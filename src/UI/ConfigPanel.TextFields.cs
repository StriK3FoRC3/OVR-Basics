// ConfigPanel text fields on the desktop, shared by the two hex chips and the three fields of a button: drawing (scrolled text, selection, blinking caret), the edit keys, Tab and the mouse.
// The editing itself is TextEdit. The VR pointer types with the SteamVR keyboard and uses none of this.
using System.Drawing.Drawing2D;

namespace OvrBasics;

/// <summary>What a hit target that is a text field adds: where its text is, whether it is being typed in and how typing starts.</summary>
/// <param name="Chip">The input chip: the I-beam cursor shows over it.</param>
/// <param name="Editing">True while this field is typed in on the desktop.</param>
/// <param name="Begin">Starts typing in it (Tab).</param>
/// <param name="PressBegins">A desktop press starts typing with the caret under the pointer (a hex chip starts on the release, all selected).</param>
/// <param name="Shown">The text on screen while the field is not typed in.</param>
/// <param name="CutChars">How many characters "..." stands for at the front of <paramref name="Shown"/> (0 = no cut).</param>
internal sealed record TextSpot(Rectangle Chip, bool Editing, Action Begin, bool PressBegins = false, string Shown = "", int CutChars = 0);

internal sealed partial class ConfigPanel
{
    /// <summary>The caret shows this long, then hides as long.</summary>
    internal const int CaretBlinkMs = 530;
    /// <summary>The pointer must move this far from a press before it selects.</summary>
    private const int DragStart = 3;
    private const int DragScrollMs = 50;
    /// <summary>The room GDI+ leaves left of a text: typed text starts where the text of the untyped field does.</summary>
    private const int TextPad = 3;

    /// <summary>Where the typed text of the last drawn page is: the text box, the x of its start, the x of every character boundary from there and the characters before the typed ones ("#").</summary>
    private sealed record TextView(Rectangle Box, float Origin, float[] Stops, int Prefix)
    {
        public float XOf(int index) => Origin + Stops[Prefix + index];
    }

    private TextView? textView;
    private float textScroll;
    private double blinkFrom, dragScrollAt;
    private bool caretPainted, textDrag, textDragMoved;
    private PointF textPress;
    /// <summary>The last measured text per font (a long text is measured at 20 and 18 px every redraw), so at most four entries; emptied when typing ends.</summary>
    private readonly Dictionary<(int Size, bool Bold), (string Text, float[] Stops)> stopsCache = [];
    /// <summary>False while the desktop window does not have the keyboard: no caret and no blink then.</summary>
    private bool keyboardFocus = true;

    private static readonly StringFormat typedFormat = new(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormat.GenericTypographic.FormatFlags | StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.None
    };

    /// <summary>The edit of the field typed in on the desktop (null = none).</summary>
    private TextEdit? ActiveEdit => hexEdit ?? fieldEdit;

    /// <summary>True while the pointer is over the text of a field, or selects in one (the desktop shows an I-beam).</summary>
    public bool OverTextField => textDrag || pointerInside && !HoverSuppressed && TargetAt(pointer) is { Field: { } spot } && spot.Chip.Contains(Point.Truncate(pointer));

    internal (string Text, int Caret, int Anchor)? TextForTest => ActiveEdit is { } edit ? (edit.Text, edit.Caret, edit.Anchor) : null;
    /// <summary>How often a text was measured (a redraw of an unchanged text must not).</summary>
    internal int TextMeasuresForTest { get; private set; }
    internal int StopsCachedForTest => stopsCache.Count;
    internal bool CaretShownForTest { get { Render(); return ActiveEdit is not null && caretPainted; } }

    /// <summary>The panel point on the boundary before character <paramref name="index"/> of the typed text.</summary>
    internal PointF CaretPointForTest(int index)
    {
        Render();
        var view = textView!;
        return new(view.XOf(index), view.Box.Y + view.Box.Height / 2f);
    }

    // ---- Drawing ----

    private static Rectangle TypedBox(Rectangle chip) => new(chip.X + 6 + TextPad, chip.Y, chip.Width - 12 - 2 * TextPad, chip.Height);

    /// <summary>20 px when the text fits its box, else 18 (the sizes of a field that is not typed in).</summary>
    private int TypedSize(Graphics g, string text, int room, bool bold) => Stops(g, text, ControlTextSize, bold)[^1] <= room ? ControlTextSize : 18;

    /// <summary>The x of every character boundary of a text from its start, measured the way it is drawn.</summary>
    private float[] Stops(Graphics g, string text, int size, bool bold)
    {
        if (stopsCache.TryGetValue((size, bold), out var cache) && cache.Text == text) return cache.Stops;
        TextMeasuresForTest++;
        var stops = new float[text.Length + 1];
        lock (textCache)
        {
            var font = CachedFont(size, bold);
            for (int i = 1; i <= text.Length; i++) stops[i] = g.MeasureString(text[..i], font, int.MaxValue, typedFormat).Width;
        }
        stopsCache[(size, bold)] = (text, stops);
        return stops;
    }

    /// <summary>The chip content of a field being typed in: the text, scrolled so the caret shows, the selection box behind it and the caret.</summary>
    private void DrawTyped(Graphics g, Rectangle chip, TextEdit edit, Color color, bool bold = false, bool centered = false, string prefix = "")
    {
        var box = TypedBox(chip);
        string shown = prefix + edit.Text;
        int size = TypedSize(g, shown, box.Width, bold);
        var stops = Stops(g, shown, size, bold);
        float width = stops[^1], caret = stops[prefix.Length + edit.Caret];
        textScroll = Math.Clamp(textScroll, 0, Math.Max(0, width - box.Width + 2));
        if (caret - textScroll < 0) textScroll = caret;
        else if (caret - textScroll > box.Width - 2 && width > box.Width) textScroll = caret - box.Width + 2;
        float origin = centered && width <= box.Width ? box.X + (box.Width - width) / 2 : box.X - textScroll;
        textView = new(box, origin, stops, prefix.Length);
        caretPainted = CaretOn;

        var state = g.Save();
        g.SetClip(Rectangle.Inflate(box, 2, 0), CombineMode.Intersect);
        if (edit.HasSelection)
        {
            float from = textView.XOf(edit.SelectionStart), to = textView.XOf(edit.SelectionEnd);
            InterfaceStyle.FillRounded(g, new RectangleF(from - 1, box.Y + 5, to - from + 2, box.Height - 10), 6, InterfaceStyle.AccentTile);
        }
        lock (textCache)
        {
            using var brush = new SolidBrush(color);
            g.DrawString(shown, CachedFont(size, bold), brush, new RectangleF(origin, box.Y, width + size, box.Height), typedFormat);
        }
        if (caretPainted)
        {
            using var brush = new SolidBrush(InterfaceStyle.Heading);
            g.FillRectangle(brush, MathF.Round(textView.XOf(edit.Caret)) - 1, box.Y + 9, 2, box.Height - 18);
        }
        g.Restore(state);
    }

    // ---- Blink ----

    private bool CaretOn => keyboardFocus && (timeMs - blinkFrom) % (2 * CaretBlinkMs) < CaretBlinkMs;

    /// <summary>After a key or a press: the caret shows solid again and the field redraws.</summary>
    private void TouchCaret()
    {
        blinkFrom = timeMs;
        dirty = true;
    }

    /// <summary>The desktop window has the keyboard (again): the caret of a typed field shows, solid first.</summary>
    internal void KeyboardFocusGained()
    {
        if (keyboardFocus) return;
        keyboardFocus = true;
        if (ActiveEdit is not null) TouchCaret();
    }

    /// <summary>A new edit starts: unscrolled, the caret solid.</summary>
    private void ResetTextView()
    {
        textScroll = 0;
        textView = null;
        TouchCaret();
    }

    /// <summary>The part of <see cref="Tick"/> for a typed field: the blink, and scrolling on while a selection is held past an end.</summary>
    private void TickText()
    {
        if (ActiveEdit is null) return;
        if (textDrag && textDragMoved && timeMs >= dragScrollAt && textView is { } view && (pointer.X < view.Box.Left || pointer.X > view.Box.Right)) DragText(pointer);
        if (CaretOn != caretPainted) dirty = true;
    }

    // ---- Keys ----

    /// <summary>
    /// The edit keys every field shares: moving, deleting, selecting all, clipboard and undo. False for any other key.
    /// Shortcuts need exactly Ctrl (not with Alt: AltGr+A is a letter on some keyboards).
    /// </summary>
    private bool EditKey(TextEdit edit, Keys keyData, Action<bool> copy, Action paste)
    {
        var key = keyData & Keys.KeyCode;
        var modifiers = keyData & Keys.Modifiers;
        if ((modifiers & Keys.Alt) != 0) return false;
        bool ctrl = (modifiers & Keys.Control) != 0, shift = (modifiers & Keys.Shift) != 0;
        switch (key)
        {
            case Keys.Left or Keys.Up: edit.Left(ctrl, shift); break;
            case Keys.Right or Keys.Down: edit.Right(ctrl, shift); break;
            case Keys.Home: edit.Home(shift); break;
            case Keys.End: edit.End(shift); break;
            case Keys.Back: edit.Backspace(ctrl); break;
            case Keys.Delete when modifiers == Keys.Shift: copy(true); break;
            case Keys.Delete: edit.Delete(ctrl); break;
            case Keys.A when modifiers == Keys.Control: edit.SelectAll(); break;
            case Keys.C or Keys.Insert when modifiers == Keys.Control: copy(false); break;
            case Keys.X when modifiers == Keys.Control: copy(true); break;
            case Keys.V when modifiers == Keys.Control:
            case Keys.Insert when modifiers == Keys.Shift: paste(); break;
            case Keys.Z when modifiers == Keys.Control: edit.Undo(); break;
            case Keys.Y when modifiers == Keys.Control:
            case Keys.Z when modifiers == (Keys.Control | Keys.Shift): edit.Redo(); break;
            default: return false;
        }
        TouchCaret();
        return true;
    }

    /// <summary>Tab / Shift+Tab: the next or previous text field of the page, all selected. The one left ends as with a press elsewhere.</summary>
    private void TabField(bool back)
    {
        var fields = targets.Where(t => t.Field is not null).Select(t => t.Field!).ToList();
        int current = fields.FindIndex(f => f.Editing);
        if (current < 0) return;
        pressInVr = false; // a key, not the VR pointer: no SteamVR keyboard
        if (fields.Count > 1) fields[(current + (back ? fields.Count - 1 : 1)) % fields.Count].Begin();
        ActiveEdit?.SelectAll();
        TouchCaret();
    }

    // ---- Mouse ----

    /// <summary>The character boundary of a text nearest to <paramref name="x"/> (from the start of the text).</summary>
    private static int NearestStop(float[] stops, float x)
    {
        int best = 0;
        for (int i = 1; i < stops.Length; i++)
            if (Math.Abs(stops[i] - x) < Math.Abs(stops[best] - x)) best = i;
        return best;
    }

    /// <summary>A desktop press on a text field: places the caret (Shift extends, a double-click takes the word) and lets a drag select. False when the field starts typing on the release instead.</summary>
    private bool PressTextField(TextSpot field, PointF p, int clicks, bool shift)
    {
        if (field.Editing)
        {
            Render();
            if (ActiveEdit is not { } edit || textView is not { } view) return false;
            if (p.X >= field.Chip.Left) // not the label
            {
                float x = p.X - view.Origin;
                if (clicks > 1)
                {
                    int under = Array.FindLastIndex(view.Stops, stop => stop <= x);
                    edit.SelectWordAt(under - view.Prefix);
                }
                else edit.SetCaret(NearestStop(view.Stops, x) - view.Prefix, shift);
            }
        }
        else
        {
            if (!field.PressBegins) return false;
            field.Begin();
            if (ActiveEdit is not { } edit) return false;
            if (p.X >= field.Chip.Left) PlaceCaret(field, edit, p.X); // a press on the label keeps the caret at the end
        }
        (textDrag, textDragMoved, textPress) = (true, false, p);
        (captureMove, captureUp) = (DragFrom, _ => textDrag = false);
        TouchCaret();
        return true;
    }

    /// <summary>The press that started typing: the caret goes to the character that was under the pointer, and the text scrolls so it stays there.</summary>
    private void PlaceCaret(TextSpot field, TextEdit edit, float x)
    {
        using var g = Graphics.FromImage(pageFrame);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var box = TypedBox(field.Chip);
        int index = NearestStop(Stops(g, field.Shown, TypedSize(g, field.Shown, box.Width, false), false), x - box.X);
        if (field.CutChars > 0) index = field.CutChars + Math.Max(0, index - 3); // 3: the "..." in front
        edit.SetCaret(index);
        var stops = Stops(g, edit.Text, TypedSize(g, edit.Text, box.Width, false), false);
        textScroll = stops[edit.Caret] - (x - box.X);
    }

    private void DragFrom(PointF p)
    {
        textDragMoved |= Math.Abs(p.X - textPress.X) > DragStart || Math.Abs(p.Y - textPress.Y) > DragStart;
        if (textDragMoved) DragText(p);
    }

    /// <summary>Selects up to the pointer; past an end of the box the caret moves on at least one character, so the text scrolls.</summary>
    private void DragText(PointF p)
    {
        Render();
        if (ActiveEdit is not { } edit || textView is not { } view) return;
        int index = NearestStop(view.Stops, p.X - view.Origin) - view.Prefix;
        if (p.X > view.Box.Right) index = Math.Max(index, edit.Caret + 1);
        else if (p.X < view.Box.Left) index = Math.Min(index, edit.Caret - 1);
        edit.SetCaret(index, extend: true);
        dragScrollAt = timeMs + DragScrollMs;
        TouchCaret();
    }
}
