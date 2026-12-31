// Self tests: the stage 6 wiring that works without SteamVR: AppServices, panel -> watch invalidation, laser event mapping, the keyboard answer routing, the Start with SteamVR row, the app manifest.
using System.Text.Json;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestWiringServices()
    {
        string folder = Path.Combine(Path.GetTempPath(), "OvrBasicsWiring-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string path = Path.Combine(folder, "settings.json");
            var services = new AppServices(new SettingsFile(path), offline: true);
            for (int i = 0; i < 3; i++) services.Tick(.01); // no SteamVR: nothing throws
            Check(!services.Dashboard.HasOverlay, "No dashboard overlay without SteamVR");
            Check(services.Panel.LiveInfo is null, "Offline the panel preview uses its sample data");
            Check(services.Panel.AutoLaunchGet is not null && services.Panel.AutoLaunchSet is not null, "The Start with SteamVR row is wired");

            // A setting changed in the panel makes the watch redraw.
            int before = services.Watch.InvalidateCount;
            CheckEqual(services.Panel.Page, PanelPage.Layout, "The app's panel starts on Layout");
            services.Panel.ShowPage(PanelPage.Look);
            Check(Click(services.Panel, "stepper:Size:+"), "The Size stepper answers");
            Check(services.Watch.InvalidateCount > before, "A panel setting change invalidates the watch");
            // The watch changed a setting (a toggle, the pose): the panel redraws.
            services.Panel.Render();
            Check(!services.Panel.NeedsRedraw, "The panel is drawn");
            services.Watch.ResetPose();
            Check(services.Panel.NeedsRedraw, "A change made by the watch invalidates the panel");

            // The dashboard drawing the picture is reported to the desktop window.
            services.Panel.Invalidate();
            int version = services.Panel.PictureVersion;
            services.Panel.Render();
            Check(services.Panel.PictureVersion == version + 1, "Render counts the pictures it draws");
            services.Panel.Render();
            Check(services.Panel.PictureVersion == version + 1, "Render without a change draws nothing new");

            // The Start with SteamVR row is dimmed and answers nothing while SteamVR is not connected.
            Check(Find(services.Panel, "switch:Start with SteamVR") is null && Find(services.Panel, "choice:Start with SteamVR") is null, "Start with SteamVR is dimmed offline");

            services.Dispose();
            Check(File.Exists(path), "Disposing the services flushes the settings");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    private static void TestWiringPointer()
    {
        // SteamVR reports y up; the panel wants y down.
        CheckEqual(OpenVr.ToTexturePoint(10, 100, 780), new PointF(10, 680), "Overlay y is flipped to panel pixels");
        CheckEqual(OpenVr.ToTexturePoint(0, 780, 780), new PointF(0, 0), "The overlay top is panel row 0");
        CheckEqual(OpenVr.ToTexturePoint(1132, 0, 780), new PointF(1132, 780), "The overlay bottom right is the panel corner");
        Check(DashboardHost.WidthMeters > 1.7f && DashboardHost.WidthMeters < 1.8f, "The dashboard overlay is about 1.77 m wide");

        using var panel = Previews.NewPanel();
        panel.ShowPage(PanelPage.Look);
        using var host = new DashboardHost(new OpenVrLink(), panel);
        var size = panel.SettingsForTest;
        int before = size.WatchSizePercent;
        var plus = Find(panel, "stepper:Size:+")!.Bounds;
        var point = new PointF(plus.X + plus.Width / 2f, plus.Y + plus.Height / 2f);
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Move, point, 0));
        Check(panel.OverControl, "A laser move over a control hovers it");
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Leave, null, 0));
        Check(!panel.OverControl, "A laser leave clears the hover");

        host.HandleEvent(new OverlayEvent(OverlayEventKind.Down, point, 1));
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Up, point, 1));
        CheckEqual(size.WatchSizePercent, before + 5, "A laser click presses the stepper once");

        // A press held while the laser leaves (or the dashboard closes) must not repeat or stay stuck.
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Down, point, 1));
        CheckEqual(size.WatchSizePercent, before + 10, "The press steps once");
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Leave, null, 0));
        for (int i = 0; i < 40; i++) panel.Tick(.1);
        CheckEqual(size.WatchSizePercent, before + 10, "A press cancelled by the leave does not repeat");
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Scroll, null, 0, null, .4f));
        host.HandleEvent(new OverlayEvent(OverlayEventKind.Scroll, null, 0, null, 1.2f)); // fractions add up to notches; this page does not scroll
    }

    private static void TestWiringKeyboard()
    {
        using var panel = Previews.NewPanel();
        using var host = new DashboardHost(new OpenVrLink(), panel);
        var requests = new List<TextRequest>();
        bool opens = true;
        host.KeyboardOpener = request => { requests.Add(request); return opens; };
        panel.ShowPage(PanelPage.Accent);
        var settings = panel.SettingsForTest;

        void ClickHexInVr()
        {
            var chip = Find(panel, "hex:1")!.Bounds;
            var point = new PointF(chip.X + chip.Width / 2f, chip.Y + chip.Height / 2f);
            host.HandleEvent(new OverlayEvent(OverlayEventKind.Down, point, 1));
            host.HandleEvent(new OverlayEvent(OverlayEventKind.Up, point, 1));
        }

        // Typed text comes back to the field.
        ClickHexInVr();
        CheckEqual(requests.Count, 1, "A VR press on the hex field asks for the keyboard");
        CheckEqual(requests[0].Field, "Hex color", "The request names the field");
        CheckEqual(requests[0].MaxLength, 7, "The request has the max length");
        host.HandleEvent(new OverlayEvent(OverlayEventKind.KeyboardDone, null, 0, "00FF00"));
        CheckEqual(settings.AccentColor1, 0x00FF00, "The keyboard text reaches the panel");

        // Closed without text: typing ends, the colour stays, the field can be selected again.
        ClickHexInVr();
        host.HandleEvent(new OverlayEvent(OverlayEventKind.KeyboardClosed, null, 0));
        CheckEqual(settings.AccentColor1, 0x00FF00, "A closed keyboard changes nothing");
        ClickHexInVr();
        CheckEqual(requests.Count, 3, "After a closed keyboard the field asks again");
        host.HandleEvent(new OverlayEvent(OverlayEventKind.KeyboardClosed, null, 0));

        // A stray keyboard event while none is open is ignored.
        host.HandleEvent(new OverlayEvent(OverlayEventKind.KeyboardDone, null, 0, "FF0000"));
        CheckEqual(settings.AccentColor1, 0x00FF00, "A keyboard answer nobody asked for is ignored");

        // The keyboard could not open: the field ends typing and the panel says so (on the next tick).
        opens = false;
        ClickHexInVr();
        host.Tick(.01);
        CheckEqual(panel.MessageForTest, ConfigPanel.HexKeyboardFailed, "A keyboard that cannot open shows the message");
        opens = true;
        ClickHexInVr();
        CheckEqual(requests.Count, 5, "After a failed open the field asks again");
    }

    private static void TestWiringManifest()
    {
        string manifestPath = Path.Combine(AppContext.BaseDirectory, "SteamVR", "app.vrmanifest");
        Check(File.Exists(manifestPath), "The app manifest is next to the exe");
        if (!File.Exists(manifestPath)) return;
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var app = document.RootElement.GetProperty("applications")[0];
        CheckEqual(app.GetProperty("app_key").GetString(), OpenVr.AppKey, "The manifest app key is the one the overlays use");
        CheckEqual(app.GetProperty("arguments").GetString(), "--steamvr", "SteamVR starts the app with --steamvr, so a second start stays silent");
        Check(app.GetProperty("is_dashboard_overlay").GetBoolean(), "The manifest says dashboard overlay");
        string manifestFolder = Path.GetDirectoryName(manifestPath)!;
        string binary = Path.GetFullPath(Path.Combine(manifestFolder, app.GetProperty("binary_path_windows").GetString()!));
        CheckEqual(Path.GetFileName(binary), "OVR Basics.exe", "The manifest starts the exe by its name");
        CheckEqual(Path.GetDirectoryName(binary), Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar), "The exe sits one folder above SteamVR");
        Check(File.Exists(Path.Combine(manifestFolder, app.GetProperty("action_manifest_path").GetString()!)), "The action manifest of the app manifest exists");
        Check(File.Exists(InterfaceStyle.LogoPath), "The dashboard icon file is next to the manifest");
    }
}
