// ConfigPanel page "Layout" (design 5.9 / 7.1): Columns and Rows steppers, Date (position), Take all off, the real watch (clock plate, grid, battery plate; the shared render of the preview) with the editing on top and the Clock, Buttons and Battery size steppers under it, and the palette of buttons that are not on it.
// Buttons are dragged with the pointer (mouse or VR): grid -> grid swaps, palette -> cell places, grid -> the list card removes (a release anywhere else cancels), a drop on the line between two cells of a row makes a wide button.
// The edits themselves are in WatchGridEdit; every change goes through Apply.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private const int LayoutCardTop = 196, LayoutCardHeight = 508;
    internal static readonly Rectangle LayoutMenuCard = new(ContentLeft, LayoutCardTop, 772, LayoutCardHeight),
        LayoutListCard = new(LayoutMenuCard.Right + 12, LayoutCardTop, ContentRight - LayoutMenuCard.Right - 12, LayoutCardHeight);
    /// <summary>The three size steppers at the bottom of the Watch card, under the picture: Clock, Buttons, Battery (equal width, 10 apart, one row high, inside the card's 14 px side inset).</summary>
    internal const int LayoutSizeGap = 10;
    /// <summary>The chip width of the size steppers (two 50 px buttons and room for 500%).</summary>
    private const int LayoutSizeChipWidth = 150, LayoutSizeLabelSize = 15;
    internal static readonly Rectangle[] LayoutSizeTiles = [.. Enumerable.Range(0, 3).Select(i =>
    {
        int width = (LayoutMenuCard.Width - 28 - 2 * LayoutSizeGap) / 3;
        return new Rectangle(LayoutMenuCard.X + 14 + i * (width + LayoutSizeGap), LayoutMenuCard.Bottom - CardBottomPad - RowHeight, width, RowHeight);
    })];
    /// <summary>The grid picture is drawn at the biggest scale that fits this area (never bigger than <see cref="LayoutMaxScale"/>); it ends 10 px above the size steppers.</summary>
    internal static readonly Rectangle LayoutPictureArea = new(LayoutMenuCard.X + 14, LayoutCardTop + CardHeader, LayoutMenuCard.Width - 28, LayoutSizeTiles[0].Y - 10 - (LayoutCardTop + CardHeader));
    private const string LayoutNote = "{0} of {1} used. Tap to add, drag to move. Between two = wide.";
    private const string LayoutNoteNoGrid = "No buttons: clock and battery only.", LayoutNoGridMessage = "The watch has no grid. Set Columns and Rows to 1 or more.";
    private const float LayoutMaxScale = .65f;
    private const int PaletteCardWidth = 128, PaletteCardHeight = 75, PaletteGap = 8, DragThreshold = 6;
    private const int PaletteMaxItems = AppSettings.MaxButtons;
    /// <summary>The palette while it scrolls: two columns of mini buttons, clipped to this area; its scrollbar is right of it. Without a scrollbar the palette sits centred in the card (<see cref="LayoutListAreaFor"/>).</summary>
    internal static readonly Rectangle LayoutListArea = new(LayoutListCard.X + 14, LayoutCardTop + CardHeader, 2 * PaletteCardWidth + PaletteGap, LayoutCardHeight - CardHeader - CardBottomPad),
        LayoutScrollTrack = new(LayoutListCard.Right - 28, LayoutCardTop + CardHeader, ScrollBarWidth, LayoutCardHeight - CardHeader - CardBottomPad);
    /// <summary>The chip widths of the top strip: the Columns and Rows steppers (two 50 px buttons and room for 10) and the Date position choice (a word and a chevron).</summary>
    private const int LayoutStepperChipWidth = 140, LayoutDateChipWidth = 118;

    /// <summary>The Date position options in the order a click steps through them.</summary>
    private static readonly DatePosition[] DatePositionOrder = [DatePosition.Right, DatePosition.Below, DatePosition.Left, DatePosition.Above];
    internal static DatePosition NextDatePosition(DatePosition position) => DatePositionOrder[(Array.IndexOf(DatePositionOrder, position) + 1) % DatePositionOrder.Length];
    internal static string DatePositionText(DatePosition position) => position.ToString();

    /// <summary>A button being dragged: <see cref="From"/> is the cell it came from (-1 = the palette); <see cref="Active"/> once the pointer moved more than a few pixels (before that a press is a tap).</summary>
    private sealed record LayoutDragState(string Id, int From, PointF Start, PointF Pointer, bool Active);
    private LayoutDragState? layoutDrag;

    private bool HoverSuppressed => layoutDrag is { Active: true };

    // ---- Geometry (design 5.9) ----

    /// <summary>Picture pixels per texture pixel: as big as fits the area in both directions (the whole watch: clock plate, grid, battery plate), never more than 0.65.</summary>
    internal static float LayoutScale(WatchLayout layout) => Math.Min(LayoutMaxScale, Math.Min(
        LayoutPictureArea.Width / (float)layout.TextureSize.Width, LayoutPictureArea.Height / (float)layout.TextureSize.Height));

    /// <summary>The picture of the whole watch, centred in its area.</summary>
    internal static Rectangle LayoutPicture(WatchLayout layout)
    {
        float scale = LayoutScale(layout);
        int width = (int)(layout.TextureSize.Width * scale), height = (int)(layout.TextureSize.Height * scale);
        return new(LayoutPictureArea.X + (LayoutPictureArea.Width - width) / 2, LayoutPictureArea.Y + (LayoutPictureArea.Height - height) / 2, width, height);
    }

    /// <summary>One grid cell in the picture (<paramref name="span"/> 2: that cell and the one to its right).</summary>
    internal static Rectangle LayoutCell(WatchLayout layout, int cell, int span = 1)
    {
        float scale = LayoutScale(layout);
        var b = layout.CellBoundsOf(cell % layout.Columns, cell / layout.Columns, span);
        var origin = LayoutPicture(layout).Location;
        return Rectangle.FromLTRB(origin.X + (int)MathF.Round(b.Left * scale), origin.Y + (int)MathF.Round(b.Top * scale),
            origin.X + (int)MathF.Round(b.Right * scale), origin.Y + (int)MathF.Round(b.Bottom * scale));
    }

    /// <summary>
    /// Where a point of the panel lands on the grid: on the line between two cells of a row (within a fifth of a cell either side of it) it is the left one of the two with wide set; otherwise the cell
    /// under it (a little forgiving across the gaps); -1 for anywhere else (the list, the rest of the page).
    /// </summary>
    internal static (int Cell, bool Wide) LayoutDropAt(PointF point, WatchLayout layout)
    {
        if (!layout.HasGrid) return (-1, false);
        int columns = layout.Columns, count = columns * layout.Rows;
        for (int cell = 0; cell < count; cell++)
        {
            if (cell % columns == columns - 1) continue;
            var left = LayoutCell(layout, cell);
            float edge = (left.Right + LayoutCell(layout, cell + 1).Left) / 2f;
            if (Math.Abs(point.X - edge) <= left.Width * .2f && point.Y >= left.Top - 2 && point.Y <= left.Bottom + 2) return (cell, true);
        }
        var at = Point.Truncate(point);
        for (int cell = 0; cell < count; cell++)
            if (Rectangle.Inflate(LayoutCell(layout, cell), 2, 2).Contains(at)) return (cell, false);
        return (-1, false);
    }

    /// <summary>True when a list of <paramref name="items"/> buttons is taller than the palette area (the scrollbar shows).</summary>
    internal static bool PaletteScrolls(int items) => PaletteContentHeight(items) > LayoutListArea.Height;

    /// <summary>The palette area for a list of <paramref name="items"/> buttons: <see cref="LayoutListArea"/> when the scrollbar shows, else the same size centred in the card.</summary>
    internal static Rectangle LayoutListAreaFor(int items) =>
        PaletteScrolls(items) ? LayoutListArea : LayoutListArea with { X = LayoutListCard.X + (LayoutListCard.Width - LayoutListArea.Width) / 2 };

    /// <summary>The palette card of an entry (index counts across, then down) in a list of <paramref name="items"/> buttons that is scrolled by <paramref name="scrolled"/> pixels.</summary>
    internal static Rectangle PaletteCard(int index, int scrolled, int items)
    {
        var area = LayoutListAreaFor(items);
        return new(area.X + index % 2 * (PaletteCardWidth + PaletteGap), area.Y + index / 2 * (PaletteCardHeight + PaletteGap) - scrolled, PaletteCardWidth, PaletteCardHeight);
    }

    private static int PaletteContentHeight(int items) => items == 0 ? 0 : (items + 1) / 2 * (PaletteCardHeight + PaletteGap) - PaletteGap;

    /// <summary>
    /// The dragged button under the pointer. Over a target cell (or the two of a wide drop) it sits just above it (below when the panel has no room above), so the target frame stays visible;
    /// elsewhere it is centred on the pointer.
    /// </summary>
    internal static Rectangle LayoutGhost(PointF pointer, WatchLayout layout)
    {
        var ghost = new Rectangle((int)pointer.X - 48, (int)pointer.Y - 28, 96, 56);
        var (cell, wide) = LayoutDropAt(pointer, layout);
        if (cell < 0) return ghost;
        var target = LayoutCell(layout, cell, wide ? 2 : 1);
        ghost.Y = target.Top - 4 - ghost.Height;
        if (ghost.Y < 0) ghost.Y = target.Bottom + 4;
        return ghost;
    }

    // ---- Page ----

    private void DrawPageLayout(Graphics g)
    {
        int columns = S.WatchColumns, rows = S.WatchRows;
        var slots = S.WatchCells;
        var labels = S.Buttons.ToDictionary(b => b.Id, b => b.Label);
        var byId = S.Buttons.ToDictionary(b => b.Id);
        int used = slots.Count(c => c.Length > 0 && c != AppSettings.Span && labels.ContainsKey(c));
        var palette = WatchGridEdit.Palette(S);

        int tileWidth = (ContentRight - ContentLeft - 3 * 10) / 4;
        var first = new Rectangle(ContentLeft, ContentTop, tileWidth, RowHeight);
        Rectangle TopTile(int i) => first with { X = ContentLeft + i * (tileWidth + 10) };
        IntStepper(g, TopTile(0), "Columns", () => S.WatchColumns, v => ResizeGrid(v, S.WatchRows), 0, AppSettings.MaxGrid, 1, v => v.ToString(), chipWidth: LayoutStepperChipWidth);
        IntStepper(g, TopTile(1), "Rows", () => S.WatchRows, v => ResizeGrid(S.WatchColumns, v), 0, AppSettings.MaxGrid, 1, v => v.ToString(), chipWidth: LayoutStepperChipWidth);
        ChoiceRow(g, TopTile(2), "Date", DatePositionText(S.DatePosition), () => Apply(() => S.DatePosition = NextDatePosition(S.DatePosition)), enabled: S.ShowTime && S.ShowDate, chipWidth: LayoutDateChipWidth);
        ButtonTile(g, TopTile(3), armed == "clear-grid" ? "Click again" : "Take all off", ClearGridClicked, GlassIcon.Reset, available: used > 0, destructive: true);

        Card(g, LayoutMenuCard, "Watch", GlassIcon.Grid);
        var drag = layoutDrag is { Active: true } active ? active : null;

        // The real watch (clock plate, buttons, battery plate), the dragged button taken out of its cell. Empty cells get a dashed outline; the cell (or two cells) under a dragged button is framed.
        var watch = RenderedWatch(out var layout, drag is { From: >= 0 } ? drag.Id : null);
        float scale = LayoutScale(layout);
        if (layout.IsEmpty) Text(g, "Nothing on the watch.", LayoutPictureArea, 18, InterfaceStyle.Muted, minSize: 15, centered: true, middle: true);
        else DrawWatchBitmap(g, watch, LayoutPicture(layout));
        using var dashed = new Pen(InterfaceStyle.Muted, 1.5f) { DashStyle = DashStyle.Dash };
        for (int cell = 0; cell < slots.Count; cell++)
        {
            string id = slots[cell];
            if (id == AppSettings.Span) continue; // drawn with the wide button to its left
            if (id.Length == 0 || !labels.ContainsKey(id))
            {
                using var face = WatchRender.MiniFacePath(LayoutCell(layout, cell), scale);
                g.DrawPath(dashed, face);
                continue;
            }
            int span = WatchGridEdit.SpanAt(S, cell);
            var bounds = LayoutCell(layout, cell, span);
            int at = cell;
            Target($"cell:{cell}", bounds, radius: Math.Max(2, (int)(WatchLayout.FaceInset * 3 * scale)), inset: Math.Max(1, (int)(WatchLayout.FaceInset * scale)), bobs: false,
                press: () => BeginLayoutDrag(id, at), dragAt: MoveLayoutDrag, released: EndLayoutDrag);
        }
        if (drag is not null && LayoutDropAt(drag.Pointer, layout) is { Cell: >= 0 } target)
            WatchRender.DrawMiniFrame(g, LayoutCell(layout, target.Cell, target.Wide ? 2 : 1), target.Wide ? 2 : 1, target.Wide);

        // The note sits in the card's header row, right of the title, on one line.
        int noteLeft = LayoutMenuCard.X + 14 + 34 + 10 + (int)MathF.Ceiling(TextWidth(g, "Watch", 23, true)) + 16;
        var noteBox = Rectangle.FromLTRB(noteLeft, LayoutMenuCard.Y + 14, LayoutMenuCard.Right - 14, LayoutMenuCard.Y + 14 + 40);
        bool hasGrid = layout.HasGrid;
        string note = !hasGrid ? LayoutNoteNoGrid : used == 0 ? "No buttons on the watch. Tap one in the list." : string.Format(LayoutNote, used, columns * rows);
        Text(g, note, noteBox, 18, hasGrid && used == 0 ? InterfaceStyle.Warning : InterfaceStyle.Muted, minSize: 15, right: true, middle: true);

        IntStepper(g, LayoutSizeTiles[0], "Clock", () => S.ClockSizePercent, v => S.ClockSizePercent = v, AppSettings.PartSizeMin, AppSettings.PartSizeMax, AppSettings.PartSizeStep, PercentText, enabled: S.ShowTime || S.ShowDate, chipWidth: LayoutSizeChipWidth, labelSize: LayoutSizeLabelSize);
        IntStepper(g, LayoutSizeTiles[1], "Buttons", () => S.ButtonSizePercent, v => S.ButtonSizePercent = v, AppSettings.PartSizeMin, AppSettings.PartSizeMax, AppSettings.PartSizeStep, PercentText, enabled: hasGrid, chipWidth: LayoutSizeChipWidth, labelSize: LayoutSizeLabelSize);
        IntStepper(g, LayoutSizeTiles[2], "Battery", () => S.BatterySizePercent, v => S.BatterySizePercent = v, AppSettings.PartSizeMin, AppSettings.PartSizeMax, AppSettings.PartSizeStep, PercentText, enabled: S.ShowBattery, chipWidth: LayoutSizeChipWidth, labelSize: LayoutSizeLabelSize);

        Card(g, LayoutListCard, "Not on the watch", GlassIcon.List);
        DrawPalette(g, palette, drag);
        currentCard = Rectangle.Empty;
        if (drag is { From: >= 0 }) DrawTakeOffTarget(g);
        if (drag is not null)
        {
            var ghost = LayoutGhost(drag.Pointer, layout);
            WatchRender.DrawMiniButton(g, ghost, 1, labels.GetValueOrDefault(drag.Id, ""), false, ghost.Width / (float)WatchLayout.CellWidth, 8, byId.GetValueOrDefault(drag.Id)?.Icon ?? "", byId.GetValueOrDefault(drag.Id)?.ShowName ?? true);
            WatchRender.DrawMiniFrame(g, ghost, 1, false);
        }
    }

    private void DrawPalette(Graphics g, List<WatchButton> palette, LayoutDragState? drag)
    {
        int count = Math.Min(palette.Count, PaletteMaxItems);
        ScrollBar(g, LayoutScrollTrack, LayoutListArea.Height, PaletteContentHeight(count));
        int scrolled = scroll.Pixels;
        float cardScale = PaletteCardWidth / (float)WatchLayout.CellWidth;
        var area = LayoutListAreaFor(count);
        var state = g.Save();
        g.SetClip(area);
        for (int i = 0; i < count; i++)
        {
            var card = PaletteCard(i, scrolled, count);
            var visible = Rectangle.Intersect(card, area);
            if (visible.IsEmpty) continue;
            var button = palette[i];
            WatchRender.DrawMiniButton(g, card, 1, button.Label, drag is { } d && d.From < 0 && d.Id == button.Id, cardScale, 9, button.Icon, button.ShowName);
            string id = button.Id;
            Target($"palette:{id}", visible, radius: (int)(WatchLayout.FaceInset * 3 * cardScale), inset: (int)(WatchLayout.FaceInset * cardScale), bobs: false,
                press: () => BeginLayoutDrag(id, -1), dragAt: MoveLayoutDrag, released: EndLayoutDrag);
        }
        g.Restore(state);
        if (count == 0)
            Text(g, S.Buttons.Count == 0 ? "No buttons yet. Add one on the Hotkeys tab." : "Every button is on the watch.", new Rectangle(LayoutListCard.X + 18, area.Y + 4, LayoutListCard.Width - 36, 56), 18, InterfaceStyle.Muted, minSize: 15, wrap: true, centered: true);
    }

    /// <summary>While a button from the grid is dragged: the list card is framed and says that a release there takes the button off (at its bottom, over the end of a long list).</summary>
    private static void DrawTakeOffTarget(Graphics g)
    {
        RingRounded(g, LayoutListCard, CardRadius, InterfaceStyle.Accent, 3);
        var label = new Rectangle(LayoutListCard.X + 14, LayoutListCard.Bottom - CardBottomPad - 40, LayoutListCard.Width - 28, 40);
        InterfaceStyle.FillRounded(g, label, 12, InterfaceStyle.Blend(InterfaceStyle.Card, InterfaceStyle.Accent, .25f));
        Text(g, "Drop here to take off", label, 20, InterfaceStyle.Heading, centered: true, bold: true, middle: true, minSize: 20);
    }

    // ---- Dragging ----

    private void BeginLayoutDrag(string id, int from) => layoutDrag = new LayoutDragState(id, from, pointer, pointer, false);

    private void MoveLayoutDrag(PointF at)
    {
        if (layoutDrag is not { } drag) return;
        bool active = drag.Active || Math.Max(Math.Abs(at.X - drag.Start.X), Math.Abs(at.Y - drag.Start.Y)) > DragThreshold;
        layoutDrag = drag with { Pointer = at, Active = active };
        if (active) dirty = true;
    }

    /// <summary>The release: a tap on a listed button puts it on the first free cell; a drag drops it (on a cell: place or swap, on the line between two cells: wide; a button from the grid released on the list card: off the grid; anywhere else: the drag is cancelled).
    /// A tap on a placed button says how to move it; a drop that pushes other buttons off the watch says so.</summary>
    private void EndLayoutDrag(PointF at)
    {
        if (layoutDrag is not { } drag) return;
        layoutDrag = null;
        dirty = true;
        if (!drag.Active)
        {
            if (drag.From >= 0)
            {
                ShowMessage("Drag it to move it.");
                return;
            }
            if (S.WatchColumns <= 0 || S.WatchRows <= 0)
            {
                ShowMessage(LayoutNoGridMessage);
                return;
            }
            int cell = -1;
            Apply(() => cell = WatchGridEdit.PlaceFirstFree(S, drag.Id));
            if (cell < 0) ShowMessage("The grid is full. Add a column or a row, or take a button off first.");
            return;
        }
        var drop = LayoutDropAt(at, CurrentLayout());
        if (drop.Cell < 0)
        {
            if (drag.From >= 0 && LayoutListCard.Contains(Point.Truncate(at))) Apply(() => WatchGridEdit.RemoveToPalette(S, drag.Id));
            return;
        }
        var before = S.Buttons.Where(b => WatchGridEdit.IsOnGrid(S, b.Id)).ToList();
        Apply(() =>
        {
            if (drop.Wide) WatchGridEdit.MakeWide(S, drag.Id, drop.Cell);
            else WatchGridEdit.Move(S, drag.Id, drop.Cell);
        });
        var pushed = before.Where(b => !WatchGridEdit.IsOnGrid(S, b.Id)).ToList();
        if (pushed is [{ Label.Length: > 0 and <= 12 } one]) ShowMessage($"\"{one.Label}\" was taken off the watch.");
        else if (pushed.Count > 0) ShowMessage(pushed.Count == 1 ? "1 button was taken off the watch." : $"{pushed.Count} buttons were taken off the watch.");
    }

    private void ClearGridClicked()
    {
        if (!Confirm("clear-grid", "Click Take all off again. The buttons stay in the list.")) return;
        Apply(() => WatchGridEdit.Clear(S));
        ShowMessage("Every button is off the watch. Tap or drag them back in from the list.");
    }

    /// <summary>A new grid size through the normal apply path; says so when buttons fell off the smaller grid (they wait in "Not on the watch").</summary>
    private void ResizeGrid(int columns, int rows)
    {
        int before = S.Buttons.Count(b => WatchGridEdit.IsOnGrid(S, b.Id));
        WatchGridEdit.Resize(S, columns, rows);
        int fallen = before - S.Buttons.Count(b => WatchGridEdit.IsOnGrid(S, b.Id));
        if (fallen > 0) ShowMessage(fallen == 1 ? "1 button was taken off the watch. It is in Not on the watch." : $"{fallen} buttons were taken off the watch. They are in Not on the watch.");
    }
}
