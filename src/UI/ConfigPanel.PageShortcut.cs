// ConfigPanel page "Shortcut" (sub-page of Buttons): edits a copy of one shortcut (modifier switches, a key picked from a scrolling grid or recorded with the real keyboard); Save writes it, Cancel drops it.
// Everything works with the pointer alone (VR); "Record" needs the real keyboard of the desktop window.
namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    internal static readonly Rectangle ShortcutLeftCard = new(ContentLeft, 190, 360, FooterTop - 10 - 190),
        ShortcutKeyCard = new(ContentLeft + 372, 190, ContentRight - ContentLeft - 372, FooterTop - 10 - 190);
    private const int KeyTileHeight = 44, KeyRowStep = 50, KeyColumns = 6, KeyTileGap = 6, KeyHeadingHeight = 28, KeyGroupGap = 10;
    /// <summary>The scrolling key grid (678 wide) and its scrollbar.</summary>
    internal static readonly Rectangle KeyArea = new(ShortcutKeyCard.X + 14, ShortcutKeyCard.Y + CardHeader, ShortcutKeyCard.Width - 28 - ScrollBarWidth - 8, ShortcutKeyCard.Height - CardHeader - CardBottomPad),
        KeyScrollTrack = new(ShortcutKeyCard.Right - 28, ShortcutKeyCard.Y + CardHeader, ScrollBarWidth, ShortcutKeyCard.Height - CardHeader - CardBottomPad);

    private bool shortcutOff, recording, editCtrl, editShift, editAlt, editWin;
    private string? editKey;
    private int buttonsScroll;
    /// <summary>Set when a sub-page opens: its first draw scrolls the current key or icon into view.</summary>
    private bool openAtCurrent;

    /// <summary>One thing in the key grid: a heading (Key null) or a key tile, positioned from the top of the list.</summary>
    private readonly record struct KeyEntry(string? Key, string Title, int Column, int Top);

    private static readonly string[] KeyGroupTitles = ["Letters", "Digits", "Function keys", "Navigation and editing", "Numpad", "Symbols", "Media and volume"];

    private static int KeyGroupOf(string name) =>
        name.Length == 1 ? (char.IsLetter(name[0]) ? 0 : 1)
        : name.Length >= 2 && name[0] == 'F' && char.IsDigit(name[1]) ? 2
        : name.StartsWith("Num", StringComparison.Ordinal) && name != "NumLock" ? 4
        : name is "Minus" or "Plus" or "Comma" or "Period" or "Semicolon" or "Slash" or "Backslash" or "Backquote" or "BracketLeft" or "BracketRight" or "Quote" ? 5
        : name.StartsWith("Media", StringComparison.Ordinal) || name.StartsWith("Volume", StringComparison.Ordinal) || name.StartsWith("Browser", StringComparison.Ordinal) ? 6
        : 3;

    /// <summary>The key grid laid out once: headings and tiles in the order of <see cref="KeyCombo.KeyNames"/> inside each group; <see cref="KeyContentHeight"/> is its height.</summary>
    private static readonly (List<KeyEntry> Entries, int Height) KeyLayout = BuildKeyLayout();
    private static int KeyContentHeight => KeyLayout.Height;

    private static (List<KeyEntry>, int) BuildKeyLayout()
    {
        var entries = new List<KeyEntry>();
        int top = 0;
        for (int group = 0; group < KeyGroupTitles.Length; group++)
        {
            var names = KeyCombo.KeyNames.Where(n => KeyGroupOf(n) == group).ToList();
            if (names.Count == 0) continue;
            entries.Add(new(null, KeyGroupTitles[group], 0, top));
            top += KeyHeadingHeight + 4;
            for (int i = 0; i < names.Count; i++) entries.Add(new(names[i], "", i % KeyColumns, top + i / KeyColumns * KeyRowStep));
            top += (names.Count + KeyColumns - 1) / KeyColumns * KeyRowStep + KeyGroupGap;
        }
        return (entries, top - KeyGroupGap);
    }

    private static string KeyLabel(string name) => name switch
    {
        "MediaPlayPause" => "Play/Pause", "MediaNextTrack" => "Next", "MediaPrevTrack" => "Previous", "MediaStop" => "Stop",
        "VolumeUp" => "Vol +", "VolumeDown" => "Vol -", "VolumeMute" => "Mute", "BrowserBack" => "Web Back", "BrowserForward" => "Web Fwd",
        "Escape" => "Esc", "PageUp" => "Page Up", "PageDown" => "Page Down", "CapsLock" => "Caps Lock", "NumLock" => "Num Lock", "ScrollLock" => "Scroll Lock",
        "PrintScreen" => "PrtScn", "BracketLeft" => "[", "BracketRight" => "]", "Backquote" => "`", "Backslash" => "\\", "Semicolon" => ";",
        "Quote" => "'", "Comma" => ",", "Period" => ".", "Slash" => "/", "Minus" => "-", "Plus" => "+",
        "NumMultiply" => "Num *", "NumAdd" => "Num +", "NumSubtract" => "Num -", "NumDecimal" => "Num .", "NumDivide" => "Num /",
        _ when name.Length == 4 && name.StartsWith("Num", StringComparison.Ordinal) && char.IsDigit(name[3]) => "Num " + name[3],
        _ => name
    };

    /// <summary>A shortcut as the user reads it: the modifiers and the nice name of the key. Text that does not parse stays as it is. What is stored keeps <see cref="KeyCombo.Format"/>.</summary>
    internal static string ShownCombo(string combo)
    {
        if (!KeyCombo.TryParse(combo, out var parsed)) return combo;
        string text = parsed.Format();
        int at = text.LastIndexOf('+') + 1;
        string key = text[at..];
        // Behind a modifier the words stay: never "Ctrl++".
        return text[..at] + (at > 0 && key is "Plus" or "Minus" ? key : KeyLabel(key));
    }

    // ---- Open, save, cancel ----

    /// <summary>Opens the Shortcut page for the "on" shortcut of a button (or the "off" shortcut of a toggle) with a copy of the stored one.</summary>
    private void OpenShortcutPage(WatchButton button, bool off)
    {
        EndFieldTyping();
        buttonsScroll = scroll.Pixels;
        ShowPage(PanelPage.Shortcut);
        shortcutOff = off;
        recording = false;
        openAtCurrent = true;
        (editCtrl, editShift, editAlt, editWin, editKey) = (false, false, false, false, null);
        if (KeyCombo.TryParse(off ? button.OffCombo : button.Combo, out var combo))
        {
            (editCtrl, editShift, editAlt, editWin) = (combo.Ctrl, combo.Shift, combo.Alt, combo.Win);
            string text = combo.Format();
            editKey = text[(text.LastIndexOf('+') + 1)..];
        }
    }

    private void CloseShortcutPage()
    {
        ShowPage(PanelPage.Buttons);
        scroll.To(buttonsScroll, buttonsScroll, false);
    }

    /// <summary>The edited shortcut as text ("" = none: no key picked).</summary>
    private string EditedCombo() =>
        editKey is not null && KeyCombo.TryParse(editKey, out var key) ? (key with { Ctrl = editCtrl, Shift = editShift, Alt = editAlt, Win = editWin }).Format() : "";

    internal const string NoKeyPicked = "No key picked. This button does nothing until you pick one.";

    private void SaveShortcut()
    {
        string text = EditedCombo();
        bool noKey = text.Length == 0 && !shortcutOff; // an empty Off shortcut is fine: it means "Same as on"
        if (Selected is { } button) Apply(() => { if (shortcutOff) button.OffCombo = text; else button.Combo = text; });
        CloseShortcutPage();
        if (noKey) ShowMessage(NoKeyPicked, error: true);
    }

    private string ReadoutText()
    {
        if (recording) return "Press a key...";
        string text = EditedCombo();
        if (text.Length > 0) return ShownCombo(text);
        string mods = (editCtrl ? "Ctrl+" : "") + (editShift ? "Shift+" : "") + (editAlt ? "Alt+" : "") + (editWin ? "Win+" : "");
        return mods.Length > 0 ? mods + "..." : "None";
    }

    // ---- Page ----

    private void DrawPageShortcut(Graphics g)
    {
        pageKeyDown = ShortcutKeyDown;
        pageKeyPress = _ => recording; // while recording every typed character belongs to the recorder
        var button = Selected;
        string what = button is null ? "" : button.Kind == ButtonKind.Toggle ? (shortcutOff ? "Off shortcut" : "On shortcut") : "Shortcut";
        Text(g, "Shortcut", new Rectangle(ContentLeft + 4, ContentTop, 200, 46), 26, InterfaceStyle.Heading, bold: true, middle: true, minSize: 26);
        if (button is not null)
            Text(g, $"{what} of \"{button.Label}\"", new Rectangle(ContentLeft + 210, ContentTop, AccentCancel.X - ContentLeft - 218, 46), 18, InterfaceStyle.Muted, right: true, middle: true, minSize: 14);

        Card(g, ShortcutLeftCard, "Shortcut", GlassIcon.Keyboard);
        var card = ShortcutLeftCard;
        var readout = new Rectangle(card.X + 14, card.Y + CardHeader, card.Width - 28, 76);
        InputChip(g, readout, recording);
        string shown = ReadoutText();
        bool none = !recording && shown == "None";
        Text(g, shown, Rectangle.Inflate(readout, -8, 0), 32, recording ? InterfaceStyle.Muted : none ? InterfaceStyle.Faint : InterfaceStyle.AccentSoft, centered: true, bold: !none, middle: true, minSize: 16);
        int top = readout.Bottom + 10;
        (string Name, bool On, Action Toggle)[] modifiers =
        [
            ("Ctrl", editCtrl, () => editCtrl = !editCtrl), ("Shift", editShift, () => editShift = !editShift),
            ("Alt", editAlt, () => editAlt = !editAlt), ("Win", editWin, () => editWin = !editWin)
        ];
        for (int i = 0; i < modifiers.Length; i++)
        {
            var (name, on, toggle) = modifiers[i];
            SwitchRow(g, new Rectangle(card.X + 14, top + i * RowStep, card.Width - 28, RowHeight), name, on, () => { toggle(); dirty = true; });
        }
        int buttonsTop = card.Bottom - CardBottomPad - RowHeight, half = (card.Width - 28 - HalfTileGap) / 2;
        ButtonTile(g, new Rectangle(card.X + 14, buttonsTop, half, RowHeight), "Record", RecordClicked, GlassIcon.Keyboard, selected: recording);
        ButtonTile(g, new Rectangle(card.X + 14 + half + HalfTileGap, buttonsTop, half, RowHeight), "Clear", () =>
        {
            (editCtrl, editShift, editAlt, editWin, editKey, recording) = (false, false, false, false, null, false);
            dirty = true;
        }, GlassIcon.Reset);

        Card(g, ShortcutKeyCard, "Key", GlassIcon.Grid);
        DrawKeyPicker(g);
        currentCard = Rectangle.Empty;
        ButtonTile(g, AccentCancel, "Cancel", CloseShortcutPage);
        ButtonTile(g, AccentSave, "Save", SaveShortcut);
    }

    private void DrawKeyPicker(Graphics g)
    {
        if (openAtCurrent && KeyLayout.Entries.FirstOrDefault(e => editKey is not null && e.Key == editKey) is { Key: not null } current)
            OpenScrolledTo(current.Top, KeyTileHeight, KeyArea.Height, KeyContentHeight);
        openAtCurrent = false;
        ScrollBar(g, KeyScrollTrack, KeyArea.Height, KeyContentHeight);
        int tileWidth = (KeyArea.Width - (KeyColumns - 1) * KeyTileGap) / KeyColumns;
        var state = g.Save();
        g.SetClip(KeyArea);
        foreach (var entry in KeyLayout.Entries)
        {
            int y = KeyArea.Y + entry.Top - scroll.Pixels;
            if (entry.Key is null)
            {
                if (y + KeyHeadingHeight > KeyArea.Y && y < KeyArea.Bottom)
                    Text(g, entry.Title, new Rectangle(KeyArea.X + 4, y, KeyArea.Width - 8, KeyHeadingHeight), 18, InterfaceStyle.Secondary, bold: true, middle: true, minSize: 18);
                continue;
            }
            var tile = new Rectangle(KeyArea.X + entry.Column * (tileWidth + KeyTileGap), y, tileWidth, KeyTileHeight);
            var visible = Rectangle.Intersect(tile, KeyArea);
            if (visible.IsEmpty) continue;
            bool picked = entry.Key == editKey;
            FillSurface(g, tile, 12, picked ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);
            if (picked) RingRounded(g, tile, 12, InterfaceStyle.Accent);
            Text(g, KeyLabel(entry.Key), Rectangle.Inflate(tile, -6, 0), ControlTextSize, picked ? InterfaceStyle.Heading : InterfaceStyle.Text, centered: true, bold: true, middle: true, minSize: 12);
            string key = entry.Key;
            ScrollItemTarget($"key:{key}", visible, KeyScrollTrack, () => { editKey = key; recording = false; dirty = true; });
        }
        g.Restore(state);
    }

    // ---- Record ----

    private void RecordClicked()
    {
        if (pressInVr)
        {
            ShowMessage("Record works with the real keyboard in the desktop window");
            return;
        }
        recording = !recording;
        ShowMessage(null);
        dirty = true;
    }

    /// <summary>The desktop window lost the keyboard focus: recording stops (the recorder only ever sees keys while the window has focus; no global hook)
    /// and the caret of a typed field hides (typing itself goes on).</summary>
    internal void KeyboardFocusLost()
    {
        keyboardFocus = false;
        if (ActiveEdit is not null) dirty = true;
        if (!recording) return;
        recording = false;
        dirty = true;
    }

    /// <summary>Recording: the next real key press with its modifiers fills the editor; Escape stops recording. Otherwise Escape leaves the page like Cancel.</summary>
    private bool ShortcutKeyDown(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (!recording)
        {
            if (key != Keys.Escape) return false;
            CloseShortcutPage();
            return true;
        }
        if (key == Keys.Escape)
        {
            recording = false;
            dirty = true;
            return true;
        }
        if (KeyCombo.FromKeys(keyData) is { } combo)
        {
            (editCtrl, editShift, editAlt) = (combo.Ctrl, combo.Shift, combo.Alt);
            string text = combo.Format();
            editKey = text[(text.LastIndexOf('+') + 1)..];
            recording = false;
            dirty = true;
        }
        return true; // a modifier on its own is swallowed while recording
    }
}
