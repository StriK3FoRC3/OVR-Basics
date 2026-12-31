// ConfigPanel page "Settings" (the fourth tab, right of Look): cards of rows, "Startup and window", "Look and reset" and, under that one, "Quest controllers" (optional battery over ADB).
// The Settings tab is lit while the page or its Accent color sub-page is open; Escape and another tab leave it.
using System.Reflection;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private const int SettingsCardTop = 190;
    internal static readonly Rectangle SettingsLeftCard = new(ContentLeft, SettingsCardTop, 544, CardHeightFor(5)),
        SettingsRightCard = new(ContentLeft + 556, SettingsCardTop, 544, CardHeightFor(3));
    /// <summary>The footer tile "Controller bindings" (the status pill and the message line sit right of it).</summary>
    internal static readonly Rectangle FooterBindings = new(ContentLeft, FooterTop, 232, FooterHeight);

    internal const string ResetAllHint = "Click again: everything resets, buttons too.";

    /// <summary>The page the Settings page returns to (the tab page that was open when it was opened).</summary>
    private PanelPage settingsReturn = PanelPage.Layout;

    /// <summary>"Quest controllers": under the right card, same x and width.</summary>
    internal static readonly Rectangle SettingsAdbCard = new(SettingsRightCard.X, SettingsRightCard.Bottom + 12, SettingsRightCard.Width, CardHeightFor(2));

    /// <summary>The host supplies the newest ADB read for the status line of "Battery over ADB" (null = none yet).</summary>
    public Func<AdbSnapshot>? AdbSnapshotGet { get; set; }
    private AdbSnapshot? shownAdb;

    /// <summary>The footer "Controller bindings" tile was pressed: the host opens SteamVR's binding screen of this app.</summary>
    public event Action? BindingsRequested;

    /// <summary>True while the Settings page or the Accent color page under it is open.</summary>
    internal bool SettingsOpen => Page is PanelPage.Settings or PanelPage.Accent;

    /// <summary>The Settings tab: opens the page; on the page it does nothing; on the Accent color page it goes back to the page.</summary>
    private void OpenSettings()
    {
        if (Page == PanelPage.Settings) return;
        if (Page == PanelPage.Accent) ShowPage(PanelPage.Settings);
        else
        {
            settingsReturn = Page is PanelPage.Shortcut or PanelPage.Icon ? PanelPage.Buttons : Page;
            ShowPage(PanelPage.Settings);
        }
    }

    private void CloseSettings() => ShowPage(settingsReturn);

    private void BindingsClicked()
    {
        BindingsRequested?.Invoke();
        if (pressInVr) ShowMessage("Controller bindings open on the desktop.");
    }

    private void DrawPageSettings(Graphics g)
    {
        pageKeyDown = key =>
        {
            if ((key & Keys.KeyCode) != Keys.Escape) return false;
            CloseSettings();
            return true;
        };
        Text(g, "Settings", new Rectangle(ContentLeft + 4, ContentTop, 300, 46), 26, InterfaceStyle.Heading, bold: true, middle: true, minSize: 26);

        Card(g, SettingsLeftCard, "Startup and window", GlassIcon.Window);
        var card = SettingsLeftCard;
        DrawAutoLaunchRow(g, Row(card, 0));
        SwitchRow(g, Row(card, 1), "Close to tray", S.CloseToTray, () => Apply(() => S.CloseToTray = !S.CloseToTray));
        SwitchRow(g, Row(card, 2), "Minimize to tray", S.MinimizeToTray, () => Apply(() => S.MinimizeToTray = !S.MinimizeToTray));
        SwitchRow(g, Row(card, 3), "Start minimized", S.StartMinimized, () => Apply(() => S.StartMinimized = !S.StartMinimized));
        var trayHint = Row(card, 4);
        Text(g, "Tray: the icon by the taskbar clock.", new(trayHint.X + 4, trayHint.Y, trayHint.Width - 8, trayHint.Height), 18, InterfaceStyle.Muted, middle: true, minSize: 18);

        Card(g, SettingsRightCard, "Look and reset", GlassIcon.Palette);
        card = SettingsRightCard;
        ChoiceRow(g, Row(card, 0), "Accent color", "Choose color", OpenAccentPage, link: true, swatch: S.AccentColor1);
        ButtonTile(g, Row(card, 1), armed == "reset-all" ? "Click again to reset everything" : "Reset all settings", ResetAllClicked, GlassIcon.Reset, destructive: true);
        var hint = Row(card, 2);
        Text(g, "Also resets your buttons and layout.", new(hint.X + 4, hint.Y, hint.Width - 8, hint.Height), 18, InterfaceStyle.Muted, middle: true, minSize: 18);

        Card(g, SettingsAdbCard, "Quest controllers", GlassIcon.Battery);
        card = SettingsAdbCard;
        SwitchRow(g, Row(card, 0), "Battery over ADB", S.AdbControllerBattery, () => Apply(() => S.AdbControllerBattery = !S.AdbControllerBattery));
        var status = Row(card, 1);
        shownAdb = AdbSnapshotGet?.Invoke();
        Text(g, AdbStatusText(S.AdbControllerBattery, shownAdb, DateTime.UtcNow), new(status.X + 4, status.Y, status.Width - 8, status.Height), 18, InterfaceStyle.Muted, middle: true, minSize: 14);
    }

    /// <summary>The one status line under "Battery over ADB". <paramref name="snapshot"/> null or Off while the switch is on = the first read is still running.</summary>
    internal static string AdbStatusText(bool on, AdbSnapshot? snapshot, DateTime nowUtc)
    {
        if (!on) return "Needs USB debugging on the Quest.";
        switch (snapshot?.Status)
        {
            case AdbStatus.Ok when snapshot!.IsFresh(nowUtc) && (snapshot.Left is not null || snapshot.Right is not null):
                return (snapshot.Left, snapshot.Right) switch
                {
                    ({ } l, { } r) => $"Left {l}%, right {r}%.",
                    ({ } l, null) => $"Left {l}%.",
                    _ => $"Right {snapshot.Right}%."
                };
            case AdbStatus.NoAdb: return "ADB not found on this PC.";
            case AdbStatus.NoHeadset: return "No headset found over ADB.";
            case AdbStatus.Unauthorized: return "Allow USB debugging in the headset.";
            case AdbStatus.NoValues: return "Headset found, no controller values.";
            default: return "Checking...";
        }
    }

    /// <summary>"Start with SteamVR": a switch while SteamVR is connected; offline a dimmed row that says Needs SteamVR (it answers nothing).</summary>
    private void DrawAutoLaunchRow(Graphics g, Rectangle tile)
    {
        const string label = "Start with SteamVR";
        if (link.Vr is null || AutoLaunchGet is null || AutoLaunchSet is null)
        {
            ChoiceRow(g, tile, label, "Needs SteamVR", () => { }, enabled: false);
            return;
        }
        bool on = AutoLaunchGet();
        SwitchRow(g, tile, label, on, () => { AutoLaunchSet(!on); dirty = true; });
    }

    private void ResetAllClicked()
    {
        if (!Confirm("reset-all", ResetAllHint)) return;
        Apply(RestoreAllDefaults);
        ShowMessage("All settings, the buttons and the layout are back to the defaults.");
    }

    /// <summary>Every setting back to a fresh install's value: look, accent, window options, watch pose, info, grid layout and the buttons.</summary>
    private void RestoreAllDefaults()
    {
        var fresh = AppSettings.Defaults();
        foreach (var property in typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (property.CanWrite) property.SetValue(S, property.GetValue(fresh));
        selectedId = null;
    }
}
