// MainWindow: the app's desktop window. Fixed like the one of OVR Space Control (not resizable, no maximize, client 822 x 566, scaled with the DPI): its client area shows the config panel picture stretched over it;
// a UI timer drives AppServices.Tick; the tray icon (Open and Quit) is used by the Close to tray, Minimize to tray and Start minimized settings.
using System.Diagnostics;

namespace OvrBasics;

internal sealed partial class MainWindow : Form
{
    /// <summary>The UI timer period in milliseconds (the same 10 ms as OVR Space Control).</summary>
    private const int TimerMs = 10;
    /// <summary>The client area at 100 % DPI (the same as OVR Space Control); AutoScaleMode.Dpi scales it on a larger display scale.</summary>
    internal const int ClientWidth = 822, ClientHeight = 566;
    private readonly AppServices services;
    private readonly PanelView view;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = TimerMs };
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip trayMenu = new()
    {
        BackColor = InterfaceStyle.Card,
        ForeColor = InterfaceStyle.Text,
        Padding = new Padding(5),
        ShowImageMargin = false,
        Renderer = new TrayMenuRenderer()
    };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Icon appIcon = AppIcon.CreateIcon();
    private bool quitting, shown;
    private double lastSeconds;

    public MainWindow(AppServices? services = null)
    {
        this.services = services ?? new AppServices();
        Text = "OVR Basics";
        Icon = appIcon;
        BackColor = InterfaceStyle.Background;
        ForeColor = InterfaceStyle.Text;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(ClientWidth, ClientHeight);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        if (this.services.Store.Current.StartMinimized) WindowState = FormWindowState.Minimized;
        view = new PanelView(this.services.Panel) { Dock = DockStyle.Fill };
        Controls.Add(view);
        this.services.Panel.BrowseRequested += BrowseForProgram;
        this.services.Panel.IconBrowseRequested += BrowseForIcon;

        tray.Text = "OVR Basics";
        tray.Icon = appIcon;
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += (_, _) => RestoreFromTray();
        trayMenu.Items.Add(new ToolStripMenuItem("Open OVR Basics", null, (_, _) => RestoreFromTray()) { Padding = new Padding(12, 6, 12, 6) });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => Quit()) { Padding = new Padding(12, 6, 12, 6), ForeColor = Color.FromArgb(255, 133, 141) });

        Shown += (_, _) =>
        {
            shown = true;
            if (this.services.Store.Current.StartMinimized && this.services.Store.Current.MinimizeToTray) HideToTray(); // started minimized: straight into the tray
        };
        Resize += (_, _) =>
        {
            if (shown && this.services.Store.Current.MinimizeToTray && WindowState == FormWindowState.Minimized) HideToTray();
        };
        timer.Tick += (_, _) => TimerTick();
        timer.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InterfaceStyle.MatchTitleBar(Handle);
    }

    private void TimerTick()
    {
        double now = clock.Elapsed.TotalSeconds;
        double seconds = now - lastSeconds;
        lastSeconds = now;
        bool changed = services.Tick(seconds); // true also when the dashboard drew the picture (the window did not see NeedsRedraw then)
        if (services.QuitRequested) { Quit(); return; }
        if (Visible && (changed || services.Panel.NeedsRedraw)) view.Invalidate();
    }

    /// <summary>"Browse" of a Program button: a file dialog; the chosen path goes back to the panel, which checks it and stores it.</summary>
    private void BrowseForProgram(string buttonId)
    {
        using var dialog = new OpenFileDialog { Title = "Choose a program or file", CheckFileExists = true, Filter = "Programs and shortcuts|*.exe;*.lnk;*.bat;*.cmd|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) services.Panel.SetProgramPath(buttonId, dialog.FileName);
    }

    /// <summary>"Add image" of the Button icon page: a file dialog; the chosen file goes back to the panel, which imports it.</summary>
    private void BrowseForIcon(string buttonId)
    {
        using var dialog = new OpenFileDialog { Title = "Pick an image", CheckFileExists = true, Filter = "Images and programs|*.png;*.jpg;*.jpeg;*.bmp;*.ico;*.exe" };
        if (dialog.ShowDialog(this) == DialogResult.OK) services.Panel.SetIconFromFile(buttonId, dialog.FileName);
    }

    private void HideToTray()
    {
        tray.Visible = true;
        Hide();
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        tray.Visible = false;
    }

    /// <summary>A second launch asks the running copy to come to the front (called on a thread-pool thread).</summary>
    public void ShowFromSecondLaunch()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(RestoreFromTray); }
        catch (InvalidOperationException) { } // the window is closing
    }

    private void Quit()
    {
        quitting = true;
        Close();
    }

    /// <summary>The close button hides the window to the tray only with Close to tray on (off = it quits the app); Quit in the tray menu and every other reason really close.</summary>
    internal static bool HidesToTray(bool closeToTray, bool quitting, CloseReason reason) => closeToTray && !quitting && reason == CloseReason.UserClosing;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (HidesToTray(services.Store.Current.CloseToTray, quitting, e.CloseReason))
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        base.OnFormClosing(e);
        timer.Stop();
        tray.Visible = false;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        timer.Dispose();
        tray.Dispose();
        trayMenu.Dispose();
        services.Dispose();
        appIcon.Dispose();
    }

    // Keys go to the panel (typing in a text field, recording a shortcut); what it uses is swallowed.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (services.Panel.KeyDown(e.KeyData)) e.Handled = e.SuppressKeyPress = true;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (services.Panel.KeyPress(e.KeyChar)) e.Handled = true;
    }
}
