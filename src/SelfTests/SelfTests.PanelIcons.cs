// Self tests: the tile grid of the Hotkeys tab (3 per row, hit targets = drawn tiles, tap selects, drag scrolls, scrolled into view) and the Button icon page
// (the Icon row of every kind, picking, None, Show name, Done, Add image, Program icon, own image files in a temp folder: never the real icons folder).
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestPanelButtonTiles()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Buttons);
        var s = panel.SettingsForTest;
        const int width = (380 - 2 * 8) / 3;
        for (int i = 0; i < s.Buttons.Count; i++)
        {
            var target = Find(panel, "item:" + s.Buttons[i].Id);
            var tile = ConfigPanel.ButtonTileRect(i, 0);
            CheckEqual(target?.Bounds, tile, $"Tile {i}: the hit target is the drawn tile");
            CheckEqual((tile.Width, tile.X, tile.Y), (width, ConfigPanel.ButtonsList.X + i % 3 * (width + 8), ConfigPanel.ButtonsList.Y + i / 3 * (tile.Height + 8)), $"Tile {i}: 3 per row, 8 px apart");
        }
        var first = ConfigPanel.ButtonTileRect(0, 0);
        Check(Math.Abs(first.Width / (float)first.Height - 128 / 75f) < .03f, "A tile has the proportion of a palette card (128 x 75)");
        Check(ConfigPanel.ButtonsList.Contains(ConfigPanel.ButtonTileRect(8, 0)), "Nine tiles fit the list without scrolling");

        // A tap on the 1st and on the 4th tile selects that button.
        Click(panel, "item:" + s.Buttons[3].Id);
        CheckEqual(panel.SelectedIdForTest, s.Buttons[3].Id, "A tap on the 4th tile selects its button");
        Click(panel, "item:" + s.Buttons[0].Id);
        CheckEqual(panel.SelectedIdForTest, s.Buttons[0].Id, "A tap on the 1st tile selects its button");

        // 30 buttons: a drag scrolls and selects nothing; a far button is scrolled into view; New button selects the new tile.
        using var many = Panel(t => Previews.FillButtons(t, 30, 6, 4));
        many.ShowPage(PanelPage.Buttons);
        var ids = many.SettingsForTest.Buttons.Select(b => b.Id).ToList();
        Check(Find(many, "scrollbar") is not null, "30 tiles scroll");
        string selectedBefore = many.SelectedIdForTest!;
        int topBefore = Find(many, "item:" + ids[4])!.Bounds.Y;
        var from = CenterOf(Find(many, "item:" + ids[4])!.Bounds);
        Previews.DragThrough(many, from, new PointF(from.X, from.Y - 40), new PointF(from.X, from.Y - 120));
        many.Tick(.1);
        many.Render();
        CheckEqual(many.SelectedIdForTest, selectedBefore, "A drag on a tile does not select it");
        var moved = Find(many, "item:" + ids[4]);
        Check(moved is not null && moved.Bounds.Y < topBefore, "A drag scrolls the grid (the tile is there and higher up)");
        Check(many.ScrollPixelsForTest > 0, "A drag changed the scroll position");

        using var far = Panel(t => Previews.FillButtons(t, 30, 6, 4));
        far.ShowPage(PanelPage.Buttons);
        far.SelectButton(far.SettingsForTest.Buttons[27].Id);
        var farTarget = Find(far, "item:" + far.SettingsForTest.Buttons[27].Id);
        Check(farTarget is not null && ConfigPanel.ButtonsList.Contains(farTarget.Bounds), "A selected far button is scrolled into view");

        using var added = Panel(t => Previews.FillButtons(t, 30, 6, 4));
        added.ShowPage(PanelPage.Buttons);
        Click(added, "button:New button");
        string newId = added.SettingsForTest.Buttons[^1].Id;
        CheckEqual(added.SelectedIdForTest, newId, "New button selects the new tile");
        var newTarget = Find(added, "item:" + newId);
        Check(newTarget is not null && ConfigPanel.ButtonsList.Contains(newTarget.Bounds), "...and scrolls it into view");

        // The wheel and every tile reachable: 100 buttons, rows of 3.
        using var full = Panel(t => Previews.FillButtons(t, 100, 10, 10));
        full.ShowPage(PanelPage.Buttons);
        var reached = new HashSet<string>();
        for (int i = 0; i < 80; i++)
        {
            foreach (var t in full.HitTargets.Where(t => t.Name.StartsWith("item:"))) reached.Add(t.Name);
            ScrollBy(full, -1);
        }
        CheckEqual(reached.Count, 100, "The wheel reaches all 100 tiles");
    }

    private static void TestPanelIconPage()
    {
        string folder = Path.Combine(Path.GetTempPath(), "OvrBasicsIconTest-" + Guid.NewGuid().ToString("N")[..8]);
        string saved = ButtonIconImages.Folder;
        Directory.CreateDirectory(folder);
        ButtonIconImages.Folder = Path.Combine(folder, "icons");
        try
        {
            IconPageFlow();
            IconPageFiles(folder);
        }
        finally
        {
            ButtonIconImages.Folder = saved;
            ButtonIconImages.Invalidate();
            try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void IconPageFlow()
    {
        using var panel = Panel(t => t.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe" }));
        panel.ShowPage(PanelPage.Buttons);
        var s = panel.SettingsForTest;
        WatchButton Get(string label) => s.Buttons.First(b => b.Label == label);

        // The Icon row opens the page for all three kinds; Done returns with the same button selected.
        foreach (string label in new[] { "Screenshot", "Mic", "Notepad" })
        {
            Click(panel, "item:" + Get(label).Id);
            Check(Find(panel, "link:Icon") is not null && Click(panel, "link:Icon"), $"{label} ({Get(label).Kind}): the Icon row opens the page");
            CheckEqual(panel.Page, PanelPage.Icon, $"{label}: Button icon page");
            Check(Click(panel, "button:Done"), $"{label}: Done answers");
            CheckEqual((panel.Page, panel.SelectedIdForTest), (PanelPage.Buttons, Get(label).Id), $"{label}: Done returns with the same button selected");
        }

        // Picking: a built-in tile sets the icon and saves; None clears it; Show name flips ShowName; the page stays open.
        Click(panel, "item:" + Get("Screenshot").Id);
        Click(panel, "link:Icon");
        var shot = Get("Screenshot");
        int changes = 0;
        panel.SettingsChanged += () => changes++;
        Click(panel, "icon:volume-up");
        CheckEqual((shot.Icon, panel.Page, panel.SettingsStoreDirtyForTest, changes), ("volume-up", PanelPage.Icon, true, 1), "A built-in tile sets Icon, saves and the page stays open");
        Check(Find(panel, "switch:Show name") is not null, "Show name answers while there is an icon");
        Click(panel, "switch:Show name");
        CheckEqual(shot.ShowName, false, "Show name off");
        Click(panel, "switch:Show name");
        CheckEqual(shot.ShowName, true, "Show name on again");
        ScrollBy(panel, 30);
        Click(panel, "icon::none");
        CheckEqual(shot.Icon, "", "None clears the icon");
        Check(Find(panel, "switch:Show name") is null, "Show name is disabled without an icon");
        Check(Find(panel, "icon::program") is null, "No Program icon tile for a shortcut button");
        Check(panel.KeyDown(Keys.Escape) && panel.Page == PanelPage.Buttons, "Escape leaves the page like Done");

        // The Icon row shows the name (checked through a fresh draw: no exception, row answers).
        Click(panel, "item:" + Get("Mic").Id);
        Check(Find(panel, "link:Icon") is not null && Find(panel, "switch:Lit now") is not null, "Toggle: Icon and Lit now share a row");

        // Add image: the desktop raises the event, VR shows the message.
        string? browsed = null;
        panel.IconBrowseRequested += id => browsed = id;
        Click(panel, "link:Icon");
        ScrollBy(panel, -30);
        ClickVr(panel, "icon::add");
        Check(browsed is null && panel.MessageForTest == ConfigPanel.IconVrAddMessage, "Add image in VR only shows the desktop message");
        CheckEqual(panel.MessageForTest, "Add images in the desktop window. After that they are listed here.", "...in easy words");
        Click(panel, "icon::add");
        CheckEqual(browsed, Get("Mic").Id, "Add image on the desktop raises IconBrowseRequested with the button Id");

        // Program icon: only for a Program button with a path.
        Check(Find(panel, "icon::program") is null, "No Program icon tile for a toggle");
        Click(panel, "button:Done");
        Click(panel, "item:" + Get("Notepad").Id);
        Click(panel, "link:Icon");
        ScrollBy(panel, -30);
        Check(Find(panel, "icon::program") is not null, "A Program button with a path has the Program icon tile");
        Click(panel, "button:Done");
        Get("Notepad").ProgramPath = "";
        Click(panel, "link:Icon");
        ScrollBy(panel, -30);
        Check(Find(panel, "icon::program") is null && Find(panel, "icon::add") is not null, "A Program button without a path has no Program icon tile");
    }

    /// <summary>A finished import is applied to its button by Id (no threads: the result is handed in directly), and a missing image says so.</summary>
    private static void IconImportApply(ConfigPanel panel, WatchButton tool, string own, string png)
    {
        string gone = "file:" + new string('a', 32);
        tool.Icon = "";
        Click(panel, "button:Done");
        CheckEqual(panel.Page, PanelPage.Buttons, "Import apply: another page is open");
        panel.ApplyImportResult(tool.Id, new(true, own, ""), "Image added.");
        CheckEqual((tool.Icon, panel.MessageForTest), (own, "Image added."), "A result goes to its button while another page is open");
        panel.ApplyImportResult(tool.Id, new(false, "", "Nope."), "Image added.");
        CheckEqual((tool.Icon, panel.MessageForTest), (own, "Nope."), "An error result keeps the icon and shows the error");
        panel.ApplyImportResult("no-such-button", new(true, gone, ""), "Image added.");
        CheckEqual(tool.Icon, own, "A result for a deleted button is dropped");
        Check(!panel.ImportingForTest, "No import is running after the direct calls");

        CheckEqual(ConfigPanel.IconNameOf(own), "Own image", "An own image that is there is called Own image");
        CheckEqual(ConfigPanel.IconNameOf(gone), "Image missing", "An own image whose file is gone is called Image missing");
        CheckEqual(ConfigPanel.IconNameOf(""), null, "No icon has no name");
        tool.Icon = gone;
        panel.Invalidate();
        panel.Render();
        Check(Find(panel, "link:Icon") is not null, "The Icon row with a missing image draws and answers");
        Click(panel, "link:Icon");
        panel.Render();
        CheckEqual(panel.Page, PanelPage.Icon, "The page with a missing image opens");
        tool.Icon = own;
        panel.Invalidate();
        Click(panel, "button:Done");
    }

    private static void IconPageFiles(string folder)
    {
        string png = IconStoreFile(folder, "mine.png", 64, 64, Color.OrangeRed, ImageFormat.Png);
        string bad = Path.Combine(folder, "bad.png");
        File.WriteAllText(bad, "this is not an image");
        using var panel = Panel(t => t.Buttons.Add(new WatchButton { Label = "Tool", Kind = ButtonKind.Program, ProgramPath = png }));
        panel.ShowPage(PanelPage.Buttons);
        var tool = panel.SettingsForTest.Buttons[^1];
        panel.SelectButton(tool.Id);
        Click(panel, "link:Icon");

        panel.SetIconFromFile(tool.Id, png);
        CheckEqual((panel.ImportingForTest, panel.MessageForTest), (true, "Reading the image ..."), "An import shows that it is reading");
        panel.SetIconFromFile(tool.Id, bad);
        Check(panel.ImportingForTest && panel.MessageForTest == "Reading the image ...", "A second import while one runs is ignored");
        Check(panel.WaitForImportForTest(10000), "The worker finishes in time");
        Check(ButtonIconStore.IsFileKey(tool.Icon) && panel.MessageForTest == "Image added.", "SetIconFromFile with a PNG sets a file: key and says so");
        Check(ButtonIconStore.List(ButtonIconImages.Folder, 60).Contains(tool.Icon), "The image is in the icons folder");
        string own = tool.Icon;
        ScrollBy(panel, -30);
        Check(Find(panel, "icon:" + own) is not null, "The new image is listed under Your images");
        CheckEqual(panel.Page, PanelPage.Icon, "The page stays open");

        panel.SetIconFromFile(tool.Id, bad);
        panel.WaitForImportForTest(10000);
        Check(panel.MessageForTest is { Length: > 0 } && panel.MessageForTest != "Image added." && tool.Icon == own, "A bad file shows an error and keeps the icon");
        panel.SetIconFromFile(tool.Id, Path.Combine(folder, "missing.png"));
        panel.WaitForImportForTest(10000);
        Check(panel.MessageForTest is { Length: > 0 } && tool.Icon == own, "A missing file shows an error and keeps the icon");
        panel.SetIconFromFile("no-such-button", png);
        Check(!panel.ImportingForTest && tool.Icon == own, "An unknown button changes nothing");
        IconImportApply(panel, tool, own, png);
        Click(panel, "link:Icon");

        // Program icon: the program path is the source (a PNG here).
        ScrollBy(panel, 30);
        Click(panel, "icon::none");
        CheckEqual(tool.Icon, "", "Icon cleared");
        ScrollBy(panel, -30);
        Click(panel, "icon::program");
        Check(panel.ImportingForTest, "The Program icon tile starts an import");
        panel.ShowMessage(null);
        Click(panel, "icon::program");
        CheckEqual((panel.ImportingForTest, panel.MessageForTest), (true, "Reading the image ..."), "A tap while an import runs starts no second one and says it is reading");
        panel.WaitForImportForTest(10000);
        Check(tool.Icon == own && panel.MessageForTest == "Program icon added.", "The Program icon tile imports the program's icon");
        tool.ProgramPath = bad;
        ScrollBy(panel, 30);
        Click(panel, "icon::none");
        ScrollBy(panel, -30);
        Click(panel, "icon::program");
        panel.WaitForImportForTest(10000);
        Check(tool.Icon == "" && panel.MessageForTest is { Length: > 0 } && panel.MessageForTest != "Program icon added.", "A program path that cannot be read shows the error");
    }
}
