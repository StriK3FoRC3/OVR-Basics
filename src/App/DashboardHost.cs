// DashboardHost: the SteamVR dashboard page of the app. Creates the dashboard overlay (and its thumbnail icon) when SteamVR connects (again after a reconnect), uploads the config panel picture
// while this overlay is the open dashboard page and the picture changed, turns the laser events into panel pointer calls, and runs the SteamVR keyboard for the panel's text fields.
// Ported from OVR Space Control (OpenVr.Dashboard.cs, MainWindow.Tick.cs). Never throws out of Tick: a failing OpenVR call drops the connection through the link.
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace OvrBasics;

internal sealed class DashboardHost : IDisposable
{
    /// <summary>The overlay is 1.6 m wide for a 1024 px panel (as in OVR Space Control): the same metres per pixel keeps every element its size in VR.</summary>
    public const float WidthMeters = 1.6f * ConfigPanel.Width / 1024f;
    /// <summary>VROverlayFlags_SendVRSmoothScrollEvents (1 &lt;&lt; 17), the flag OVR Space Control sets on its wrist menu to get ScrollSmooth events.</summary>
    private const int SmoothScrollFlag = 131072;
    /// <summary>The thumbnail icon call can fail while the dashboard starts: it is tried again every 3 s, 10 times in all.</summary>
    private const int IconTries = 10;
    private const long IconRetryMs = 3000;
    /// <summary>A release at this point cancels a press (it is on no control).</summary>
    private static readonly PointF Outside = new(-1, -1);

    private readonly OpenVrLink link;
    private readonly ConfigPanel panel;
    private readonly List<OverlayEvent> events = [];
    private OpenVr? vr; // the connection the handles belong to
    private ulong handle, icon;
    private int iconTries;
    private bool iconSet, wasShown, pressed, keyboardWaiting, keyboardFailed;
    private long nextIconTry;
    private int uploadedVersion = -1;
    private float scrollRest;
    private TextRequest failedRequest;
    private byte[] pixels = [];

    /// <summary>Self-test seam: runs instead of the SteamVR keyboard; true = it opened.</summary>
    internal Func<TextRequest, bool>? KeyboardOpener;

    public DashboardHost(OpenVrLink link, ConfigPanel panel)
    {
        (this.link, this.panel) = (link, panel);
        link.Changed += OnLinkChanged;
        panel.TextInputRequested += OnTextRequested;
    }

    /// <summary>True while the dashboard overlay exists (SteamVR connected and the setup worked).</summary>
    internal bool HasOverlay => handle != 0;

    private void OnLinkChanged(OpenVr? connection)
    {
        // The old connection is gone with its overlays: forget the handles (never call it), start from scratch on the new one.
        handle = icon = 0;
        vr = connection;
        iconSet = false;
        iconTries = 0;
        nextIconTry = 0;
        uploadedVersion = -1;
        wasShown = false;
        scrollRest = 0;
        EndPointer();
        if (keyboardWaiting) { keyboardWaiting = false; panel.SubmitText(null); } // the keyboard went away with SteamVR
    }

    /// <summary>
    /// Call every UI tick (after the link ticked). Does nothing without SteamVR. True when this call drew a new panel picture (the desktop window then repaints too).
    /// </summary>
    public bool Tick(double seconds)
    {
        FlushKeyboardFailure();
        var connection = link.Vr;
        if (!ReferenceEquals(connection, vr)) OnLinkChanged(connection); // a connect or drop this host did not hear about
        if (connection is null) return false;
        try { return TickCore(connection); }
        catch (Exception exception) { link.ReportFailure(exception); return false; }
    }

    private bool TickCore(OpenVr v)
    {
        if (handle == 0) Create(v);
        long now = AppClock.Ms;
        if (icon != 0 && !iconSet && iconTries < IconTries && now >= nextIconTry)
        {
            nextIconTry = now + IconRetryMs;
            iconTries++;
            iconSet = v.TrySetOverlayImageFromFile(icon, InterfaceStyle.LogoPath);
        }

        bool visible = v.DashboardVisible;
        bool shown = visible && (v.IsActiveDashboardOverlay(handle) || v.KeyboardOpen);
        if (!visible && v.KeyboardOpen)
        {
            // The dashboard closed with the keyboard open: close it too, the field gets "no text".
            v.HideKeyboard();
            if (keyboardWaiting) { keyboardWaiting = false; panel.SubmitText(null); }
        }

        events.Clear();
        v.PollOverlayEvents(handle, ConfigPanel.Height, events);
        foreach (var e in events)
            if (shown || e.Kind is OverlayEventKind.KeyboardDone or OverlayEventKind.KeyboardClosed) HandleEvent(e);
        if (!shown)
        {
            if (wasShown) EndPointer(); // the dashboard closed or another page opened: no stuck press or hover
            wasShown = false;
            return false;
        }

        int before = panel.PictureVersion;
        var picture = panel.Render();
        bool drew = panel.PictureVersion != before;
        if (panel.PictureVersion != uploadedVersion || !wasShown) Upload(v, picture);
        wasShown = true;
        return drew;
    }

    private void Create(OpenVr v)
    {
        (handle, icon) = v.CreateDashboardOverlay("OVR Basics");
        v.SetOverlayMouseInput(handle, true, new Size(ConfigPanel.Width, ConfigPanel.Height)); // laser input, mouse positions in panel pixels
        v.SetOverlayWidth(handle, WidthMeters);
        try { v.SetOverlayFlag(handle, SmoothScrollFlag, true); }
        catch (InvalidOperationException) { } // only the mouse wheel of the laser is lost
    }

    private void Upload(OpenVr v, Bitmap picture)
    {
        int length = picture.Width * picture.Height * 4;
        if (pixels.Length < length) pixels = new byte[length];
        var data = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride == picture.Width * 4) Marshal.Copy(data.Scan0, pixels, 0, length);
            else for (int y = 0; y < picture.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * picture.Width * 4, picture.Width * 4);
        }
        finally { picture.UnlockBits(data); }
        v.UploadOverlay(handle, pixels, picture.Width, picture.Height);
        uploadedVersion = panel.PictureVersion;
    }

    // ---- Pointer ----

    /// <summary>One laser event for the panel. Pointer events are dropped while the SteamVR keyboard is open (it is modal).</summary>
    internal void HandleEvent(OverlayEvent e)
    {
        switch (e.Kind)
        {
            case OverlayEventKind.KeyboardDone:
                if (keyboardWaiting) { keyboardWaiting = false; panel.SubmitText(e.Text); }
                break;
            case OverlayEventKind.KeyboardClosed:
                if (keyboardWaiting) { keyboardWaiting = false; panel.SubmitText(null); }
                break;
            case OverlayEventKind.Move when !keyboardWaiting && e.Position is { } move:
                panel.PointerMove(move);
                break;
            case OverlayEventKind.Down when !keyboardWaiting && e.Position is { } down:
                pressed = true;
                panel.PointerDown(down, inVr: true);
                break;
            case OverlayEventKind.Up when !keyboardWaiting && e.Position is { } up:
                pressed = false;
                panel.PointerUp(up);
                break;
            case OverlayEventKind.Leave:
                EndPointer();
                break;
            case OverlayEventKind.Scroll when !keyboardWaiting:
                scrollRest += e.Scroll;
                int notches = (int)scrollRest; // whole notches only: a smooth scroll sends fractions
                scrollRest -= notches;
                if (notches != 0) panel.Wheel(notches);
                break;
        }
    }

    /// <summary>The laser left the panel or the dashboard closed: a held press is cancelled (released on no control) so a stepper or drag cannot stay stuck, and the hover goes away.</summary>
    private void EndPointer()
    {
        if (pressed) { pressed = false; panel.PointerUp(Outside); }
        panel.PointerLeave();
    }

    // ---- SteamVR keyboard ----

    private void OnTextRequested(TextRequest request)
    {
        if (keyboardWaiting) return; // the keyboard is modal: no second request while one is open
        bool opened = false;
        try { opened = KeyboardOpener?.Invoke(request) ?? OpenKeyboard(request); }
        catch (Exception exception) { link.ReportFailure(exception); }
        if (opened) { keyboardWaiting = true; return; }
        // The panel is still inside its press handler and sets its "typing with the keyboard" state after this returns: answer on the next Tick.
        (keyboardFailed, failedRequest) = (true, request);
    }

    private bool OpenKeyboard(TextRequest request) =>
        link.Vr is { } connection && handle != 0 && ReferenceEquals(connection, vr) && connection.ShowKeyboard(handle, request.Current, request.Description, request.MaxLength) == 0;

    private void FlushKeyboardFailure()
    {
        if (!keyboardFailed) return;
        keyboardFailed = false;
        panel.SubmitText(null);
        panel.ShowMessage(failedRequest.Field == "Hex color" ? ConfigPanel.HexKeyboardFailed : "SteamVR keyboard could not open. Select the field to retry.", error: true);
    }

    public void Dispose()
    {
        link.Changed -= OnLinkChanged;
        panel.TextInputRequested -= OnTextRequested;
        if (vr is { } connection)
            try
            {
                connection.HideKeyboard();
                connection.DestroyOverlay(icon);
                connection.DestroyOverlay(handle);
            }
            catch (Exception) { }
        handle = icon = 0;
        vr = null;
    }
}
