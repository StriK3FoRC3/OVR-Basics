// Self tests: the Settings page (rows, the Settings tab, opening and closing, Reset all), the three tray settings, the fixed window and its mouse mapping, the lit pattern reroll.
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestPanelSettingsPage()
    {
        using var panel = Panel();
        // The footer: Controller bindings is dashed (no answer) while SteamVR is offline; the footer has no Settings tile (it is the fourth tab).
        Check(Find(panel, "button:Controller bindings") is null, "Controller bindings is unavailable offline");
        Check(Find(panel, "button:Settings") is null, "The footer has no Settings tile");
        Check(Find(panel, "tab:Settings") is not null, "The Settings tab answers");
        Check(ConfigPanel.TabBounds(3).X == ConfigPanel.TabBounds(2).Right + 10, "The Settings tab sits right of Look");

        Click(panel, "tab:Settings");
        CheckEqual(panel.Page, PanelPage.Settings, "The Settings tab opens the page");
        Check(panel.SettingsOpen, "Settings is open");
        Check(panel.HitTargets.Count(t => t.Name.StartsWith("tab:")) == 3 && Find(panel, "tab:Settings") is null, "The Settings tab is lit while Settings is open");
        foreach (string row in new[] { "switch:Close to tray", "switch:Minimize to tray", "switch:Start minimized", "link:Accent color", "button:Reset all settings" })
            Check(Find(panel, row) is not null, $"Settings row {row} exists");
        Check(Find(panel, "choice:Start with SteamVR") is null && Find(panel, "switch:Start with SteamVR") is null, "Start with SteamVR is dimmed offline");

        // Start with SteamVR left the Look page; so did Accent color.
        panel.ShowPage(PanelPage.Look);
        Check(Find(panel, "link:Accent color") is null && Find(panel, "choice:Start with SteamVR") is null, "Look has neither Accent color nor Start with SteamVR");
        Check(Find(panel, "switch:Background") is not null && Find(panel, "switch:Button faces") is not null, "Look has Background and Button faces");

        // Open from Look: the tab again stays on the page; Escape returns to where it was.
        Click(panel, "tab:Settings");
        Check(Find(panel, "tab:Settings") is null, "A second click on the lit Settings tab has nothing to press");
        CheckEqual(panel.Page, PanelPage.Settings, "The Settings tab stays on the page");
        Check(panel.KeyDown(Keys.Escape), "Escape is used on the Settings page");
        CheckEqual(panel.Page, PanelPage.Look, "Escape returns to Look");
        panel.ShowPage(PanelPage.Layout);
        Click(panel, "tab:Settings");
        Check(panel.KeyDown(Keys.Escape), "Escape is used on the Settings page");
        CheckEqual(panel.Page, PanelPage.Layout, "Escape returns to the page it was opened from");
        panel.ShowPage(PanelPage.Shortcut);
        Check(Find(panel, "tab:Hotkeys") is null, "Shortcut page lights Hotkeys");
        Click(panel, "tab:Settings");
        Check(panel.KeyDown(Keys.Escape), "Escape is used on the Settings page");
        CheckEqual(panel.Page, PanelPage.Buttons, "Escape from Settings opened on a Shortcut page returns to Hotkeys");
        Click(panel, "tab:Settings");
        Click(panel, "tab:Layout");
        CheckEqual(panel.Page, PanelPage.Layout, "A tab leaves the Settings page");
        Click(panel, "tab:Settings");
        Check(Find(panel, "link:Watch settings") is null, "The Watch settings row is gone from the Settings page");

        // The Accent color page belongs to Settings and returns to it.
        Click(panel, "link:Accent color");
        CheckEqual(panel.Page, PanelPage.Accent, "Accent color opens its page");
        Check(panel.SettingsOpen, "The Accent color page counts as Settings (the Settings tab is lit)");
        Click(panel, "button:Save");
        CheckEqual(panel.Page, PanelPage.Settings, "Save returns to Settings");
        Click(panel, "link:Accent color");
        Click(panel, "tab:Settings");
        CheckEqual(panel.Page, PanelPage.Settings, "The Settings tab on the Accent color page goes back to Settings");
        Click(panel, "link:Accent color");
        Check(panel.KeyDown(Keys.Escape), "Escape is used on the Accent color page");
        CheckEqual(panel.Page, PanelPage.Settings, "Escape on an unchanged Accent color page returns to Settings");
    }

    private static void TestPanelResetAll()
    {
        using var panel = Panel();
        var s = panel.SettingsForTest;
        panel.ShowPage(PanelPage.Settings);
        Click(panel, "switch:Close to tray");
        s.AccentColor1 = 0x112233;
        s.WatchSizePercent = 200;
        s.WatchButtonFaces = false;
        s.Buttons.RemoveAt(0);
        s.WatchColumns = 5;
        s.WatchPoseLeft = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0];
        panel.Invalidate();
        string changedJson = Json(s);
        int changes = 0;
        panel.SettingsChanged += () => changes++;

        Click(panel, "button:Reset all settings");
        CheckEqual(Json(s), changedJson, "The first click on Reset all only arms it");
        Check(panel.MessageForTest is { } text && text.Contains("buttons", StringComparison.OrdinalIgnoreCase), "The confirm text says the buttons are reset too");
        Check(Find(panel, "button:Click again to reset everything") is not null, "The armed button says so");
        Click(panel, "button:Click again to reset everything");
        CheckEqual(Json(s), ResetShape(s), "Reset all restores the defaults");
        CheckEqual(s.Buttons.Count, 9, "Reset all restores the nine default buttons");
        CheckEqual(s.WatchColumns, 3, "Reset all restores the grid");
        Check(!s.CloseToTray && s.WatchButtonFaces && s.WatchPoseLeft is null && s.WatchSizePercent == 70 && s.AccentColor1 == InterfaceStyle.DefaultAccentRgb, "Reset all restores look, accent, window options and the pose");
        CheckEqual(changes, 1, "Reset all raises one change");

        // Arming runs out, and leaving the page disarms it.
        Click(panel, "button:Reset all settings");
        for (int i = 0; i < 50; i++) panel.Tick(.1);
        Check(Find(panel, "button:Reset all settings") is not null, "The armed Reset all disarms after a while");
        Click(panel, "button:Reset all settings");
        panel.ShowPage(PanelPage.Look);
        panel.ShowPage(PanelPage.Settings);
        Check(Find(panel, "button:Reset all settings") is not null, "Leaving the page disarms Reset all");
    }

    /// <summary>The settings as JSON with the generated button ids of the fresh defaults replaced by the ones in use (ids are random, everything else must match).</summary>
    private static string ResetShape(AppSettings actual)
    {
        var fresh = AppSettings.Defaults();
        for (int i = 0; i < fresh.Buttons.Count && i < actual.Buttons.Count; i++)
        {
            string old = fresh.Buttons[i].Id;
            fresh.Buttons[i].Id = actual.Buttons[i].Id;
            fresh.WatchCells = [.. fresh.WatchCells.Select(c => c == old ? actual.Buttons[i].Id : c)];
        }
        return Json(fresh);
    }

    private static void TestTraySettingsAndWindow()
    {
        // Defaults (the same as OVR Space Control: all off), validation and the file round trip.
        var fresh = AppSettings.Defaults();
        Check(!fresh.CloseToTray && !fresh.MinimizeToTray && !fresh.StartMinimized, "The three tray settings default to off");
        string folder = Folder("tray");
        try
        {
            var file = new SettingsFile(Path.Combine(folder, "settings.json"));
            var saved = AppSettings.Defaults();
            (saved.CloseToTray, saved.MinimizeToTray, saved.StartMinimized) = (true, true, true);
            file.Save(saved);
            var loaded = file.Load();
            Check(loaded.CloseToTray && loaded.MinimizeToTray && loaded.StartMinimized, "The three tray settings survive the file");
            saved.CloseToTray = false;
            file.Save(saved);
            var again = file.Load();
            Check(!again.CloseToTray && again.MinimizeToTray && again.StartMinimized, "Each tray setting is stored on its own");
            File.WriteAllText(file.FilePath, "{}");
            var empty = file.Load();
            Check(!empty.CloseToTray && !empty.MinimizeToTray && !empty.StartMinimized, "A file without the values means off");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }

        // What the close button does.
        Check(MainWindow.HidesToTray(true, false, CloseReason.UserClosing), "Close to tray on: the close button hides to the tray");
        Check(!MainWindow.HidesToTray(false, false, CloseReason.UserClosing), "Close to tray off: the close button quits");
        Check(!MainWindow.HidesToTray(true, true, CloseReason.UserClosing), "Quit from the tray menu closes for real");
        Check(!MainWindow.HidesToTray(true, false, CloseReason.WindowsShutDown), "Windows shutting down closes for real");

        // The window constant and the mouse mapping at 100 % and 150 % DPI (pure functions).
        CheckEqual(new Size(MainWindow.ClientWidth, MainWindow.ClientHeight), new Size(822, 566), "The window client size is 822 x 566 like OVR Space Control");
        foreach (double scale in new[] { 1.0, 1.5 })
        {
            var client = new Size((int)Math.Round(822 * scale), (int)Math.Round(566 * scale));
            var topLeft = PanelView.ToPanel(client, new Point(0, 0));
            var bottomRight = PanelView.ToPanel(client, new Point(client.Width, client.Height));
            var middle = PanelView.ToPanel(client, new Point(client.Width / 2, client.Height / 2));
            Check(Math.Abs(topLeft.X) < .01f && Math.Abs(topLeft.Y) < .01f, $"{scale:P0}: the client origin is the panel origin");
            Check(Math.Abs(bottomRight.X - ConfigPanel.Width) < .01f && Math.Abs(bottomRight.Y - ConfigPanel.Height) < .01f, $"{scale:P0}: the client corner is the panel corner");
            Check(Math.Abs(middle.X - 566) < 1.5f && Math.Abs(middle.Y - 390) < 1.5f, $"{scale:P0}: the client middle is the panel middle");
        }
        CheckEqual(PanelView.ToPanel(new Size(822, 566), new Point(411, 283)).X, 566f, "A click in the middle at 100 %");

        // The real window: fixed, no maximize, client size scaled by the DPI.
        string windowFolder = Folder("window");
        try
        {
            var services = new AppServices(new SettingsFile(Path.Combine(windowFolder, "settings.json")), offline: true);
            var window = new MainWindow(services);
            try
            {
                _ = window.Handle; // the DPI needs the handle; the window is never shown
                CheckEqual(window.FormBorderStyle, FormBorderStyle.FixedDialog, "The window has a fixed dialog border");
                Check(!window.MaximizeBox, "The window cannot be maximized");
                int expectedWidth = (int)Math.Round(822 * window.DeviceDpi / 96.0), expectedHeight = (int)Math.Round(566 * window.DeviceDpi / 96.0);
                Check(Math.Abs(window.ClientSize.Width - expectedWidth) <= 2 && Math.Abs(window.ClientSize.Height - expectedHeight) <= 2,
                    $"The client size is 822 x 566 scaled by the DPI ({window.DeviceDpi}): expected {expectedWidth} x {expectedHeight}, got {window.ClientSize}");
            }
            finally { window.Close(); window.Dispose(); }

            // The Start minimized setting alone decides the window state at the start (never shown here).
            foreach (bool minimized in new[] { false, true })
            {
                var file = new SettingsFile(Path.Combine(windowFolder, $"start-{minimized}.json"));
                var settings = AppSettings.Defaults();
                settings.StartMinimized = minimized;
                file.Save(settings);
                var started = new MainWindow(new AppServices(file, offline: true));
                try
                {
                    CheckEqual(started.WindowState, minimized ? FormWindowState.Minimized : FormWindowState.Normal, $"Start minimized {(minimized ? "on" : "off")}: the window state at the start");
                    _ = started.Handle; // with a handle Close() runs the real closing path (timer, tray and services are disposed); without one it only disposes the form
                }
                finally { started.Close(); started.Dispose(); }
            }
        }
        finally { try { Directory.Delete(windowFolder, true); } catch (IOException) { } }
    }

    private static void TestPanelLitReroll()
    {
        LitPattern.ResetVariants();
        try
        {
            const string Scope = LitPattern.DashboardScope;
            using var panel = Panel();
            var s = panel.SettingsForTest;
            panel.ShowPage(PanelPage.Settings);
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Close to tray"), 0, "A row that was never on has its first pattern");

            Click(panel, "switch:Close to tray"); // off -> on
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Close to tray"), 1, "Turning a row on gives it a new pattern");
            int seed = LitPattern.Seed(Scope, "Close to tray");

            // A redraw, a tick, the hover and another row do not change it.
            panel.Invalidate();
            panel.Render();
            panel.Tick(.2);
            panel.PointerMove(new PointF(ConfigPanel.Row(ConfigPanel.SettingsLeftCard, 1).X + 20, ConfigPanel.Row(ConfigPanel.SettingsLeftCard, 1).Y + 20));
            panel.Tick(.2);
            panel.Render();
            CheckEqual(LitPattern.Seed(Scope, "Close to tray"), seed, "A redraw or a hover keeps the pattern");
            Click(panel, "switch:Start minimized");
            panel.Render();
            CheckEqual(LitPattern.Seed(Scope, "Close to tray"), seed, "Another row turning on does not touch this one");
            CheckEqual(LitPattern.Variant(Scope, "Start minimized"), 1, "The other row got its own new pattern");

            Click(panel, "switch:Close to tray"); // on -> off
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Close to tray"), 1, "Turning a row off keeps its variant");
            Click(panel, "switch:Close to tray"); // off -> on again
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Close to tray"), 2, "Turning it on again gives another new pattern");

            // Whatever turns it on: a change made elsewhere (the watch flipped it, a reset).
            s.StartMinimized = false;
            panel.Invalidate();
            panel.Render();
            s.StartMinimized = true;
            panel.Invalidate();
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Start minimized"), 2, "A change made elsewhere that turns a row on rerolls it");

            // A page change only remembers: the row that is on already does not reroll when its page is shown.
            panel.ShowPage(PanelPage.Look);
            panel.ShowPage(PanelPage.Settings);
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Start minimized"), 2, "Showing a page does not reroll the rows that are on");

            // The Lit now switch of a toggle button and a modifier of the shortcut editor.
            string mute = s.Buttons.First(b => b.Kind == ButtonKind.Toggle).Id;
            panel.ShowPage(PanelPage.Buttons);
            panel.SelectButton(mute);
            panel.Render();
            bool wasOn = s.Buttons.First(b => b.Id == mute).ToggleOn;
            Click(panel, "switch:Lit now");
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Lit now"), wasOn ? 0 : 1, "The Lit now switch rerolls when it turns on, not when it turns off");
            Click(panel, "switch:Lit now");
            panel.Render();
            CheckEqual(LitPattern.Variant(Scope, "Lit now"), 1, "The Lit now switch has one variant after it went on once");
        }
        finally { LitPattern.ResetVariants(); }
    }
}
