// VrCheck: the command line tools that talk to a live SteamVR without starting the app.
//   --vr-check                      connect WITHOUT adding the manifest and run every OpenVR call the app makes once; the report goes to stdout and vr-check.txt next to the exe.
//   --unregister-manifest <path>    connect (no overlays, no manifest add), RemoveApplicationManifest(path), report the code, exit. --unregister: this exe's own manifest.
// The only way to validate the interop slots without a person in the headset. Exit code 0 = no errors.
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace OvrBasics;

internal static class VrCheck
{
    private const string ReportName = "vr-check.txt";
    private const int SmoothScrollFlag = 131072;

    // ---- Report ----

    /// <summary>Writes every line to stdout and (flushed at once, so a crash keeps what came before) to the report file.</summary>
    private sealed class Report : IDisposable
    {
        private readonly StreamWriter? file;
        public int Errors { get; private set; }

        public Report()
        {
            try { file = new StreamWriter(Path.Combine(AppContext.BaseDirectory, ReportName), false, new UTF8Encoding(false)) { AutoFlush = true }; }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("Could not write " + ReportName + ": " + exception.Message); }
        }

        public void Line(string text)
        {
            Console.WriteLine(text);
            file?.WriteLine(text);
        }

        public void Fail(string text)
        {
            Errors++;
            Line("ERROR " + text);
        }

        /// <summary>Runs one call; an exception (the OpenVR calls throw with the SteamVR error code in the text) is reported, not swallowed. True when it did not throw.</summary>
        public bool Step(string name, Action action)
        {
            try
            {
                action();
                Line("ok    " + name);
                return true;
            }
            catch (Exception exception)
            {
                Fail($"{name}: {exception.GetType().Name}: {exception.Message}");
                return false;
            }
        }

        public int Finish()
        {
            Line(Errors == 0 ? "RESULT: no errors" : $"RESULT: {Errors} error(s)");
            return Errors == 0 ? 0 : 1;
        }

        public void Dispose() => file?.Dispose();
    }

    private sealed class InertKeys : IKeySender
    {
        public bool Send(KeyCombo combo, out string? error) { error = "keys are off in --vr-check"; return false; }
    }

    private sealed class InertLauncher : IProgramLauncher
    {
        public bool Start(string path, string args, out string? error) { error = "programs are off in --vr-check"; return false; }
    }

    // ---- --unregister-manifest ----

    public static int Unregister(string? manifestPath)
    {
        using var report = new Report();
        string path = Path.GetFullPath(manifestPath ?? OpenVr.OwnManifestPath);
        if (!OpenVr.SessionRunning()) { report.Fail("SteamVR (vrserver + vrmonitor) is not running"); return report.Finish(); }
        if (!OpenVr.TryConnect(out var vr, out string status, OpenVrSetup.Bare)) { report.Fail("Could not connect: " + status); return report.Finish(); }
        using (vr)
        {
            int code = -1;
            if (!report.Step("RemoveApplicationManifest", () => code = vr!.RemoveManifest(path))) return report.Finish();
            string result = $"RemoveApplicationManifest({path}) = {code} ({vr!.ApplicationErrorName(code)})";
            if (code == 0) report.Line(result); else report.Fail(result);
            report.Line($"{OpenVr.AppKey} installed now: {(vr.IsAppInstalled() ? "yes, binary " + vr.ApplicationBinaryPath(OpenVr.AppKey, out _) : "no")}");
            return report.Finish();
        }
    }

    // ---- --vr-check ----

    public static int Run()
    {
        using var report = new Report();
        report.Line($"OVR Basics vr-check {DateTime.Now:s}  exe={Environment.ProcessPath}");
        if (!OpenVr.SessionRunning()) { report.Line("connected: no"); report.Fail("SteamVR (vrserver + vrmonitor) is not running"); return report.Finish(); }
        if (!OpenVr.TryConnect(out var vr, out string status, OpenVrSetup.NoManifest)) { report.Line("connected: no"); report.Fail(status); return report.Finish(); }
        report.Line("connected: yes");
        IReadOnlyList<DeviceBattery> devices = [];
        using var link = new OpenVrLink { NeverConnect = true };
        string temporary = Path.Combine(Path.GetTempPath(), "ovrbasics-vrcheck-" + Guid.NewGuid().ToString("N"), "settings.json");
        var store = new SettingsStore(new SettingsFile(temporary)); // does not exist: default settings, nothing is ever saved
        try
        {
            link.Adopt(vr!); // the link owns the connection from here (it is closed by the link)
            Registration(report, vr!);
            devices = Devices(report, vr!);
            OverlayPass(report, vr!, store.Current, devices);
            WatchHostPhase(report, link, store);
            DashboardPhase(report, link, store);
        }
        finally
        {
            link.Dispose();
            report.Line("disconnected");
            try { Directory.Delete(Path.GetDirectoryName(temporary)!, true); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
        return report.Finish();
    }

    private static void Registration(Report report, OpenVr vr)
    {
        report.Line("-- registration (read only)");
        report.Line("input actions: " + (vr.InputError ?? "loaded"));
        report.Step("GetApplicationCount / GetApplicationKeyByIndex / BinaryPath of the known apps", () =>
        {
            foreach (var (key, binary) in vr.InstalledApplications(30)) report.Line($"  app {key}: {binary ?? "-"}");
        });
        report.Step("IsApplicationInstalled / GetApplicationPropertyString(BinaryPath)", () =>
        {
            bool installed = vr.IsAppInstalled();
            string? binary = vr.ApplicationBinaryPath(OpenVr.AppKey, out int error);
            report.Line($"{OpenVr.AppKey}: installed={installed}, binary={binary ?? "-"} (error {error} {vr.ApplicationErrorName(error)}), error name of 0 = {vr.ApplicationErrorName(0)}");
            report.Line("this exe: " + Environment.ProcessPath + ", stale manifest by rule: " + (OpenVr.StaleManifestPath(binary, Environment.ProcessPath) ?? "none"));
        });
    }

    private static IReadOnlyList<DeviceBattery> Devices(Report report, OpenVr vr)
    {
        report.Line("-- devices");
        IReadOnlyList<DeviceBattery> devices = [];
        report.Step("ReadBatteries", () => devices = vr.ReadBatteries());
        report.Line($"hmd present: {(devices.Any(d => d.Class == DeviceClass.Headset) ? "yes" : "no")}   devices (headset, controllers, trackers): {devices.Count}");
        foreach (var d in devices)
        {
            report.Line($"  #{d.Index} {d.Class} role={d.Role} serial='{d.Serial}' model='{d.Model}' battery={(d.ProvidesBattery ? d.Percent + "%" : "none")} charging={d.IsCharging}");
            if (d.Percent is < 0 or > 100) report.Fail($"device {d.Index}: battery percent {d.Percent} outside 0..100");
            if (!Readable(d.Serial) || !Readable(d.Model)) report.Fail($"device {d.Index}: serial or model is not readable text");
            if (!Enum.IsDefined(d.Class)) report.Fail($"device {d.Index}: implausible class {d.Class}");
        }
        foreach (var hand in new[] { Hand.Left, Hand.Right })
        {
            uint index = uint.MaxValue;
            bool aim = false;
            report.Step($"{hand}: HandIndex / TryAimPose / HandPose / Haptic", () =>
            {
                index = vr.HandIndex(hand);
                aim = vr.TryAimPose(hand, out _);
                var pose = vr.HandPose(hand);
                report.Line($"  {hand} hand index={(index == uint.MaxValue ? "none" : index.ToString())} aim pose valid={aim} raw pose tracked={pose.Tracked}" + (pose.Tracked && !Finite(pose.Matrix) ? " NOT FINITE" : ""));
                if (pose.Tracked && !Finite(pose.Matrix)) report.Fail($"{hand} pose has NaN or infinity");
                report.Line($"  {hand} click haptic (zero strength): code {vr.Haptic(hand, 0f, 0f, 0f)}");
            });
        }
        report.Step("HeadPose", () =>
        {
            var head = vr.HeadPose();
            report.Line($"  head pose valid={head.Tracked} (result {head.TrackingResult})" + (head.Tracked && !Finite(head.Matrix) ? " NOT FINITE" : ""));
            if (head.Tracked && !Finite(head.Matrix)) report.Fail("head pose has NaN or infinity");
        });
        return devices;
    }

    private static bool Readable(string text) => text.All(c => !char.IsControl(c) && c != '\uFFFD');

    private static bool Finite(Matrix34 m) => WatchPose.ToArray(m).All(float.IsFinite);

    /// <summary>Copies the bitmap's pixels as BGRA bytes (what UploadOverlay takes).</summary>
    private static byte[] Pixels(Bitmap bitmap)
    {
        var bytes = new byte[bitmap.Width * bitmap.Height * 4];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < bitmap.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * bitmap.Width * 4, bitmap.Width * 4);
        }
        finally { bitmap.UnlockBits(data); }
        return bytes;
    }

    /// <summary>The watch overlays made by hand, call by call as WatchHost makes them: flat (the default bend) and a 35 % bend (7 strips).</summary>
    private static void OverlayPass(Report report, OpenVr vr, AppSettings settings, IReadOnlyList<DeviceBattery> devices)
    {
        var info = new WatchInfoState(DateTime.Now, WatchHost.BuildChips(devices));
        WatchLayout? layout = null;
        byte[] pixels = [];
        int pixelWidth = 0, pixelHeight = 0;
        report.Line("-- watch overlays (by hand)");
        report.Step("WatchLayout.Create", () => layout = WatchLayout.Create(settings, info));
        if (layout is null) return;
        if (layout.IsEmpty)
        {
            report.Line("  nothing is shown on the watch (no grid, clock or battery chip): no overlay is made, as in the app");
            return;
        }
        report.Step("WatchRender.Render", () =>
        {
            var size = layout.UploadSize;
            using var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            InterfaceStyle.SetAccent(settings.AccentColor1, settings.AccentColor2);
            WatchRender.Render(bitmap, layout, settings, info, new WatchRenderState());
            (pixels, pixelWidth, pixelHeight) = (Pixels(bitmap), size.Width, size.Height);
        });
        if (pixels.Length == 0) return;
        report.Line($"  texture {layout.TextureSize.Width}x{layout.TextureSize.Height}, upload {pixelWidth}x{pixelHeight}, {layout.Slots.Count} buttons");

        float width = WatchHost.WorldWidth(settings.WatchSizePercent, layout);
        float height = width * layout.TextureSize.Height / layout.TextureSize.Width;
        float opacity = WatchFade.Opacity(WatchFade.BaseOpacity(settings.WatchTransparency, WatchFade.LimitPointed(settings.WatchPointedTransparency, settings.WatchTransparency), 0), 1);
        var watchHand = settings.WatchHand == WatchHand.Left ? Hand.Left : Hand.Right;
        uint device = vr.HandIndex(watchHand);
        if (device == uint.MaxValue) device = devices.Where(d => d.Class == DeviceClass.Controller).Select(d => d.Index).DefaultIfEmpty(uint.MaxValue).First();

        foreach (int bend in new[] { settings.WatchBendPercent, 35 }.Distinct())
        {
            var strips = WatchBend.Build(width, height, bend, settings.WatchBendAxis);
            report.Line($"  bend {bend} %: {strips.Count} strip(s), world size {width:0.000} x {height:0.000} m, alpha {opacity:0.00}");
            var handles = new List<ulong>();
            try
            {
                if (!report.Step("CreateOverlay x" + strips.Count, () => { for (int i = 0; i < strips.Count; i++) handles.Add(vr.CreateOverlay(".watch" + i, "OVR Basics watch")); })) continue;
                report.Step("SetOverlayWidth", () => { for (int i = 0; i < handles.Count; i++) vr.SetOverlayWidth(handles[i], strips[i].WidthMeters); });
                report.Step("SetOverlayTextureBounds", () => { for (int i = 0; i < handles.Count; i++) vr.SetOverlayTextureBounds(handles[i], strips[i].UMin, strips[i].VMin, strips[i].UMax, strips[i].VMax); });
                report.Step("SetOverlaySortOrder", () => handles.ForEach(h => vr.SetOverlaySortOrder(h, 1)));
                report.Step("SetOverlayAlpha", () => handles.ForEach(h => vr.SetOverlayAlpha(h, opacity)));
                if (device != uint.MaxValue)
                    report.Step($"SetOverlayTransformTrackedDeviceRelative (device {device})", () =>
                    {
                        var relative = WatchPose.DefaultPose(settings.WatchHand);
                        for (int i = 0; i < handles.Count; i++) vr.SetOverlayTransformTrackedDeviceRelative(handles[i], device, WatchPose.Multiply(relative, strips[i].Local));
                    });
                else
                    report.Step("SetOverlayTransformAbsolute (no controller)", () => vr.SetOverlayTransformAbsolute(handles[0], Matrix34.Identity));
                report.Step("UploadOverlayGroup", () => vr.UploadOverlayGroup(handles, pixels, pixelWidth, pixelHeight));
                report.Line($"  picture path: {(vr.UsesSharedTexture(handles[0]) ? "shared D3D11 texture" : "raw pixel fallback")}" + (vr.SharedTextureError is { } why ? " (" + why + ")" : ""));
                report.Step("ShowOverlay", () => handles.ForEach(vr.ShowOverlay));
                report.Step("HideOverlay", () => handles.ForEach(vr.HideOverlay));
                LaserCalls(report, vr, handles[0]);
            }
            finally
            {
                report.Step("DestroyOverlay", () => handles.ForEach(vr.DestroyOverlay));
            }
        }
        GrabPadCheck(report, vr, width, height);
    }

    /// <summary>The two laser calls on one strip: hover target (expected False, nothing points at it) and a zero-strength haptic pulse. Neither may throw.</summary>
    private static void LaserCalls(Report report, OpenVr vr, ulong strip)
    {
        try { report.Line("  hover target: " + vr.IsHoverTarget(strip)); }
        catch (Exception exception) { report.Line("  hover target: error " + exception.Message); }
        try { vr.LaserHaptic(strip, 0f, 0f, 0f); report.Line("  laser haptic: ok"); }
        catch (Exception exception) { report.Line("  laser haptic: error " + exception.Message); }
    }

    /// <summary>Makes the invisible grab pad (128 px wide, every pixel alpha 12) the way WatchHost does, then destroys it.</summary>
    private static void GrabPadCheck(Report report, OpenVr vr, float width, float height)
    {
        ulong pad = 0;
        try
        {
            var (padWidth, padHeight) = WatchHost.PadSizeFor(width, height);
            var texture = WatchHost.PadTextureFor(padWidth, padHeight);
            var pixels = new byte[texture.Width * texture.Height * 4];
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = WatchHost.PadPixelAlpha;
            pad = vr.CreateOverlay(".watchpad", "OVR Basics watch grab area");
            vr.SetOverlayWidth(pad, padWidth);
            vr.SetOverlayAlpha(pad, 1);
            vr.SetOverlaySortOrder(pad, 0);
            vr.EnableWatchLaser(pad, texture);
            vr.UploadOverlay(pad, pixels, texture.Width, texture.Height);
            report.Line("  grab pad: ok");
        }
        catch (Exception exception) { report.Line("  grab pad: error " + exception.Message); }
        finally
        {
            try { if (pad != 0) vr.DestroyOverlay(pad); } catch (Exception) { }
        }
    }

    /// <summary>The real WatchHost for about 2 s (it creates the overlays itself when a watch controller is tracked). A call that throws drops the connection through the link: the exception is reported.</summary>
    private static void WatchHostPhase(Report report, OpenVrLink link, SettingsStore store)
    {
        report.Line("-- WatchHost.Tick for 2 s");
        var host = new WatchHost(link, store, new WatchActions(new InertKeys(), new InertLauncher()));
        try
        {
            int ticks = 0;
            long end = AppClock.Ms + 2000;
            while (AppClock.Ms < end && link.Vr is not null)
            {
                host.Tick(.016);
                ticks++;
                Thread.Sleep(16);
            }
            if (link.LastFailure is { } failure) report.Fail($"WatchHost.Tick (tick {ticks}): {failure.GetType().Name}: {failure.Message}");
            else report.Line($"ok    WatchHost.Tick x{ticks}" + (host.LastActionError is { } action ? ", action error: " + action : ""));
        }
        finally { host.Dispose(); }
    }

    private static void DashboardPhase(Report report, OpenVrLink link, SettingsStore store)
    {
        report.Line("-- dashboard overlay");
        var vr = link.Vr;
        if (vr is null)
        {
            if (!OpenVr.TryConnect(out vr, out string status, OpenVrSetup.NoManifest)) { report.Fail("reconnect for the dashboard failed: " + status); return; }
            link.Adopt(vr!);
        }
        using var panel = new ConfigPanel(store, link);
        ulong handle = 0, icon = 0;
        try
        {
            report.Step("CreateDashboardOverlay", () => (handle, icon) = vr!.CreateDashboardOverlay("OVR Basics"));
            if (handle == 0) return;
            report.Step("SetOverlayMouseInput", () => vr!.SetOverlayMouseInput(handle, true, new Size(ConfigPanel.Width, ConfigPanel.Height)));
            report.Step("SetOverlayWidth", () => vr!.SetOverlayWidth(handle, DashboardHost.WidthMeters));
            report.Step("SetOverlayFlag(smooth scroll)", () => vr!.SetOverlayFlag(handle, SmoothScrollFlag, true));
            report.Step("UploadOverlay (panel picture)", () =>
            {
                var picture = panel.Render();
                vr!.UploadOverlay(handle, Pixels(picture), picture.Width, picture.Height);
            });
            report.Line($"  picture path: {(vr!.UsesSharedTexture(handle) ? "shared D3D11 texture" : "raw pixel fallback")}" + (vr.SharedTextureError is { } why ? " (" + why + ")" : ""));
            report.Step("DashboardVisible / IsActiveDashboardOverlay / PollOverlayEvents", () =>
            {
                bool visible = vr.DashboardVisible, active = vr.IsActiveDashboardOverlay(handle);
                var events = new List<OverlayEvent>();
                vr.PollOverlayEvents(handle, ConfigPanel.Height, events);
                report.Line($"  dashboard visible={visible}, this page active={active}, events={events.Count}");
            });
            if (icon != 0) report.Line($"  dashboard icon from file: {(vr.TrySetOverlayImageFromFile(icon, InterfaceStyle.LogoPath) ? "ok" : "failed (cosmetic, retried by the app)")}");
        }
        finally
        {
            report.Step("DestroyOverlay (dashboard)", () => { vr!.DestroyOverlay(icon); vr.DestroyOverlay(handle); });
        }
    }
}
