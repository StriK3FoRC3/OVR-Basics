// WatchRender, info area: dark neon glass with the glowing clock digits, the date and the battery chips. Drawn into a cached layer (it changes about once a second).
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace OvrBasics;

internal static partial class WatchRender
{
    private static readonly Color BatteryCritical = Rgb(0xFF414C);
    private const float DigitGlowReach = 8, DigitGlowPeak = .6f;
    private const int DigitGlowSteps = 4;

    /// <summary>A cached strip of the picture (the info glass or the battery glass): re-rendered only when its key changes.</summary>
    private sealed class InfoLayer
    {
        public Bitmap? Bitmap;
        public string? Key;
    }

    private static readonly object infoGate = new();
    private static readonly InfoLayer topLayer = new(), batteryLayer = new();

    /// <summary>
    /// Draws the info glass (time, date) and the battery glass (chips) at their places in <paramref name="g"/> (pixels, no transform), each re-rendered only when its content changed.
    /// A layer covers its area plus the gap towards the grid (the glow of the glass edge that faces the grid).
    /// </summary>
    private static void DrawInfoCached(Graphics g, WatchLayout layout, AppSettings settings, WatchInfoState info, float sx, float sy)
    {
        var culture = CultureInfo.CurrentCulture;
        var accents = $"{InterfaceStyle.Accent.ToArgb()},{InterfaceStyle.Accent2.ToArgb()}";
        bool plate = settings.WatchPanelBackground, faces = settings.WatchButtonFaces; // "Background" off: no glass behind the clock and the chips
        if (layout.InfoPlan is { } plan)
        {
            var key = new StringBuilder().Append(plan.Key).Append('|').Append(accents).Append(plate ? "|plate" : "|bare")
                .Append('|').Append(plan.Time is null ? "" : WatchText.Time(settings, info.Now, culture)).Append('|').Append(plan.Date is null ? "" : WatchText.Date(info.Now, culture));
            DrawLayerCached(g, topLayer, layout, 0, plan.Height + WatchLayout.InfoGap, sx, sy, key.ToString(), layer =>
            {
                if (plate) DrawGlass(layer, plan.Glass, GlassRadius);
                if (plan.Time is { } time) DrawNeonText(layer, WatchText.Time(settings, info.Now, culture), time, big: true);
                if (plan.Date is { } date) DrawNeonText(layer, WatchText.Date(info.Now, culture), date, big: false);
            });
        }
        if (layout.BatteryPlan is { } battery)
        {
            var key = new StringBuilder().Append(battery.Key).Append('|').Append(accents).Append(plate ? "|plate" : "|bare").Append(faces ? "|faces" : "|open").Append('|').Append(settings.LowBatteryPercent).Append(',').Append(settings.CriticalBatteryPercent);
            // The plan is cached by chip identity (so the layout never moves); the levels and the lit mark come from the current info.
            IReadOnlyList<BatteryChip> shown = WatchInfoPlan.VisibleChips(settings, info) is { } now && now.Count == battery.Chips.Count ? now : battery.Chips;
            foreach (var chip in shown) key.Append('|').Append(chip.Percent).Append(chip.Charging ? '+' : '-').Append('L').Append((int)MathF.Round(Math.Clamp(chip.Lit, 0f, 1f) * 100));
            DrawLayerCached(g, batteryLayer, layout, layout.BatteryBounds.Y - WatchLayout.InfoGap, battery.Height + WatchLayout.InfoGap, sx, sy, key.ToString(), layer =>
            {
                if (plate) DrawGlass(layer, battery.Glass, GlassRadius);
                for (int i = 0; i < battery.ChipRects.Count && i < shown.Count; i++)
                    DrawChip(layer, battery.ChipRects[i], shown[i], battery.ChipScale, settings);
            });
        }
    }

    /// <summary>The texture rows <paramref name="regionTop"/> .. +<paramref name="regionHeight"/> (full width) as a cached bitmap; <paramref name="draw"/> works in texture pixels.</summary>
    private static void DrawLayerCached(Graphics g, InfoLayer cache, WatchLayout layout, int regionTop, int regionHeight, float sx, float sy, string key, Action<Graphics> draw)
    {
        int width = (int)MathF.Round(layout.TextureSize.Width * sx), height = (int)MathF.Round(regionHeight * sy), y = (int)MathF.Round(regionTop * sy);
        string text = $"{key}|{width}x{height}";
        lock (infoGate)
        {
            if (cache.Bitmap is null || cache.Bitmap.Width != width || cache.Bitmap.Height != height || cache.Key != text)
            {
                cache.Bitmap?.Dispose();
                cache.Bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using var layer = Graphics.FromImage(cache.Bitmap);
                layer.SmoothingMode = SmoothingMode.AntiAlias;
                layer.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                layer.Clear(Color.Transparent);
                layer.ScaleTransform(sx, sy);
                layer.TranslateTransform(0, -regionTop);
                draw(layer);
                cache.Key = text;
            }
            g.DrawImage(cache.Bitmap, 0, y, width, height);
        }
    }

    /// <summary>
    /// The text as a path whose digits sit with their top at the box top (the box is the ink area, not the font line).
    /// The top of the digits is measured from the font's outline, not taken from its metrics: those put the digits a few pixels too low.
    /// </summary>
    private static GraphicsPath TextPath(string text, WatchInfoPlan.TextBox box)
    {
        var font = WatchFonts.Get(box.Size);
        float top = box.Box.Y - DigitInk(new WatchFonts.NumberFace(font, 0), box.Size).Top;
        using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = box.Align, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
        var path = new GraphicsPath();
        path.AddString(text, font.FontFamily, (int)font.Style, box.Size, new RectangleF(box.Box.X, top, box.Box.Width, box.Size * 2), format);
        return path;
    }

    /// <summary>
    /// Neon text: a glow of widening low-alpha strokes in the accent colours, a thin coloured rim, and a bright core.
    /// The time is brighter and glows more; the date is in the soft accent.
    /// </summary>
    private static void DrawNeonText(Graphics g, string text, WatchInfoPlan.TextBox box, bool big)
    {
        using var path = TextPath(text, box);
        var area = RectangleF.Inflate(box.Box, 4, 8);
        float reach = big ? DigitGlowReach * Math.Max(.6f, box.Size / 64f) : 4.5f;
        DrawGlow(g, path, area, reach, DigitGlowSteps, big ? DigitGlowPeak : .5f, GlowA, GlowB);
        if (big)
        {
            DrawTube(g, path, area, 2.2f);
            using var core = new SolidBrush(Mix(Rgb(0xF4F5FA), InterfaceStyle.AccentBright, .10f));
            g.FillPath(core, path);
        }
        else
        {
            using var core = new SolidBrush(InterfaceStyle.AccentSoft);
            g.FillPath(core, path);
        }
    }

    // ---- Battery chips ----

    private static Color ChipColor(BatteryChip chip, AppSettings settings, out bool normal)
    {
        normal = false;
        if (chip.Charging) return InterfaceStyle.Ok;
        if (chip.Percent <= settings.CriticalBatteryPercent) return BatteryCritical;
        if (chip.Percent <= settings.LowBatteryPercent) return InterfaceStyle.Warning;
        normal = true;
        return InterfaceStyle.AccentSoft;
    }

    private static GlassIcon IconFor(BatteryDeviceKind kind) => kind switch
    {
        BatteryDeviceKind.Headset => GlassIcon.Headset,
        BatteryDeviceKind.Tracker => GlassIcon.Tracker,
        _ => GlassIcon.VrController
    };

    /// <summary>The icon of a chip is drawn mirrored for the left controller (the shape is the right hand one).</summary>
    private static bool MirrorIcon(BatteryDeviceKind kind) => kind == BatteryDeviceKind.LeftController;

    private static float Lerp(float a, float b, float t) => t <= 0 ? a : t >= 1 ? b : a + (b - a) * t;
    /// <summary>The colour between <paramref name="a"/> (at 0) and <paramref name="b"/> (at 1); exactly one of them at the ends.</summary>
    private static Color Fade(Color a, Color b, float t) => t <= 0 ? a : t >= 1 ? b : Mix(a, b, t);

    /// <summary>
    /// One pill: device icon, short label and the battery body with the level as a number inside. Edge and glow take the state colour (accent gradient when normal).
    /// A lit chip (its tracker is being shaken) is filled with the lit accent gradient; <see cref="BatteryChip.Lit"/> blends every part from the normal look (0) to the lit look (1).
    /// </summary>
    internal static void DrawChip(Graphics g, Rectangle rect, BatteryChip chip, float scale, AppSettings settings)
    {
        var m = new WatchChipMetrics(scale);
        float lit = float.IsFinite(chip.Lit) ? Math.Clamp(chip.Lit, 0f, 1f) : 0f;
        var colour = ChipColor(chip, settings, out bool normal);
        var (litStart, litEnd, litInk) = InterfaceStyle.LitColors(Accent, Accent2, InterfaceStyle.Accent2IsAuto);
        var normalEdgeA = normal ? TubeA : Mix(colour, Color.White, .2f);
        var edgeA = Fade(normalEdgeA, Mix(litStart, Color.White, .55f), lit);
        var edgeB = Fade(normal ? TubeB : normalEdgeA, Mix(litEnd, Color.White, .55f), lit);
        var glowA = Fade(normal ? GlowA : colour, litStart, lit);
        var glowB = Fade(normal ? GlowB : colour, litEnd, lit);

        using (var shape = RoundedShape(rect, rect.Height / 2f))
        {
            var state = g.Save();
            g.SetClip(shape, CombineMode.Exclude);
            DrawGlow(g, shape, rect, Lerp(5 * scale + 1, 9 * scale + 2, lit), (int)MathF.Round(Lerp(4, 6, lit)), Lerp(.30f, .55f, lit), glowA, glowB);
            g.Restore(state);
            if (lit < 1 && settings.WatchButtonFaces) // "Button faces" off: no dark fill, the outline, icon and text carry the chip
                using (var fill = VerticalBrush(rect, Mix(Rgb(0x23262F), colour, normal ? .08f : .16f), Mix(Rgb(0x1A1C24), colour, normal ? .05f : .10f)))
                    g.FillPath(fill, shape);
            if (lit > 0) // the lit fill shows even without button faces: it is the whole point of the chip; it fades in over the normal fill
            {
                int alpha = lit >= 1 ? 255 : (int)MathF.Round(255 * lit);
                using var fill = VerticalBrush(rect, Color.FromArgb(alpha, litStart), Color.FromArgb(alpha, litEnd));
                g.FillPath(fill, shape);
            }
        }
        using (var edge = RoundedShape(RectangleF.Inflate(rect, -.9f, -.9f), rect.Height / 2f - .9f))
            DrawTube(g, edge, rect, Lerp(FaceTubeWidth, FaceTubeWidth * 1.4f, lit), (int)MathF.Round(Lerp(235, 255, lit)), edgeA, edgeB);
        var textColour = Fade(LabelColor, litInk, lit);

        int x = rect.X + m.Pad, midY = rect.Y + rect.Height / 2;
        GlassIcons.Draw(g, IconFor(chip.Kind), new RectangleF(x, midY - m.Icon / 2f, m.Icon, m.Icon), Fade(normal ? InterfaceStyle.AccentSoft : colour, litInk, lit), 2f, MirrorIcon(chip.Kind));
        x += m.Icon + m.GapIcon;
        if (chip.ShortLabel.Length > 0) // icons only: no label and no room for it
        {
            int labelWidth = WatchChipMetrics.LabelWidth(chip, scale);
            using var format = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            var font = WatchFonts.Get(m.Font);
            var labelRect = new RectangleF(x, rect.Y, labelWidth + 4, rect.Height);
            // Without a fill behind it the text gets the soft dark shadow of the button labels, so it reads on any background.
            using var shadow = new SolidBrush(Color.FromArgb(LabelShadowAlpha, Rgb(0x07080D)));
            if (!settings.WatchButtonFaces)
            {
                labelRect.Offset(0, 1);
                g.DrawString(chip.ShortLabel, font, shadow, labelRect, format);
                labelRect.Offset(0, -1);
            }
            using (var label = new SolidBrush(textColour))
                g.DrawString(chip.ShortLabel, font, label, labelRect, format);
            x += m.LabelSpan(chip);
        }

        var body = new RectangleF(x, midY - m.GlyphHeight / 2f, m.GlyphWidth, m.GlyphHeight);
        // Normal: the state colour with a dark number (white while charging or critical). Lit: ink-coloured fill with the opposite tone as the dim rest, so the number reads on both.
        var opposite = litInk.GetBrightness() > .5f ? NumberDark : Color.White;
        var normalNumber = chip.Charging || chip.Percent <= settings.CriticalBatteryPercent ? Color.White : NumberDark;
        DrawBattery(g, body, m, chip, Fade(colour, litInk, lit), Fade(colour, opposite, lit), Fade(normalNumber, opposite, lit), Fade(normalNumber, litInk, lit));
    }

    private static readonly Color NumberDark = Rgb(0x101116);
    /// <summary>Strength of the empty part of the battery body (the state colour, dimmed).</summary>
    private const float EmptyBodyAlpha = .55f;

    /// <summary>
    /// The battery as iOS draws it: a wide rounded body with a nub, filled from the left with the level in <paramref name="fill"/>, the rest in <paramref name="empty"/> dimmed,
    /// the level as a number inside (no percent sign; <paramref name="onFill"/> over the filled part, <paramref name="onEmpty"/> over the rest). Charging adds a bolt right of the number, centred together with it.
    /// </summary>
    private static void DrawBattery(Graphics g, RectangleF body, WatchChipMetrics m, BatteryChip chip, Color fill, Color empty, Color onFill, Color onEmpty)
    {
        float radius = body.Height * .3f, level = Math.Clamp(chip.Percent, 0, 100) / 100f, splitX = body.X + body.Width * level;
        var outer = g.Save();
        using (var shape = RoundedShape(body, radius))
        using (var nub = RoundedShape(new RectangleF(body.Right + m.GapNub, body.Y + body.Height * .3f, m.Nub, body.Height * .4f), m.Nub / 2f))
        using (var dim = new SolidBrush(Color.FromArgb((int)(EmptyBodyAlpha * 255), empty)))
        using (var solid = new SolidBrush(fill))
        {
            g.FillPath(dim, nub);
            g.IntersectClip(new RectangleF(splitX, body.Y - 1, body.Right + 1 - splitX, body.Height + 2));
            g.FillPath(dim, shape);
            g.Restore(outer);
            outer = g.Save();
            g.IntersectClip(new RectangleF(body.X - 1, body.Y - 1, splitX - body.X + 1, body.Height + 2));
            g.FillPath(solid, shape);
            g.Restore(outer);
        }
        // Number and bolt, centred together; the number in two passes split at the fill edge so it reads on both parts.
        // The bolt shrinks (never the number) when "100" and the bolt would leave less than BodyAir on the sides.
        string text = Math.Clamp(chip.Percent, 0, 100).ToString(CultureInfo.InvariantCulture);
        var face = WatchFonts.GetNumber(m.NumberFont);
        using var path = NumberPath(text, face, m.NumberFont, out float inkLeft, out float inkTop, out float inkWidth, out float inkHeight);
        float numberWidth = inkWidth, boltHeight = m.NumberFont * .72f, boltWidth = boltHeight * BoltAspect, boltGap = Math.Max(1, m.Scale * 1.5f);
        float room = body.Width - 2 * Math.Max(1, m.Scale * BodyAir) - numberWidth - boltGap;
        if (boltWidth > room) (boltWidth, boltHeight) = (Math.Max(boltWidth * .5f, room), Math.Max(boltWidth * .5f, room) / BoltAspect);
        float content = numberWidth + (chip.Charging ? boltGap + boltWidth : 0), left = body.X + (body.Width - content) / 2;
        using (var move = new Matrix()) // the ink box (the digit set's top and bottom, the string's left and right) lands centred in the body
        {
            move.Translate(left - inkLeft, body.Y + body.Height / 2 - (inkTop + inkHeight / 2));
            path.Transform(move);
        }
        void Pass(RectangleF clip, Color colour, bool bolt)
        {
            var state = g.Save();
            g.IntersectClip(clip);
            using (var brush = new SolidBrush(colour))
                g.FillPath(brush, path);
            if (face.Stroke > 0)
                using (var pen = new Pen(colour, face.Stroke) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, path);
            if (bolt && chip.Charging) DrawBolt(g, new RectangleF(left + numberWidth + boltGap, body.Y + (body.Height - boltHeight) / 2, boltWidth, boltHeight), colour);
            g.Restore(state);
        }
        var all = new RectangleF(body.X - 2, body.Y - 2, body.Width + 4, body.Height + 4);
        if (onFill == onEmpty) { Pass(all, onFill, true); return; }
        Pass(new RectangleF(all.X, all.Y, splitX - all.X, all.Height), onFill, true);
        Pass(new RectangleF(splitX, all.Y, all.Right - splitX, all.Height), onEmpty, true);
    }

    /// <summary>Width over height of the charging bolt, and the least air (px at scale 1) between the number (with the bolt) and the side of the body.</summary>
    private const float BoltAspect = .62f, BodyAir = 3;

    /// <summary>
    /// The digits as a path at the origin, with the real ink box: left and width of this string, top and height of the digit set "0123456789" (one reference, so the baseline never jumps between values).
    /// The bounds come from a flattened copy: the bounds of the raw path are the control-point box of the curves, not the ink.
    /// </summary>
    private static GraphicsPath NumberPath(string text, WatchFonts.NumberFace face, float size, out float inkLeft, out float inkTop, out float inkWidth, out float inkHeight)
    {
        var path = DigitsPath(text, face, size);
        var (left, width) = InkBox(path, face.Stroke);
        var (top, height) = DigitInk(face, size);
        (inkLeft, inkWidth, inkTop, inkHeight) = (left, width, top, height);
        return path;
    }

    private static GraphicsPath DigitsPath(string text, WatchFonts.NumberFace face, float size)
    {
        using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
        var path = new GraphicsPath();
        path.AddString(text, face.Font.FontFamily, (int)face.Font.Style, size, new RectangleF(0, 0, size * 4, size * 2), format);
        return path;
    }

    /// <summary>Left and width of the ink of a path (the outline stroke included).</summary>
    private static (float Left, float Width) InkBox(GraphicsPath path, float stroke)
    {
        using var copy = (GraphicsPath)path.Clone();
        copy.Flatten(null, .05f);
        var box = copy.GetBounds();
        return (box.X - stroke / 2, box.Width + stroke);
    }

    private static readonly Dictionary<(string Family, FontStyle Style, int Size), (float Top, float Height)> digitInk = [];

    /// <summary>Top and height of the ink of all ten digits of a face at a size, from the top of the text line (cached per face and size: the chips are redrawn every tick during a fade).</summary>
    private static (float Top, float Height) DigitInk(WatchFonts.NumberFace face, float size)
    {
        var key = (face.Font.Name, face.Font.Style, (int)MathF.Round(size * 16));
        lock (digitInk)
        {
            if (!digitInk.TryGetValue(key, out var ink))
            {
                if (digitInk.Count > 300) digitInk.Clear();
                using var path = DigitsPath("0123456789", face, size);
                using var copy = (GraphicsPath)path.Clone();
                copy.Flatten(null, .05f);
                var box = copy.GetBounds();
                digitInk[key] = ink = (box.Y - face.Stroke / 2, box.Height + face.Stroke);
            }
            return ink;
        }
    }

    /// <summary>The solid charging bolt in the box (the Bolt icon's outline, filled).</summary>
    private static void DrawBolt(Graphics g, RectangleF box, Color colour)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 13f, box.Height / 20f);
        g.TranslateTransform(-5, -2);
        using var path = GlassIcons.Parse("M13 2L5 13.5h6L10 22l8-11.5h-6z");
        using var brush = new SolidBrush(colour);
        using var pen = new Pen(colour, 1.2f) { LineJoin = LineJoin.Round };
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
        g.Restore(state);
    }
}
