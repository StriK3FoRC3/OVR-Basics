// ConfigPanel page "Accent color" (sub-page of Settings, design 1.8 to 1.13): Edit chooser (Color 1 / Color 2), R/G/B sliders, swatch and two typable hex chips, Save / Cancel with the discard question.
// The right card is the live watch preview. Everything is live: a change is written to the settings at once; Cancel asks before it restores the snapshot taken when the page opened.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private const int AccentCardTop = 190;
    internal static readonly Rectangle AccentColorCard = new(ContentLeft, AccentCardTop, 544, CardHeightFor(5)),
        AccentPreviewCard = new(ContentLeft + 556, AccentCardTop, 544, CardHeightFor(5));
    internal static readonly Rectangle AccentCancel = new(ContentRight - 148 - 140, ContentTop, 140, 46), AccentSave = new(ContentRight - 140, ContentTop, 140, 46);
    private static readonly Rectangle AccentDiscardText = new(AccentCancel.X - 8 - 272, ContentTop, 272, 46);
    private const int HexSwatchWidth = 110, HexSwatchHeight = 40, HexArrowWidth = 32, HexPartGap = 16;

    internal const string HexNeedsDigits = "A hex color needs 3 or 6 digits (0-9, A-F).";
    internal const string HexNotAColor = "That is not a hex color. Use 6 digits like FF4689.";
    internal const string HexKeyboardFailed = "SteamVR keyboard could not open. Select the hex color to retry.";
    internal const string HexCopyFailed = "Could not copy to the clipboard.";

    private (int One, int Two) accentSnapshot;
    private bool accentPickSecond, discardPrompt, hexTyping, hexKeyboard;
    private TextEdit? hexEdit; // the code typed on the desktop (null while not typing there)

    internal (bool Typing, string Text, bool Marked) HexForTest => (hexTyping, hexEdit?.Text ?? "", hexEdit?.AllSelected ?? false);

    private static char? HexDigit(char c) => char.IsAsciiHexDigit(c) ? char.ToUpperInvariant(c) : null;

    /// <summary>The text of the clipboard (Ctrl+V in a text field); a test replaces it.</summary>
    internal Func<string?> ClipboardText { get; set; } = ReadClipboard;

    private static string? ReadClipboard()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.ExternalException or ThreadStateException) { return null; }
    }

    /// <summary>Puts a text on the clipboard (Ctrl+C and Ctrl+X), false when that failed; a test replaces it.</summary>
    internal Func<string, bool> CopyToClipboard { get; set; } = WriteClipboard;

    private static bool WriteClipboard(string text)
    {
        try { Clipboard.SetText(text); return true; }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.ExternalException or ThreadStateException) { return false; }
    }

    /// <summary>Ctrl+C: the text goes to the clipboard and the message line says so (a copy shows nothing else). False when that failed.</summary>
    private bool CopyHex(string code)
    {
        bool copied = CopyToClipboard(code);
        if (copied) ShowMessage($"Copied {code}.");
        else ShowMessage(HexCopyFailed, error: true);
        return copied;
    }

    /// <summary>Copy or cut in a typed hex chip: the whole code (also with nothing selected) gets its "#", a part is just its digits. A cut removes the selection.</summary>
    private void CopyTypedHex(TextEdit edit, bool cut)
    {
        if (edit.Text.Length == 0 || cut && !edit.HasSelection) return;
        if (CopyHex(!edit.HasSelection || edit.AllSelected ? "#" + edit.Text : edit.SelectedText) && cut) edit.Cut();
    }

    /// <summary>Only a whole colour is taken, and it replaces the whole code.</summary>
    private void PasteHex(TextEdit edit)
    {
        if (!HexColor.TryParse(ClipboardText(), out int pasted)) return;
        edit.SelectAll();
        edit.Insert(HexColor.Format(pasted)[1..]);
    }

    private int PickedColor => accentPickSecond ? S.AccentColor2 : S.AccentColor1;

    /// <summary>Opens the page: remembers the colours to go back to and picks Color 1.</summary>
    private void OpenAccentPage()
    {
        ShowPage(PanelPage.Accent);
        accentSnapshot = (S.AccentColor1, S.AccentColor2);
        accentPickSecond = false;
        discardPrompt = false;
        hexTyping = hexKeyboard = false;
        hexEdit = null;
    }

    /// <summary>Color 1 or Color 2 (whichever is picked) from the sliders, the chips or a paste: masked to 24 bits, ignored when unchanged.</summary>
    internal void SetPickedColor(int rgb)
    {
        rgb &= 0xFFFFFF;
        if (rgb == PickedColor) return;
        Apply(() => { if (accentPickSecond) S.AccentColor2 = rgb; else S.AccentColor1 = rgb; });
    }

    private void CancelAccentPage()
    {
        EndHexTyping(false);
        if ((S.AccentColor1, S.AccentColor2) == accentSnapshot) ShowPage(PanelPage.Settings);
        else discardPrompt = true;
        dirty = true;
    }

    private void DiscardAccentChanges()
    {
        Apply(() => (S.AccentColor1, S.AccentColor2) = accentSnapshot);
        ShowPage(PanelPage.Settings);
    }

    private static Color OpaqueRgb(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | (rgb & 0xFFFFFF));

    /// <summary>The preview row of the colour card: swatch (Color 1 to Color 2), hex chip 1, arrow, hex chip 2 (16 px gaps and padding).</summary>
    internal static Rectangle HexChip(int index)
    {
        var row = Row(AccentColorCard, 4);
        int width = (row.Width - 2 * HexPartGap - HexSwatchWidth - HexArrowWidth - 3 * HexPartGap) / 2;
        return new(row.X + HexPartGap + HexSwatchWidth + HexPartGap + index * (width + HexPartGap + HexArrowWidth + HexPartGap), row.Y + (row.Height - InputChipHeight) / 2, width, InputChipHeight);
    }

    private void DrawPageAccent(Graphics g)
    {
        pageKeyDown = AccentKeyDown;
        pageKeyPress = AccentKeyPress;
        pageText = AccentText;
        int rgb = S.AccentColor1, rgb2 = S.AccentColor2, picked = PickedColor;

        Text(g, "Accent color", new Rectangle(ContentLeft + 4, ContentTop, 300, 46), 26, InterfaceStyle.Heading, bold: true, middle: true, minSize: 26);
        if (discardPrompt) Text(g, "Discard changes?", AccentDiscardText, 20, InterfaceStyle.Text, right: true, middle: true, minSize: 20);
        else Text(g, "Changes show live.", new Rectangle(ContentLeft + 300, ContentTop, AccentCancel.X - ContentLeft - 308, 46), 18, InterfaceStyle.Muted, right: true, middle: true, minSize: 18);

        // While "Discard changes?" is asked the page is drawn the same but does not answer (only its two buttons do).
        suppressTargets = discardPrompt;
        Card(g, AccentColorCard, "Color", GlassIcon.Palette);
        var card = AccentColorCard;
        SegmentRow(g, Row(card, 0), "Edit", ["Color 1", "Color 2"], accentPickSecond ? 1 : 0, i =>
        {
            EndHexTyping(true); // a complete typed code still goes to the colour it was typed for
            accentPickSecond = i == 1;
            dirty = true;
        });
        string[] names = ["Red", "Green", "Blue"];
        for (int channel = 0; channel < 3; channel++)
        {
            int shift = (2 - channel) * 8, mask = 255 << shift, value = (picked & mask) >> shift, baseRgb = picked & ~mask;
            SliderRow(g, Row(card, channel + 1), names[channel], value.ToString(), value / 255f,
                fraction => SetPickedColor((PickedColor & ~mask) | ((int)MathF.Round(fraction * 255) << shift)),
                (target, track, path) =>
                {
                    using var gradient = new LinearGradientBrush(RectangleF.Inflate(track, 1, 0), OpaqueRgb(baseRgb), OpaqueRgb(baseRgb | mask), 0f);
                    target.FillPath(gradient, path);
                });
        }
        DrawHexRow(g, Row(card, 4), rgb, rgb2);

        PreviewCard(g, AccentPreviewCard);
        currentCard = Rectangle.Empty; // the page buttons belong to no card

        suppressTargets = false;
        if (discardPrompt)
        {
            ButtonTile(g, AccentCancel, "Discard", DiscardAccentChanges, destructive: true);
            ButtonTile(g, AccentSave, "Keep editing", () => { discardPrompt = false; dirty = true; });
        }
        else
        {
            ButtonTile(g, AccentCancel, "Cancel", CancelAccentPage);
            ButtonTile(g, AccentSave, "Save", () => { if (FinishHexTyping()) ShowPage(PanelPage.Settings); });
        }
    }

    /// <summary>The preview row: swatch (Color 1 to Color 2), the two hex chips (the picked one bold and light; while typing it has the accent ring, and on the desktop the typed digits with a caret and a selection) and the arrow between them.</summary>
    private void DrawHexRow(Graphics g, Rectangle row, int rgb, int rgb2)
    {
        RowTile(g, row);
        var swatch = new Rectangle(row.X + HexPartGap, row.Y + (row.Height - HexSwatchHeight) / 2, HexSwatchWidth, HexSwatchHeight);
        using (var path = InterfaceStyle.Rounded(swatch, 10))
        using (var gradient = new LinearGradientBrush(RectangleF.Inflate(swatch, 1, 0), OpaqueRgb(rgb), OpaqueRgb(rgb2), 0f))
            g.FillPath(gradient, path);
        for (int index = 0; index < 2; index++)
        {
            var chip = HexChip(index);
            bool edited = (index == 1) == accentPickSecond, typing = edited && hexTyping, desktop = typing && !hexKeyboard;
            InputChip(g, chip, typing);
            var color = typing ? InterfaceStyle.Secondary : edited ? InterfaceStyle.AccentSoft : InterfaceStyle.Muted;
            if (desktop) DrawTyped(g, chip, hexEdit!, InterfaceStyle.Heading, bold: true, centered: true, prefix: "#");
            else Text(g, HexColor.Format(index == 0 ? rgb : rgb2), new(chip.X + 6, chip.Y, chip.Width - 12, chip.Height), ControlTextSize, color, centered: true, bold: edited, middle: true, minSize: ControlTextSize);
            bool second = index == 1;
            if (Target($"hex:{index + 1}", chip, radius: 12, click: () => BeginHexTyping(second)) is { } target)
                target.Field = new(chip, desktop, () => BeginHexTyping(second));
        }
        var arrowLeft = HexChip(0).Right + HexPartGap;
        Text(g, "->", new Rectangle(arrowLeft, row.Y, HexArrowWidth, row.Height), ControlTextSize, InterfaceStyle.Muted, centered: true, middle: true, minSize: ControlTextSize);
    }

    // ---- Hex typing (design 1.11) ----

    /// <summary>
    /// Selecting a chip picks that colour for editing and starts typing its code: on the desktop the current 6 digits, all selected (selecting the typed chip again changes nothing).
    /// In VR the SteamVR keyboard opens and the chip keeps showing the current code.
    /// </summary>
    private void BeginHexTyping(bool second)
    {
        if (hexTyping && !hexKeyboard && !pressInVr && second == accentPickSecond) return;
        EndHexTyping(true); // a complete typed code still goes to the colour it was typed for
        accentPickSecond = second;
        ShowMessage(null);
        (hexTyping, hexKeyboard) = (true, false);
        hexEdit = pressInVr ? null : new TextEdit(HexColor.Format(PickedColor)[1..], 6, HexDigit);
        hexEdit?.SelectAll();
        ResetTextView();
        if (!pressInVr) return;
        if (RequestText(new TextRequest("Hex color", HexColor.Format(PickedColor)[1..], 7, "Hex color (6 digits, like FF4689)"))) hexKeyboard = true;
        else
        {
            EndHexTyping(false);
            ShowMessage(HexKeyboardFailed, error: true);
        }
    }

    /// <summary>Ends typing. With <paramref name="apply"/> a text of 3 or 6 digits becomes the picked colour; any other text is dropped.</summary>
    private void EndHexTyping(bool apply)
    {
        if (!hexTyping) return;
        string text = hexEdit?.Text ?? "";
        (hexTyping, hexKeyboard, hexEdit) = (false, false, null);
        stopsCache.Clear();
        textDrag = false;
        dirty = true;
        if (apply && text.Length is 3 or 6 && HexColor.TryParse(text, out int rgb)) SetPickedColor(rgb);
    }

    /// <summary>Enter and Save: applies a typed code of 3 or 6 digits (nothing typed is fine too). Any other length ends typing with the message and returns false.</summary>
    private bool FinishHexTyping()
    {
        if ((hexEdit?.Text.Length ?? 0) is 0 or 3 or 6)
        {
            EndHexTyping(true);
            return true;
        }
        EndHexTyping(false);
        ShowMessage(HexNeedsDigits, error: true);
        return false;
    }

    private bool AccentKeyDown(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (hexTyping)
        {
            if (hexEdit is not { } edit) return false; // the SteamVR keyboard types, not the desktop keys
            switch (key)
            {
                case Keys.Return: FinishHexTyping(); return true;
                case Keys.Escape: EndHexTyping(false); return true;
                case Keys.Tab: TabField((keyData & Keys.Shift) != 0); return true;
                default: return EditKey(edit, keyData, cut => CopyTypedHex(edit, cut), () => PasteHex(edit));
            }
        }
        if (key == Keys.C && (keyData & Keys.Modifiers) == Keys.Control) // not typing: the code of the picked colour
        {
            CopyHex(HexColor.Format(PickedColor));
            return true;
        }
        if (key == Keys.Escape)
        {
            if (discardPrompt) { discardPrompt = false; dirty = true; }
            else CancelAccentPage();
            return true;
        }
        return false;
    }


    private bool AccentKeyPress(char key)
    {
        if (hexEdit is not { } edit || !char.IsAsciiHexDigit(key)) return false;
        edit.Insert(key.ToString());
        TouchCaret();
        return true;
    }

    /// <summary>The SteamVR keyboard closed: valid text is applied; invalid text shows a message and changes nothing; no text just ends typing. An answer that comes after typing went on at the desktop is dropped.</summary>
    private void AccentText(string? text)
    {
        if (!hexKeyboard) return;
        EndHexTyping(false);
        if (text is null) return;
        if (HexColor.TryParse(text, out int rgb)) SetPickedColor(rgb);
        else ShowMessage(HexNotAColor, error: true);
    }
}
