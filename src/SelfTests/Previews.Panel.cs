// Panel previews (stage 5a): the config panel pages with fixed fake data, rendered through the real input path (clicks and hover), 1132 x 780 each.
using System.Globalization;

namespace OvrBasics;

internal static partial class Previews
{
    /// <summary>A panel on a throw-away settings file (never the user's), with a fixed clock.</summary>
    internal static ConfigPanel NewPanel(Action<AppSettings>? tweak = null, string? folder = null)
    {
        folder ??= Path.Combine(Path.GetTempPath(), "OvrBasicsPanel-" + Guid.NewGuid().ToString("N")[..8]);
        var store = new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json")));
        tweak?.Invoke(store.Current);
        return new ConfigPanel(store, new OpenVrLink()) { Now = () => FakeNow };
    }

    /// <summary>The Accent color page the way a user opens it: Settings page, then the Accent color link.</summary>
    private static void OpenAccentPreview(ConfigPanel panel)
    {
        panel.ShowPage(PanelPage.Settings);
        ClickTarget(panel, "link:Accent color");
    }

    private static PointF Center(Rectangle rect) => new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);

    /// <summary>Clicks the target with this name (press and release at its centre).</summary>
    internal static void ClickTarget(ConfigPanel panel, string name)
    {
        var target = panel.HitTargets.First(t => t.Name == name);
        var point = Center(target.Bounds);
        panel.PointerDown(point);
        panel.PointerUp(point);
    }

    private static IEnumerable<string> PanelPreviews(string folder)
    {
        var saved = (CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var created = new List<ConfigPanel>();
        // These previews are of the Look page (the app itself starts on Layout).
        ConfigPanel Panel(Action<AppSettings>? tweak = null) { var panel = NewPanel(tweak); panel.ShowPage(PanelPage.Look); created.Add(panel); return panel; }
        try
        {
            var look = Panel();
            yield return Save(look.Render(), folder, "panel-look.png");

            var dim = Panel(s => { s.ShowTime = false; s.ShowBattery = false; });
            dim.ShowPage(PanelPage.Look);
            yield return Save(dim.Render(), folder, "panel-look-dimmed.png");

            var settings = Panel(s => (s.CloseToTray, s.MinimizeToTray, s.StartMinimized) = (true, true, true));
            settings.ShowPage(PanelPage.Settings);
            yield return Save(settings.Render(), folder, "panel-settings.png");

            var settingsOffline = Panel(); // SteamVR is never connected here: Start with SteamVR is dimmed (Needs SteamVR) and Controller bindings dashed
            settingsOffline.ShowPage(PanelPage.Settings);
            yield return Save(settingsOffline.Render(), folder, "panel-settings-offline.png");

            var settingsAdb = Panel(s => s.AdbControllerBattery = true); // a fake snapshot: the previews never touch the real adb
            settingsAdb.AdbSnapshotGet = () => new AdbSnapshot(85, 91, AdbStatus.Ok, DateTime.UtcNow);
            settingsAdb.ShowPage(PanelPage.Settings);
            yield return Save(settingsAdb.Render(), folder, "panel-settings-adb.png");

            var resetArmed = Panel();
            resetArmed.ShowPage(PanelPage.Settings);
            ClickTarget(resetArmed, "button:Reset all settings");
            yield return Save(resetArmed.Render(), folder, "panel-settings-reset-armed.png");

            var accent = Panel();
            OpenAccentPreview(accent);
            yield return Save(accent.Render(), folder, "panel-accent.png");

            var discard = Panel();
            OpenAccentPreview(discard);
            var slider = discard.HitTargets.First(t => t.Name == "slider:Green");
            discard.PointerDown(new PointF(slider.Bounds.X + slider.Bounds.Width * .8f, slider.Bounds.Y + 10));
            discard.PointerUp(new PointF(slider.Bounds.X + slider.Bounds.Width * .8f, slider.Bounds.Y + 10));
            ClickTarget(discard, "button:Cancel");
            yield return Save(discard.Render(), folder, "panel-accent-discard.png");

            var typing = Panel();
            OpenAccentPreview(typing);
            ClickTarget(typing, "hex:2");
            yield return Save(typing.Render(), folder, "panel-accent-typing-marked.png");
            typing.KeyPress('f');
            typing.KeyPress('0');
            yield return Save(typing.Render(), folder, "panel-accent-typing.png");

            // Part of a code selected, the caret at its end.
            var selecting = Panel();
            OpenAccentPreview(selecting);
            ClickTarget(selecting, "hex:1");
            foreach (var key in new[] { Keys.Home, Keys.Right, Keys.Shift | Keys.Right, Keys.Shift | Keys.Right, Keys.Shift | Keys.Right }) selecting.KeyDown(key);
            yield return Save(selecting.Render(), folder, "panel-accent-typing-selection.png");

            // A button's name with the caret in its middle.
            var naming = Panel();
            naming.ShowPage(PanelPage.Buttons);
            ClickTarget(naming, "field:Name");
            naming.KeyDown(Keys.Home);
            for (int i = 0; i < 4; i++) naming.KeyDown(Keys.Right);
            yield return Save(naming.Render(), folder, "panel-buttons-name-caret.png");

            // A long program path: scrolled so its end and the caret show.
            var pathing = Panel(s => (s.Buttons[0].Kind, s.Buttons[0].ProgramPath) = (ButtonKind.Program, @"C:\Program Files (x86)\Steam\steamapps\common\SomeVeryLongGameFolderName\bin\win64\game.exe"));
            pathing.ShowPage(PanelPage.Buttons);
            ClickTarget(pathing, "field:Program or link");
            pathing.KeyDown(Keys.End);
            yield return Save(pathing.Render(), folder, "panel-buttons-path-scrolled.png");

            var hover = Panel();
            var plus = hover.HitTargets.First(t => t.Name == "stepper:Size:+");
            hover.PointerMove(Center(plus.Bounds));
            hover.Tick(.2);
            yield return Save(hover.Render(), folder, "panel-hover.png");

            var destructive = Panel();
            var reset = destructive.HitTargets.First(t => t.Name == "button:Reset look");
            destructive.PointerMove(Center(reset.Bounds));
            destructive.Tick(.2);
            yield return Save(destructive.Render(), folder, "panel-hover-destructive.png");

            var teal = Panel(s => { s.AccentColor1 = 0x00B8A9; s.AccentColor2 = 0x2EE6A6; });
            yield return Save(teal.Render(), folder, "panel-teal.png");
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture) = saved;
            foreach (var panel in created) panel.Dispose();
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        }
    }
}
