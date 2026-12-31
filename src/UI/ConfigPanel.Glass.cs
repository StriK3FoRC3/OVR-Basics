// ConfigPanel soft glass drawing primitives (no hit targets): lit brush, top and bottom edge, glow, surface, ring, card, row tile, switch track, round buttons, input chip, status pill, hover and press bob.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    // One size standard (design 4.2): every page takes these.
    internal const int RowHeight = 58, RowStep = 66, CardHeader = 64, CardBottomPad = 14, CardRadius = 22, ControlWidth = 184, LabelWrapPad = 16;
    internal const int PillHeight = 50, PillInset = 6, ButtonSize = 50, HalfTileGap = 10, InputChipHeight = 42;
    private const float GlowFalloff = 1.7f;

    /// <summary>The lit gradient over <paramref name="area"/>: the one fill of every solid accent surface (diagonal, Color 1 top-left to Color 2 bottom-right). One pixel bigger on every side (GDI+ paints a wrong first and last row otherwise).</summary>
    private static LinearGradientBrush LitBrush(RectangleF area) =>
        new(new RectangleF(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2), InterfaceStyle.PanelLitStart, InterfaceStyle.PanelLitEnd, LinearGradientMode.ForwardDiagonal) { WrapMode = WrapMode.TileFlipXY };

    /// <summary>The faint lighter top edge of a surface: a 1 px white line along the top that follows the rounded corners and fades out down them.</summary>
    private static void TopHighlight(Graphics g, RectangleF bounds, float radius, float alpha)
    {
        var state = g.Save();
        try
        {
            g.IntersectClip(new RectangleF(bounds.X - 1, bounds.Y - 1, bounds.Width + 2, radius + 2));
            using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -.5f, -.5f), Math.Max(1, radius - .5f));
            using var brush = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, radius + 1), Color.FromArgb((int)(alpha * 255), Color.White), Color.FromArgb(0, Color.White), LinearGradientMode.Vertical);
            using var pen = new Pen(brush, 1);
            g.DrawPath(pen, path);
        }
        finally { g.Restore(state); }
    }

    /// <summary>A 1 px darker line along the bottom edge (black, fading up the corners).</summary>
    private static void BottomEdge(Graphics g, RectangleF bounds, float radius, float alpha)
    {
        var state = g.Save();
        try
        {
            g.IntersectClip(new RectangleF(bounds.X - 1, bounds.Bottom - radius - 1, bounds.Width + 2, radius + 2));
            using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -.5f, -.5f), Math.Max(1, radius - .5f));
            using var brush = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Bottom - radius, bounds.Width, radius + 1), Color.FromArgb(0, Color.Black), Color.FromArgb((int)(alpha * 255), Color.Black), LinearGradientMode.Vertical);
            using var pen = new Pen(brush, 1);
            g.DrawPath(pen, path);
        }
        finally { g.Restore(state); }
    }

    /// <summary>A soft glow around a rounded rectangle: stacked strokes falling off from <paramref name="peak"/> (alpha 0..1) at the edge to nothing at <paramref name="reach"/>. Draw it before the surface.</summary>
    private static void SoftGlow(Graphics g, RectangleF bounds, float radius, Color color, float reach, float peak, float offsetY = 0, int steps = 8)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(0, offsetY);
            using var path = InterfaceStyle.Rounded(bounds, radius);
            float Total(int band) => band >= steps ? 0 : peak * MathF.Pow(1 - (band + .5f) / steps, GlowFalloff) / MathF.Pow(1 - .5f / steps, GlowFalloff);
            for (int band = steps - 1; band >= 0; band--)
            {
                float alpha = 1 - (1 - Total(band)) / (1 - Total(band + 1));
                using var pen = new Pen(Color.FromArgb(Math.Clamp((int)MathF.Round(alpha * 255), 1, 255), color), 2 * reach * (band + 1) / steps) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
        }
        finally { g.Restore(state); }
    }

    private static void FillSurface(Graphics g, RectangleF bounds, float radius, Color color, float highlight)
    {
        InterfaceStyle.FillRounded(g, bounds, radius, color);
        if (highlight > 0) TopHighlight(g, bounds, radius, highlight);
    }

    private static void RingRounded(Graphics g, RectangleF bounds, float radius, Color color, float width = 2)
    {
        using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -width / 2, -width / 2), Math.Max(1, radius - width / 2));
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    private static void DashedOutline(Graphics g, RectangleF bounds, float radius)
    {
        using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -1, -1), Math.Max(1, radius - 1));
        using var pen = new Pen(InterfaceStyle.DashedEdge, 2) { DashPattern = [3f, 3f] };
        g.DrawPath(pen, path);
    }

    /// <summary>The tile behind a row: Button fill (accent tile when on), faint top edge.</summary>
    private static void RowTile(Graphics g, Rectangle bounds, bool on = false) =>
        FillSurface(g, bounds, 14, on ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);

    /// <summary>A lit tile: the pattern of <paramref name="seedText"/> in the lit colours over the rounded tile, with the faint top edge.</summary>
    private void LitTile(Graphics g, Rectangle bounds, float radius, string seedText, float highlight)
    {
        using (var path = InterfaceStyle.Rounded(bounds, radius))
            LitPattern.Fill(g, path, bounds, LitPattern.Seed(LitPattern.DashboardScope, seedText), InterfaceStyle.PanelLitStart, InterfaceStyle.PanelLitEnd);
        if (highlight > 0) TopHighlight(g, bounds, radius, highlight);
    }

    /// <summary>
    /// What each switch row drew last (row key: the label, on the Buttons page with the edited button). A row that was drawn off and is lit now gets a NEW pattern (never on -> off),
    /// whatever turned it on: a click, a toggle flipped on the watch, a reset. The first draw of a row after a page change only remembers its state.
    /// </summary>
    private readonly Dictionary<string, bool> litSeen = [];

    private void TrackLit(string label, bool lit)
    {
        string key = Page == PanelPage.Buttons ? $"{selectedId}|{label}" : label;
        if (lit && litSeen.TryGetValue(key, out bool was) && !was) LitPattern.Reroll(LitPattern.DashboardScope, label);
        litSeen[key] = lit;
    }


    /// <summary>The on switch track on a lit tile: one plain dark colour (the middle of the lit colours darkened by 60 %), so it shows on every part of the pattern.</summary>
    internal static Color LitTrack => InterfaceStyle.Blend(InterfaceStyle.Blend(InterfaceStyle.PanelLitStart, InterfaceStyle.PanelLitEnd, .5f), Color.Black, .6f);

    /// <summary>The on/off track with its knob (and a check mark when on). 48 x 28; the on track is one plain colour, never a gradient. On but disabled: the dim track with the knob on the right.</summary>
    internal static void GlassSwitch(Graphics g, Rectangle track, bool on, bool enabled = true, bool onLitTile = false)
    {
        const int knob = 22, inset = 3;
        float radius = track.Height / 2f;
        bool lit = on && enabled;
        if (lit)
        {
            InterfaceStyle.FillRounded(g, track, radius, onLitTile ? LitTrack : InterfaceStyle.Accent);
            TopHighlight(g, track, radius, .20f);
        }
        else InterfaceStyle.FillRounded(g, track, radius, enabled ? InterfaceStyle.SwitchOff : InterfaceStyle.KnobUnavailable);
        var knobRect = new RectangleF(on ? track.Right - inset - knob : track.X + inset, track.Y + (track.Height - knob) / 2f, knob, knob);
        using (var shadow = new SolidBrush(Color.FromArgb(60, Color.Black)))
            g.FillEllipse(shadow, knobRect.X, knobRect.Y + 1, knob, knob);
        using (var fill = new SolidBrush(lit ? Color.White : enabled ? InterfaceStyle.SwitchKnobOff : InterfaceStyle.Faint))
            g.FillEllipse(fill, knobRect);
        if (lit)
        {
            const float check = 14;
            float freeLeft = track.X + inset, freeRight = knobRect.X;
            var box = new RectangleF(freeLeft + (freeRight - freeLeft - check) / 2f, track.Y + (track.Height - check) / 2f, check, check);
            GlassIcons.Draw(g, GlassIcon.Check, box, onLitTile ? Color.White : InterfaceStyle.LitText, 3f * 24f / check);
        }
    }

    /// <summary>The "-" or "+" round button of a stepper (<paramref name="hit"/> is 50 x 50, the circle 44; the size sliders' buttons are 36 x 36 with a circle of 30).</summary>
    private static void RoundButton(Graphics g, Rectangle hit, bool plus, bool enabled)
    {
        var circle = new RectangleF(hit.X + 3, hit.Y + 3, hit.Width - 6, hit.Height - 6);
        using (var shadow = new SolidBrush(Color.FromArgb(40, Color.Black)))
            g.FillEllipse(shadow, circle.X - 1, circle.Y + 1, circle.Width + 2, circle.Height + 2);
        using (var shadow = new SolidBrush(Color.FromArgb(70, Color.Black)))
            g.FillEllipse(shadow, circle.X, circle.Y + 1.5f, circle.Width, circle.Height);
        using (var fill = new SolidBrush(enabled ? InterfaceStyle.Knob : InterfaceStyle.KnobUnavailable))
            g.FillEllipse(fill, circle);
        if (enabled) TopHighlight(g, circle, circle.Width / 2, .20f);
        float arm = circle.Width * 6f / 44f; // 6 px at the full size
        using var pen = new Pen(enabled ? Color.White : InterfaceStyle.Faint, 2.5f * arm / 6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = circle.X + circle.Width / 2, cy = circle.Y + circle.Height / 2;
        g.DrawLine(pen, cx - arm, cy, cx + arm, cy);
        if (plus) g.DrawLine(pen, cx, cy - arm, cx, cy + arm);
    }

    /// <summary>The chrome of every input chip (text field): Background fill, radius 12, 1 px outline, or the accent ring while typing.</summary>
    private static void InputChip(Graphics g, Rectangle chip, bool typing)
    {
        InterfaceStyle.FillRounded(g, chip, 12, InterfaceStyle.Background);
        if (typing) RingRounded(g, chip, 12, InterfaceStyle.Accent);
        else
        {
            using var pen = new Pen(InterfaceStyle.DashedEdge, 1);
            using var path = InterfaceStyle.Rounded(RectangleF.Inflate(chip, -.5f, -.5f), 11.5f);
            g.DrawPath(pen, path);
        }
    }

    /// <summary>The right chip of a tile (stepper pill, choice chip, segment chips): right side, inset, vertically centred, 184 wide (less in a half tile, so the label keeps 110 px).</summary>
    internal static Rectangle ChipOf(Rectangle tile)
    {
        int width = Math.Min(ControlWidth, tile.Width - PillInset - 110);
        return new(tile.Right - PillInset - width, tile.Y + (tile.Height - PillHeight) / 2, width, PillHeight);
    }

    /// <summary>Like <see cref="ChipOf"/> but <paramref name="width"/> wide (a full-width row with a long value or many segments).</summary>
    internal static Rectangle WideChipOf(Rectangle tile, int width) => new(tile.Right - PillInset - width, tile.Y + (tile.Height - PillHeight) / 2, width, PillHeight);

    /// <summary>The connection pill in the footer (dot and word); returns its right edge.</summary>
    private static int StatusPill(Graphics g, int left, int centerY, bool connected)
    {
        string text = connected ? "SteamVR connected" : "SteamVR offline";
        int width = 12 + 12 + 8 + (int)MathF.Ceiling(TextWidth(g, text, ControlTextSize, connected)) + 16 + 8;
        var pill = new Rectangle(left, centerY - 17, width, 34);
        InterfaceStyle.FillRounded(g, pill, 17, connected ? Color.FromArgb(36, InterfaceStyle.Ok) : Color.FromArgb(20, Color.White));
        var dot = new RectangleF(pill.X + 12, centerY - 6, 12, 12);
        if (connected)
        {
            using var halo = new SolidBrush(Color.FromArgb(40, InterfaceStyle.Ok));
            g.FillEllipse(halo, dot.X - 4, dot.Y - 4, 20, 20);
        }
        using (var brush = new SolidBrush(connected ? InterfaceStyle.Ok : InterfaceStyle.Offline)) g.FillEllipse(brush, dot);
        Text(g, text, new(pill.X + 12 + 12 + 8, pill.Y, pill.Width - 44, pill.Height), ControlTextSize, connected ? InterfaceStyle.OkText : InterfaceStyle.Text, bold: connected, middle: true, minSize: ControlTextSize);
        return pill.Right;
    }

    // ---- Press bob: the pressed control is drawn scaled about its centre (the surroundings were drawn before it, so no gap shows) ----

    /// <summary>Small controls squeeze 10 %; a control longer than 120 px squeezes less, so its far edges move 6 px at most.</summary>
    internal static float SqueezeFor(Size shape) => Math.Min(.10f, 12f / Math.Max(1, Math.Max(shape.Width, shape.Height)));

    private readonly struct BobScope(Graphics g, GraphicsState? state) : IDisposable
    {
        public void Dispose() { if (state is not null) g.Restore(state); }
    }

    /// <summary>Scales what is drawn next about the centre of <paramref name="shape"/> while the control with the hit area <paramref name="hit"/> is bobbing. Dispose ends it.</summary>
    private BobScope Bob(Graphics g, Rectangle hit, Rectangle? shape = null)
    {
        if (!bobSpring.Active || bobTarget != hit) return new(g, null);
        var box = shape ?? hit;
        float scale = 1 - SqueezeFor(box.Size) * bobSpring.Position;
        float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
        var state = g.Save();
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-cx, -cy);
        return new(g, state);
    }

    private Rectangle bobTarget;
}
