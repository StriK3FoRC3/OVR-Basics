// ConfigPanel page "Buttons" (the Hotkeys tab): a scrolling grid of tiles, 3 per row, drawn like the buttons of the layout editor (left) and the settings of the selected one (right): name, kind (shortcut, program, toggle), what it does, icon, Test and Delete.
// Text fields type live: the desktop keys go through pageKeyDown / pageKeyPress, the VR pointer asks for the SteamVR keyboard (TextInputRequested / SubmitText). The Shortcut sub-page is in ConfigPanel.PageShortcut.cs, the Button icon sub-page in ConfigPanel.PageIcon.cs.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    internal static readonly Rectangle ButtonsListCard = new(ContentLeft, ContentTop, ButtonsListCardWidth, FooterTop - 10 - ContentTop),
        ButtonsDetailCard = new(ContentLeft + ButtonsListCardWidth + 12, ContentTop, ContentRight - ContentLeft - ButtonsListCardWidth - 12, FooterTop - 10 - ContentTop);
    private const int ButtonsListCardWidth = 430, ButtonsListWidth = ButtonsListCardWidth - 50;
    private const int NewButtonHeight = 50;
    /// <summary>The tile grid: 3 per row, 8 px apart, each with the proportion of a palette card of the layout editor (128 x 75).</summary>
    private const int ButtonGridColumns = 3, ButtonGridGap = 8, ButtonTileWidth = (ButtonsListWidth - (ButtonGridColumns - 1) * ButtonGridGap) / ButtonGridColumns,
        ButtonTileHeight = (ButtonTileWidth * PaletteCardHeight + PaletteCardWidth / 2) / PaletteCardWidth, ButtonTileStep = ButtonTileHeight + ButtonGridGap, ButtonTileMinText = 9;
    private const int MaxLabelInMessage = 16;
    private const string ToggleHint = "Stays lit after a press. Lit now sends nothing.";
    /// <summary>The scrolling list (380 wide), its scrollbar right of it and the "New button" tile under it.</summary>
    internal static readonly Rectangle ButtonsList = new(ButtonsListCard.X + 14, ButtonsListCard.Y + CardHeader, ButtonsListWidth, ButtonsListCard.Height - CardHeader - CardBottomPad - NewButtonHeight - 8),
        ButtonsScrollTrack = new(ButtonsListCard.X + 14 + ButtonsListWidth + 8, ButtonsListCard.Y + CardHeader, ScrollBarWidth, ButtonsListCard.Height - CardHeader - CardBottomPad - NewButtonHeight - 8),
        ButtonsNewTile = new(ButtonsListCard.X + 14, ButtonsListCard.Bottom - CardBottomPad - NewButtonHeight, ButtonsListCard.Width - 28, NewButtonHeight);

    private enum TypingField { None, Name, Path, Args }

    private string? selectedId;
    private TypingField typingField;
    private bool fieldKeyboard, scrollToSelected;
    /// <summary>Ctrl+A marked the whole text of the field being typed in: the next character or paste replaces it.</summary>
    private bool allMarked;
    private string nameBuffer = "";

    /// <summary>The button the Buttons tab edits (the first one when none was picked or the picked one is gone); null when there are no buttons.</summary>
    private WatchButton? Selected
    {
        get
        {
            var button = S.Buttons.FirstOrDefault(b => b.Id == selectedId) ?? S.Buttons.FirstOrDefault();
            selectedId = button?.Id;
            return button;
        }
    }

    /// <summary>Picks a button in the list (and scrolls to it on the next draw).</summary>
    internal void SelectButton(string id)
    {
        if (S.Buttons.All(b => b.Id != id) || id == selectedId) return;
        EndFieldTyping();
        selectedId = id;
        scrollToSelected = true;
        dirty = true;
    }

    /// <summary>The tile of the button at <paramref name="index"/> in the list (counts across, then down) when the list is scrolled by <paramref name="scrolled"/> pixels.</summary>
    internal static Rectangle ButtonTileRect(int index, int scrolled) => new(ButtonsList.X + index % ButtonGridColumns * (ButtonTileWidth + ButtonGridGap),
        ButtonsList.Y + index / ButtonGridColumns * ButtonTileStep - scrolled, ButtonTileWidth, ButtonTileHeight);

    private static int ButtonGridHeight(int count) => count == 0 ? 0 : (count + ButtonGridColumns - 1) / ButtonGridColumns * ButtonTileStep - ButtonGridGap;

    /// <summary>The combo as the user sees it: the nice key names, or <paramref name="empty"/> when there is none.</summary>
    private static string ComboText(string combo, string empty) => string.IsNullOrWhiteSpace(combo) ? empty : ShownCombo(combo);

    private void DrawPageButtons(Graphics g)
    {
        pageKeyDown = ButtonsKeyDown;
        pageKeyPress = ButtonsKeyPress;
        pageText = ButtonsText;
        var selected = Selected;

        Card(g, ButtonsListCard, "Buttons", GlassIcon.Keyboard);
        DrawButtonList(g, selected);
        ButtonTile(g, ButtonsNewTile, "New button", NewButtonClicked, GlassIcon.Plus, available: S.Buttons.Count < AppSettings.MaxButtons);

        Card(g, ButtonsDetailCard, "Button", GlassIcon.Pencil);
        if (selected is null)
        {
            Text(g, "No buttons yet. Use New button to add one.", new Rectangle(ButtonsDetailCard.X + 30, RowTop(ButtonsDetailCard.Y, 0), ButtonsDetailCard.Width - 60, RowHeight), ControlTextSize, InterfaceStyle.Muted, middle: true, minSize: ControlTextSize);
            return;
        }
        DrawButtonDetail(g, selected);
    }

    private void DrawButtonList(Graphics g, WatchButton? selected)
    {
        var buttons = S.Buttons;
        ScrollBar(g, ButtonsScrollTrack, ButtonsList.Height, ButtonGridHeight(buttons.Count));
        if (scrollToSelected && selected is not null)
        {
            int top = buttons.IndexOf(selected) / ButtonGridColumns * ButtonTileStep;
            ScrollIntoView(top - 3, top + ButtonTileHeight + 3, ButtonsList.Height);
        }
        scrollToSelected = false;
        float scale = ButtonTileWidth / (float)WatchLayout.CellWidth;
        var state = g.Save();
        g.SetClip(ButtonsList);
        for (int i = 0; i < buttons.Count; i++)
        {
            var tile = ButtonTileRect(i, scroll.Pixels);
            var visible = Rectangle.Intersect(tile, ButtonsList);
            if (visible.IsEmpty) continue;
            var button = buttons[i];
            WatchRender.DrawMiniButton(g, tile, 1, button.Label, false, scale, ButtonTileMinText, button.Icon, button.ShowName);
            if (button == selected) WatchRender.DrawMiniFrame(g, tile, 1, true);
            string id = button.Id;
            ScrollItemTarget($"item:{id}", visible, ButtonsScrollTrack, () => SelectButton(id), radius: (int)(WatchLayout.FaceInset * 3 * scale), inset: (int)(WatchLayout.FaceInset * scale));
        }
        g.Restore(state);
    }

    private void DrawButtonDetail(Graphics g, WatchButton b)
    {
        var card = ButtonsDetailCard;
        bool onWatch = WatchGridEdit.IsOnGrid(S, b.Id);
        Text(g, onWatch ? "On the watch" : "Not on the watch. Add it on the Layout tab.", new Rectangle(card.X + 140, card.Y + 14, card.Width - 140 - 18, 40), 18,
            onWatch ? InterfaceStyle.OkText : InterfaceStyle.Muted, right: true, middle: true, minSize: 15);

        TextField(g, Row(card, 0), "Name", TypingField.Name, typingField == TypingField.Name ? nameBuffer : b.Label, "Button name");
        SegmentRow(g, Row(card, 1), "Kind", ["Shortcut", "Program", "Toggle"], (int)b.Kind, i =>
        {
            EndFieldTyping();
            Apply(() => b.Kind = (ButtonKind)i);
        }, chipWidth: 420);
        switch (b.Kind)
        {
            case ButtonKind.KeyCombo:
                ChoiceRow(g, Row(card, 2), "Shortcut", ComboText(b.Combo, "None: tap to pick"), () => OpenShortcutPage(b, false), link: true, chipWidth: 320);
                IconRow(g, Row(card, 3), b, 320);
                break;
            case ButtonKind.Toggle:
                ChoiceRow(g, Row(card, 2), "On shortcut", ComboText(b.Combo, "None: tap to pick"), () => OpenShortcutPage(b, false), link: true, chipWidth: 320);
                ChoiceRow(g, Row(card, 3), "Off shortcut", ComboText(b.OffCombo, "Same as on"), () => OpenShortcutPage(b, true), link: true, chipWidth: 320);
                // No room for one more row above the hint: Icon and Lit now share a row.
                var iconTile = Half(card, 4, false);
                IconRow(g, iconTile, b, iconTile.Width - PillInset - 84);
                SwitchRow(g, Half(card, 4, true), "Lit now", b.ToggleOn, () => Apply(() => b.ToggleOn = !b.ToggleOn));
                var hint = Row(card, 5);
                Text(g, ToggleHint, new Rectangle(hint.X + 4, hint.Y, hint.Width - 8, card.Bottom - CardBottomPad - RowHeight - 6 - hint.Y), 18, InterfaceStyle.Muted, middle: true, minSize: 18);
                break;
            default:
                var pathRow = Row(card, 2);
                var pathTile = pathRow with { Width = pathRow.Width - 150 };
                TextField(g, pathTile, "Program or link", TypingField.Path, b.ProgramPath, "File, program or web link");
                ButtonTile(g, new Rectangle(pathRow.Right - 140, pathRow.Y, 140, pathRow.Height), "Browse", BrowseClicked, GlassIcon.Window);
                var argsRow = Row(card, 3);
                TextField(g, argsRow, "Arguments", TypingField.Args, b.ProgramArgs, "Optional");
                IconRow(g, Row(card, 4), b, 320);
                break;
        }

        int bottom = card.Bottom - CardBottomPad - RowHeight, half = (card.Width - 28 - HalfTileGap) / 2;
        string id = b.Id;
        ButtonTile(g, new Rectangle(card.X + 14, bottom, half, RowHeight), "Test", () => TestRequested?.Invoke(id), GlassIcon.Play);
        ButtonTile(g, new Rectangle(card.X + 14 + half + HalfTileGap, bottom, half, RowHeight), armed == "delete:" + id ? "Click again to delete" : "Delete", () => DeleteClicked(id), GlassIcon.Trash, destructive: true);
    }

    /// <summary>The "Icon" row: a small preview of the icon, its name and a chevron; a tap opens the Button icon page.</summary>
    private void IconRow(Graphics g, Rectangle tile, WatchButton b, int chipWidth)
    {
        string key = b.Icon;
        bool own = ButtonIconStore.IsFileKey(key), builtIn = ButtonIcons.TryGet(key, out var glyph);
        string text = IconNameOf(key) ?? "None: tap to pick";
        var chip = WideChipOf(tile, chipWidth);
        using (Bob(g, tile))
        {
            RowTile(g, tile);
            FillSurface(g, chip, 25, InterfaceStyle.Knob, .12f);
            BottomEdge(g, chip, 25, .18f);
            RowLabel(g, "Icon", new Rectangle(tile.X + 16, tile.Y, chip.X - tile.X - 20, tile.Height), InterfaceStyle.Text);
            var preview = new RectangleF(chip.X + 14, chip.Y + (chip.Height - 26) / 2f, 26, 26);
            if (own) ButtonIconImages.Draw(g, key, preview);
            else if (builtIn) GlassIcons.Draw(g, glyph, preview, InterfaceStyle.AccentSoft);
            else DashedOutline(g, preview, 7);
            int textLeft = chip.X + 14 + 26 + 8;
            Text(g, text, new Rectangle(textLeft, chip.Y, chip.Right - 30 - textLeft, chip.Height), ControlTextSize, own || builtIn ? InterfaceStyle.Text : InterfaceStyle.Secondary, bold: true, middle: true, wrap: true, minSize: 15);
            GlassIcons.Draw(g, GlassIcon.ChevronRight, new RectangleF(chip.Right - 9 - 16, chip.Y + (chip.Height - 16) / 2f, 16, 16), InterfaceStyle.Muted);
        }
        Target("link:Icon", tile, radius: 14, click: () => OpenIconPage(b));
    }

    // ---- New and delete ----

    private void NewButtonClicked()
    {
        EndFieldTyping();
        WatchButton? added = null;
        int cell = -1;
        Apply(() => added = WatchGridEdit.NewButton(S, out cell));
        if (added is null)
        {
            ShowMessage($"{AppSettings.MaxButtons} buttons is the most there can be.", error: true);
            return;
        }
        selectedId = added.Id;
        scrollToSelected = true;
        ShowMessage(cell >= 0 ? $"Added \"{added.Label}\" to the watch. Now pick its shortcut." : $"Added \"{added.Label}\". Now pick its shortcut. The watch is full.");
    }

    private void DeleteClicked(string id)
    {
        int index = S.Buttons.FindIndex(b => b.Id == id);
        if (index < 0) return;
        string label = S.Buttons[index].Label;
        string name = label.Trim().Length == 0 ? "this button" : $"\"{ShortName(label)}\"";
        if (!Confirm("delete:" + id, $"Click again to delete {name} for good.")) return;
        EndFieldTyping();
        Apply(() => WatchGridEdit.DeleteButton(S, id));
        selectedId = S.Buttons.Count == 0 ? null : S.Buttons[Math.Min(index, S.Buttons.Count - 1)].Id;
        scrollToSelected = true;
        ShowMessage($"Deleted \"{label}\".");
    }

    /// <summary>A long name cut for a one-line message ("..." behind it); a surrogate pair is never split.</summary>
    private static string ShortName(string label)
    {
        if (label.Length <= MaxLabelInMessage) return label;
        int end = char.IsHighSurrogate(label[MaxLabelInMessage - 1]) ? MaxLabelInMessage - 1 : MaxLabelInMessage;
        return label[..end].TrimEnd() + "...";
    }

    /// <summary>The host changed a setting behind the panel's back (a toggle flipped by Test): save it and redraw.</summary>
    internal void NotifySettingsChanged() => Apply(() => { });

    // ---- Program ----

    private void BrowseClicked()
    {
        if (Selected is not { } button) return;
        if (pressInVr) ShowMessage("Browse works in the desktop window");
        else BrowseRequested?.Invoke(button.Id);
    }

    /// <summary>The file dialog of the desktop window chose a program or file for a Program button. A path with control characters or over the limit is refused.</summary>
    internal void SetProgramPath(string buttonId, string path)
    {
        if (S.Buttons.FirstOrDefault(b => b.Id == buttonId) is not { } button) return;
        path = path.Trim();
        if (path.Length == 0 || path.Length > WatchButton.MaxPath || path.Any(char.IsControl))
        {
            ShowMessage("That path cannot be used.", error: true);
            return;
        }
        Apply(() => button.ProgramPath = path);
        ValidateProgram(button);
    }

    /// <summary>Checks the program and its arguments without starting anything; the error shows in the message line (the value is stored anyway: the user may be mid-typing).</summary>
    private void ValidateProgram(WatchButton button)
    {
        if (button.ProgramPath.Trim().Length > 0 && !Win32ProgramLauncher.Validate(button.ProgramPath, button.ProgramArgs, out string? error)) ShowMessage(error ?? "That cannot be started.", error: true);
        else ShowMessage(null);
    }

    // ---- Typing ----

    private int FieldMax(TypingField field) => field == TypingField.Name ? WatchButton.MaxLabel : field == TypingField.Path ? WatchButton.MaxPath : WatchButton.MaxArgs;

    private string FieldValue(WatchButton b) => typingField switch { TypingField.Name => nameBuffer, TypingField.Path => b.ProgramPath, TypingField.Args => b.ProgramArgs, _ => "" };

    /// <summary>One text field of the detail card. While typing: caret, the end of a long text, and the highlight after Ctrl+A. Otherwise a long file path keeps its end (the file name).</summary>
    private void TextField(Graphics g, Rectangle tile, string label, TypingField field, string value, string placeholder)
    {
        bool typing = typingField == field;
        string shown = typing ? TypedText(g, tile, label, value)
            : field == TypingField.Path && !IsWebLink(value) ? FrontCut(g, value, FieldRoom(g, tile, label) - 6) // 6: the padding the drawing adds around a text
            : value;
        FieldTile(g, tile, label, shown, placeholder, typing, () => BeginFieldTyping(field));
        if (typing && allMarked) DrawMarked(g, tile, label, shown);
    }

    internal static bool IsWebLink(string path) =>
        path.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.TrimStart().StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where the chip of a field starts (after its label), as FieldTile lays it out.</summary>
    private static int FieldChipLeft(Graphics g, Rectangle tile, string label) => tile.X + 16 + (int)MathF.Ceiling(TextWidth(g, label, ControlTextSize, true)) + 12 + 4;

    private static float FieldRoom(Graphics g, Rectangle tile, string label) => tile.Right - PillInset - FieldChipLeft(g, tile, label) - 12 - 4;

    /// <summary>The text as it is when it fits <paramref name="room"/> at 18 px, else "..." and as much of its end as fits.</summary>
    internal static string FrontCut(Graphics g, string text, float room)
    {
        if (TextWidth(g, text, 18) <= room) return text;
        int cut = 0;
        while (cut < text.Length - 1 && TextWidth(g, "..." + text[cut..], 18) > room) cut++;
        return "..." + text[cut..];
    }

    /// <summary>The typed text of a field with a caret; when it is too long for its box the end shows (with "..." in front).</summary>
    private string TypedText(Graphics g, Rectangle tile, string label, string value) =>
        FrontCut(g, fieldKeyboard ? value : value + "|", FieldRoom(g, tile, label));

    /// <summary>Draws the marked text of a field again, on the accent tile, over what FieldTile drew.</summary>
    private void DrawMarked(Graphics g, Rectangle tile, string label, string shown)
    {
        int left = FieldChipLeft(g, tile, label), width = tile.Right - PillInset - left;
        var box = new Rectangle(left + 6, tile.Y + (tile.Height - InputChipHeight) / 2, width - 12, InputChipHeight);
        using (Bob(g, tile))
        {
            int size = Text(g, shown, box, ControlTextSize, InterfaceStyle.Heading, middle: true, minSize: 18, measureOnly: true);
            var mark = new RectangleF(box.X - 2, box.Y + 5, Math.Min(box.Width + 4, TextWidth(g, shown, size) + 10), box.Height - 10);
            InterfaceStyle.FillRounded(g, mark, 6, InterfaceStyle.AccentTile);
            Text(g, shown, box, size, InterfaceStyle.Heading, middle: true, minSize: size);
        }
    }

    /// <summary>Starts typing in a field: on the desktop the keys type into it; with the VR pointer the SteamVR keyboard opens.</summary>
    private void BeginFieldTyping(TypingField field)
    {
        if (Selected is not { } button) return;
        if (typingField == field && !fieldKeyboard) return;
        EndFieldTyping();
        typingField = field;
        fieldKeyboard = false;
        allMarked = false;
        nameBuffer = button.Label;
        ShowMessage(null);
        dirty = true;
        if (!pressInVr) return;
        var request = field switch
        {
            TypingField.Name => new TextRequest("Button name", button.Label, WatchButton.MaxLabel, "Button name"),
            TypingField.Path => new TextRequest("Program or link", button.ProgramPath, WatchButton.MaxPath, "Program or link"),
            _ => new TextRequest("Arguments", button.ProgramArgs, WatchButton.MaxArgs, "Arguments")
        };
        if (RequestText(request)) fieldKeyboard = true;
        else
        {
            EndFieldTyping();
            ShowMessage(HexKeyboardFailed, error: true);
        }
    }

    /// <summary>Ends typing. A name is trimmed and kept; an empty name is refused and the old one stays.</summary>
    private void EndFieldTyping()
    {
        if (typingField == TypingField.None) return;
        var field = typingField;
        typingField = TypingField.None;
        fieldKeyboard = false;
        allMarked = false;
        dirty = true;
        if (field != TypingField.Name || Selected is not { } button) return;
        string name = nameBuffer.Trim();
        if (name.Length == 0) ShowMessage("A button needs a name. The old name stays.", error: true);
        else if (button.Label != name) Apply(() => button.Label = name);
    }

    /// <summary>
    /// True while the program path or the arguments of this button are being typed on the desktop (the stored value is live and may be half-finished, e.g. "https://exa"):
    /// the watch must not run the button until typing ends. The SteamVR keyboard stores nothing until it is done, so it does not count.
    /// </summary>
    internal bool IsEditingProgram(string buttonId) =>
        typingField is TypingField.Path or TypingField.Args && !fieldKeyboard && selectedId == buttonId;

    /// <summary>Called for every press: a press that is not on a text field ends typing.</summary>
    private void PressElsewhere(HitTarget? target)
    {
        if (typingField != TypingField.None && target?.Name.StartsWith("field:") != true) EndFieldTyping();
    }

    /// <summary>
    /// The whole text of the field being typed in (control characters dropped); a name is stored while it is not empty, a program and arguments always.
    /// A text over the field's limit is refused whole (the old value stays), never cut: a cut paste could turn into a different, valid path (see AppSettings.EmptyIfTooLong).
    /// </summary>
    private void SetFieldValue(string value)
    {
        if (Selected is not { } button || typingField == TypingField.None) return;
        value = new string([.. value.Where(c => !char.IsControl(c))]);
        if (value.Length > FieldMax(typingField))
        {
            ShowMessage($"That is too long (at most {FieldMax(typingField)} characters).", error: true);
            return;
        }
        dirty = true;
        allMarked = false; // any edit ends the mark
        switch (typingField)
        {
            case TypingField.Name:
                nameBuffer = value;
                if (value.Trim().Length > 0 && button.Label != value.Trim()) Apply(() => button.Label = value.Trim());
                break;
            case TypingField.Path:
                Apply(() => button.ProgramPath = value);
                ValidateProgram(button);
                break;
            default:
                Apply(() => button.ProgramArgs = value);
                ValidateProgram(button);
                break;
        }
    }

    private bool ButtonsKeyDown(Keys keyData)
    {
        if (typingField == TypingField.None || fieldKeyboard || Selected is not { } button) return false;
        var key = keyData & Keys.KeyCode;
        switch (key)
        {
            case Keys.Return or Keys.Escape:
                EndFieldTyping();
                return true;
            case Keys.A when (keyData & Keys.Modifiers) == Keys.Control: // not with Alt: AltGr+A is a letter on some keyboards
                allMarked = FieldValue(button).Length > 0;
                dirty = true;
                return true;
            case Keys.Back when allMarked || (keyData & Keys.Control) != 0:
            case Keys.Delete when allMarked:
                SetFieldValue("");
                return true;
            case Keys.Back:
                string value = FieldValue(button);
                if (value.Length > 0) SetFieldValue(value[..^1]);
                return true;
            case Keys.V when (keyData & Keys.Control) != 0:
                // A paste of only control characters is nothing: it must not clear a marked text.
                if (ClipboardText() is { Length: > 0 } pasted && !pasted.All(char.IsControl)) SetFieldValue((allMarked ? "" : FieldValue(button)) + pasted);
                return true;
            default: return false;
        }
    }

    private bool ButtonsKeyPress(char key)
    {
        if (typingField == TypingField.None || fieldKeyboard || Selected is not { } button || char.IsControl(key)) return false;
        SetFieldValue((allMarked ? "" : FieldValue(button)) + key);
        return true;
    }

    /// <summary>The SteamVR keyboard closed: the text typed (null = closed without text) replaces the field.</summary>
    private void ButtonsText(string? text)
    {
        if (typingField == TypingField.None) return;
        if (text is not null) SetFieldValue(text);
        EndFieldTyping();
    }
}
