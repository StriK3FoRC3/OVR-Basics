// Watch model: the grid geometry (design 7.1), the info area plan above it, the battery area plan below it (design 7.13) and the hit test. Pure maths: no drawing (WatchRender draws), no OpenVR.
using System.Globalization;

namespace OvrBasics;

internal enum BatteryDeviceKind { Headset, LeftController, RightController, Tracker }
/// <summary><see cref="Lit"/> is how lit the chip is (a shaken tracker): 0 = normal, 1 = fully lit, in between while it fades. Never changes the geometry.</summary>
internal sealed record BatteryChip(BatteryDeviceKind Kind, string ShortLabel, int Percent, bool Charging, float Lit = 0);
internal sealed record WatchInfoState(DateTime Now, IReadOnlyList<BatteryChip> Batteries);
/// <summary>A filled grid cell: <see cref="Cell"/> is the hit area (a wide button covers two cells), <see cref="Face"/> the visible button.</summary>
internal sealed record WatchSlot(string ButtonId, int Column, int Row, int Span, Rectangle Cell, Rectangle Face);

internal sealed class WatchLayout
{
    public const int CellWidth = 225, CellHeight = 131, Gap = 10, Margin = 14, FaceInset = 5, MaxUploadSide = 2048;
    /// <summary>The neon edge of the grid panel and the info glass sits this far inside its region, so the glow is never clipped at the texture edge.</summary>
    public const int GlowInset = 10;
    /// <summary>Gap between the info area and the grid area, and between the grid area and the battery area.</summary>
    public const int InfoGap = 10;
    /// <summary>The texture is never longer than this on a side (the grid keeps its pixel size; a huge clock or battery size is shrunk until it fits).</summary>
    public const int MaxTextureSide = 4096;
    /// <summary>The least factor of the clock and battery against the grid (a smaller ratio of the sizes is not drawn smaller).</summary>
    public const float MinPartFactor = .1f;
    /// <summary>Buttons = 100 % is this part of the old unit: the watch is this big in the world and the clock and battery sizes are measured against it.</summary>
    public const float ButtonBaseScale = .6f;

    private readonly WatchSlot[] slots;
    internal WatchInfoPlan? InfoPlan { get; }
    internal WatchBatteryPlan? BatteryPlan { get; }

    public Size TextureSize { get; }
    /// <summary>Buttons size / 100 * <see cref="ButtonBaseScale"/>: the grid always has its normal pixel size, so the world size of the whole texture is multiplied by this (clock and battery are laid out relative to the grid).</summary>
    public float WorldScale { get; }
    public float UploadScale { get; }
    public Size UploadSize { get; }
    /// <summary>The info area (time and date; empty when hidden): full texture width, from the top. Its glass is inset <see cref="GlowInset"/> on left, right and top; the bottom edge touches the gap.</summary>
    public Rectangle InfoBounds { get; }
    /// <summary>The grid area: always the grid's own width, centred in the texture (the texture is wider when the clock or the battery needs more room).</summary>
    public Rectangle GridBounds { get; }
    /// <summary>The battery area (the chips; empty when hidden): full texture width, below the grid area and the gap. Its glass is inset <see cref="GlowInset"/> on left, right and bottom; the top edge touches the gap.</summary>
    public Rectangle BatteryBounds { get; }
    public int Columns { get; }
    public int Rows { get; }
    /// <summary>False when Columns or Rows is 0: no button grid, only the clock and / or the battery plate.</summary>
    public bool HasGrid => Columns > 0 && Rows > 0;
    /// <summary>True when nothing at all is shown (no grid, no clock, no date, no battery chip): the watch is hidden in VR.</summary>
    public bool IsEmpty => !HasGrid && InfoPlan is null && BatteryPlan is null;
    public IReadOnlyList<WatchSlot> Slots => slots;

    private WatchLayout(int columns, int rows, Size texture, float worldScale, WatchInfoPlan? plan, Rectangle info, Rectangle grid, WatchBatteryPlan? battery, Rectangle batteryBounds, WatchSlot[] slots)
    {
        (Columns, Rows, TextureSize, WorldScale, InfoPlan, InfoBounds, GridBounds, BatteryPlan, BatteryBounds, this.slots) = (columns, rows, texture, worldScale, plan, info, grid, battery, batteryBounds, slots);
        int longer = Math.Max(texture.Width, texture.Height);
        UploadScale = longer > MaxUploadSide ? MaxUploadSide / (float)longer : 1f;
        UploadSize = UploadScale == 1f ? texture
            : new Size(Math.Max(1, (int)MathF.Round(texture.Width * UploadScale)), Math.Max(1, (int)MathF.Round(texture.Height * UploadScale)));
    }

    /// <summary>The texture width of a grid: 2 * margin + columns * cell + (columns - 1) * gap.</summary>
    public static int TextureWidthFor(int columns) => 2 * Margin + columns * CellWidth + (columns - 1) * Gap;
    public static int GridHeightFor(int rows) => 2 * Margin + rows * CellHeight + (rows - 1) * Gap;

    /// <summary>The hit area of the cell at (column, row), a wide button <paramref name="span"/> cells wide; <paramref name="gridTop"/> and <paramref name="gridLeft"/> are the position of the grid area.</summary>
    public static Rectangle CellBounds(int column, int row, int span, int gridTop = 0, int gridLeft = 0) =>
        new(gridLeft + Margin + column * (CellWidth + Gap), gridTop + Margin + row * (CellHeight + Gap), span * CellWidth + (span - 1) * Gap, CellHeight);

    /// <summary>The cell hit area at (column, row) of a layout's grid (its grid area's position included).</summary>
    public Rectangle CellBoundsOf(int column, int row, int span = 1) => CellBounds(column, row, span, GridBounds.Y, GridBounds.X);

    /// <summary>The Buttons size in the unit of the part sizes: Buttons * <see cref="ButtonBaseScale"/> (100 gives 60), rounded so the product has no float noise.</summary>
    private static float ButtonUnits(int buttonPercent) => MathF.Round(Math.Clamp(buttonPercent, AppSettings.PartSizeMin, AppSettings.PartSizeMax) * ButtonBaseScale, 3);

    /// <summary>The factor of a part (clock or battery) against the grid: its size over the Buttons size (Buttons * <see cref="ButtonBaseScale"/>), at least <see cref="MinPartFactor"/>.</summary>
    internal static float PartFactor(int partPercent, int buttonPercent) =>
        Math.Max(MinPartFactor, Math.Clamp(partPercent, AppSettings.PartSizeMin, AppSettings.PartSizeMax) / ButtonUnits(buttonPercent));

    public static Rectangle FaceOf(Rectangle cell) => Rectangle.Inflate(cell, -FaceInset, -FaceInset);

    /// <summary>Pure and deterministic: the same settings and info (the clock text may change) give the same geometry. Invalid cells are read as empty, nothing is changed.</summary>
    public static WatchLayout Create(AppSettings settings, WatchInfoState info)
    {
        int buttonPercent = Math.Clamp(settings.ButtonSizePercent, AppSettings.PartSizeMin, AppSettings.PartSizeMax);
        float clock = PartFactor(settings.ClockSizePercent, buttonPercent), battery = PartFactor(settings.BatterySizePercent, buttonPercent);
        float worldScale = ButtonUnits(buttonPercent) / 100f;
        var layout = Build(settings, info, worldScale, clock, battery);
        // Texture guard: a texture over MaxTextureSide is built again with both parts smaller (the grid is never scaled). A few passes get under the limit.
        for (int pass = 0; pass < 3; pass++)
        {
            int longer = Math.Max(layout.TextureSize.Width, layout.TextureSize.Height);
            if (longer <= MaxTextureSide) break;
            // Only the clock and battery part of the long side shrinks: the grid in it stays, so a plain 4096 / longer would stop short.
            int fixedPart = layout.TextureSize.Width >= layout.TextureSize.Height ? layout.GridBounds.Width : layout.GridBounds.Height;
            float shrink = Math.Min(MaxTextureSide / (float)longer, .98f * (MaxTextureSide - fixedPart) / (longer - fixedPart));
            (clock, battery) = (clock * shrink, battery * shrink);
            layout = Build(settings, info, worldScale, clock, battery);
        }
        return layout;
    }

    /// <summary>One layout for the part factors <paramref name="clockFactor"/> and <paramref name="batteryFactor"/> (against the grid).</summary>
    private static WatchLayout Build(AppSettings settings, WatchInfoState info, float worldScale, float clockFactor, float batteryFactor)
    {
        int columns = Math.Clamp(settings.WatchColumns, 0, AppSettings.MaxGrid), rows = Math.Clamp(settings.WatchRows, 0, AppSettings.MaxGrid);
        var chips = WatchInfoPlan.VisibleChips(settings, info);
        if (columns == 0 || rows == 0) return BuildPlatesOnly(settings, columns, rows, chips, worldScale, clockFactor, batteryFactor);
        int gridWidth = TextureWidthFor(columns);
        // The texture is as wide as the grid, or wider when the clock or the battery chips need more room; the grid stays centred.
        int width = Math.Max(gridWidth, Math.Max(WatchInfoPlan.NeededWidth(settings, gridWidth, clockFactor), WatchBatteryPlan.NeededWidth(chips, gridWidth, batteryFactor)));
        var plan = WatchInfoPlan.For(settings, gridWidth, clockFactor, width);
        int gridTop = plan is null ? 0 : plan.Height + InfoGap;
        var grid = new Rectangle((width - gridWidth) / 2, gridTop, gridWidth, GridHeightFor(rows));
        var infoBounds = plan is null ? Rectangle.Empty : new Rectangle(0, 0, width, plan.Height);
        int batteryTop = grid.Bottom + InfoGap;
        var battery = WatchBatteryPlan.For(chips, gridWidth, batteryFactor, width, batteryTop);
        var batteryBounds = battery is null ? Rectangle.Empty : new Rectangle(0, batteryTop, width, battery.Height);

        var known = new HashSet<string>(settings.Buttons.Select(b => b.Id), StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var cells = settings.WatchCells ?? [];
        string CellAt(int index) => index >= 0 && index < cells.Count ? cells[index] ?? "" : "";
        var slots = new List<WatchSlot>();
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                string id = CellAt(row * columns + column);
                if (id.Length == 0 || id == AppSettings.Span || !known.Contains(id) || !used.Add(id)) continue;
                int span = column + 1 < columns && CellAt(row * columns + column + 1) == AppSettings.Span ? 2 : 1;
                var cell = CellBounds(column, row, span, gridTop, grid.X);
                slots.Add(new WatchSlot(id, column, row, span, cell, FaceOf(cell)));
            }
        return new WatchLayout(columns, rows, new Size(width, battery is null ? grid.Bottom : batteryBounds.Bottom), worldScale, plan, infoBounds, grid, battery, batteryBounds, [.. slots]);
    }

    /// <summary>
    /// No grid: the info plate, one <see cref="InfoGap"/>, the battery plate. The info plate and the chip scale are fitted to the reference width of a 3 column grid; the chips wrap inside the widest of that,
    /// the info plate and the widest chip, and the texture then hugs the content (the info plate or the widest chip row, whichever is wider). Both plates span the texture.
    /// A plate that stands alone gets <see cref="GlowInset"/> of room on its open side, so its glow is not cut off.
    /// </summary>
    private static WatchLayout BuildPlatesOnly(AppSettings settings, int columns, int rows, List<BatteryChip> chips, float worldScale, float clockFactor, float batteryFactor)
    {
        int reference = TextureWidthFor(3);
        int infoNeeded = WatchInfoPlan.NeededWidth(settings, reference, clockFactor);
        int wrapWidth = Math.Max(reference, Math.Max(infoNeeded, WatchBatteryPlan.NeededWidth(chips, reference, batteryFactor)));
        int width = Math.Max(infoNeeded, WatchBatteryPlan.RowsWidth(chips, reference, batteryFactor, wrapWidth));
        if (width == 0) return new WatchLayout(columns, rows, new Size(1, 1), worldScale, null, Rectangle.Empty, Rectangle.Empty, null, Rectangle.Empty, []);
        var plan = WatchInfoPlan.For(settings, reference, clockFactor, width);
        int batteryTop = plan is null ? GlowInset : plan.Height + InfoGap;
        var battery = WatchBatteryPlan.For(chips, reference, batteryFactor, width, batteryTop);
        var infoBounds = plan is null ? Rectangle.Empty : new Rectangle(0, 0, width, plan.Height);
        var batteryBounds = battery is null ? Rectangle.Empty : new Rectangle(0, batteryTop, width, battery.Height);
        int height = battery is null ? infoBounds.Bottom + GlowInset : batteryBounds.Bottom;
        return new WatchLayout(columns, rows, new Size(width, height), worldScale, plan, infoBounds, Rectangle.Empty, battery, batteryBounds, []);
    }

    /// <summary>The index into <see cref="Slots"/> of the button under the point (texture pixels), or -1. The full cell is the hit area; gaps and empty cells hit nothing.</summary>
    public int HitTest(PointF texturePoint)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            var cell = slots[i].Cell;
            if (texturePoint.X >= cell.Left && texturePoint.X < cell.Right && texturePoint.Y >= cell.Top && texturePoint.Y < cell.Bottom) return i;
        }
        return -1;
    }

    /// <summary>True when both layouts draw the same boxes (so a picture or strip set can be kept). The clock text and the battery percents do not count.</summary>
    public bool SameGeometry(WatchLayout other) =>
        TextureSize == other.TextureSize && WorldScale == other.WorldScale && UploadSize == other.UploadSize && InfoBounds == other.InfoBounds && GridBounds == other.GridBounds && BatteryBounds == other.BatteryBounds
        && InfoKey == other.InfoKey && BatteryKey == other.BatteryKey && slots.AsSpan().SequenceEqual(other.slots);

    /// <summary>All info boxes and sizes as text (empty without an info area).</summary>
    internal string InfoKey => InfoPlan?.Key ?? "";

    /// <summary>All chip boxes, sizes and the chip identities as text (empty without a battery area).</summary>
    internal string BatteryKey => BatteryPlan?.Key ?? "";
}

/// <summary>The info area: where the time and the date go (texture pixels), computed from the widest possible texts so the boxes never move while the clock ticks.</summary>
internal sealed class WatchInfoPlan
{
    internal readonly record struct TextBox(Rectangle Box, int Size, StringAlignment Align);

    public const int TimeMax = 64, TimeMinWide = 44, DateSide = 26, TimeGap = 36, ChipGapX = 10, ChipGapY = 8, PadTop = 18, StackedGapMin = 8;
    /// <summary>The top and bottom padding of the info and battery glass at a factor: 18 scaled, never under 8 or over 48.</summary>
    public const int PadTopMin = 8, PadTopMax = 48;
    public static int PadTopFor(float factor) => Math.Clamp((int)MathF.Round(PadTop * factor), PadTopMin, PadTopMax);
    /// <summary>Stacked layout: the date is at most this part of the time size, and the gap under the time is at least <see cref="StackedGapRatio"/> of the time size.</summary>
    public const float StackedDateMaxRatio = .6f, StackedGapRatio = .2f;
    public static int StackedGap(int timeSize) => Math.Max(StackedGapMin, (int)MathF.Ceiling(timeSize * StackedGapRatio) + 2);
    /// <summary>The ink height of digits and of date text (with the letters that hang below the line), in em.</summary>
    public const float CapHeight = .72f, DateInkHeight = .94f;
    public const int ChipHeight = 46;
    public const float ChipMinScale = .7f;

    public int Height { get; private init; }
    /// <summary>The glass shape rectangle (inset from the info area on left, right and top).</summary>
    public Rectangle Glass { get; private init; }
    public TextBox? Time { get; private init; }
    public TextBox? Date { get; private init; }
    public string Key { get; private init; } = "";

    /// <summary>The chips the watch shows: the info's list limited by the three device switches; with icons only their label is empty (no text, no room for it).</summary>
    public static List<BatteryChip> VisibleChips(AppSettings settings, WatchInfoState info) => !settings.ShowBattery ? [] : [.. info.Batteries.Where(chip => chip.Kind switch
    {
        BatteryDeviceKind.Headset => settings.BatteryHeadset,
        BatteryDeviceKind.Tracker => settings.BatteryTrackers,
        _ => settings.BatteryControllers
    }).Select(chip => settings.BatteryIconsOnly ? chip with { ShortLabel = "" } : chip)];

    /// <summary>
    /// The plan in a texture <paramref name="width"/> (at least <see cref="NeededWidth"/>; the content is centred), or null when neither time nor date is shown (the batteries have their own area below the grid, <see cref="WatchBatteryPlan"/>).
    /// <paramref name="gridWidth"/> is the width of the grid: the arrangement (side by side or stacked) is decided for it at factor 1, then every size is scaled by <paramref name="factor"/>.
    /// </summary>
    public static WatchInfoPlan? For(AppSettings settings, int gridWidth, float factor, int width)
    {
        var recipe = RecipeFor(settings, gridWidth, factor);
        if (recipe is null) return null;
        string cacheKey = $"{recipe.Key}|{width}";
        lock (memo)
        {
            if (memoKey == cacheKey && memoPlan is not null) return memoPlan;
        }
        var plan = Build(recipe, width);
        lock (memo) (memoKey, memoPlan) = (cacheKey, plan);
        return plan;
    }

    /// <summary>The width the info plate needs (its content and the side paddings), 0 when neither time nor date is shown.</summary>
    public static int NeededWidth(AppSettings settings, int gridWidth, float factor) => RecipeFor(settings, gridWidth, factor)?.NeededWidth ?? 0;

    private static readonly object memo = new();
    private static string? memoKey;
    private static WatchInfoPlan? memoPlan;
    private static string? recipeKey;
    private static Recipe? recipeMemo;

    private enum Arrangement { TimeOnly, DateOnly, SideBySide, Stacked }

    /// <summary>The sizes of one plan before it is placed in a width: what is shown where, the font sizes, the gap and how wide the content is.</summary>
    private sealed record Recipe(string Key, Arrangement Arrangement, bool DateFirst, int TimeSize, int DateSize, int Gap, int TimeWidth, int DateWidth, int SidePad, int PadTop, int NeededWidth);

    private static int TimeInk(int size) => (int)MathF.Ceiling(size * CapHeight);
    private static int DateInk(int size) => (int)MathF.Ceiling(size * DateInkHeight);

    private static Recipe? RecipeFor(AppSettings settings, int gridWidth, float factor)
    {
        var culture = CultureInfo.CurrentCulture;
        bool showTime = settings.ShowTime, showDate = settings.ShowDate;
        if (!showTime && !showDate) return null;
        string key = $"{gridWidth}|{showTime}|{showDate}|{settings.ClockFormat}|{settings.ShowSeconds}|{culture.Name}|{settings.DatePosition}|{factor}";
        lock (memo)
        {
            if (recipeKey == key && recipeMemo is not null) return recipeMemo;
        }
        var recipe = MakeRecipe(key, settings, culture, gridWidth, factor, showTime, showDate);
        lock (memo) (recipeKey, recipeMemo) = (key, recipe);
        return recipe;
    }

    /// <summary>
    /// Step 1: the base plan for the grid width at factor 1 (side by side or stacked, the biggest sizes that fit). Step 2: every font size, the gap and the top padding scaled by <paramref name="k"/>
    /// (a text is not shrunk to fit any more: when it needs more room the texture gets wider). The arrangement is decided in step 1 only, so it never flips while the size changes.
    /// </summary>
    private static Recipe MakeRecipe(string key, AppSettings settings, CultureInfo culture, int gridWidth, float k, bool showTime, bool showDate)
    {
        bool narrow = gridWidth < 400;
        int sidePad = narrow ? 10 : 22;
        int avail = gridWidth - 2 * (WatchLayout.GlowInset + sidePad);
        string timeTemplate = showTime ? WatchText.WidestTime(settings, culture) : "", dateTemplate = showDate ? WatchText.WidestDate(culture) : "";
        int TimeWidth(int size) => (int)MathF.Ceiling(WatchFonts.Measure(timeTemplate, size)) + 2;
        int DateWidth(int size) => (int)MathF.Ceiling(WatchFonts.Measure(dateTemplate, size)) + 2;

        Arrangement arrangement;
        bool dateFirst = false;
        int timeSize = 0, dateSize = 0, gap = 0;
        if (showTime && showDate)
        {
            var position = settings.DatePosition;
            arrangement = Arrangement.Stacked;
            if (position is DatePosition.Right or DatePosition.Left)
            {
                int dateWidth = DateWidth(DateSide);
                for (int size = TimeMax; size >= TimeMinWide; size -= 2)
                    if (TimeWidth(size) + TimeGap + dateWidth <= avail) { timeSize = size; break; }
                if (timeSize > 0) (arrangement, dateFirst, dateSize, gap) = (Arrangement.SideBySide, position == DatePosition.Left, DateSide, TimeGap);
            }
            if (arrangement == Arrangement.Stacked)
            {
                // Stacked (narrow panels, or Above / Below): the time as big as fits, the date next to it (under it, or over it for Above).
                timeSize = FitSize(TimeMax, narrow ? 24 : 32, avail, TimeWidth);
                int dateCap = Math.Max(10, (int)(timeSize * StackedDateMaxRatio));
                dateSize = FitSize(Math.Min(narrow ? 28 : 30, dateCap), Math.Min(narrow ? 14 : 22, dateCap), avail, DateWidth);
                gap = StackedGap(timeSize);
                dateFirst = position == DatePosition.Above;
            }
        }
        else if (showTime)
        {
            arrangement = Arrangement.TimeOnly;
            timeSize = FitSize(TimeMax, narrow ? 24 : 32, avail, TimeWidth);
        }
        else
        {
            arrangement = Arrangement.DateOnly;
            dateSize = FitSize(36, narrow ? 14 : 22, avail, DateWidth);
        }

        int Scaled(int value, int min) => value == 0 ? 0 : Math.Max(min, (int)MathF.Round(value * k));
        (timeSize, dateSize, gap) = (Scaled(timeSize, 2), Scaled(dateSize, 2), Scaled(gap, 1));
        int timeWidthPx = showTime ? TimeWidth(timeSize) : 0, dateWidthPx = showDate ? DateWidth(dateSize) : 0;
        int content = arrangement switch
        {
            Arrangement.SideBySide => timeWidthPx + gap + dateWidthPx,
            _ => Math.Max(timeWidthPx, dateWidthPx)
        };
        return new Recipe(key, arrangement, dateFirst, timeSize, dateSize, gap, timeWidthPx, dateWidthPx, sidePad, PadTopFor(k), content + 2 * (WatchLayout.GlowInset + sidePad));
    }

    private static WatchInfoPlan Build(Recipe r, int width)
    {
        int left = WatchLayout.GlowInset + r.SidePad, avail = width - 2 * left;
        int y = WatchLayout.GlowInset + r.PadTop;
        TextBox? time = null, date = null;
        int headerHeight;
        switch (r.Arrangement)
        {
            case Arrangement.SideBySide:
            {
                // The pair is centred. The date's box is its digits and capitals only, so their middle is level with the middle of the time's digits
                // (letters that hang below the line reach under the box, into the room the taller time leaves).
                int start = left + (avail - (r.TimeWidth + r.Gap + r.DateWidth)) / 2;
                int timeX = r.DateFirst ? start + r.DateWidth + r.Gap : start, dateX = r.DateFirst ? start : start + r.TimeWidth + r.Gap;
                int timeInk = TimeInk(r.TimeSize), dateCaps = TimeInk(r.DateSize);
                headerHeight = Math.Max(timeInk, DateInk(r.DateSize));
                time = new(new Rectangle(timeX, y + (headerHeight - timeInk) / 2, r.TimeWidth, timeInk), r.TimeSize, StringAlignment.Center);
                date = new(new Rectangle(dateX, y + (headerHeight - dateCaps) / 2, r.DateWidth, dateCaps), r.DateSize, StringAlignment.Center);
                break;
            }
            case Arrangement.Stacked:
            {
                // The date's box is its digits and capitals only, so the gap to the time looks the same with the date above or below.
                // Letters that hang below the line reach under the box: into the gap (date above) or into the bottom padding (date below).
                int timeInk = TimeInk(r.TimeSize), dateCaps = TimeInk(r.DateSize), tails = DateInk(r.DateSize) - dateCaps;
                int timeY = r.DateFirst ? y + dateCaps + r.Gap : y, dateY = r.DateFirst ? y : y + timeInk + r.Gap;
                time = new(new Rectangle(left + (avail - r.TimeWidth) / 2, timeY, r.TimeWidth, timeInk), r.TimeSize, StringAlignment.Center);
                date = new(new Rectangle(left + (avail - r.DateWidth) / 2, dateY, r.DateWidth, dateCaps), r.DateSize, StringAlignment.Center);
                // A huge clock has tails longer than the bottom padding (it stops growing at PadTopMax): the plate then grows so a third of the padding stays clear under them.
                int tailRoom = r.DateFirst ? 0 : Math.Max(0, tails + r.PadTop / 3 - r.PadTop);
                headerHeight = timeInk + r.Gap + dateCaps + tailRoom;
                break;
            }
            case Arrangement.TimeOnly:
                time = new(new Rectangle(left + (avail - r.TimeWidth) / 2, y, r.TimeWidth, TimeInk(r.TimeSize)), r.TimeSize, StringAlignment.Center);
                headerHeight = TimeInk(r.TimeSize);
                break;
            default:
                date = new(new Rectangle(left + (avail - r.DateWidth) / 2, y, r.DateWidth, DateInk(r.DateSize)), r.DateSize, StringAlignment.Center);
                headerHeight = DateInk(r.DateSize);
                break;
        }

        int height = WatchLayout.GlowInset + r.PadTop + headerHeight + r.PadTop;
        string key = $"{width}|{height}|T{time}|D{date}";
        return new WatchInfoPlan
        {
            Height = height, Glass = new Rectangle(WatchLayout.GlowInset, WatchLayout.GlowInset, width - 2 * WatchLayout.GlowInset, height - WatchLayout.GlowInset),
            Time = time, Date = date, Key = key
        };
    }

    /// <summary>The biggest size from <paramref name="max"/> down (step 2) whose width fits; <paramref name="min"/> when none does.</summary>
    private static int FitSize(int max, int min, int avail, Func<int, int> width)
    {
        for (int size = max; size > min; size -= 2)
            if (width(size) <= avail) return size;
        return min;
    }
}

/// <summary>
/// The battery area below the grid: where the chips go (texture pixels, absolute), computed from the widest possible percent text so nothing moves while the levels change.
/// One scale for all chips, so the widest fits; they wrap into as many centred rows as needed. The glass is inset on left, right and bottom; its top edge touches the gap above.
/// The base scale is what fits the grid width (as it always was); the battery size then multiplies it, and the texture gets wider when the widest chip needs more room.
/// </summary>
internal sealed class WatchBatteryPlan
{
    public int Height { get; private init; }
    /// <summary>The glass shape rectangle (inset from the battery area on left, right and bottom).</summary>
    public Rectangle Glass { get; private init; }
    public IReadOnlyList<BatteryChip> Chips { get; private init; } = [];
    public IReadOnlyList<Rectangle> ChipRects { get; private init; } = [];
    public float ChipScale { get; private init; } = 1;
    public string Key { get; private init; } = "";

    /// <summary>
    /// The plan in a texture <paramref name="width"/> (at least <see cref="NeededWidth"/>) whose battery area starts at <paramref name="top"/>, or null when no chip is shown.
    /// <paramref name="gridWidth"/> is the width of the grid; <paramref name="factor"/> the battery size against the grid.
    /// </summary>
    public static WatchBatteryPlan? For(List<BatteryChip> chips, int gridWidth, float factor, int width, int top)
    {
        if (chips.Count == 0) return null;
        string cacheKey = $"{gridWidth}|{width}|{top}|{factor}|" + ChipIdentity(chips);
        lock (memo)
        {
            if (memoKey == cacheKey && memoPlan is not null) return memoPlan;
        }
        var (scale, _) = Sizing(chips, gridWidth, factor);
        var plan = Build(width, top, chips, scale, SidePadFor(gridWidth), WatchInfoPlan.PadTopFor(factor));
        lock (memo) (memoKey, memoPlan) = (cacheKey, plan);
        return plan;
    }

    /// <summary>The width the battery plate needs (the widest chip and the side paddings), 0 when no chip is shown.</summary>
    public static int NeededWidth(List<BatteryChip> chips, int gridWidth, float factor) => chips.Count == 0 ? 0 : Sizing(chips, gridWidth, factor).Needed;

    /// <summary>The width the battery plate needs when the chips wrap inside a texture <paramref name="width"/>: the widest row and the side paddings (0 when no chip is shown).</summary>
    public static int RowsWidth(List<BatteryChip> chips, int gridWidth, float factor, int width)
    {
        if (chips.Count == 0) return 0;
        var (scale, _) = Sizing(chips, gridWidth, factor);
        int left = WatchLayout.GlowInset + SidePadFor(gridWidth), avail = width - 2 * left;
        int gapX = Math.Max(1, (int)MathF.Round(WatchInfoPlan.ChipGapX * scale)), widest = 0;
        foreach (var row in SplitRows(chips, scale, gapX, avail)) widest = Math.Max(widest, row.Width);
        return widest + 2 * left;
    }

    /// <summary>
    /// The chips of each row, in order. There are as many rows as filling each one up to <paramref name="avail"/> needs; the chips are then spread evenly over them
    /// (5 in 2 rows = 3 + 2), the earlier rows taking the extra ones. When an even row would not fit, the filled rows stay.
    /// </summary>
    private static List<(int First, int Count, int Width)> SplitRows(List<BatteryChip> chips, float scale, int gapX, int avail)
    {
        int RowWidth(int first, int count) => Enumerable.Range(first, count).Sum(i => WatchChipMetrics.Width(chips[i], scale)) + (count - 1) * gapX;
        var filled = new List<(int First, int Count, int Width)>();
        for (int index = 0; index < chips.Count;)
        {
            int count = 1;
            while (index + count < chips.Count && RowWidth(index, count + 1) <= avail) count++;
            filled.Add((index, count, RowWidth(index, count)));
            index += count;
        }
        var even = new List<(int First, int Count, int Width)>();
        for (int row = 0, first = 0; row < filled.Count; row++)
        {
            int count = chips.Count / filled.Count + (row < chips.Count % filled.Count ? 1 : 0);
            even.Add((first, count, RowWidth(first, count)));
            first += count;
        }
        return even.All(row => row.Count == 1 || row.Width <= avail) ? even : filled;
    }

    private static readonly object memo = new();
    private static string? memoKey;
    private static WatchBatteryPlan? memoPlan;
    private static string? sizingKey;
    private static (float Scale, int Needed) sizingMemo;

    private static string ChipIdentity(List<BatteryChip> chips) => string.Join(",", chips.Select(c => c.Kind + ":" + c.ShortLabel));
    private static int SidePadFor(int gridWidth) => gridWidth < 400 ? 10 : 22;

    /// <summary>The chip scale (the base scale that fits the grid width, times <paramref name="factor"/>) and the width that scale needs.</summary>
    private static (float Scale, int Needed) Sizing(List<BatteryChip> chips, int gridWidth, float factor)
    {
        string key = $"{gridWidth}|{factor}|" + ChipIdentity(chips);
        lock (memo)
        {
            if (sizingKey == key) return sizingMemo;
        }
        int left = WatchLayout.GlowInset + SidePadFor(gridWidth);
        float s0 = 1;
        while (s0 > WatchInfoPlan.ChipMinScale && chips.Max(c => WatchChipMetrics.Width(c, s0)) > gridWidth - 2 * left) s0 = MathF.Round(s0 - .02f, 2);
        float scale = MathF.Round(s0 * factor, 4);
        var result = (scale, chips.Max(c => WatchChipMetrics.Width(c, scale)) + 2 * left);
        lock (memo) (sizingKey, sizingMemo) = (key, result);
        return result;
    }

    private static WatchBatteryPlan Build(int width, int top, List<BatteryChip> chips, float scale, int sidePad, int padTop)
    {
        int left = WatchLayout.GlowInset + sidePad, avail = width - 2 * left;
        var m = new WatchChipMetrics(scale);
        int rowGap = Math.Max(1, (int)MathF.Round(WatchInfoPlan.ChipGapY * scale)), gapX = Math.Max(1, (int)MathF.Round(WatchInfoPlan.ChipGapX * scale));
        var chipRects = new List<Rectangle>();
        int chipY = top + padTop;
        foreach (var (first, count, rowWidth) in SplitRows(chips, scale, gapX, avail))
        {
            int x = left + (avail - rowWidth) / 2;
            for (int i = first; i < first + count; i++)
            {
                int w = WatchChipMetrics.Width(chips[i], scale);
                chipRects.Add(new Rectangle(x, chipY, w, m.Height));
                x += w + gapX;
            }
            chipY += m.Height + rowGap;
        }
        int chipsBottom = chipY - rowGap;
        int height = chipsBottom + padTop + WatchLayout.GlowInset - top;
        string key = $"{width}|{top}|{height}|S{scale}|" + string.Join(";", chipRects.Select((r, i) => $"{chips[i].Kind}:{chips[i].ShortLabel}:{r}"));
        return new WatchBatteryPlan
        {
            Height = height, Glass = new Rectangle(WatchLayout.GlowInset, top, width - 2 * WatchLayout.GlowInset, height - WatchLayout.GlowInset),
            Chips = chips, ChipRects = chipRects, ChipScale = scale, Key = key
        };
    }
}

/// <summary>Chip sizes at a scale (1 = the VR size: 46 px high, 22 px text). Every size is at least 1 px, so any scale from tiny to huge gives a drawable chip.</summary>
internal readonly struct WatchChipMetrics(float scale)
{
    private static int Px(float value) => Math.Max(1, (int)MathF.Round(value));

    public int Height { get; } = Px(WatchInfoPlan.ChipHeight * scale);
    public float Scale => scale;
    public int Pad => Px(14 * scale);
    /// <summary>The device icon: 26 px at first, made 40% bigger on request (the battery body keeps its size).</summary>
    public int Icon => Px(26 * 1.4f * scale);
    public int GapIcon => Px(6 * scale);
    public int GapGlyph => Px(10 * scale);
    /// <summary>The battery body (the number sits inside it); the same width for every level, so "100" and "100" with the bolt both fit.</summary>
    public int GlyphWidth => Px(62 * scale);
    public int GlyphHeight => Px(30 * scale);
    public int Nub => Math.Max(2, (int)MathF.Round(4 * scale));
    public int GapNub => Px(2 * scale);
    public float Font => 22 * scale;
    public float NumberFont => 24 * scale;

    public static int LabelWidth(BatteryChip chip, float scale) => chip.ShortLabel.Length == 0 ? 0 : (int)MathF.Ceiling(WatchFonts.Measure(chip.ShortLabel, 22 * scale)) + 2;

    /// <summary>Label plus its gap to the battery body; nothing at all for an empty label (icons only).</summary>
    public int LabelSpan(BatteryChip chip) => chip.ShortLabel.Length == 0 ? 0 : LabelWidth(chip, scale) + GapGlyph;

    /// <summary>Chip width from its label and the fixed battery body, so a level changing never moves anything.</summary>
    public static int Width(BatteryChip chip, float scale)
    {
        var m = new WatchChipMetrics(scale);
        return m.Pad + m.Icon + m.GapIcon + m.LabelSpan(chip) + m.GlyphWidth + m.GapNub + m.Nub + m.Pad;
    }
}

/// <summary>The info texts. The widest versions (digits as 8) size the boxes; the real ones are drawn into them.</summary>
internal static class WatchText
{
    /// <summary>The time as the settings want it: 24 h, 12 h (always AM or PM) or the culture's short pattern (long pattern with seconds).</summary>
    public static string Time(AppSettings settings, DateTime now, CultureInfo culture)
    {
        bool seconds = settings.ShowSeconds;
        string AmPm() => now.Hour < 12 ? "AM" : "PM";
        switch (settings.ClockFormat)
        {
            case ClockFormat.H24: return now.ToString(seconds ? "HH':'mm':'ss" : "HH':'mm", CultureInfo.InvariantCulture);
            case ClockFormat.H12: return now.ToString(seconds ? "h':'mm':'ss" : "h':'mm", CultureInfo.InvariantCulture) + " " + AmPm();
        }
        string pattern = seconds ? culture.DateTimeFormat.LongTimePattern : culture.DateTimeFormat.ShortTimePattern;
        string text = now.ToString(pattern, culture).Trim();
        if (!pattern.Contains('h')) return text; // a 24 hour pattern stays as it is
        string designator = now.Hour < 12 ? culture.DateTimeFormat.AMDesignator : culture.DateTimeFormat.PMDesignator;
        return pattern.Contains('t') && designator.Trim().Length > 0 ? text.ToUpper(culture) : text + " " + AmPm();
    }

    /// <summary>The date, such as "Sun 20 Dec" (current culture's short names).</summary>
    public static string Date(DateTime now, CultureInfo culture) => now.ToString("ddd d MMM", culture);

    /// <summary>The widest time text: every digit an 8, the wider of 10:44 (morning) and 22:44 (evening).</summary>
    public static string WidestTime(AppSettings settings, CultureInfo culture)
    {
        string Template(int hour) => new(Time(settings, new DateTime(2000, 1, 1, hour, 44, 44), culture).Select(c => char.IsDigit(c) ? '8' : c).ToArray());
        string morning = Template(10), evening = Template(22);
        return WatchFonts.Measure(evening, 40) > WatchFonts.Measure(morning, 40) ? evening : morning;
    }

    /// <summary>The widest date text: the widest day name, "88" and the widest month name.</summary>
    public static string WidestDate(CultureInfo culture)
    {
        var format = culture.DateTimeFormat;
        string Widest(IEnumerable<string> names) => names.Where(n => n.Length > 0).OrderByDescending(n => WatchFonts.Measure(n, 26)).FirstOrDefault() ?? "";
        return $"{Widest(format.AbbreviatedDayNames)} 88 {Widest(format.AbbreviatedMonthGenitiveNames.Concat(format.AbbreviatedMonthNames))}";
    }
}

/// <summary>Cached semibold fonts and text measuring for the watch (one measuring surface, locked).</summary>
internal static class WatchFonts
{
    private static readonly object gate = new();
    private static readonly Dictionary<int, Font> fonts = [];
    private static readonly Bitmap measureBitmap = new(1, 1);
    private static readonly Graphics measure = Graphics.FromImage(measureBitmap);
    private static readonly StringFormat typographic = new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };

    /// <summary>The semibold font of a pixel size (quarter pixel steps). Shared: never dispose it.</summary>
    public static Font Get(float pixels)
    {
        int key = (int)MathF.Round(Math.Max(1, pixels) * 4);
        lock (gate)
        {
            if (!fonts.TryGetValue(key, out var font))
            {
                if (fonts.Count > 300) fonts.Clear();
                fonts[key] = font = InterfaceStyle.CreateFont(key / 4f, semibold: true);
            }
            return font;
        }
    }

    /// <summary>The font of the battery numbers and the width of the outline stroke that makes it bolder (0 when the font is a real bold face).</summary>
    internal readonly record struct NumberFace(Font Font, float Stroke);

    /// <summary>Outline stroke of a font without a bold face: this part of the font size, drawn in the text colour round the glyphs.</summary>
    public const float FauxBoldStroke = .04f;
    private static readonly Dictionary<int, NumberFace> numberFaces = [];
    private static readonly FontFamily textFamily = new(InterfaceStyle.FontFamily);

    /// <summary>
    /// The number face of a pixel size: the bold face of the watch font's family when it has one (or the watch font itself when that already is bold), else the watch font with a thin outline stroke.
    /// Shared: never dispose the font.
    /// </summary>
    public static NumberFace GetNumber(float pixels)
    {
        int key = (int)MathF.Round(Math.Max(1, pixels) * 4);
        var plain = Get(pixels);
        lock (gate)
        {
            if (!numberFaces.TryGetValue(key, out var face))
            {
                if (numberFaces.Count > 300) numberFaces.Clear();
                // The Semibold family has no Bold style of its own (GDI+ answers yes but draws the same weight): the Bold face lives in the text family it is a weight of.
                if ((plain.Style & FontStyle.Bold) != 0) face = new NumberFace(plain, 0);
                else if (textFamily.IsStyleAvailable(FontStyle.Bold)) face = new NumberFace(new Font(textFamily, key / 4f, FontStyle.Bold, GraphicsUnit.Pixel), 0);
                else face = new NumberFace(plain, FauxBoldStroke * key / 4f);
                numberFaces[key] = face;
            }
            return face;
        }
    }

    /// <summary>Width in pixels of a battery number (the outline stroke included).</summary>
    public static float MeasureNumber(string text, float pixels)
    {
        var face = GetNumber(pixels);
        lock (gate) return measure.MeasureString(text, face.Font, PointF.Empty, typographic).Width + face.Stroke;
    }

    /// <summary>Width in pixels of the text with no side padding (the way the neon digits and the chip texts are drawn).</summary>
    public static float Measure(string text, float pixels)
    {
        var font = Get(pixels);
        lock (gate) return measure.MeasureString(text, font, PointF.Empty, typographic).Width;
    }
}
