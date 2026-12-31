// AppServices: everything the app owns besides its window: settings, the SteamVR link, the key sender, the program launcher, the button actions and the config panel.
// One Tick drives all of it from the UI timer. The VR watch (WatchHost) and the dashboard overlay (DashboardHost) are wired to the panel here.
using System.Collections.Concurrent;

namespace OvrBasics;

internal sealed class AppServices : IDisposable
{
    private readonly ConcurrentQueue<string> keyErrors = new();

    public SettingsStore Store { get; }
    public OpenVrLink Link { get; } = new();
    public Win32KeySender Keys { get; } = new();
    public Win32ProgramLauncher Programs { get; } = new();
    public WatchActions Actions { get; }
    public ConfigPanel Panel { get; }

    /// <summary>Raised when SteamVR asked the app to quit.</summary>
    public bool QuitRequested => Link.QuitRequested;

    /// <summary><paramref name="file"/> null = settings.json in the app folder (next to the exe).</summary>
    /// <param name="offline">Self tests: never connect to SteamVR, even when it runs.</param>
    public AppServices(SettingsFile? file = null, bool offline = false)
    {
        Link.NeverConnect = offline;
        Store = new SettingsStore(file ?? SettingsFile.ForAppFolder());
        Store.CleanUpIcons(); // own icon images no button uses any more; only after a clean load of the file (Program runs the one-time copy from %APPDATA% before this)
        Actions = new WatchActions(Keys, Programs);
        Panel = new ConfigPanel(Store, Link);
        Keys.Failed += keyErrors.Enqueue; // raised on the sender's worker thread: shown from Tick
        InterfaceStyle.SetAccent(Store.Current.AccentColor1, Store.Current.AccentColor2);
        Watch = new WatchHost(Link, Store, Actions);
        Dashboard = new DashboardHost(Link, Panel);
        Panel.SettingsChanged += Watch.Invalidate;
        Watch.SettingsChangedByWatch += Panel.Invalidate;
        Panel.ResetPoseRequested += Watch.ResetPose;
        Panel.TestRequested += TestButton;
        Panel.BindingsRequested += OpenBindings;
        Watch.IsButtonBusy = Panel.IsEditingProgram; // a half-typed program path never runs from the watch
        Panel.AutoLaunchGet = GetAutoLaunch;
        Panel.AutoLaunchSet = SetAutoLaunch;
        // Switched off while a read is still running: that read must not start an adb server any more.
        var adbClient = new AdbClient(findAdb: () => Store.Current.AdbControllerBattery ? AdbLocator.Find(Store.Current.AdbPath) : null);
        Adb = new AdbMonitor(() => adbClient.Read());
        Watch.AdbSnapshotGet = () => Adb.Snapshot;
        Panel.AdbSnapshotGet = () => Adb.Snapshot;
        Link.Changed += OnLinkChanged;
    }

    public WatchHost Watch { get; }
    public DashboardHost Dashboard { get; }
    /// <summary>The optional controller battery readout over ADB (idle while the setting is off).</summary>
    public AdbMonitor Adb { get; }

    /// <summary>The "Test" button of the Hotkeys tab: runs the button once like a press on the watch and shows what happened in the panel's message line.</summary>
    private void TestButton(string buttonId)
    {
        if (Store.Current.Buttons.FirstOrDefault(b => b.Id == buttonId) is not { } button) return;
        var result = Actions.Execute(button);
        Panel.ShowMessage(result.Ok ? TestDoneText(button) : result.Error ?? "Could not run the button", error: !result.Ok);
        if (result.SettingsChanged) Panel.NotifySettingsChanged(); // a toggle flipped
    }

    /// <summary>What a successful Test did, in words: the shortcut sent, the program started, or the toggle's new state (read after the press, so ToggleOn is the new state).</summary>
    internal static string TestDoneText(WatchButton button)
    {
        switch (button.Kind)
        {
            case ButtonKind.KeyCombo:
                return $"Sent {ConfigPanel.ShownCombo(button.Combo)}.";
            case ButtonKind.Program:
                return $"Started \"{button.Label}\".";
            default:
                string sent = button.ToggleOn || string.IsNullOrWhiteSpace(button.OffCombo) ? button.Combo : button.OffCombo;
                string state = $"\"{button.Label}\" is now {(button.ToggleOn ? "lit" : "off")}.";
                return string.IsNullOrWhiteSpace(sent) ? $"No shortcut is set, so nothing was sent. {state}" : $"Sent {ConfigPanel.ShownCombo(sent)}. {state}";
        }
    }

    /// <summary>The footer "Controller bindings" tile: SteamVR's binding screen of this app (it opens in the desktop SteamVR window).</summary>
    private void OpenBindings()
    {
        try { Link.Vr?.OpenBindings(); }
        catch (Exception exception)
        {
            Link.ReportFailure(exception);
            Panel.ShowMessage("Could not open the controller bindings: " + exception.Message, error: true);
        }
    }

    private bool? autoLaunch; // SteamVR's auto-launch flag of this app; read once per connection (null = not read yet), so drawing the Look page makes no OpenVR call

    /// <summary>Connected: the panel preview shows the watch's real clock and batteries (SteamVR offline: the panel's sample data). The auto-launch flag is read again.</summary>
    private void OnLinkChanged(OpenVr? connection)
    {
        autoLaunch = null;
        Panel.LiveInfo = connection is null ? null : () => Watch.CurrentInfo;
        Panel.Invalidate();
    }

    private bool GetAutoLaunch()
    {
        if (autoLaunch is { } known) return known;
        bool read = false;
        try { read = Link.Vr?.GetAutoLaunch() ?? false; }
        catch (Exception exception) { Link.ReportFailure(exception); }
        return (autoLaunch = read).Value;
    }

    private void SetAutoLaunch(bool enabled)
    {
        try
        {
            Link.Vr?.SetAutoLaunch(enabled);
            autoLaunch = enabled;
        }
        catch (Exception exception)
        {
            autoLaunch = null;
            Link.ReportFailure(exception);
            Panel.ShowMessage("Could not change Start with SteamVR: " + exception.Message, error: true);
        }
        Panel.Invalidate();
    }

    private string? shownActionError;

    /// <summary>One step of the app (UI thread): link, settings saver, panel animation. Returns true when the panel picture changed.</summary>
    public bool Tick(double seconds)
    {
        Link.Tick();
        Store.Tick();
        Adb.SetEnabled(Store.Current.AdbControllerBattery);
        while (keyErrors.TryDequeue(out string? error))
        {
            Panel.ShowMessage(error, error: true);
            Watch.ShowSendFailed();
        }
        Watch.Tick(seconds);
        Panel.WatchStatus = Watch.StatusText; // shown in the footer message line while the user moves the watch in VR
        if (Watch.LastActionError != shownActionError)
        {
            shownActionError = Watch.LastActionError;
            if (shownActionError is not null) Panel.ShowMessage(shownActionError, error: true);
        }
        // The dashboard may draw the panel picture itself (Render clears the dirty flags): its result tells the desktop window to repaint too.
        bool drawnByDashboard = Dashboard.Tick(seconds);
        return Panel.Tick(seconds) | drawnByDashboard;
    }

    public void Dispose()
    {
        Link.Changed -= OnLinkChanged;
        Adb.Dispose();
        Dashboard.Dispose();
        Watch.Dispose();
        Store.Flush();
        Keys.Dispose();
        Link.Dispose();
        Panel.Dispose();
    }
}
