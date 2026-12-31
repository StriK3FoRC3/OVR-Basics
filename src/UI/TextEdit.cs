// TextEdit: the editing model of one text field as the desktop fields use it: text, caret, selection, word moves, undo. No drawing, no clipboard, no window.
namespace OvrBasics;

/// <summary>
/// A line of text with a caret and a selection (from <see cref="Anchor"/> to <see cref="Caret"/>), edited like a Windows edit box.
/// A word is a run of letters and digits; everything else is a break. A surrogate pair is never split.
/// </summary>
internal sealed class TextEdit
{
    /// <summary>How many edits <see cref="Undo"/> can take back.</summary>
    internal const int MaxUndo = 100;

    private readonly Func<char, char?>? filter;
    private readonly List<(string Text, int Caret, int Anchor)> undo = [], redo = [];
    private char held; // the first half of a surrogate pair being typed (0 = none)

    /// <summary>Starts with <paramref name="text"/> as it is, the caret at its end. <paramref name="filter"/> says what a typed or pasted character becomes (null = dropped).</summary>
    public TextEdit(string text = "", int maxLength = int.MaxValue, Func<char, char?>? filter = null)
    {
        (Text, MaxLength, this.filter) = (text, maxLength, filter);
        Caret = Anchor = text.Length;
    }

    public string Text { get; private set; }
    /// <summary>Where typing goes: 0 to the length of the text.</summary>
    public int Caret { get; private set; }
    /// <summary>The other end of the selection; equal to <see cref="Caret"/> when nothing is selected.</summary>
    public int Anchor { get; private set; }
    public int MaxLength { get; }

    public bool HasSelection => Caret != Anchor;
    public int SelectionStart => Math.Min(Caret, Anchor);
    public int SelectionEnd => Math.Max(Caret, Anchor);
    public string SelectedText => Text[SelectionStart..SelectionEnd];
    public bool AllSelected => Text.Length > 0 && SelectionStart == 0 && SelectionEnd == Text.Length;

    // ---- Caret and selection ----

    /// <summary>Puts the caret at <paramref name="index"/>; with <paramref name="extend"/> the other end of the selection stays.</summary>
    public void SetCaret(int index, bool extend = false)
    {
        index = Math.Clamp(index, 0, Text.Length);
        if (InsidePair(index)) index--;
        Caret = index;
        if (!extend) Anchor = index;
    }

    public void SelectAll() => (Anchor, Caret) = (0, Text.Length);

    /// <summary>Selects the word (or the run of breaks) the character at <paramref name="index"/> belongs to.</summary>
    public void SelectWordAt(int index)
    {
        if (Text.Length == 0) return;
        index = Math.Clamp(index, 0, Text.Length - 1);
        bool word = IsWord(index);
        int start = index, end = index + 1;
        while (start > 0 && IsWord(start - 1) == word) start--;
        while (end < Text.Length && IsWord(end) == word) end++;
        (Anchor, Caret) = (start, end);
    }

    public void Left(bool word = false, bool extend = false)
    {
        if (HasSelection && !extend && !word) SetCaret(SelectionStart);
        else SetCaret(word ? PreviousWord(Caret) : Previous(Caret), extend);
    }

    public void Right(bool word = false, bool extend = false)
    {
        if (HasSelection && !extend && !word) SetCaret(SelectionEnd);
        else SetCaret(word ? NextWord(Caret) : Next(Caret), extend);
    }

    public void Home(bool extend = false) => SetCaret(0, extend);
    public void End(bool extend = false) => SetCaret(Text.Length, extend);

    // ---- Edits ----

    /// <summary>Puts a text at the caret in place of the selection. False (nothing changes) when the filter leaves nothing of it or the result would be too long.</summary>
    public bool Insert(string text)
    {
        if (filter is not null) text = new string([.. text.Select(filter).OfType<char>()]);
        text = WholePairs(text);
        if (text.Length == 0 || Text.Length - (SelectionEnd - SelectionStart) + text.Length > MaxLength) return false;
        Replace(SelectionStart, SelectionEnd, text);
        return true;
    }

    /// <summary>
    /// One typed character. An emoji arrives as two (a surrogate pair): the first half waits for the second and both go in as one edit,
    /// so one undo takes both back and a refusal at the maximum length refuses both.
    /// </summary>
    public bool Type(char key)
    {
        char first = held;
        held = char.IsHighSurrogate(key) ? key : '\0';
        if (held != 0) return false;
        return Insert(first != 0 && char.IsLowSurrogate(key) ? new string([first, key]) : key.ToString());
    }

    /// <summary>The text without halves of surrogate pairs that have no other half.</summary>
    public static string WholePairs(string text) =>
        new([.. text.Where((c, i) => !char.IsSurrogate(c) || i > 0 && char.IsSurrogatePair(text[i - 1], c) || i + 1 < text.Length && char.IsSurrogatePair(c, text[i + 1]))]);

    /// <summary>Removes the selection, else the character (with <paramref name="word"/> the word) before the caret.</summary>
    public bool Backspace(bool word = false) => Remove(word ? PreviousWord(Caret) : Previous(Caret), Caret);

    /// <summary>Removes the selection, else the character (with <paramref name="word"/> the word) after the caret.</summary>
    public bool Delete(bool word = false) => Remove(Caret, word ? NextWord(Caret) : Next(Caret));

    /// <summary>Removes the selected text and returns it ("" when nothing is selected).</summary>
    public string Cut()
    {
        if (!HasSelection) return "";
        string cut = SelectedText;
        Replace(SelectionStart, SelectionEnd, "");
        return cut;
    }

    public bool Undo() => Step(undo, redo);
    public bool Redo() => Step(redo, undo);

    /// <summary>Takes the last edit back as if it never happened (the caller refused the result).</summary>
    public void Revert()
    {
        if (undo.Count == 0) return;
        (Text, Caret, Anchor) = undo[^1];
        undo.RemoveAt(undo.Count - 1);
    }

    private bool Remove(int from, int to)
    {
        if (HasSelection) (from, to) = (SelectionStart, SelectionEnd);
        if (from == to) return false;
        Replace(from, to, "");
        return true;
    }

    private void Replace(int from, int to, string text)
    {
        undo.Add((Text, Caret, Anchor));
        if (undo.Count > MaxUndo) undo.RemoveAt(0);
        redo.Clear();
        Text = Text[..from] + text + Text[to..];
        Caret = Anchor = from + text.Length;
    }

    private bool Step(List<(string Text, int Caret, int Anchor)> from, List<(string Text, int Caret, int Anchor)> to)
    {
        if (from.Count == 0) return false;
        to.Add((Text, Caret, Anchor));
        (Text, Caret, Anchor) = from[^1];
        from.RemoveAt(from.Count - 1);
        return true;
    }

    // ---- Positions ----

    private bool InsidePair(int index) => index > 0 && index < Text.Length && char.IsSurrogatePair(Text[index - 1], Text[index]);
    private int Previous(int index) => index <= 0 ? 0 : InsidePair(index - 1) ? index - 2 : index - 1;
    private int Next(int index) => index >= Text.Length ? Text.Length : InsidePair(index + 1) ? index + 2 : index + 1;
    private bool IsWord(int index) => char.IsLetterOrDigit(Text[index]);

    /// <summary>The start of the word before <paramref name="index"/>.</summary>
    private int PreviousWord(int index)
    {
        while (index > 0 && !IsWord(index - 1)) index--;
        while (index > 0 && IsWord(index - 1)) index--;
        return index;
    }

    /// <summary>The start of the next word (the end of the text when there is none).</summary>
    private int NextWord(int index)
    {
        while (index < Text.Length && IsWord(index)) index++;
        while (index < Text.Length && !IsWord(index)) index++;
        return index;
    }
}
