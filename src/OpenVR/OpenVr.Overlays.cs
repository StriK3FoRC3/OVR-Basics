// OpenVR overlays: create/destroy/show/hide, size, alpha, order, transforms, texture bounds, texture upload, mouse events, dashboard overlay.
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

namespace OvrBasics;

/// <summary>
/// A mouse-style event of an overlay (laser pointer): <see cref="Kind"/> Move / Down / Up / Leave; <see cref="Position"/> in texture pixels, y down (null for Leave and the keyboard kinds).
/// Scroll: <see cref="Scroll"/> is the vertical wheel amount in notches (positive = up). KeyboardDone: <see cref="Text"/> is what was typed; KeyboardClosed: closed without text.
/// </summary>
internal readonly record struct OverlayEvent(OverlayEventKind Kind, PointF? Position, int Button, string? Text = null, float Scroll = 0);

internal enum OverlayEventKind { Move, Down, Up, Leave, Scroll, KeyboardDone, KeyboardClosed }

internal sealed unsafe partial class OpenVr
{
    // IVROverlay_028 slots used (openvr_capi.h order).
    private const int SlotFind = 0, SlotCreate = 1, SlotDestroy = 3, SlotSetFlag = 11, SlotSetAlpha = 16, SlotSetSortOrder = 20, SlotSetWidth = 22,
        SlotSetColorSpace = 28, SlotSetTextureBounds = 30, SlotSetTransformAbsolute = 33, SlotSetTransformDevice = 35, SlotShow = 43, SlotHide = 44,
        SlotPollEvent = 48, SlotSetInputMethod = 50, SlotSetMouseScale = 52, SlotIsHoverTarget = 54, SlotLaserHaptic = 56, SlotSetTexture = 60, SlotSetRaw = 62, SlotSetFromFile = 63,
        SlotCreateDashboard = 67, SlotDashboardVisible = 68, SlotActiveDashboard = 69;

    private readonly HashSet<ulong> overlays = [];
    private readonly Dictionary<ulong, SharedTexture> sharedTextures = [];
    private readonly Dictionary<ulong, long> nextSharedTry = [];
    private readonly HashSet<ulong> gammaSent = [];
    private int dxgiAdapter = -1;
    private byte[] rawScratch = [];

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeTexture(nint Handle, int Type, int ColorSpace);

    /// <summary>VRTextureBounds_t: the part of the texture one overlay shows (0..1, v = 0 at the top).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TextureBounds { public float UMin, VMin, UMax, VMax; }

    /// <summary>Creates an overlay (<paramref name="keySuffix"/> is appended to the app key, e.g. ".watch0"). Reuses it when SteamVR still has one with that key (an earlier call may have timed out after SteamVR made it). Throws on failure.</summary>
    public ulong CreateOverlay(string keySuffix, string name)
    {
        ulong handle = 0;
        UseString(AppKey + keySuffix, key => UseString(name, text =>
        {
            ulong result = 0;
            int error = ((delegate* unmanaged<byte*, byte*, ulong*, int>)Slot(overlay, SlotCreate))(key, text, &result);
            if (error != 0)
            {
                ulong found = 0;
                if (((delegate* unmanaged<byte*, ulong*, int>)Slot(overlay, SlotFind))(key, &found) != 0 || found == 0)
                    Check(error, "Create " + name);
                result = found;
            }
            handle = result;
        }));
        overlays.Add(handle);
        return handle;
    }

    public void DestroyOverlay(ulong handle)
    {
        if (handle == 0) return;
        ((delegate* unmanaged<ulong, int>)Slot(overlay, SlotDestroy))(handle);
        overlays.Remove(handle);
        gammaSent.Remove(handle);
        nextSharedTry.Remove(handle);
        if (sharedTextures.Remove(handle, out var texture)) texture.Dispose();
    }

    /// <summary>--vr-check: true while the overlay's picture goes through the shared D3D11 texture (false = raw pixel fallback).</summary>
    internal bool UsesSharedTexture(ulong handle) => sharedTextures.ContainsKey(handle);

    /// <summary>--vr-check: why the last shared-texture hand-over failed (null = it did not fail).</summary>
    internal string? SharedTextureError { get; private set; }

    public void ShowOverlay(ulong handle) => Check(((delegate* unmanaged<ulong, int>)Slot(overlay, SlotShow))(handle), "Show overlay");
    public void HideOverlay(ulong handle) => Check(((delegate* unmanaged<ulong, int>)Slot(overlay, SlotHide))(handle), "Hide overlay");

    /// <summary>Width in metres (the height follows from the texture aspect).</summary>
    public void SetOverlayWidth(ulong handle, float meters) =>
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, SlotSetWidth))(handle, meters), "Size overlay");

    /// <summary>Opacity 0..1.</summary>
    public void SetOverlayAlpha(ulong handle, float alpha) =>
        Check(((delegate* unmanaged<ulong, float, int>)Slot(overlay, SlotSetAlpha))(handle, Math.Clamp(alpha, 0f, 1f)), "Fade overlay");

    /// <summary>Higher sort order draws on top.</summary>
    public void SetOverlaySortOrder(ulong handle, uint order) =>
        Check(((delegate* unmanaged<ulong, uint, int>)Slot(overlay, SlotSetSortOrder))(handle, order), "Order overlay");

    /// <summary>Shows only the part (uMin,vMin)-(uMax,vMax) of the texture (0..1, v = 0 at the top): how one watch texture is cut into strips.</summary>
    public void SetOverlayTextureBounds(ulong handle, float uMin, float vMin, float uMax, float vMax)
    {
        var bounds = new TextureBounds { UMin = uMin, VMin = vMin, UMax = uMax, VMax = vMax };
        Check(((delegate* unmanaged<ulong, TextureBounds*, int>)Slot(overlay, SlotSetTextureBounds))(handle, &bounds), "Set overlay texture bounds");
    }

    /// <summary>Places the overlay in the room (standing space).</summary>
    public void SetOverlayTransformAbsolute(ulong handle, Matrix34 pose) =>
        Check(((delegate* unmanaged<ulong, int, Matrix34*, int>)Slot(overlay, SlotSetTransformAbsolute))(handle, Standing, &pose), "Place overlay");

    /// <summary>Attaches the overlay to a tracked device (a controller), <paramref name="relative"/> to that device.</summary>
    public void SetOverlayTransformTrackedDeviceRelative(ulong handle, uint device, Matrix34 relative) =>
        Check(((delegate* unmanaged<ulong, uint, Matrix34*, int>)Slot(overlay, SlotSetTransformDevice))(handle, device, &relative), "Attach overlay");

    /// <summary>Turns the laser mouse input on or off. <paramref name="textureSize"/> is the pixel size the mouse positions are reported in.</summary>
    public void SetOverlayMouseInput(ulong handle, bool enabled, Size textureSize)
    {
        Check(((delegate* unmanaged<ulong, int, int>)Slot(overlay, SlotSetInputMethod))(handle, enabled ? 1 : 0), "Set overlay input method");
        if (!enabled) return;
        var scale = new Vector2(textureSize.Width, textureSize.Height);
        Check(((delegate* unmanaged<ulong, Vector2*, int>)Slot(overlay, SlotSetMouseScale))(handle, &scale), "Set overlay mouse scale");
    }

    /// <summary>VROverlayFlags bit on or off (e.g. 131072 = SendVRSmoothScrollEvents).</summary>
    public void SetOverlayFlag(ulong handle, int flag, bool on) =>
        Check(((delegate* unmanaged<ulong, int, byte, int>)Slot(overlay, SlotSetFlag))(handle, flag, on ? (byte)1 : (byte)0), "Set overlay flag");

    /// <summary>True while a dashboard laser points at the overlay (slot 54 IsHoverTargetOverlay). A failure counts as false: never throws, never drops the link.</summary>
    public bool IsHoverTarget(ulong handle)
    {
        try { return handle != 0 && ((delegate* unmanaged<ulong, byte>)Slot(overlay, SlotIsHoverTarget))(handle) != 0; }
        catch (Exception) { return false; }
    }

    /// <summary>A short haptic pulse on the controller whose laser points at the overlay (slot 56 TriggerLaserMouseHapticVibration). A failure is ignored: never throws, never drops the link.</summary>
    public void LaserHaptic(ulong handle, float seconds, float hz, float amplitude)
    {
        try { if (handle != 0) ((delegate* unmanaged<ulong, float, float, float, int>)Slot(overlay, SlotLaserHaptic))(handle, seconds, hz, amplitude); }
        catch (Exception) { }
    }

    /// <summary>
    /// Puts a picture on an overlay. <paramref name="bgra"/> is width x height x 4 bytes in BGRA order (what GDI+ Format32bppArgb gives; straight alpha).
    /// Method (as in OVR Space Control): the pixels are copied into a shared D3D11 texture (BGRA8, two per size, alternating) on SteamVR's GPU and handed over with
    /// IVROverlay::SetOverlayTexture (TextureType DirectX, Gamma colour space). Only when that fails (and again after 5 s) the pixels go
    /// through IVROverlay::SetOverlayRaw (RGBA8, 4 bytes per pixel). Call only when the picture changed.
    /// </summary>
    public void UploadOverlay(ulong handle, byte[] bgra, int width, int height)
    {
        if (bgra.Length < (long)width * height * 4) throw new ArgumentException("Pixels must fill the texture.", nameof(bgra));
        if (TrySubmitShared(handle, bgra, width, height)) return;
        int length = width * height * 4;
        if (rawScratch.Length < length) rawScratch = new byte[length];
        for (int i = 0; i < length; i += 4)
        {
            rawScratch[i] = bgra[i + 2];
            rawScratch[i + 1] = bgra[i + 1];
            rawScratch[i + 2] = bgra[i];
            rawScratch[i + 3] = bgra[i + 3];
        }
        fixed (byte* pixels = rawScratch)
            Check(((delegate* unmanaged<ulong, byte*, uint, uint, uint, int>)Slot(overlay, SlotSetRaw))(handle, pixels, (uint)width, (uint)height, 4), "Upload overlay texture");
    }

    /// <summary>
    /// Puts ONE picture on several overlays (the strips of the bent watch, each shows its own part through <see cref="SetOverlayTextureBounds"/>). Same method as
    /// <see cref="UploadOverlay"/>: the pixels are copied once into the shared D3D11 texture of the first overlay and the same texture handle goes to every overlay in the list
    /// (SetOverlayTexture); only when that fails the pixels go through SetOverlayRaw to each overlay. Call only when the picture changed.
    /// </summary>
    public void UploadOverlayGroup(IReadOnlyList<ulong> handles, byte[] bgra, int width, int height)
    {
        if (handles.Count == 0) return;
        if (bgra.Length < (long)width * height * 4) throw new ArgumentException("Pixels must fill the texture.", nameof(bgra));
        if (TrySubmitSharedGroup(handles, bgra, width, height)) return;
        int length = width * height * 4;
        if (rawScratch.Length < length) rawScratch = new byte[length];
        for (int i = 0; i < length; i += 4)
        {
            rawScratch[i] = bgra[i + 2];
            rawScratch[i + 1] = bgra[i + 1];
            rawScratch[i + 2] = bgra[i];
            rawScratch[i + 3] = bgra[i + 3];
        }
        fixed (byte* pixels = rawScratch)
            foreach (ulong handle in handles)
                Check(((delegate* unmanaged<ulong, byte*, uint, uint, uint, int>)Slot(overlay, SlotSetRaw))(handle, pixels, (uint)width, (uint)height, 4), "Upload overlay texture");
    }

    /// <summary>The shared texture belongs to the first overlay of the group (it is released with it); every overlay of the group is pointed at the same GPU texture.</summary>
    private bool TrySubmitSharedGroup(IReadOnlyList<ulong> group, byte[] bgra, int width, int height)
    {
        ulong owner = group[0];
        if (!sharedTextures.TryGetValue(owner, out var texture))
        {
            if (AppClock.Ms < nextSharedTry.GetValueOrDefault(owner)) return false;
            nextSharedTry[owner] = AppClock.Ms + 5000;
            texture = SharedTexture.TryCreate(dxgiAdapter, width, height);
            if (texture is null) return false;
            sharedTextures[owner] = texture;
        }
        try
        {
            nint shared = texture.Upload(bgra, width * height * 4, width, height);
            if (shared != 0)
            {
                bool all = true;
                foreach (ulong handle in group)
                {
                    if (gammaSent.Add(handle)) ((delegate* unmanaged<ulong, int, int>)Slot(overlay, SlotSetColorSpace))(handle, 1); // Gamma, once per overlay
                    var native = new NativeTexture(shared, 0, 1); // DirectX, gamma-encoded BGRA
                    int error = ((delegate* unmanaged<ulong, NativeTexture*, int>)Slot(overlay, SlotSetTexture))(handle, &native);
                    if (error != 0) { SharedTextureError = $"SetOverlayTexture error {error}"; all = false; break; }
                }
                if (all) return true;
            }
        }
        catch (Exception exception) when (exception is not ArgumentException)
        {
            Trace.WriteLine("Shared overlay group texture failed: " + exception.Message);
        }
        Trace.WriteLine("SteamVR shared texture submission failed. Falling back to raw pixels.");
        texture.Dispose();
        sharedTextures.Remove(owner);
        nextSharedTry[owner] = AppClock.Ms + 5000;
        return false;
    }

    private bool TrySubmitShared(ulong handle, byte[] bgra, int width, int height)
    {
        if (!sharedTextures.TryGetValue(handle, out var texture))
        {
            if (AppClock.Ms < nextSharedTry.GetValueOrDefault(handle)) return false;
            nextSharedTry[handle] = AppClock.Ms + 5000;
            texture = SharedTexture.TryCreate(dxgiAdapter, width, height);
            if (texture is null) return false;
            sharedTextures[handle] = texture;
        }
        try
        {
            nint shared = texture.Upload(bgra, width * height * 4, width, height);
            if (shared != 0)
            {
                if (gammaSent.Add(handle)) ((delegate* unmanaged<ulong, int, int>)Slot(overlay, SlotSetColorSpace))(handle, 1); // Gamma, once per overlay
                var native = new NativeTexture(shared, 0, 1); // DirectX, gamma-encoded BGRA
                int error = ((delegate* unmanaged<ulong, NativeTexture*, int>)Slot(overlay, SlotSetTexture))(handle, &native);
                if (error == 0) return true;
                SharedTextureError = $"SetOverlayTexture error {error}";
            }
        }
        catch (Exception exception) when (exception is not ArgumentException)
        {
            Trace.WriteLine("Shared overlay texture failed: " + exception.Message);
        }
        Trace.WriteLine("SteamVR shared texture submission failed. Falling back to raw pixels.");
        texture.Dispose();
        sharedTextures.Remove(handle);
        nextSharedTry[handle] = AppClock.Ms + 5000;
        return false;
    }

    /// <summary>
    /// Reads the pending laser events of an overlay into <paramref name="events"/>. <paramref name="textureHeight"/> flips the y axis (SteamVR reports y up).
    /// Down/Up are for button 1 (VRMouseButton_Left) only; a focus-leave or hide event comes as Leave.
    /// </summary>
    public void PollOverlayEvents(ulong handle, int textureHeight, List<OverlayEvent> events)
    {
        uint* data = stackalloc uint[16];
        while (((delegate* unmanaged<ulong, uint*, uint, byte>)Slot(overlay, SlotPollEvent))(handle, data, 64) != 0)
        {
            uint type = data[0];
            if (TryReadKeyboardEvent(data, out var keyboard)) { events.Add(keyboard); continue; } // KeyboardClosed, KeyboardDone (OpenVr.Keyboard.cs)
            if (type == 309) // ScrollSmooth (needs the overlay flag 131072): VREvent_Scroll_t { xdelta, ydelta } at data[4], data[5], as in OVR Space Control's wrist menu
            {
                float notches = *(float*)&data[5];
                if (notches != 0) events.Add(new OverlayEvent(OverlayEventKind.Scroll, null, 0, null, notches));
                continue;
            }
            if (type is 304 or 501) { events.Add(new OverlayEvent(OverlayEventKind.Leave, null, 0)); continue; } // FocusLeave, OverlayHidden
            if (type is not (300 or 301 or 302)) continue; // MouseMove, MouseButtonDown, MouseButtonUp
            if (type != 300 && data[6] != 1) continue;
            var point = ToTexturePoint(*(float*)&data[4], *(float*)&data[5], textureHeight);
            events.Add(new OverlayEvent(type == 300 ? OverlayEventKind.Move : type == 301 ? OverlayEventKind.Down : OverlayEventKind.Up, point, (int)data[6]));
        }
    }

    /// <summary>SteamVR reports the mouse with y up (0 = bottom, in the units of the mouse scale); texture pixels have y down.</summary>
    internal static PointF ToTexturePoint(float x, float yUp, int textureHeight) => new(x, textureHeight - yUp);

    // ---- Dashboard ----

    public bool DashboardVisible => ((delegate* unmanaged<byte>)Slot(overlay, SlotDashboardVisible))() != 0;
    public bool IsActiveDashboardOverlay(ulong panel) => panel != 0 && ((delegate* unmanaged<ulong, byte>)Slot(overlay, SlotActiveDashboard))(panel) != 0;

    /// <summary>
    /// Creates the dashboard overlay under the app key (the panel is the overlay you upload to) plus its icon overlay.
    /// Reuses an overlay SteamVR already made for the key (then the icon is 0). Throws on failure.
    /// </summary>
    public (ulong Panel, ulong Icon) CreateDashboardOverlay(string name)
    {
        ulong madePanel = 0, madeIcon = 0;
        UseString(AppKey, key => UseString(name, text =>
        {
            ulong panel = 0, icon = 0;
            int error = ((delegate* unmanaged<byte*, byte*, ulong*, ulong*, int>)Slot(overlay, SlotCreateDashboard))(key, text, &panel, &icon);
            if (error != 0)
            {
                ulong found = 0;
                if (((delegate* unmanaged<byte*, ulong*, int>)Slot(overlay, SlotFind))(key, &found) != 0 || found == 0)
                    Check(error, "Create SteamVR dashboard");
                (panel, icon) = (found, 0UL);
            }
            (madePanel, madeIcon) = (panel, icon);
        }));
        overlays.Add(madePanel);
        if (madeIcon != 0) overlays.Add(madeIcon);
        return (madePanel, madeIcon);
    }

    /// <summary>Sets the dashboard icon from a PNG file. Cosmetic: returns false instead of throwing (a call can block about 1 s).</summary>
    public bool TrySetOverlayImageFromFile(ulong handle, string path)
    {
        if (handle == 0) return false;
        int error = -1;
        try
        {
            UseString(path, text => error = ((delegate* unmanaged<ulong, byte*, int>)Slot(overlay, SlotSetFromFile))(handle, text));
        }
        catch (Exception) { error = -1; }
        return error == 0;
    }

    private void DisposeOverlays()
    {
        foreach (var texture in sharedTextures.Values) texture.Dispose();
        sharedTextures.Clear();
        foreach (ulong handle in overlays.ToArray())
            ((delegate* unmanaged<ulong, int>)Slot(overlay, SlotDestroy))(handle);
        overlays.Clear();
    }
}
