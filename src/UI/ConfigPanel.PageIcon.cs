// ConfigPanel page "Button icon" (sub-page of Buttons): a scrolling grid of icon tiles (None, the built-in set, own images, Add image, Program icon) and a big preview of the button with the "Show name" switch.
// A tap on a tile sets the icon of the button at once (the watch updates live); Done (or Escape) goes back to the Hotkeys tab with the same button selected.
// The files themselves are read and checked by ButtonIconStore on a worker: the panel only hands it the path and applies the result on its own thread.
using System.Collections.Concurrent;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private const int IconCardTop = 190, IconLeftWidth = 720, IconColumns = 9, IconTileGap = 8, IconMaxOwn = 60, IconPreviewWidth = 260;
    private const int IconAreaWidth = IconLeftWidth - 28 - ScrollBarWidth - 8, IconTileSize = (IconAreaWidth - (IconColumns - 1) * IconTileGap) / IconColumns, IconTileStep = IconTileSize + IconTileGap;
    internal static readonly Rectangle IconLeftCard = new(ContentLeft, IconCardTop, IconLeftWidth, FooterTop - 10 - IconCardTop),
        IconRightCard = new(ContentLeft + IconLeftWidth + 12, IconCardTop, ContentRight - ContentLeft - IconLeftWidth - 12, FooterTop - 10 - IconCardTop);
    /// <summary>The scrolling tile grid and its scrollbar.</summary>
    internal static readonly Rectangle IconArea = new(IconLeftCard.X + 14, IconLeftCard.Y + CardHeader, IconAreaWidth, IconLeftCard.Height - CardHeader - CardBottomPad),
        IconScrollTrack = new(IconLeftCard.Right - 28, IconLeftCard.Y + CardHeader, ScrollBarWidth, IconLeftCard.Height - CardHeader - CardBottomPad);
    internal const string IconNone = ":none", IconAdd = ":add", IconProgram = ":program";
    internal const string IconHint = "Tap an icon to use it. Show name off: only the icon is on the button.";
    internal const string IconVrAddMessage = "Add images in the desktop window. After that they are listed here.";

    /// <summary>One thing in the grid: a heading (<see cref="Heading"/>) or a tile whose Key is an icon key, <see cref="IconNone"/>, <see cref="IconAdd"/> or <see cref="IconProgram"/>.</summary>
    private readonly record struct IconEntry(string Key, int Column, int Top, bool Heading);

    private List<string> ownIcons = [];

    /// <summary>The tile of an entry at its column and top (from the top of the list) when the list is scrolled by <paramref name="scrolled"/> pixels.</summary>
    internal static Rectangle IconTileRect(int column, int top, int scrolled) =>
        new(IconArea.X + column * IconTileStep, IconArea.Y + top - scrolled, IconTileSize, IconTileSize);

    /// <summary>The grid laid out: None and the built-in icons, the heading "Your images", the own images, Add image and (for a Program button with a path) Program icon.</summary>
    private static (List<IconEntry> Entries, int Height) IconLayout(IReadOnlyList<string> own, bool program)
    {
        var entries = new List<IconEntry>();
        int top = AddIconTiles(entries, [IconNone, .. ButtonIcons.All.Select(e => e.Key)], 0);
        entries.Add(new("", 0, top, true));
        top += KeyHeadingHeight + 4;
        var yours = new List<string>(own) { IconAdd };
        if (program) yours.Add(IconProgram);
        top += AddIconTiles(entries, yours, top);
        return (entries, top - IconTileGap);
    }

    private static int AddIconTiles(List<IconEntry> entries, IReadOnlyList<string> keys, int top)
    {
        for (int i = 0; i < keys.Count; i++) entries.Add(new(keys[i], i % IconColumns, top + i / IconColumns * IconTileStep, false));
        return (keys.Count + IconColumns - 1) / IconColumns * IconTileStep;
    }

    private static bool HasProgramIcon(WatchButton b) => b.Kind == ButtonKind.Program && b.ProgramPath.Trim().Length > 0;

    // ---- Open, close ----

    /// <summary>Opens the Button icon page for a button.</summary>
    private void OpenIconPage(WatchButton button)
    {
        EndFieldTyping();
        buttonsScroll = scroll.Pixels;
        selectedId = button.Id;
        ShowPage(PanelPage.Icon);
        openAtCurrent = true;
        RefreshOwnIcons();
    }

    private void CloseIconPage()
    {
        ShowPage(PanelPage.Buttons);
        scroll.To(buttonsScroll, buttonsScroll, false);
    }

    private void RefreshOwnIcons() => ownIcons = [.. ButtonIconStore.List(ButtonIconImages.Folder, IconMaxOwn)];

    // ---- Page ----

    private void DrawPageIcon(Graphics g)
    {
        pageKeyDown = key =>
        {
            if ((key & Keys.KeyCode) != Keys.Escape) return false;
            CloseIconPage();
            return true;
        };
        var button = Selected;
        Text(g, "Button icon", new Rectangle(ContentLeft + 4, ContentTop, 300, 46), 26, InterfaceStyle.Heading, bold: true, middle: true, minSize: 26);
        if (button is not null)
            Text(g, $"Icon of \"{button.Label}\"", new Rectangle(ContentLeft + 310, ContentTop, ContentRight - ContentLeft - 310, 46), 18, InterfaceStyle.Muted, right: true, middle: true, minSize: 14);

        Card(g, IconLeftCard, "Icons", GlassIcon.Grid);
        if (button is not null) DrawIconGrid(g, button);
        Card(g, IconRightCard, "Preview", GlassIcon.Wrist);
        if (button is not null) DrawIconPreview(g, button);
    }

    private void DrawIconGrid(Graphics g, WatchButton button)
    {
        var (entries, height) = IconLayout(ownIcons, HasProgramIcon(button));
        if (openAtCurrent && entries.FirstOrDefault(e => !e.Heading && e.Key == button.Icon) is { Key: not null } current)
            OpenScrolledTo(current.Top, IconTileSize, IconArea.Height, height);
        openAtCurrent = false;
        ScrollBar(g, IconScrollTrack, IconArea.Height, height);
        var state = g.Save();
        g.SetClip(IconArea);
        foreach (var entry in entries)
        {
            if (entry.Heading)
            {
                int y = IconArea.Y + entry.Top - scroll.Pixels;
                if (y + KeyHeadingHeight > IconArea.Y && y < IconArea.Bottom)
                    Text(g, "Your images", new Rectangle(IconArea.X + 4, y, IconArea.Width - 8, KeyHeadingHeight), 18, InterfaceStyle.Secondary, bold: true, middle: true, minSize: 18);
                continue;
            }
            var tile = IconTileRect(entry.Column, entry.Top, scroll.Pixels);
            var visible = Rectangle.Intersect(tile, IconArea);
            if (visible.IsEmpty) continue;
            string key = entry.Key;
            bool picked = key == IconNone ? button.Icon.Length == 0 : key != IconAdd && key != IconProgram && key == button.Icon;
            FillSurface(g, tile, 12, picked ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);
            if (picked) RingRounded(g, tile, 12, InterfaceStyle.Accent);
            DrawIconTile(g, tile, key, picked);
            ScrollItemTarget($"icon:{key}", visible, IconScrollTrack, () => IconTileClicked(key));
        }
        g.Restore(state);
    }

    /// <summary>The picture of a tile: a built-in icon (32 px) or an own image alone; the special tiles have a small icon and a label under it.</summary>
    private static void DrawIconTile(Graphics g, Rectangle tile, string key, bool picked)
    {
        var color = picked ? InterfaceStyle.Heading : InterfaceStyle.AccentSoft;
        (GlassIcon icon, string label)? special = key switch
        {
            IconNone => (GlassIcon.Close, "None"),
            IconAdd => (GlassIcon.Plus, "Add image"),
            IconProgram => (GlassIcon.Window, "Program icon"),
            _ => null
        };
        if (special is { } s)
        {
            GlassIcons.Draw(g, s.icon, new RectangleF(tile.X + (tile.Width - 24) / 2f, tile.Y + 7, 24, 24), color);
            Text(g, s.label, new Rectangle(tile.X + 2, tile.Y + 33, tile.Width - 4, 30), 14, picked ? InterfaceStyle.Heading : InterfaceStyle.Text, centered: true, bold: true, middle: true, wrap: true, minSize: 12);
        }
        else if (ButtonIconStore.IsFileKey(key)) ButtonIconImages.Draw(g, key, new RectangleF(tile.X + 8, tile.Y + 8, tile.Width - 16, tile.Height - 16));
        else if (ButtonIcons.TryGet(key, out var glyph)) GlassIcons.Draw(g, glyph, new RectangleF(tile.X + (tile.Width - 32) / 2f, tile.Y + (tile.Height - 32) / 2f, 32, 32), color);
    }

    private void DrawIconPreview(Graphics g, WatchButton button)
    {
        var card = IconRightCard;
        int height = (int)MathF.Round(IconPreviewWidth * WatchLayout.CellHeight / (float)WatchLayout.CellWidth);
        var box = new Rectangle(card.X + (card.Width - IconPreviewWidth) / 2, card.Y + CardHeader, IconPreviewWidth, height);
        WatchRender.DrawMiniButton(g, box, 1, button.Label, false, IconPreviewWidth / (float)WatchLayout.CellWidth, 12, button.Icon, button.ShowName);
        string name = IconNameOf(button.Icon) ?? "No icon";
        Text(g, name, new Rectangle(card.X + 14, box.Bottom + 6, card.Width - 28, 34), ControlTextSize, InterfaceStyle.AccentSoft, centered: true, bold: true, middle: true, minSize: 16);
        var row = new Rectangle(card.X + 14, box.Bottom + 46, card.Width - 28, RowHeight);
        bool hasIcon = button.Icon.Length > 0; // without an icon the name is always on the button: the dimmed switch says so
        SwitchRow(g, row, "Show name", !hasIcon || button.ShowName, () => Apply(() => button.ShowName = !button.ShowName), enabled: hasIcon, showWhenDisabled: true);
        int doneTop = card.Bottom - CardBottomPad - RowHeight;
        Text(g, IconHint, new Rectangle(card.X + 18, row.Bottom + 6, card.Width - 36, doneTop - 6 - row.Bottom - 6), 18, InterfaceStyle.Muted, wrap: true, middle: true, minSize: 16);
        ButtonTile(g, new Rectangle(card.X + 14, doneTop, card.Width - 28, RowHeight), "Done", CloseIconPage, GlassIcon.Check);
    }

    // ---- Picking ----

    private void IconTileClicked(string key)
    {
        if (Selected is not { } button) return;
        if (importing && key is IconAdd or IconProgram)
        {
            ShowMessage(IconReadingMessage); // the tap is not lost without a word (another page may have cleared the message)
            messageUntil = 0;
            return;
        }
        switch (key)
        {
            case IconAdd:
                if (pressInVr) ShowMessage(IconVrAddMessage);
                else IconBrowseRequested?.Invoke(button.Id);
                break;
            case IconProgram:
                ImportIcon(button.Id, button.ProgramPath, "Program icon added.");
                break;
            default:
                string icon = key == IconNone ? "" : key;
                if (button.Icon != icon) Apply(() => button.Icon = icon);
                ShowMessage(null);
                break;
        }
    }

    /// <summary>The file dialog of the desktop window chose an image or a program for the icon of a button. The path goes to <see cref="ButtonIconStore.Import"/> unchanged: it checks and reads the file.</summary>
    internal void SetIconFromFile(string buttonId, string path) => ImportIcon(buttonId, path, "Image added.");

    /// <summary>The name of an icon for the Icon row and the preview: the built-in name, "Own image" (or "Image missing" when its file is gone) or null for no icon.</summary>
    internal static string? IconNameOf(string key) =>
        ButtonIconStore.IsFileKey(key) ? ButtonIconImages.IsAvailable(key) ? "Own image" : "Image missing" : ButtonIcons.TryGet(key, out _) ? ButtonIcons.NameOf(key) : null;

    // ---- Import on a worker ----

    private const string IconReadingMessage = "Reading the image ...";
    private readonly ConcurrentQueue<Action> finishedImports = new();
    private bool importing;

    /// <summary>Reads the image on a worker (a big image or a share that cannot be reached takes seconds); the result is applied by <see cref="Tick"/> on the panel's thread. Taps while one import runs are ignored.</summary>
    private void ImportIcon(string buttonId, string path, string done)
    {
        if (importing || S.Buttons.All(b => b.Id != buttonId)) return;
        importing = true;
        ShowMessage(IconReadingMessage);
        messageUntil = 0; // stays until the result comes
        string folder = ButtonIconImages.Folder;
        _ = Task.Run(() =>
        {
            ButtonIconStore.ImportResult result;
            try { result = ButtonIconStore.Import(path, folder); }
            catch (Exception) { result = new(false, "", ButtonIconStore.ErrorUnreadable); } // the store does not throw; the worker must never be where that is found out
            finishedImports.Enqueue(() => ApplyImportResult(buttonId, result, done));
        });
    }

    /// <summary>Applies the finished imports (panel thread, start of <see cref="Tick"/>).</summary>
    private void DrainImports()
    {
        while (finishedImports.TryDequeue(out var apply))
        {
            importing = false;
            try { apply(); }
            catch (Exception) { ShowMessage(ButtonIconStore.ErrorUnreadable, error: true); }
        }
    }

    /// <summary>A finished import: sets the icon of the button with this Id (also when another page is open), or shows the error. Dropped quietly when the button is gone.</summary>
    internal void ApplyImportResult(string buttonId, ButtonIconStore.ImportResult result, string done)
    {
        if (S.Buttons.FirstOrDefault(b => b.Id == buttonId) is not { } button)
        {
            if (message == IconReadingMessage) ShowMessage(null);
            return;
        }
        if (!result.Ok)
        {
            ShowMessage(result.Error, error: true);
            return;
        }
        ButtonIconImages.Invalidate();
        Apply(() => button.Icon = result.Key);
        if (Page == PanelPage.Icon) RefreshOwnIcons();
        ShowMessage(done);
    }

    /// <summary>Test hook: ticks until the running import is applied; false when it did not finish in time.</summary>
    internal bool WaitForImportForTest(int timeoutMs)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (importing && watch.ElapsedMilliseconds < timeoutMs) { Thread.Sleep(5); Tick(0); }
        return !importing;
    }

    internal bool ImportingForTest => importing;
}
