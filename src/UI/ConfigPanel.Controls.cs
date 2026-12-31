// ConfigPanel kit controls: card, rows (stepper, switch, choice / link, segment, button, field, slider) and tabs. Each control draws itself and registers its hit target, so drawing and answering never disagree.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private Rectangle currentCard;
    /// <summary>While true controls draw as usual but do not answer (the discard question).</summary>
    private bool suppressTargets;

    // ---- Geometry helpers ----

    /// <summary>Top of row <paramref name="row"/> (0 = first) in a card that starts at <paramref name="cardTop"/>.</summary>
    internal static int RowTop(int cardTop, int row) => cardTop + CardHeader + row * RowStep;
    /// <summary>A full-width row tile in a card.</summary>
    internal static Rectangle Row(Rectangle card, int row) => new(card.X + 14, RowTop(card.Y, row), card.Width - 28, RowHeight);
    /// <summary>The left or right half tile of a row in a card.</summary>
    internal static Rectangle Half(Rectangle card, int row, bool right)
    {
        int half = (card.Width - 28 - HalfTileGap) / 2;
        return new(card.X + 14 + (right ? half + HalfTileGap : 0), RowTop(card.Y, row), half, RowHeight);
    }
    /// <summary>Height of a card with <paramref name="rows"/> rows.</summary>
    internal static int CardHeightFor(int rows) => CardHeader + (rows - 1) * RowStep + RowHeight + CardBottomPad;

    /// <summary>Registers what answers the pointer (nothing while <see cref="suppressTargets"/>).</summary>
    private HitTarget? Target(string name, Rectangle bounds, Rectangle? shape = null, int radius = 12, int inset = 0, Action? click = null, Action? press = null,
        bool repeats = false, Action<float>? drag = null, bool bobs = true, bool destructive = false, Action<PointF>? dragAt = null, Action<PointF>? released = null)
    {
        if (suppressTargets) return null;
        var target = new HitTarget
        {
            Name = name, Bounds = bounds, Shape = shape ?? bounds, Radius = radius, Inset = inset, Click = click, Press = press,
            Repeats = repeats, Drag = drag, Bobs = bobs, Destructive = destructive, DragAt = dragAt, Released = released, Card = currentCard
        };
        targets.Add(target);
        return target;
    }

    /// <summary>A card: surface, then the header line (icon chip and title). 14 px padding and a 40 px header line. Controls drawn after it belong to it (the self test checks they lie inside).</summary>
    private void Card(Graphics g, Rectangle bounds, string title, GlassIcon icon)
    {
        FillSurface(g, bounds, CardRadius, InterfaceStyle.Card, .08f);
        const int padding = 14, header = 40;
        var chip = new Rectangle(bounds.X + 14, bounds.Y + padding + (header - 34) / 2, 34, 34);
        FillSurface(g, chip, 10, InterfaceStyle.Blend(InterfaceStyle.Card, InterfaceStyle.Accent, .25f), 0);
        GlassIcons.Draw(g, icon, new RectangleF(chip.X + 7, chip.Y + 7, 20, 20), InterfaceStyle.AccentSoft);
        Text(g, title, new(chip.Right + 10, bounds.Y + padding, bounds.Width - 80, header), 23, InterfaceStyle.Heading, bold: true, middle: true, minSize: 23);
        currentCard = bounds;
        cardRects.Add(bounds);
    }

    /// <summary>The label of a row, in two lines when one is too long for its box.</summary>
    private static void RowLabel(Graphics g, string label, Rectangle box, Color color, int size = ControlTextSize) =>
        Text(g, label, box, size, color, bold: true, middle: true, wrap: TextWidth(g, label, size, true) + LabelWrapPad > box.Width, minSize: size);

    // ---- Stepper ----

    /// <summary>
    /// A number row: label left, a pill with "-" and "+" round buttons and the value between them. <paramref name="step"/> gets -1 or +1 and is called on press and again while held.
    /// A button at its limit is dimmed and silent (the other still answers); a disabled row is dimmed and answers nothing.
    /// </summary>
    private void StepperRow(Graphics g, Rectangle tile, string label, string value, Action<int> step, bool atMin, bool atMax, bool enabled = true, int chipWidth = 0, int labelSize = ControlTextSize)
    {
        RowTile(g, tile);
        var pill = chipWidth > 0 ? WideChipOf(tile, chipWidth) : ChipOf(tile);
        RowLabel(g, label, new Rectangle(tile.X + 16, tile.Y, pill.X - tile.X - 16, tile.Height), enabled ? InterfaceStyle.Text : InterfaceStyle.Faint, labelSize);
        FillSurface(g, pill, 25, InterfaceStyle.Pill, .12f);
        BottomEdge(g, pill, 25, .18f);
        var minus = new Rectangle(pill.X, pill.Y, ButtonSize, PillHeight);
        var plus = new Rectangle(pill.Right - ButtonSize, pill.Y, ButtonSize, PillHeight);
        using (Bob(g, minus, Rectangle.Inflate(minus, -3, -3))) RoundButton(g, minus, false, enabled && !atMin);
        using (Bob(g, plus, Rectangle.Inflate(plus, -3, -3))) RoundButton(g, plus, true, enabled && !atMax);
        var box = new Rectangle(pill.X + ButtonSize, pill.Y, pill.Width - 2 * ButtonSize, pill.Height);
        // The size is found with the same measuring as the drawing, so a long value is never cut off.
        int size = Text(g, value, box, 22, Color.White, centered: true, bold: true, minSize: 16, measureOnly: true);
        Text(g, value, box, size, enabled ? InterfaceStyle.AccentSoft : InterfaceStyle.Faint, centered: true, bold: true, minSize: size);
        if (!enabled) return;
        if (!atMin) Target($"stepper:{label}:-", minus, radius: 22, inset: 3, press: () => step(-1), repeats: true);
        if (!atMax) Target($"stepper:{label}:+", plus, radius: 22, inset: 3, press: () => step(1), repeats: true);
    }

    // ---- Switch ----

    /// <summary>A switch row: label left, the word On or Off and the small switch right. A lit pattern while on. The whole tile is the target. A disabled row is dimmed, answers nothing and shows Off; with <paramref name="showWhenDisabled"/> it shows its real state (dimmed, never lit).</summary>
    private void SwitchRow(Graphics g, Rectangle tile, string label, bool on, Action toggle, bool enabled = true, bool showWhenDisabled = false)
    {
        bool lit = on && enabled, shownOn = on && (enabled || showWhenDisabled);
        TrackLit(label, lit);
        using (Bob(g, tile))
        {
            if (lit) LitTile(g, tile, 14, label, .07f);
            else RowTile(g, tile);
            var track = new Rectangle(tile.Right - 12 - 48, tile.Y + (tile.Height - 28) / 2, 48, 28);
            string word = shownOn ? "On" : "Off";
            int wordWidth = (int)MathF.Ceiling(TextWidth(g, word, ControlTextSize, true)) + 14;
            var wordBox = new Rectangle(track.X - 8 - wordWidth, tile.Y, wordWidth, tile.Height);
            RowLabel(g, label, new Rectangle(tile.X + 16, tile.Y, wordBox.X - tile.X - 22, tile.Height), lit ? InterfaceStyle.PanelLitText : enabled ? InterfaceStyle.Text : InterfaceStyle.Faint);
            Text(g, word, wordBox, ControlTextSize, lit ? InterfaceStyle.PanelLitText : enabled ? InterfaceStyle.Muted : InterfaceStyle.Faint, right: true, bold: true, middle: true, minSize: ControlTextSize);
            GlassSwitch(g, track, shownOn, enabled, onLitTile: lit);
        }
        if (enabled) Target($"switch:{label}", tile, radius: 14, click: toggle);
    }

    // ---- Choice and link ----

    /// <summary>A choice row: label left, a chip with the current option and a chevron right; a click steps to the next option. A disabled chip has no chevron and its text uses the whole chip. A link (opens another page) has a Knob chip and may show a colour swatch (RGB) left of it.</summary>
    private void ChoiceRow(Graphics g, Rectangle tile, string label, string option, Action click, bool enabled = true, bool link = false, int swatch = -1, int chipWidth = 0)
    {
        var chip = chipWidth > 0 ? WideChipOf(tile, chipWidth) : ChipOf(tile);
        using (Bob(g, tile))
        {
            RowTile(g, tile);
            FillSurface(g, chip, 25, link ? InterfaceStyle.Knob : InterfaceStyle.Pill, .12f);
            BottomEdge(g, chip, 25, .18f);
            int swatchSpace = swatch >= 0 ? 34 : 0;
            if (swatch >= 0) InterfaceStyle.FillRounded(g, new Rectangle(chip.X - 34, tile.Y + (tile.Height - 24) / 2, 24, 24), 6, Color.FromArgb(unchecked((int)0xff000000) | swatch));
            RowLabel(g, label, new Rectangle(tile.X + 16, tile.Y, chip.X - tile.X - 20 - swatchSpace, tile.Height), enabled ? InterfaceStyle.Text : InterfaceStyle.Faint);
            var text = new Rectangle(chip.X + 8, chip.Y, chip.Width - 8 - (enabled ? 30 : 8), chip.Height);
            var color = enabled ? InterfaceStyle.Text : InterfaceStyle.Faint;
            // Chip text: 21 px semibold, 20 px if that makes it fit; else two lines at 20 px (split at the space nearest the middle); one long word shrinks, never under 18 px.
            int fitSize = 0;
            for (int size = ControlTextSize + 1; size >= ControlTextSize && fitSize == 0; size--)
                if (TextWidth(g, option, size, true) + 10 <= text.Width) fitSize = size;
            int space = option.IndexOf(' ') < 0 ? -1 : NearestSpace(option);
            if (fitSize > 0) Text(g, option, text, fitSize, color, centered: true, bold: true, minSize: fitSize);
            else if (space > 0)
            {
                int middle = chip.Y + chip.Height / 2, step = ControlTextSize + 2;
                Text(g, option[..space], new(text.X, middle - step / 2 - 15, text.Width, 30), ControlTextSize, color, centered: true, bold: true, minSize: ControlTextSize, middle: true);
                Text(g, option[(space + 1)..], new(text.X, middle + step / 2 - 15, text.Width, 30), ControlTextSize, color, centered: true, bold: true, minSize: ControlTextSize, middle: true);
            }
            else Text(g, option, text, ControlTextSize, color, centered: true, bold: true, minSize: ControlTextSize - 2, middle: true);
            if (enabled) GlassIcons.Draw(g, GlassIcon.ChevronRight, new RectangleF(chip.Right - 9 - 16, chip.Y + (chip.Height - 16) / 2f, 16, 16), InterfaceStyle.Muted);
        }
        if (enabled) Target($"{(link ? "link" : "choice")}:{label}", tile, radius: 14, click: click);
    }

    private static int NearestSpace(string text)
    {
        int best = text.IndexOf(' '), middle = text.Length / 2;
        for (int i = best; i >= 0; i = text.IndexOf(' ', i + 1))
            if (Math.Abs(i - middle) < Math.Abs(best - middle)) best = i;
        return best;
    }

    // ---- Segment ----

    /// <summary>A chooser row: label left and two or more chips side by side on the right; the picked one is lit. Only a chip that is not picked answers (its target is as high as the tile).</summary>
    private void SegmentRow(Graphics g, Rectangle tile, string label, string[] names, int picked, Action<int> pick, bool enabled = true, int chipWidth = 0, int labelSize = ControlTextSize)
    {
        RowTile(g, tile);
        var pill = chipWidth > 0 ? WideChipOf(tile, chipWidth) : ChipOf(tile);
        RowLabel(g, label, new Rectangle(tile.X + 16, tile.Y, pill.X - tile.X - 20, tile.Height), enabled ? InterfaceStyle.Text : InterfaceStyle.Faint);
        int width = (pill.Width - 4 * (names.Length - 1)) / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            var chip = new Rectangle(pill.X + i * (width + 4), pill.Y, width, PillHeight);
            var hit = new Rectangle(chip.X, tile.Y, chip.Width, tile.Height);
            int radius = Math.Min(25, chip.Width / 2);
            bool isPicked = i == picked;
            using (Bob(g, hit, chip))
            {
                if (isPicked)
                {
                    using var path = InterfaceStyle.Rounded(chip, radius);
                    using var brush = LitBrush(chip);
                    g.FillPath(brush, path);
                    TopHighlight(g, chip, radius, .28f);
                }
                else
                {
                    FillSurface(g, chip, radius, InterfaceStyle.Pill, .12f);
                    BottomEdge(g, chip, radius, .18f);
                }
                Text(g, names[i], chip, ControlTextSize, isPicked ? InterfaceStyle.PanelLitText : enabled ? InterfaceStyle.Secondary : InterfaceStyle.Faint, centered: true, bold: true, middle: true, minSize: ControlTextSize - 2);
            }
            int index = i;
            if (enabled && !isPicked) Target($"segment:{label}:{names[i]}", hit, shape: chip, radius: radius, click: () => pick(index));
        }
    }

    // ---- Button ----

    /// <summary>A button tile (an action, not a setting): optional icon left of the centred label. Selected = accent ring on an accent tile; unavailable = dashed outline and no answer; destructive = turns red on hover.</summary>
    private void ButtonTile(Graphics g, Rectangle bounds, string label, Action click, GlassIcon? icon = null, bool selected = false, bool available = true, bool destructive = false, int radius = 14, int textSize = ControlTextSize)
    {
        void Content(Graphics target)
        {
            var color = available ? InterfaceStyle.Text : InterfaceStyle.Faint;
            if (icon is GlassIcon glyph)
            {
                float labelWidth = Math.Min(TextWidth(target, label, textSize, true) + 10, bounds.Width - 50);
                float left = bounds.X + (bounds.Width - (20 + 10 + labelWidth)) / 2f;
                GlassIcons.Draw(target, glyph, new RectangleF(left, bounds.Y + (bounds.Height - 20) / 2f, 20, 20), available ? InterfaceStyle.AccentSoft : InterfaceStyle.Faint);
                Text(target, label, new((int)MathF.Round(left) + 30, bounds.Y, (int)(labelWidth + 8), bounds.Height), textSize, color, bold: true, middle: true, minSize: textSize);
            }
            else Text(target, label, Rectangle.Inflate(bounds, -4, 0), textSize, color, centered: true, bold: true, middle: true, minSize: textSize);
        }
        using (Bob(g, bounds))
        {
            if (available)
            {
                FillSurface(g, bounds, radius, selected ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);
                if (selected) RingRounded(g, bounds, radius, InterfaceStyle.Accent);
            }
            else DashedOutline(g, bounds, radius);
            Content(g);
        }
        if (!available) return;
        var target = Target($"button:{label}", bounds, radius: radius, click: click, destructive: destructive);
        if (target is not null && destructive) target.Content = Content;
    }

    // ---- Field ----

    /// <summary>A text field row: label left and an input chip right (Background fill, 1 px outline, accent ring while typing) with the text or its placeholder, or the desktop edit (<paramref name="edit"/>). The whole tile is the target.</summary>
    private void FieldTile(Graphics g, Rectangle tile, string label, string value, string placeholder, bool typing, TextEdit? edit, Action click, int cutChars)
    {
        Rectangle chip;
        using (Bob(g, tile))
        {
            RowTile(g, tile);
            int labelWidth = (int)MathF.Ceiling(TextWidth(g, label, ControlTextSize, true)) + 12;
            Text(g, label, new(tile.X + 16, tile.Y, labelWidth, tile.Height), ControlTextSize, InterfaceStyle.Text, bold: true, middle: true, minSize: ControlTextSize);
            int left = tile.X + 16 + labelWidth + 4;
            chip = new Rectangle(left, tile.Y + (tile.Height - InputChipHeight) / 2, tile.Right - PillInset - left, InputChipHeight);
            InputChip(g, chip, typing);
            bool empty = string.IsNullOrEmpty(value);
            if (edit is not null) DrawTyped(g, chip, edit, InterfaceStyle.Text);
            else Text(g, empty ? placeholder : value, new(chip.X + 6, chip.Y, chip.Width - 12, chip.Height), ControlTextSize, empty ? InterfaceStyle.Secondary : InterfaceStyle.Text, middle: true, minSize: empty ? ControlTextSize : 18);
        }
        if (Target($"field:{label}", tile, radius: 14, click: click) is { } target)
            target.Field = new(chip, edit is not null, click, PressBegins: true, value, cutChars);
    }

    // ---- Slider ----

    /// <summary>Room for a slider row's label (left of the track) and its value (right of it).</summary>
    private const int SliderRadius = 17, SliderThumb = 26, SliderLabelWidth = 136, SliderValueWidth = 60;

    /// <summary>The slider track of a row (34 high).</summary>
    internal static Rectangle SliderTrack(Rectangle row)
    {
        int left = row.X + 16 + SliderLabelWidth + 4;
        return new(left, row.Y + 12, row.Right - 14 - SliderValueWidth - 22 - left, 34);
    }

    /// <summary>One slider row: tile, label, the track (<paramref name="fill"/> paints it, else one colour), its thumb and the value. A press or drag calls <paramref name="set"/> with 0..1 of the track; the target is the whole row height and half a thumb past each end.</summary>
    private void SliderRow(Graphics g, Rectangle row, string label, string value, float fraction, Action<float> set, Action<Graphics, RectangleF, GraphicsPath>? fill = null)
    {
        var track = SliderTrack(row);
        RowTile(g, row);
        Text(g, label, new(row.X + 16, row.Y, SliderLabelWidth, row.Height), ControlTextSize, InterfaceStyle.Text, bold: true, middle: true, minSize: ControlTextSize);
        using (var path = InterfaceStyle.Rounded(track, SliderRadius))
        {
            if (fill is null) InterfaceStyle.FillRounded(g, track, SliderRadius, InterfaceStyle.Pill);
            else fill(g, track, path);
        }
        TopHighlight(g, track, SliderRadius, .15f);
        float x = track.Left + fraction * (track.Width - 1), y = track.Y + track.Height / 2f, r = SliderThumb / 2f;
        using (var shadow = new SolidBrush(Color.FromArgb(90, Color.Black)))
            g.FillEllipse(shadow, x - r, y - r + 1.5f, SliderThumb, SliderThumb);
        g.FillEllipse(Brushes.White, x - r, y - r, SliderThumb, SliderThumb);
        using (var ring = new Pen(InterfaceStyle.Background, 2)) g.DrawEllipse(ring, x - r + 1, y - r + 1, SliderThumb - 2, SliderThumb - 2);
        Text(g, value, new(row.Right - 14 - SliderValueWidth, row.Y, SliderValueWidth, row.Height), ControlTextSize, InterfaceStyle.Text, right: true, bold: true, middle: true, minSize: ControlTextSize);
        var hit = new Rectangle(track.X - SliderThumb / 2, row.Y, track.Width + SliderThumb, row.Height);
        Target($"slider:{label}", hit, shape: track, radius: SliderRadius, bobs: false, drag: px => set(Math.Clamp((px - track.Left) / (track.Width - 1), 0f, 1f)));
    }

    // ---- Tab ----

    /// <summary>A top tab: pill with icon and label; the active one has the accent gradient and a soft glow under it, and does not answer (unless answers is set: the Settings tab on its Accent color page).</summary>
    private void TabPill(Graphics g, Rectangle bounds, string label, GlassIcon icon, bool active, Action click, bool answers = false)
    {
        using (Bob(g, bounds))
        {
            if (active)
            {
                SoftGlow(g, bounds, 24, InterfaceStyle.Accent, 16, .38f, offsetY: 4);
                using var path = InterfaceStyle.Rounded(bounds, 24);
                using var brush = LitBrush(bounds);
                g.FillPath(brush, path);
                TopHighlight(g, bounds, 24, .28f);
            }
            else FillSurface(g, bounds, 24, InterfaceStyle.Card, .08f);
            var color = active ? InterfaceStyle.PanelLitText : InterfaceStyle.Secondary;
            float labelWidth = Math.Min(TextWidth(g, label, ControlTextSize + 1, true) + 10, bounds.Width - 50);
            float left = bounds.X + (bounds.Width - (20 + 10 + labelWidth)) / 2f;
            GlassIcons.Draw(g, icon, new RectangleF(left, bounds.Y + (bounds.Height - 20) / 2f, 20, 20), color);
            Text(g, label, new((int)MathF.Round(left) + 30, bounds.Y, (int)(labelWidth + 8), bounds.Height), ControlTextSize + 1, color, bold: true, middle: true, minSize: ControlTextSize + 1);
        }
        if (!active || answers) Target($"tab:{label}", bounds, radius: 24, click: click);
    }
}
