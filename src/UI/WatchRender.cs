// WatchRender: the neon watch picture. Dark glass surfaces of the wrist menu design (7.3 to 7.6) with a neon tube edge and glow on the panel, the info glass and every button.
// Look numbers live in the style block; sizes are texture pixels. Render draws into a caller-owned bitmap (the info area is cached: it only changes with the clock text, batteries and accent).
using System.Drawing.Drawing2D;

namespace OvrBasics;

/// <summary>What changes while the watch is used: hover, press bob, red ring, pointer dot and grab.</summary>
internal sealed class WatchRenderState
{
    public int HoverSlot = -1;
    public int PressedSlot = -1;
    public float PressScale = 1f;
    /// <summary>The slot whose action failed: its ring is drawn in danger red. -1 = none.</summary>
    public int FailedSlot = -1;
    /// <summary>Pointer dot position in texture pixels; null = no dot.</summary>
    public PointF? Pointer;
    /// <summary>Draws the grab outline (design 7.6) baked in.</summary>
    public bool Grabbed;
    /// <summary>Faint grab outline while the dashboard is open: 0 none, 1 the watch can be moved, 2 the laser or the hand is on it (grab ready). Not drawn while <see cref="Grabbed"/>.</summary>
    public int GrabHint;
    /// <summary>The slot drawn "taken out" (flat dashed face, dim label): the button being dragged in the Layout editor. -1 = none.</summary>
    public int DimmedSlot = -1;
}

/// <summary>The red ring after a failed press: which slot wears it and until when. The caller gives the time (<see cref="AppClock.Ms"/>).</summary>
internal sealed class WatchFailRing
{
    /// <summary>How long the ring stays, in milliseconds.</summary>
    public const long ShowMs = 1000;
    private int slot = -1;
    private long until;

    public void Start(int failedSlot, long now) => (slot, until) = (failedSlot, now + ShowMs);
    /// <summary>This slot worked: its ring goes at once (the ring of another slot stays).</summary>
    public void Clear(int workedSlot) { if (slot == workedSlot) slot = -1; }
    public void Reset() => slot = -1;
    /// <summary>The slot with the ring at this time, -1 = none.</summary>
    public int SlotAt(long now) => now < until ? slot : -1;
}

internal static partial class WatchRender
{
    // ---- Style block ----
    private const float FaceRadius = 16, PanelRadius = 26, GlassRadius = 22;
    private const int PanelAlpha = 235, PanelLightAlpha = 16, FaceLightAlpha = 20;

    /// <summary>Neon tube of the panel and the info glass: 2 px line, glow reach 9.5 on both sides (the tube centre is 11 px inside the texture edge), peak .45.</summary>
    private const float TubeWidth = 2, PanelGlowReach = 9.5f, PanelGlowPeak = .45f;
    private const int PanelGlowSteps = 8;
    /// <summary>Idle button: thin tube (alpha 230 = 90 %) and a small glow outside the face.</summary>
    private const float FaceTubeWidth = 1.75f, FaceGlowReach = 5, FaceGlowPeak = .28f;
    private const int FaceTubeAlpha = 230, FaceGlowSteps = 4;
    /// <summary>Lit button: ring and the stronger glow of design 7.5 (clipped to the cell plus 5 px).</summary>
    private const float LitRingWidth = 3, LitGlowReach = 8, LitGlowPeak = .5f;
    private const int LitGlowSteps = 6, LitPad = 5;
    private const float GlowFalloff = 1.7f;
    private const int GlowMinAlpha = 2;
    private const float TubeWhite = .35f, GlowWhite = .15f;

    private const int LabelInset = 12, LabelMaxPixels = 34, LabelMinPixels = 12, LabelShadowAlpha = 110;
    private const float HoverRingWidth = 2.5f, HoverFaceInset = 1, HoverRingWhite = .45f;
    private const int HoverFillAlpha = 30, HoverRingAlpha = 235;
    private const float TameBelowSaturation = .2f, TameAmount = .5f;
    private const float GrabWidth = 4, GrabGlowReach = 9, GrabGlowPeak = .45f;
    private const int GrabGlowSteps = 8;
    private const float CursorGlowRadius = 14.5f, CursorRing = 12, CursorDot = 7;

    private static Color Rgb(int rgb) => Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
    private static Color Mix(Color a, Color b, float amount) => InterfaceStyle.Blend(a, b, amount);

    /// <summary>Accents with little saturation (white, grey) are pulled toward a cool grey-blue so edges and glows do not go flat grey (design 7.3).</summary>
    private static Color Tame(Color color)
    {
        float saturation = color.GetSaturation();
        return saturation >= TameBelowSaturation ? color : Mix(color, Rgb(0x8A8FB0), TameAmount * (1 - saturation / TameBelowSaturation));
    }

    private static Color Accent => Tame(InterfaceStyle.Accent);
    private static Color Accent2 => Tame(InterfaceStyle.Accent2);
    /// <summary>The two ends of the neon tube (Color 1 and Color 2, lightened .35) and of the glow (.15).</summary>
    private static Color TubeA => Mix(Accent, Color.White, TubeWhite);
    private static Color TubeB => Mix(Accent2, Color.White, TubeWhite);
    private static Color GlowA => Mix(Accent, Color.White, GlowWhite);
    private static Color GlowB => Mix(Accent2, Color.White, GlowWhite);

    private static Color PanelTop => Mix(Rgb(0x1C1E27), Accent, .05f);
    private static Color PanelBottom => Mix(Rgb(0x17191F), Accent, .03f);
    private static Color FaceTop => Mix(Rgb(0x2A2D3A), Accent, .14f);
    private static Color FaceBottom => Mix(Rgb(0x23262F), Accent, .10f);
    private static readonly Color UnavailableFace = Rgb(0x14151B), UnavailableEdge = Rgb(0x3A3E50), UnavailableLabel = Rgb(0x7D8296);
    private static readonly Color LabelColor = InterfaceStyle.LabelLight, DarkLabel = InterfaceStyle.LabelDark;

    // ---- Shapes and brushes ----

    private static GraphicsPath RoundedShape(RectangleF r, float radius) =>
        InterfaceStyle.Rounded(r, Math.Max(.5f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2)));

    private static GraphicsPath FacePath(RectangleF face, float inset = 0) =>
        RoundedShape(RectangleF.Inflate(face, -inset, -inset), FaceRadius - inset);

    /// <summary>A vertical gradient over <paramref name="area"/>; the brush rectangle is 1 px bigger on every side (GDI+ paints wrong first and last rows otherwise).</summary>
    private static LinearGradientBrush VerticalBrush(RectangleF area, Color top, Color bottom) =>
        new(new RectangleF(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2), top, bottom, LinearGradientMode.Vertical) { WrapMode = WrapMode.TileFlipXY };

    /// <summary>The neon gradient: <paramref name="a"/> top left to <paramref name="b"/> bottom right.</summary>
    private static LinearGradientBrush DiagonalBrush(RectangleF area, Color a, Color b, int alpha) =>
        new(new RectangleF(area.X - 1, area.Y - 1, Math.Max(2, area.Width + 2), Math.Max(2, area.Height + 2)), Color.FromArgb(alpha, a), Color.FromArgb(alpha, b), LinearGradientMode.ForwardDiagonal) { WrapMode = WrapMode.TileFlipXY };

    /// <summary>The bright neon line along a path.</summary>
    private static void DrawTube(Graphics g, GraphicsPath path, RectangleF area, float width, int alpha = 255, Color? a = null, Color? b = null)
    {
        using var brush = DiagonalBrush(area, a ?? TubeA, b ?? TubeB, alpha);
        using var pen = new Pen(brush, width) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// A soft glow round a path (no blur in GDI+): <paramref name="steps"/> strokes with round joins, widest first, centred on the path, <c>2 * reach</c> across at most.
    /// The alphas make the stack fall off smoothly from <paramref name="peak"/> next to the line to nothing at the reach (design 7.5), in the neon gradient.
    /// </summary>
    private static void DrawGlow(Graphics g, GraphicsPath path, RectangleF area, float reach, int steps, float peak, Color? a = null, Color? b = null)
    {
        float Total(int band) => band >= steps ? 0 : peak * MathF.Pow(1 - (band + .5f) / steps, GlowFalloff) / MathF.Pow(1 - .5f / steps, GlowFalloff);
        for (int band = steps - 1; band >= 0; band--)
        {
            float alpha = 1 - (1 - Total(band)) / (1 - Total(band + 1));
            using var brush = DiagonalBrush(area, a ?? GlowA, b ?? GlowB, Math.Clamp((int)MathF.Round(alpha * 255), GlowMinAlpha, 255));
            using var pen = new Pen(brush, 2 * reach * (band + 1) / steps) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
        }
    }

    /// <summary>A 1 px lighter line just inside the top edge of a rounded shape; it follows the corners and fades out down the sides.</summary>
    private static void DrawTopLight(Graphics g, RectangleF shape, float radius, float inset, int alpha)
    {
        using var line = RoundedShape(RectangleF.Inflate(shape, -inset, -inset), radius - inset);
        using var brush = VerticalBrush(shape, Color.White, Color.White);
        brush.InterpolationColors = new ColorBlend(3)
        {
            Colors = [Color.FromArgb(alpha, Color.White), Color.FromArgb(0, Color.White), Color.FromArgb(0, Color.White)],
            Positions = [0, Math.Min(.9f, radius / Math.Max(1, shape.Height)), 1]
        };
        using var pen = new Pen(brush, 1) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, line);
    }

    // ---- Glass (grid panel and info area) ----

    /// <summary>Dark glass with the neon tube: fill (7.3 colours), glow on both sides, 2 px tube centred 1 px inside the edge, top light.</summary>
    private static void DrawGlass(Graphics g, RectangleF rect, float radius)
    {
        using var shape = RoundedShape(rect, radius);
        using (var fill = VerticalBrush(rect, Color.FromArgb(PanelAlpha, PanelTop), Color.FromArgb(PanelAlpha, PanelBottom)))
            g.FillPath(fill, shape);
        using (var tubeShape = RoundedShape(RectangleF.Inflate(rect, -TubeWidth / 2, -TubeWidth / 2), radius - TubeWidth / 2))
        {
            DrawGlow(g, tubeShape, rect, PanelGlowReach, PanelGlowSteps, PanelGlowPeak);
            DrawTube(g, tubeShape, rect, TubeWidth);
        }
        DrawTopLight(g, rect, radius, TubeWidth + .5f, PanelLightAlpha);
    }

    /// <summary>The grid panel shape of a layout: the grid area inset by <see cref="WatchLayout.GlowInset"/>.</summary>
    private static Rectangle PanelRect(Rectangle grid) => Rectangle.Inflate(grid, -WatchLayout.GlowInset, -WatchLayout.GlowInset);

    // ---- Buttons ----

    /// <summary>The idle button: dark face, top light, thin neon tube and a small glow outside it. Unavailable = the flat dashed look (editor "dimmed").</summary>
    private static void DrawIdleFace(Graphics g, RectangleF face, bool unavailable)
    {
        using var shape = FacePath(face);
        using var edgeShape = FacePath(face, FaceTubeWidth / 2);
        if (unavailable)
        {
            using var flat = new SolidBrush(UnavailableFace);
            using var dashed = new Pen(UnavailableEdge, 1.5f) { LineJoin = LineJoin.Round, DashPattern = [6 / 1.5f, 5 / 1.5f] };
            g.FillPath(flat, shape);
            g.DrawPath(dashed, edgeShape);
            return;
        }
        var state = g.Save();
        g.SetClip(shape, CombineMode.Exclude);
        DrawGlow(g, shape, face, FaceGlowReach, FaceGlowSteps, FaceGlowPeak);
        g.Restore(state);
        using (var fill = VerticalBrush(face, FaceTop, FaceBottom))
            g.FillPath(fill, shape);
        DrawTopLight(g, face, FaceRadius, FaceTubeWidth + .5f, FaceLightAlpha);
        DrawTube(g, edgeShape, face, FaceTubeWidth, FaceTubeAlpha);
    }

    /// <summary>The idle button without its face ("Button faces" off): only the thin neon tube and the small glow outside it; the inside stays fully transparent.</summary>
    private static void DrawIdleOutline(Graphics g, RectangleF face)
    {
        using var shape = FacePath(face);
        using var edgeShape = FacePath(face, FaceTubeWidth / 2);
        var state = g.Save();
        g.SetClip(shape, CombineMode.Exclude);
        DrawGlow(g, shape, face, FaceGlowReach, FaceGlowSteps, FaceGlowPeak);
        g.Restore(state);
        DrawTube(g, edgeShape, face, FaceTubeWidth, FaceTubeAlpha);
    }

    /// <summary>The frame of the lit look on a face: neon glow outside the ring, the ring on the face edge, and an optional pale tint (alpha 0 = none; the editor's drop frame).</summary>
    private static void DrawSelectedFrame(Graphics g, RectangleF face, int tintAlpha)
    {
        using var shape = FacePath(face);
        if (tintAlpha > 0)
        {
            using var tint = new SolidBrush(Color.FromArgb(tintAlpha, Mix(Accent, LabelColor, .65f)));
            g.FillPath(tint, shape);
        }
        var state = g.Save();
        g.SetClip(shape, CombineMode.Exclude);
        DrawGlow(g, shape, face, LitGlowReach, LitGlowSteps, LitGlowPeak);
        g.Restore(state);
        using var ringShape = FacePath(face, LitRingWidth / 2);
        DrawTube(g, ringShape, face, LitRingWidth);
    }

    /// <summary>A failed press: the ring and glow of the lit look in danger red, over whatever the button shows.</summary>
    private static void DrawFailRing(Graphics g, RectangleF face)
    {
        var red = InterfaceStyle.PointerRed;
        using var shape = FacePath(face);
        var state = g.Save();
        g.SetClip(shape, CombineMode.Exclude);
        DrawGlow(g, shape, face, LitGlowReach, LitGlowSteps, LitGlowPeak, red, red);
        g.Restore(state);
        using var ringShape = FacePath(face, LitRingWidth / 2);
        DrawTube(g, ringShape, face, LitRingWidth, 255, red, red);
    }

    /// <summary>The lit look over the idle face: liquid pattern (seeded by the button), top light, ring and glow, label in the lit label colour.</summary>
    private static void DrawLitButton(Graphics g, Rectangle cell, WatchButton button, bool faces)
    {
        var face = WatchLayout.FaceOf(cell);
        var (start, end, labelColor) = InterfaceStyle.LitColors(Accent, Accent2, InterfaceStyle.Accent2IsAuto);
        var state = g.Save();
        g.SetClip(Rectangle.Inflate(cell, LitPad, LitPad));
        if (faces)
        {
            using (var shape = FacePath(face))
                LitPattern.Fill(g, shape, face, LitPattern.Seed(LitScope, button.Id), start, end);
            DrawTopLight(g, face, FaceRadius, 2f, FaceLightAlpha);
        }
        else labelColor = InterfaceStyle.AccentSoft; // no fill to carry the lit label colour: the bright soft accent reads on the see-through watch
        DrawSelectedFrame(g, face, 0);
        g.SetClip(cell);
        DrawContent(g, button.Label, button.Icon, button.ShowName, face, labelColor, false);
        g.Restore(state);
    }

    private static void DrawHover(Graphics g, Rectangle face)
    {
        using var shape = FacePath(face, HoverFaceInset);
        using var line = FacePath(face, HoverFaceInset + HoverRingWidth / 2);
        using var fill = new SolidBrush(Color.FromArgb(HoverFillAlpha, Color.White));
        using var ring = new Pen(Color.FromArgb(HoverRingAlpha, Mix(Accent, Color.White, HoverRingWhite)), HoverRingWidth) { LineJoin = LineJoin.Round };
        g.FillPath(fill, shape);
        g.DrawPath(ring, line);
    }

    /// <summary>The pattern scope of the watch's lit buttons (seed = scope + button Id; WatchHost rerolls it when a toggle goes off to on).</summary>
    internal const string LitScope = LitPattern.WristScope;

    private static void DrawButton(Graphics g, WatchSlot slot, WatchButton button, bool hover, float scale, bool faces, bool dimmed = false, bool failed = false)
    {
        if (dimmed)
        {
            var taken = g.Save();
            g.SetClip(slot.Cell);
            DrawIdleFace(g, slot.Face, true);
            DrawContent(g, button.Label, button.Icon, button.ShowName, slot.Face, UnavailableLabel, true);
            g.Restore(taken);
            return;
        }
        var state = g.Save();
        if (scale != 1f)
        {
            var centre = new PointF(slot.Cell.X + slot.Cell.Width / 2f, slot.Cell.Y + slot.Cell.Height / 2f);
            g.TranslateTransform(centre.X, centre.Y);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-centre.X, -centre.Y);
        }
        var face = slot.Face;
        bool lit = button.Kind == ButtonKind.Toggle && button.ToggleOn;
        var inner = g.Save();
        g.SetClip(slot.Cell);
        if (faces) DrawIdleFace(g, face, false);
        else if (!lit) DrawIdleOutline(g, face); // a lit button without a face draws its own ring and glow
        g.Restore(inner);
        if (lit) DrawLitButton(g, slot.Cell, button, faces);
        else
        {
            inner = g.Save();
            g.SetClip(slot.Cell);
            DrawContent(g, button.Label, button.Icon, button.ShowName, face, LabelColor, false);
            g.Restore(inner);
        }
        if (hover) DrawHover(g, face);
        if (failed) DrawFailRing(g, face); // after the hover ring: the pointer is still on the button
        g.Restore(state);
    }

    // ---- Labels ----

    private static readonly Dictionary<(string, int, int), int> labelSizes = [];

    /// <summary>
    /// A button label in the semibold font: the biggest size up to 34 px that fits the face minus 12 px each side (down to 12 px, then an ellipsis), with a soft shadow.
    /// <paramref name="scale"/> draws a scaled copy for the editor; <paramref name="minPixels"/> keeps it readable (the name is cut off instead). <paramref name="startPixels"/> above 0 sets the biggest size (the one line name under an icon).
    /// </summary>
    private static void DrawLabel(Graphics g, string label, RectangleF bounds, Brush brush, float scale = 1, float minPixels = 0, int startPixels = 0)
    {
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        var textBounds = RectangleF.Inflate(bounds, -MathF.Round(LabelInset * scale), 0);
        int start = startPixels > 0 ? startPixels : Math.Min(LabelMaxPixels, (int)(bounds.Height / scale) * 5 / 10);
        var key = (label, (int)MathF.Round(textBounds.Width * 4), start * 1000 + (int)MathF.Round(scale * 100) + (int)MathF.Round(minPixels * 7919));
        int size;
        lock (labelSizes)
        {
            if (!labelSizes.TryGetValue(key, out size))
            {
                for (size = start; ; size--)
                {
                    float pixels = size * scale;
                    if (size > LabelMinPixels && pixels > minPixels && g.MeasureString(label, WatchFonts.Get(pixels), 10000, format).Width > textBounds.Width) continue;
                    break;
                }
                if (labelSizes.Count > 600) labelSizes.Clear();
                labelSizes[key] = size;
            }
        }
        var font = WatchFonts.Get(size * scale);
        if (brush is not SolidBrush { Color: var ink } || ink != DarkLabel) // a shadow would only smear a dark label
        {
            using var shadow = new SolidBrush(Color.FromArgb(LabelShadowAlpha, Rgb(0x07080D)));
            var shadowBounds = textBounds;
            shadowBounds.Y += Math.Max(1, MathF.Round(scale));
            g.DrawString(label, font, shadow, shadowBounds, format);
        }
        g.DrawString(label, font, brush, textBounds, format);
    }

    // ---- Overlays baked in ----

    private static void DrawPointer(Graphics g, PointF at)
    {
        for (float radius = CursorGlowRadius; radius > CursorRing; radius -= 1)
        {
            float t = (CursorGlowRadius - radius) / (CursorGlowRadius - CursorRing);
            using var halo = new SolidBrush(Color.FromArgb((int)(10 + 34 * t * t), Accent));
            g.FillEllipse(halo, at.X - radius, at.Y - radius, 2 * radius, 2 * radius);
        }
        using var ring = new SolidBrush(Accent);
        using var dot = new SolidBrush(Color.White);
        g.FillEllipse(ring, at.X - CursorRing, at.Y - CursorRing, 2 * CursorRing, 2 * CursorRing);
        g.FillEllipse(dot, at.X - CursorDot, at.Y - CursorDot, 2 * CursorDot, 2 * CursorDot);
    }

    /// <summary>The grab outline: glow inside the glass shape, then a 4 px line along it. <paramref name="strength"/> (0..1) scales the glow peak and the line alpha (the hint outline is fainter).</summary>
    private static void DrawGrab(Graphics g, RectangleF rect, float radius, float strength = 1)
    {
        using var shape = RoundedShape(rect, radius);
        var state = g.Save();
        g.SetClip(shape, CombineMode.Replace);
        DrawGlow(g, shape, rect, GrabGlowReach, GrabGlowSteps, GrabGlowPeak * strength);
        g.Restore(state);
        DrawTube(g, shape, rect, GrabWidth, Math.Clamp((int)MathF.Round(255 * strength), 0, 255));
    }

    /// <summary>Strength of the hint outline: hint 2 (grab ready) .7, hint 1 (movable) .3.</summary>
    internal static float HintStrength(int grabHint) => grabHint >= 2 ? .7f : grabHint == 1 ? .3f : 0f;

    // ---- Render ----

    /// <summary>
    /// Draws the watch into <paramref name="target"/> (a 32bppArgb bitmap of <see cref="WatchLayout.UploadSize"/>, any other size is stretched): transparent background, info area, grid panel, buttons (idle, lit, hover, pressed, failed), grab outline, pointer dot.
    /// </summary>
    public static void Render(Bitmap target, WatchLayout layout, AppSettings settings, WatchInfoState info, WatchRenderState state)
    {
        float sx = target.Width / (float)layout.TextureSize.Width, sy = target.Height / (float)layout.TextureSize.Height;
        using var g = Graphics.FromImage(target);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);
        DrawInfoCached(g, layout, settings, info, sx, sy);
        g.ScaleTransform(sx, sy);
        if (settings.WatchPanelBackground && layout.HasGrid) DrawGlass(g, PanelRect(layout.GridBounds), PanelRadius);

        var buttons = new Dictionary<string, WatchButton>(settings.Buttons.Count, StringComparer.Ordinal);
        foreach (var button in settings.Buttons) buttons.TryAdd(button.Id, button);
        for (int i = 0; i < layout.Slots.Count; i++)
        {
            var slot = layout.Slots[i];
            if (!buttons.TryGetValue(slot.ButtonId, out var button)) continue;
            DrawButton(g, slot, button, i == state.HoverSlot, i == state.PressedSlot ? state.PressScale : 1f, settings.WatchButtonFaces, i == state.DimmedSlot, i == state.FailedSlot);
        }
        float grab = state.Grabbed ? 1f : HintStrength(state.GrabHint);
        if (grab > 0)
        {
            // Also without the plates (and the button faces): the outline shows where the watch is, so where to grab it.
            if (layout.HasGrid) DrawGrab(g, PanelRect(layout.GridBounds), PanelRadius, grab);
            if (layout.InfoPlan is { } plan) DrawGrab(g, plan.Glass, GlassRadius, grab);
            if (layout.BatteryPlan is { } battery) DrawGrab(g, battery.Glass, GlassRadius, grab);
        }
        if (state.Pointer is PointF pointer) DrawPointer(g, pointer);
    }

    // ---- Editor miniatures (design 7.8) ----

    /// <summary>Runs <paramref name="draw"/> in texture pixels, mapped so that (0, 0, width, height) lands on <paramref name="target"/>.</summary>
    private static void InTextureSpace(Graphics g, RectangleF target, int width, int height, Action draw)
    {
        var state = g.Save();
        g.TranslateTransform(target.X, target.Y);
        g.ScaleTransform(target.Width / width, target.Height / height);
        draw();
        g.Restore(state);
    }

    /// <summary>The neon grid panel of a <paramref name="columns"/> x <paramref name="rows"/> watch, scaled into <paramref name="target"/> (the picture of the whole grid area, glow room included).</summary>
    public static void DrawMiniPanel(Graphics g, RectangleF target, int columns, int rows)
    {
        int width = WatchLayout.TextureWidthFor(columns), height = WatchLayout.GridHeightFor(rows);
        InTextureSpace(g, target, width, height, () => DrawGlass(g, PanelRect(new Rectangle(0, 0, width, height)), PanelRadius));
    }

    private static Rectangle ButtonTexture(int span) => new(0, 0, span * WatchLayout.CellWidth + (span - 1) * WatchLayout.Gap, WatchLayout.CellHeight);

    /// <summary>One idle button (<paramref name="span"/> 1 or 2 cells) scaled into <paramref name="target"/>; <paramref name="dimmed"/> = being dragged away (flat dashed look). The label and the icon are drawn outside the transform so the font is sized for real pixels; <paramref name="icon"/> and <paramref name="showName"/> as in <see cref="DrawContent"/>.</summary>
    public static void DrawMiniButton(Graphics g, RectangleF target, int span, string label, bool dimmed, float scale, int minTextPixels, string icon = "", bool showName = true)
    {
        var texture = ButtonTexture(span);
        InTextureSpace(g, target, texture.Width, texture.Height, () => DrawIdleFace(g, WatchLayout.FaceOf(texture), dimmed));
        float sx = target.Width / texture.Width, sy = target.Height / texture.Height;
        var area = WatchLayout.FaceOf(texture);
        var labelArea = new RectangleF(target.X + area.X * sx, target.Y + area.Y * sy, area.Width * sx, area.Height * sy);
        DrawContent(g, label, icon, showName, labelArea, dimmed ? UnavailableLabel : LabelColor, dimmed, scale, minTextPixels);
    }

    /// <summary>The selected frame (neon ring and glow) on the face shape: the drop target or the dragged item; <paramref name="fill"/> adds the pale tint.</summary>
    public static void DrawMiniFrame(Graphics g, RectangleF target, int span, bool fill)
    {
        var texture = ButtonTexture(span);
        InTextureSpace(g, target, texture.Width, texture.Height, () => DrawSelectedFrame(g, WatchLayout.FaceOf(texture), fill ? 70 : 0));
    }

    /// <summary>The rounded face of an empty cell scaled by <paramref name="scale"/>: <c>inflate(target, -5 * scale)</c>, radius <c>16 * scale</c>. The caller strokes it dashed and disposes it.</summary>
    public static GraphicsPath MiniFacePath(RectangleF target, float scale) =>
        RoundedShape(RectangleF.Inflate(target, -WatchLayout.FaceInset * scale, -WatchLayout.FaceInset * scale), FaceRadius * scale);
}
