// Panel page previews (stage 5b): the Layout page (default, a drag in progress, 6 x 4 with a wide button, 10 x 10), the Buttons page (shortcut, toggle, program, many buttons) and the Shortcut sub-page.
// Rendered through the real input path (clicks, a held press); nothing starts a program or sends a key.
using System.Globalization;

namespace OvrBasics;

internal static partial class Previews
{
    /// <summary>A press at one point, moves through the others and a release at the last one (all in panel pixels).</summary>
    internal static void DragThrough(ConfigPanel panel, PointF from, params PointF[] path)
    {
        panel.PointerDown(from);
        foreach (var point in path) panel.PointerMove(point);
        panel.PointerUp(path.Length > 0 ? path[^1] : from);
    }

    /// <summary>One wheel notch down on the open page list, with the glide finished.</summary>
    private static void WheelDown(ConfigPanel panel)
    {
        panel.Render(); // the page sets how far it scrolls while it draws
        AppClock.TestNow = (AppClock.TestNow ?? 1000) + 1000;
        panel.Wheel(-1);
        AppClock.TestNow += 1000;
        panel.Tick(.1);
    }

    /// <summary>Settings with <paramref name="count"/> shortcut buttons ("Button 1", ...), placed row by row in a columns x rows grid as far as it goes.</summary>
    internal static void FillButtons(AppSettings s, int count, int columns, int rows)
    {
        s.Buttons = [.. Enumerable.Range(1, count).Select(n => new WatchButton { Label = n % 4 == 0 ? $"Long button name {n}" : $"Button {n}", Combo = n % 5 == 0 ? "" : $"Ctrl+Alt+{(char)('A' + n % 26)}" })];
        (s.WatchColumns, s.WatchRows, s.WatchCells) = (columns, rows, [.. new string[columns * rows].Select(_ => "")]);
        foreach (var button in s.Buttons) WatchGridEdit.PlaceFirstFree(s, button.Id);
    }

    private static IEnumerable<string> PanelPagePreviews(string folder)
    {
        var saved = (CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var created = new List<ConfigPanel>();
        ConfigPanel Panel(Action<AppSettings>? tweak = null, PanelPage? page = null)
        {
            var panel = NewPanel(tweak);
            created.Add(panel);
            panel.ShowPage(page ?? PanelPage.Look); // no page given: the Look page (the app itself starts on Layout)
            return panel;
        }
        string IdOf(ConfigPanel panel, string label) => panel.SettingsForTest.Buttons.First(b => b.Label == label).Id;
        long? savedClock = AppClock.TestNow;
        string savedIcons = ButtonIconImages.Folder, iconFolder = Path.Combine(Path.GetTempPath(), "OvrBasicsIcons-" + Guid.NewGuid().ToString("N")[..8]);
        ButtonIconImages.Folder = iconFolder; // never the real icons folder
        try
        {
            var layout = Panel(page: PanelPage.Layout);
            yield return Save(layout.Render(), folder, "panel-layout.png");

            // Columns 0: no grid, the clock and the battery plate only; every button waits in the list.
            var noGrid = Panel(s => WatchGridEdit.Resize(s, 0, s.WatchRows), PanelPage.Layout);
            yield return Save(noGrid.Render(), folder, "panel-layout-no-grid.png");

            // The three sizes and the date place: a big clock widens the picture, the grid stays centred.
            var sizes = Panel(s => (s.ClockSizePercent, s.ButtonSizePercent, s.BatterySizePercent, s.DatePosition) = (250, 60, 150, DatePosition.Above), PanelPage.Layout);
            yield return Save(sizes.Render(), folder, "panel-layout-sizes.png");

            // A drag in progress: "Play / Pause" is lifted out of the first cell and held over the middle one.
            var drag = Panel(page: PanelPage.Layout);
            var cells = drag.HitTargets.Where(t => t.Name.StartsWith("cell:")).ToDictionary(t => t.Name);
            drag.PointerDown(Center(cells["cell:0"].Bounds));
            drag.PointerMove(Center(cells["cell:0"].Bounds) + new SizeF(30, 20));
            drag.PointerMove(Center(cells["cell:4"].Bounds) + new SizeF(10, 6));
            yield return Save(drag.Render(), folder, "panel-layout-drag.png");

            var wide = Panel(s =>
            {
                FillButtons(s, 17, 6, 4);
                WatchGridEdit.MakeWide(s, s.Buttons[2].Id, 2); // pushes the button on cell 3 to the list
                WatchGridEdit.RemoveToPalette(s, s.Buttons[8].Id); // an empty cell
                WatchGridEdit.RemoveToPalette(s, s.Buttons[9].Id);
                WatchGridEdit.MakeWide(s, s.Buttons[12].Id, 14);
            }, PanelPage.Layout);
            yield return Save(wide.Render(), folder, "panel-layout-6x4-wide.png");

            var big = Panel(s => { FillButtons(s, 70, 10, 10); WatchGridEdit.RemoveToPalette(s, s.Buttons[5].Id); }, PanelPage.Layout);
            yield return Save(big.Render(), folder, "panel-layout-10x10.png");

            var shortcut = Panel(page: PanelPage.Buttons);
            yield return Save(shortcut.Render(), folder, "panel-buttons-shortcut.png");

            var toggle = Panel(page: PanelPage.Buttons);
            ClickTarget(toggle, "item:" + IdOf(toggle, "Mic"));
            toggle.PointerLeave();
            yield return Save(toggle.Render(), folder, "panel-buttons-toggle.png");

            var program = Panel(s => s.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe", ProgramArgs = "notes.txt" }), PanelPage.Buttons);
            program.SelectButton(program.SettingsForTest.Buttons[^1].Id);
            yield return Save(program.Render(), folder, "panel-buttons-program.png");

            var many = Panel(s => FillButtons(s, 30, 6, 4), PanelPage.Buttons);
            many.SelectButton(many.SettingsForTest.Buttons[19].Id);
            yield return Save(many.Render(), folder, "panel-buttons-many.png");

            var editor = Panel(page: PanelPage.Buttons);
            ClickTarget(editor, "item:" + IdOf(editor, "Mic"));
            ClickTarget(editor, "link:On shortcut");
            editor.PointerLeave();
            yield return Save(editor.Render(), folder, "panel-shortcut-editor.png");

            // The key tiles with the shortened texts (Esc, Page Down, Caps Lock, Num 0, Web Back ...): the key list scrolled down in four steps.
            var keys = Panel(page: PanelPage.Buttons);
            ClickTarget(keys, "link:Shortcut");
            // The page opens at the current key: back to the top of the list first.
            keys.Render();
            for (int notch = 0; notch < 40; notch++) keys.Wheel(1);
            AppClock.TestNow = (AppClock.TestNow ?? 1000) + 1000;
            keys.Tick(.1);
            for (int step = 1; step <= 4; step++)
            {
                for (int notch = 0; notch < 3; notch++) WheelDown(keys);
                yield return Save(keys.Render(), folder, $"panel-shortcut-keys-{step}.png");
            }

            // A 40 character name and a toggle without shortcuts: the longest texts of the Hotkeys tab.
            var longName = Panel(s => { s.Buttons[6].Label = new string('W', 40); s.Buttons[6].Combo = ""; });
            longName.ShowPage(PanelPage.Buttons);
            longName.SelectButton(longName.SettingsForTest.Buttons[6].Id);
            yield return Save(longName.Render(), folder, "panel-buttons-long-name.png");

            // The longest message-line texts: the footer must show them in full.
            var lookArmed = Panel();
            ClickTarget(lookArmed, "button:Reset look");
            yield return Save(lookArmed.Render(), folder, "panel-look-reset-armed.png");

            var deleteArmed = Panel(s => s.Buttons[6].Label = new string('W', 40), PanelPage.Buttons);
            deleteArmed.SelectButton(deleteArmed.SettingsForTest.Buttons[6].Id);
            ClickTarget(deleteArmed, "button:Delete");
            yield return Save(deleteArmed.Render(), folder, "panel-buttons-delete-armed.png");

            var fullWatch = Panel(page: PanelPage.Buttons);
            ClickTarget(fullWatch, "button:New button");
            yield return Save(fullWatch.Render(), folder, "panel-buttons-new-full.png");

            var fewerRows = Panel(page: PanelPage.Layout);
            ClickTarget(fewerRows, "stepper:Rows:-");
            yield return Save(fewerRows.Render(), folder, "panel-layout-fewer-rows.png");

            var recording = Panel(page: PanelPage.Buttons);
            ClickTarget(recording, "item:" + IdOf(recording, "Screenshot"));
            ClickTarget(recording, "link:Shortcut");
            ClickTarget(recording, "button:Record");
            recording.PointerLeave();
            yield return Save(recording.Render(), folder, "panel-shortcut-recording.png");

            // The Hotkeys tab as a tile grid: 30 buttons, some with icons (one without its name), scrolled to a button far down.
            var grid = Panel(s =>
            {
                FillButtons(s, 30, 6, 4);
                string[] keys = ["play-pause", "mic", "camera", "volume-up", "home", "star", "record"];
                for (int i = 0; i < s.Buttons.Count; i += 2) s.Buttons[i].Icon = keys[i / 2 % keys.Length];
                s.Buttons[4].ShowName = false;
            }, PanelPage.Buttons);
            grid.SelectButton(grid.SettingsForTest.Buttons[22].Id);
            yield return Save(grid.Render(), folder, "panel-buttons-grid-30.png");

            // The three kinds with an icon: the Icon row sits under the other rows (Toggle: next to Lit now).
            var kinds = Panel(s =>
            {
                s.Buttons[6].Icon = "mic";
                s.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe", ProgramArgs = "notes.txt", Icon = "window" });
            }, PanelPage.Buttons);
            kinds.SelectButton(kinds.SettingsForTest.Buttons[6].Id);
            yield return Save(kinds.Render(), folder, "panel-buttons-toggle-icon.png");
            kinds.SelectButton(kinds.SettingsForTest.Buttons[^1].Id);
            yield return Save(kinds.Render(), folder, "panel-buttons-program-icon.png");
            kinds.SelectButton(kinds.SettingsForTest.Buttons[0].Id);
            yield return Save(kinds.Render(), folder, "panel-buttons-shortcut-icon.png");

            // The Button icon page: a built-in icon picked; own images present and a Program button (so "Program icon" shows); no icon at all.
            var icon = Panel(s => s.Buttons[1].Icon = "volume-up", PanelPage.Buttons);
            icon.SelectButton(icon.SettingsForTest.Buttons[1].Id);
            ClickTarget(icon, "link:Icon");
            icon.PointerLeave();
            yield return Save(icon.Render(), folder, "panel-icon.png");

            Directory.CreateDirectory(iconFolder);
            var own = new List<string>();
            foreach (var color in new[] { Color.OrangeRed, Color.DeepSkyBlue, Color.LimeGreen })
            {
                string path = Path.Combine(iconFolder, color.Name + ".png");
                using (var bitmap = new Bitmap(128, 128))
                {
                    using var painter = Graphics.FromImage(bitmap);
                    painter.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using var brush = new SolidBrush(color);
                    painter.FillEllipse(brush, 14, 14, 100, 100);
                    bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                own.Add(ButtonIconStore.Import(path, iconFolder).Key);
                File.Delete(path);
            }
            ButtonIconImages.Invalidate();
            var ownPage = Panel(s => { s.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe", Icon = own[1] }); }, PanelPage.Buttons);
            ownPage.SelectButton(ownPage.SettingsForTest.Buttons[^1].Id);
            ClickTarget(ownPage, "link:Icon");
            for (int notch = 0; notch < 8; notch++) WheelDown(ownPage); // down to "Your images"
            ownPage.PointerLeave();
            yield return Save(ownPage.Render(), folder, "panel-icon-own.png");

            var noIcon = Panel(s => s.Buttons[0].Icon = "", PanelPage.Buttons);
            ClickTarget(noIcon, "link:Icon");
            noIcon.PointerLeave();
            yield return Save(noIcon.Render(), folder, "panel-icon-none.png");
        }
        finally
        {
            ButtonIconImages.Folder = savedIcons;
            ButtonIconImages.Invalidate();
            try { Directory.Delete(iconFolder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            (CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture) = saved;
            AppClock.TestNow = savedClock;
            foreach (var panel in created) panel.Dispose();
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        }
    }
}
