// WatchHost: the wrist watch in VR. Owns the strip overlays (one flat overlay per strip of WatchBend, all showing the same texture), places them on the watch hand's
// controller, reads the other hand's pointer (ray, trigger = press), draws the watch texture and runs the button actions. With the SteamVR dashboard open the watch is moved instead
// (grip near it, or the dashboard laser's trigger) and resized (joystick under the laser).
// Ported from OVR Space Control (OpenVr.Wrist.cs, MainWindow.Wrist.cs): pointer ray, grab to move, pose validation, fade stepping, input priority.
//
// Conventions: Matrix34 = OpenVR 3x4 row-major rigid transform, p' = R * p + t (see WatchBend / WatchPose). All poses are standing space, right-handed, +Y up.
// A controller points along its -Z axis, so the pointer ray is (position, Matrix34.Forward = -Z column). The watch pose is RELATIVE to the watch controller
// (controller space), the strip pose is relative * strip.Local (strip centre in panel space). UI thread only.
namespace OvrBasics;

internal sealed partial class WatchHost : IDisposable
{
    /// <summary>The default 3-column watch is 723 px wide and 0.16 m wide at 100 % (design 7.2): a button never changes its world size.</summary>
    public const float BaseWidthMeters = .16f, BaseTextureWidth = 723f;

    /// <summary>The width of the watch in the world (metres): the watch Size, the texture width and the Buttons size (<see cref="WatchLayout.WorldScale"/>: the grid keeps its pixel size, the factor makes it bigger or smaller).</summary>
    internal static float WorldWidth(int watchSizePercent, WatchLayout layout) =>
        BaseWidthMeters * Math.Clamp(watchSizePercent, 10, 250) / 100f * layout.WorldScale * layout.TextureSize.Width / BaseTextureWidth;
    /// <summary>Pointer-dot and press-bob redraws are uploaded at most this often (about 45 a second).</summary>
    public const long SoftUploadMs = 22;
    /// <summary>The pointing hand arms the grip when it is within max(GrabArmMeters, 2.5 x width) of the watch; the grip starts a grab within max(GrabNearMeters, 1.5 x width).</summary>
    public const float GrabNearMeters = .25f, GrabArmMeters = .40f;
    /// <summary>The invisible laser grab pad is this much bigger than the watch on every side, and sits this far behind its furthest strip edge.</summary>
    public const float PadMargin = .035f, PadBackGap = .005f;
    /// <summary>The pad texture: this wide (pixels), every pixel RGB 0 with this alpha (just enough for the laser to hit it).</summary>
    public const int PadTexturePixels = 128, PadPixelAlpha = 12;

    private readonly OpenVrLink link;
    private readonly SettingsStore store;
    private readonly WatchActions actions;
    private OpenVr? vr; // the connection the overlay handles belong to
    private readonly List<ulong> handles = [];
    private IReadOnlyList<WatchStrip> strips = [];
    private (float Width, float Height, int Bend, WatchBendAxis Axis) stripKey = (float.NaN, 0, 0, default);

    // What still has to be sent to SteamVR / redrawn.
    private bool layoutDirty = true, contentDirty = true, stripsDirty = true, poseDirty = true, textureDirty = true, alphaDirty = true;
    private bool shown, hasTexture;
    private uint appliedDevice = uint.MaxValue;
    private Matrix34 appliedRelative;
    private float appliedAlpha = float.NaN;

    // Pointer, fade, press, grab.
    private float fade = 1, pointedBlend;
    private readonly WatchPressBob bob = new();
    private readonly WatchFailRing failRing = new();
    private (int Slot, long Ms)? lastSend; // the last press that queued a shortcut (see ShowSendFailed)
    private readonly WatchRenderState state = new();
    private RenderSig lastSig;
    private long lastUploadMs;
    private bool grabbing, grabByLaser, grabArmed, grabWasHeld = true;
    private uint grabDevice = uint.MaxValue;
    private Matrix34 grabOffset, grabRelative; // grabOffset: panel relative to the grabbing controller; grabRelative: the panel relative to the watch controller while grabbing
    private long savePoseAt; // when the grabbed pose is written (0 = nothing waiting): 250 ms after the grab ended
    private float sizeExact; // WatchSizePercent as a fraction while the joystick resizes
    private int resizeDirection;
    private long resizeUntil, resizeTick;
    private readonly List<(int Strip, OpenVr.LaserEvent Event)> laserEvents = [];
    private readonly WatchPoseCache poseCache = new();

    // The laser grab pad (one invisible overlay behind the watch, only while the dashboard is open) and the laser state per overlay (strips, then the pad).
    private ulong padHandle;
    private bool padShown, padBroken, padDirty = true;
    private (float Width, float Height) padSize;
    private Size padTexture;
    private float padDepth, padAppliedDepth = float.NaN;
    private uint padAppliedDevice = uint.MaxValue;
    private Matrix34 padAppliedRelative;
    private readonly List<ulong> laserHandles = [];
    private readonly bool[] laserOn = new bool[WatchBend.MaxStrips + 1];
    private int laserPointStrip = -1;
    private bool laserOver, wasLaserOver, grabInZone;
    private long armedSinceMs;

    /// <summary>A joystick tilt under the dashboard laser resizes this many percent a second (OVR Space Control: WristResizePercentPerSecond).</summary>
    public const float ResizePercentPerSecond = 30;
    /// <summary>The pose is saved this long after the grab ended.</summary>
    public const long SaveDelayMs = 250;

    /// <summary>What the footer of the config panel shows about moving the watch (null = nothing to say). Set every tick; read it when you refresh the footer.</summary>
    public string? StatusText { get; private set; }
    /// <summary>True while the watch follows a controller.</summary>
    public bool IsMoving => grabbing;
    /// <summary>Where the dashboard laser points on the watch, in texture pixels (null = not on it). Diagnostic.</summary>
    public PointF? LaserPoint { get; private set; }

    /// <summary>The last button action that failed (null after the next success), for the footer of the config UI.</summary>
    public string? LastActionError { get; private set; }
    /// <summary>A toggle was flipped by a click, or the pose was saved: settings changed, the UI should refresh.</summary>
    public event Action? SettingsChangedByWatch;
    /// <summary>True for a button that must not run now (its program path is being typed in the config panel and may be half-finished). Wired by AppServices.</summary>
    public Func<string, bool>? IsButtonBusy { get; set; }

    /// <summary>The watch picture: what the pointer sees, without the pointer dot, grab outline or press bob.</summary>
    internal readonly record struct RenderSig(int Hover, int Pressed, int Scale, int PointerX, int PointerY, bool HasPointer, bool Grabbed, int GrabHint, int Failed);

    public WatchHost(OpenVrLink link, SettingsStore store, WatchActions actions)
    {
        (this.link, this.store, this.actions) = (link, store, actions);
        link.Changed += OnLinkChanged;
    }

    /// <summary>How often <see cref="Invalidate"/> ran (self tests).</summary>
    internal int InvalidateCount { get; private set; }

    /// <summary>Settings changed: lay out, redraw and re-place on the next <see cref="Tick"/>.</summary>
    public void Invalidate()
    {
        InvalidateCount++;
        layoutDirty = contentDirty = stripsDirty = poseDirty = textureDirty = alphaDirty = true;
        poseCache.Invalidate();
        nextBatteryRead = 0;
        lastSig = default;
    }

    /// <summary>Back to the default pose of the current hand (saved).</summary>
    public void ResetPose()
    {
        ReleaseGrab(save: false);
        savePoseAt = 0;
        var settings = store.Current;
        if (settings.WatchHand == WatchHand.Left) settings.WatchPoseLeft = null; else settings.WatchPoseRight = null;
        poseCache.Invalidate();
        poseDirty = true;
        store.MarkDirty();
        SettingsChangedByWatch?.Invoke();
    }

    private void OnLinkChanged(OpenVr? connection)
    {
        // The old connection is gone with its overlays: forget the handles (never call it), start from scratch on the new one.
        handles.Clear();
        padHandle = 0;
        padShown = padBroken = false;
        padDirty = true;
        padTexture = default;
        padAppliedDepth = float.NaN;
        padAppliedDevice = uint.MaxValue;
        Array.Clear(laserOn);
        laserPointStrip = -1;
        laserOver = wasLaserOver = grabInZone = false;
        armedSinceMs = 0;
        state.GrabHint = 0;
        vr = connection;
        shown = hasTexture = false;
        appliedDevice = uint.MaxValue;
        appliedAlpha = float.NaN;
        layoutDirty = contentDirty = stripsDirty = poseDirty = textureDirty = alphaDirty = true;
        stripKey = (float.NaN, 0, 0, default);
        grabbing = grabArmed = false;
        grabWasHeld = true;
        StatusText = null;
        LaserPoint = null;
        pointedBlend = 0;
        bob.Reset();
        failRing.Reset();
        lastSend = null;
        lastSig = default;
        nextBatteryRead = 0;
    }

    /// <summary>Call every UI tick. Does nothing without SteamVR; never throws (a failing OpenVR call drops the connection through the link).</summary>
    public void Tick(double seconds)
    {
        if (savePoseAt != 0 && AppClock.Ms >= savePoseAt)
        {
            // The grabbed pose has been in the settings since the grab ended; now it counts as a change (written, panel told).
            savePoseAt = 0;
            store.MarkDirty();
            SettingsChangedByWatch?.Invoke();
        }
        var connection = link.Vr;
        if (!ReferenceEquals(connection, vr)) OnLinkChanged(connection); // a connect or drop this host did not hear about
        if (connection is null)
        {
            // No SteamVR: nothing to show, but the pattern of a toggle that went on is still renewed (the config preview draws it).
            var settings = store.Current;
            if (layout is null || layoutDirty) RebuildLayout(settings); // also tracks the lit set
            else UpdateLit(settings);
            return;
        }
        try { TickCore(connection, (float)Math.Clamp(seconds, 0, .1)); }
        catch (Exception exception) { link.ReportFailure(exception); }
    }

    private void TickCore(OpenVr v, float seconds)
    {
        var settings = store.Current;
        long now = AppClock.Ms;
        StatusText = null;
        UpdateInfo(v, settings, now);
        if (layout is null || layoutDirty) RebuildLayout(settings);
        var currentLayout = layout!;
        UpdateLit(settings); // a toggle that went off to on (clicked, Test button, settings panel) gets a new pattern before anything is drawn
        if (currentLayout.IsEmpty)
        {
            // Nothing to show (no grid, no clock, no battery chip): no overlay, no upload, no grab pad. It comes back as soon as a new layout has something to draw.
            ReleaseGrab(save: true);
            DisarmWhileHidden(v);
            HideAll(v);
            return;
        }

        // The watch controller. Not tracked (or none): nothing to attach to.
        var watchHand = settings.WatchHand == WatchHand.Left ? Hand.Left : Hand.Right;
        var pointerHand = watchHand == Hand.Left ? Hand.Right : Hand.Left;
        uint device = v.HandIndex(watchHand);
        var wrist = device == uint.MaxValue ? default : v.DevicePose(device);
        if (!wrist.Tracked)
        {
            ReleaseGrab(save: true);
            DisarmWhileHidden(v);
            HideAll(v);
            return;
        }

        // World size and strips.
        float width = WorldWidth(settings.WatchSizePercent, currentLayout);
        float height = width * currentLayout.TextureSize.Height / currentLayout.TextureSize.Width;
        var key = (width, height, settings.WatchBendPercent, settings.WatchBendAxis);
        if (key != stripKey)
        {
            strips = WatchBend.Build(width, height, settings.WatchBendPercent, settings.WatchBendAxis);
            padDepth = WatchBend.BackDepth(strips);
            stripKey = key;
            stripsDirty = poseDirty = true;
        }
        EnsureOverlays(v, strips.Count);
        EnsurePad(v);

        var relative = grabbing ? grabRelative : poseCache.Get(settings);
        var panel = WatchPose.Multiply(wrist.Matrix, relative);

        // Hide at angle (never while held or while the dashboard is open), stepped so tracking jitter does not shimmer.
        bool dashboard = v.DashboardVisible;
        var head = v.HeadPose();
        float target = WatchFade.Target(settings.WatchHideAngle, head.Tracked ? WatchPose.ViewAngle(panel, head.Matrix.Position) : 0, grabbing, dashboard, head.Tracked);
        fade = WatchFade.StepFade(fade, target, seconds);
        if (fade <= .001f)
        {
            ReleaseGrab(save: true);
            DisarmWhileHidden(v);
            HideAll(v);
            pointedBlend = 0;
            bob.Reset();
            return;
        }

        // Pointer: the other hand's ray (raw controller pose: origin = its position, direction = -Z). In dashboard mode a hit only feeds arming and nearness, it never clicks a button.
        bool clickable = fade >= WatchFade.ClickableFade || grabbing || dashboard;
        var pointer = v.HandPose(pointerHand);
        PointF uv = default;
        // Ray from the aim pose when SteamVR delivers one, else from the raw pose; grab maths stays on the raw pose.
        var ray = v.TryAimPose(pointerHand, out var aim) ? aim : pointer.Matrix;
        bool hit = pointer.Tracked && clickable && WatchBend.Raycast(strips, panel, ray.Position, ray.Forward, WatchBend.Reach, out uv, out _);

        // As in OVR Space Control's wrist menu: outside the SteamVR dashboard the watch can only be clicked (trigger), inside it only moved (grip near it, or the dashboard laser's trigger).
        // A grab interrupted by closing the dashboard ends where it is.
        if (!dashboard) ReleaseGrab(save: true);

        // Pointing at the watch takes the trigger from the game. The grip action runs only while the grab is armed (see below). Updated every tick, so a press made elsewhere is no edge on the watch.
        v.UpdateInput(!dashboard && hit, dashboard && grabArmed ? pointerHand : null);
        var input = v.ReadHand(pointerHand);

        PointF? texturePoint = null;
        int hover = -1;
        if (dashboard)
        {
            MoveWatch(v, settings, currentLayout, now, pointerHand, wrist, pointer, hit, width, ref relative, ref panel, input);
        }
        else
        {
            laserEvents.Clear();
            v.ReadWatchLaser(LaserHandles(), laserEvents); // leftovers from the dashboard (also the grab pad's)
            laserEvents.Clear();
            LaserPoint = null;
            laserPointStrip = -1;
            Array.Clear(laserOn);
            laserOver = wasLaserOver = grabInZone = false;
            armedSinceMs = 0;
            grabArmed = false;
            grabWasHeld = true;
            resizeUntil = 0;
            relative = poseCache.Get(settings);
            panel = WatchPose.Multiply(wrist.Matrix, relative);

            // Hover and click.
            if (hit) texturePoint = new PointF(uv.X * currentLayout.TextureSize.Width, uv.Y * currentLayout.TextureSize.Height);
            hover = texturePoint is PointF point ? currentLayout.HitTest(point) : -1;
            if (hover >= 0 && input.Click.Pressed) Click(settings, currentLayout, hover);
        }
        pointedBlend = WatchFade.StepPointedBlend(pointedBlend, hit, seconds);

        float scale = bob.Step(seconds);
        state.HoverSlot = hover;
        state.PressedSlot = bob.IsActive ? bob.Slot : -1;
        state.PressScale = scale;
        state.FailedSlot = failRing.SlotAt(AppClock.Ms);
        state.Pointer = texturePoint;
        state.Grabbed = grabbing;
        state.GrabHint = (!dashboard || grabbing) ? 0 : (laserOver || grabInZone) ? 2 : 1;

        float opacity = WatchFade.Opacity(WatchFade.BaseOpacity(settings.WatchTransparency, WatchFade.LimitPointed(settings.WatchPointedTransparency, settings.WatchTransparency), pointedBlend), fade);
        if (dashboard) opacity = Math.Max(opacity, WatchFade.DashboardMinOpacity); // pops in at once, never fainter than 50 % while the dashboard is open
        PlaceStrips(v, device, relative, currentLayout.TextureSize);
        if (opacity != appliedAlpha || alphaDirty)
        {
            foreach (ulong handle in handles) v.SetOverlayAlpha(handle, opacity);
            appliedAlpha = opacity;
            alphaDirty = false;
        }
        UploadIfDue(v, settings, currentLayout, now);
        if (!shown && hasTexture)
        {
            foreach (ulong handle in handles) v.ShowOverlay(handle);
            shown = true;
        }
        if (dashboard && shown) ShowPad(v, device, relative, width, height);
        else HidePad(v);
    }

    // ---- Overlays ----

    private void EnsureOverlays(OpenVr v, int count)
    {
        while (handles.Count < count)
        {
            handles.Add(v.CreateOverlay(".watch" + handles.Count, "OVR Basics watch"));
            stripsDirty = poseDirty = textureDirty = alphaDirty = true;
            shown = false;
        }
        while (handles.Count > count)
        {
            v.DestroyOverlay(handles[^1]);
            handles.RemoveAt(handles.Count - 1);
            textureDirty = true; // the group changed
            shown = false;
        }
    }

    /// <summary>Width, texture bounds and (when the pose moved) the transform of every strip. Strip pose = relative * strip.Local, attached to the watch controller.</summary>
    private void PlaceStrips(OpenVr v, uint device, Matrix34 relative, Size texture)
    {
        if (stripsDirty)
        {
            for (int i = 0; i < handles.Count; i++)
            {
                var strip = strips[i];
                v.SetOverlayWidth(handles[i], strip.WidthMeters);
                v.SetOverlayTextureBounds(handles[i], strip.UMin, strip.VMin, strip.UMax, strip.VMax);
                v.SetOverlaySortOrder(handles[i], 1); // above the grab pad (order 0)
                v.EnableWatchLaser(handles[i], StripPixels(strip, texture)); // the dashboard laser can press on the strip (move the watch)
            }
            stripsDirty = false;
            poseDirty = true;
        }
        if (!poseDirty && device == appliedDevice && relative == appliedRelative) return;
        for (int i = 0; i < handles.Count; i++)
            v.SetOverlayTransformTrackedDeviceRelative(handles[i], device, WatchPose.Multiply(relative, strips[i].Local));
        appliedDevice = device;
        appliedRelative = relative;
        poseDirty = false;
    }

    private void HideAll(OpenVr v)
    {
        pointedBlend = 0;
        HidePad(v);
        if (!shown) return;
        foreach (ulong handle in handles) v.HideOverlay(handle);
        shown = false;
    }

    // ---- Grab pad ----

    /// <summary>Pad size in metres: the watch plus <see cref="PadMargin"/> on every side.</summary>
    internal static (float Width, float Height) PadSizeFor(float width, float height) => (width + 2 * PadMargin, height + 2 * PadMargin);

    /// <summary>Pad texture size: <see cref="PadTexturePixels"/> wide, the height follows the pad's aspect.</summary>
    internal static Size PadTextureFor(float padWidth, float padHeight) => new(PadTexturePixels, Math.Max(1, (int)MathF.Round(PadTexturePixels * padHeight / padWidth)));

    /// <summary>Pad pose in panel space: straight back from the panel centre, behind the furthest strip edge by <see cref="PadBackGap"/>.</summary>
    internal static Matrix34 PadLocal(float backDepth) => Matrix34.Identity.Translate(new System.Numerics.Vector3(0, 0, -(backDepth + PadBackGap)));

    /// <summary>The overlays the laser events are read from: the strips (index = strip), then the grab pad (index = strips.Count).</summary>
    private List<ulong> LaserHandles()
    {
        laserHandles.Clear();
        laserHandles.AddRange(handles);
        if (padHandle != 0) laserHandles.Add(padHandle);
        return laserHandles;
    }

    private void EnsurePad(OpenVr v)
    {
        if (padHandle != 0 || padBroken) return;
        try
        {
            padHandle = v.CreateOverlay(".watchpad", "OVR Basics watch grab area");
            padDirty = true;
        }
        catch (Exception) { DropPad(v); } // the watch works without it
    }

    /// <summary>The pad failed (create, upload or place): forget it for this connection and carry on without. Never throws.</summary>
    private void DropPad(OpenVr v)
    {
        padBroken = true;
        padShown = false;
        if (padHandle != 0)
            try { v.DestroyOverlay(padHandle); } catch (Exception) { }
        padHandle = 0;
    }

    /// <summary>Sizes, uploads (only when the size changed) and places the pad, then shows it. A failing call drops the pad, never the VR link.</summary>
    private void ShowPad(OpenVr v, uint device, Matrix34 relative, float width, float height)
    {
        if (padHandle == 0 || padBroken) return;
        try
        {
            var size = PadSizeFor(width, height);
            var texture = PadTextureFor(size.Width, size.Height);
            if (padDirty || size != padSize || texture != padTexture)
            {
                v.SetOverlayWidth(padHandle, size.Width);
                v.SetOverlayAlpha(padHandle, 1);
                v.SetOverlaySortOrder(padHandle, 0); // below the strips (order 1)
                v.EnableWatchLaser(padHandle, texture);
                if (texture != padTexture || padDirty)
                {
                    var pixels = new byte[texture.Width * texture.Height * 4];
                    for (int i = 3; i < pixels.Length; i += 4) pixels[i] = PadPixelAlpha; // RGB 0, alpha 12
                    v.UploadOverlay(padHandle, pixels, texture.Width, texture.Height);
                }
                (padSize, padTexture, padDirty) = (size, texture, false);
                padAppliedDepth = float.NaN;
            }
            if (padDepth != padAppliedDepth || device != padAppliedDevice || relative != padAppliedRelative)
            {
                v.SetOverlayTransformTrackedDeviceRelative(padHandle, device, WatchPose.Multiply(relative, PadLocal(padDepth)));
                (padAppliedDepth, padAppliedDevice, padAppliedRelative) = (padDepth, device, relative);
            }
            if (!padShown)
            {
                v.ShowOverlay(padHandle);
                padShown = true;
            }
        }
        catch (Exception) { DropPad(v); }
    }

    private void HidePad(OpenVr v)
    {
        if (!padShown) return;
        padShown = false;
        if (padHandle == 0) return;
        try { v.HideOverlay(padHandle); } catch (Exception) { DropPad(v); }
    }

    /// <summary>
    /// Hidden (watch hand not tracked, or faded out): give the grip back to the game, forget the grab state and throw away every pending laser event, so an armed action set
    /// cannot keep input from the game and old events cannot replay later (as DisarmWristInput plus the drain loop in OVR Space Control's MainWindow.Wrist.cs).
    /// </summary>
    private void DisarmWhileHidden(OpenVr v)
    {
        v.UpdateInput(false);
        grabArmed = false;
        grabWasHeld = true;
        laserEvents.Clear();
        v.ReadWatchLaser(LaserHandles(), laserEvents);
        laserEvents.Clear();
        LaserPoint = null;
        laserPointStrip = -1;
        Array.Clear(laserOn);
        laserOver = wasLaserOver = grabInZone = false;
        armedSinceMs = 0;
        state.GrabHint = 0;
        HidePad(v);
    }

    // ---- Click and grab ----

    /// <summary>What <see cref="WatchActions"/> answers to a repeat within its 150 ms guard. The first press ran, so no red ring for this one.</summary>
    private const string RepeatRefused = "Pressed too fast";

    /// <summary>The button that wears the red ring right now, -1 = none (self tests).</summary>
    internal int FailedSlot => failRing.SlotAt(AppClock.Ms);

    /// <summary>A queued shortcut could not be sent after all (the key sender reports that later): the red ring goes on the button clicked last, if that was just now.</summary>
    internal void ShowSendFailed()
    {
        long now = AppClock.Ms;
        if (lastSend is { } send && now - send.Ms < WatchFailRing.ShowMs) failRing.Start(send.Slot, now);
    }

    /// <summary>A trigger press on a button: bob, a pulse in the pointing hand, the action, and the red ring when it did not work.</summary>
    internal void Click(AppSettings settings, WatchLayout currentLayout, int slot)
    {
        var button = settings.Buttons.FirstOrDefault(b => b.Id == currentLayout.Slots[slot].ButtonId);
        if (button is null) return;
        bob.Start(slot);
        vr?.Haptic(settings.WatchHand == WatchHand.Left ? Hand.Right : Hand.Left, .03f, 150, .5f); // the pointing hand; a failure is ignored
        if (IsButtonBusy?.Invoke(button.Id) == true)
        {
            LastActionError = "Finish editing this button in the settings first";
            failRing.Start(slot, AppClock.Ms);
            return;
        }
        try
        {
            var result = actions.Execute(button);
            LastActionError = result.Ok ? null : result.Error ?? "The button action failed";
            if (result.Ok)
            {
                failRing.Clear(slot);
                if (button.Kind != ButtonKind.Program) lastSend = (slot, AppClock.Ms);
            }
            else if (result.Error != RepeatRefused) failRing.Start(slot, AppClock.Ms);
            if (result.SettingsChanged)
            {
                store.MarkDirty();
                contentDirty = true;
                UpdateLit(settings);
                SettingsChangedByWatch?.Invoke();
            }
        }
        catch (Exception exception)
        {
            LastActionError = exception.Message; // a failing key send or program start must not drop the VR connection
            failRing.Start(slot, AppClock.Ms);
        }
    }

    /// <summary>
    /// Moving the watch with the SteamVR dashboard open (port of OVR Space Control's wrist menu, MainWindow.Wrist.cs). Two ways to grab: the dashboard laser's trigger on the watch
    /// (overlay mouse events, strips or grab pad), or the grip action with the pointing hand near the watch (closer than max(25 cm, 1.5 x width), or a fresh press with a hit). The watch then follows the grabbing controller rigidly
    /// until release. The joystick under the laser resizes it. The watch is not clicked in this mode.
    /// </summary>
    private void MoveWatch(OpenVr v, AppSettings settings, WatchLayout currentLayout, long now, Hand pointerHand, TrackedPose wrist, TrackedPose hand, bool hit, float width,
        ref Matrix34 relative, ref Matrix34 panel, HandInput input)
    {
        bob.Reset(); // the watch stays steady while it is moved
        bool laserPressed = false, laserReleased = false;
        uint laserDevice = uint.MaxValue;
        int laserDownOverlay = -1;
        bool wasResizing = now < resizeUntil;
        var overlays = LaserHandles(); // strips, then the grab pad
        laserEvents.Clear();
        v.ReadWatchLaser(overlays, laserEvents);
        foreach (var (strip, laser) in laserEvents)
            switch (laser.Kind)
            {
                case OpenVr.LaserKind.Scroll:
                    // Joystick under the laser: only the direction counts, the speed is fixed so resizing is slow and even.
                    resizeDirection = Math.Sign(laser.ScrollX);
                    resizeUntil = now + 150;
                    break;
                case OpenVr.LaserKind.Down: laserPressed = true; laserReleased = false; laserDevice = laser.Device; laserDownOverlay = strip; break;
                case OpenVr.LaserKind.Up: laserReleased = true; break;
                case OpenVr.LaserKind.Move:
                    if ((uint)strip < (uint)laserOn.Length) laserOn[strip] = true;
                    if ((uint)strip < (uint)strips.Count) // the pad (index = strips.Count) reports no texture position
                    {
                        LaserPoint = LaserToTexture(strips[strip], currentLayout.TextureSize, laser.X, laser.YUp);
                        laserPointStrip = strip;
                    }
                    break;
                case OpenVr.LaserKind.Leave:
                    // Each overlay has its own flag and the events come grouped by overlay, so the Leave of the old strip never wipes the Move of the new one.
                    if ((uint)strip < (uint)laserOn.Length) laserOn[strip] = false;
                    if (strip == laserPointStrip) { LaserPoint = null; laserPointStrip = -1; }
                    break;
            }

        // Is the laser on the watch (a Move came and no Leave since, or SteamVR says this overlay is the hover target)? A fresh touch gives a short buzz.
        int onOverlay = -1;
        for (int i = 0; i < overlays.Count && onOverlay < 0; i++)
            if (i < laserOn.Length && laserOn[i]) onOverlay = i;
        for (int i = 0; i < overlays.Count && onOverlay < 0; i++)
            if (v.IsHoverTarget(overlays[i])) onOverlay = i;
        laserOver = onOverlay >= 0;
        if (laserOver && !wasLaserOver && !grabbing) v.LaserHaptic(overlays[onOverlay], .02f, 160f, .35f);
        wasLaserOver = laserOver;

        float seconds = Math.Clamp((now - resizeTick) / 1000f, 0, .05f);
        resizeTick = now;
        if (now < resizeUntil)
        {
            sizeExact = NextSize(sizeExact, settings.WatchSizePercent, wasResizing, resizeDirection, seconds);
            int resized = (int)MathF.Round(sizeExact);
            if (resized != settings.WatchSizePercent)
            {
                settings.WatchSizePercent = resized;
                store.MarkDirty();
                SettingsChangedByWatch?.Invoke();
            }
            StatusText = $"Watch size {settings.WatchSizePercent}%. Joystick right: bigger, left: smaller.";
        }
        else sizeExact = settings.WatchSizePercent;

        // How close the pointing hand is to the watch (before the watch follows a grab): inside the zone a squeeze grabs, nearer than the arm distance the grip action is armed.
        float distance = hand.Tracked ? System.Numerics.Vector3.Distance(hand.Matrix.Position, panel.Position) : float.MaxValue;
        bool inZone = distance < Math.Max(GrabNearMeters, width * 1.5f);
        bool reachable = IsReachable(hand.Tracked, hit, distance, width);
        grabInZone = inZone && hand.Tracked;

        if (grabbing)
        {
            var holder = grabByLaser ? v.DevicePose(grabDevice) : hand;
            bool holding = grabByLaser ? !laserReleased : input.Grab.Held;
            if (holding && holder.Tracked)
            {
                // Rigid follow: relative = inverse(wrist) * (holder * offset), position and rotation.
                var heldPanel = WatchPose.Multiply(holder.Matrix, grabOffset);
                grabRelative = WatchPose.Multiply(WatchPose.Inverse(wrist.Matrix), heldPanel);
                relative = grabRelative;
                panel = heldPanel;
                StatusText = grabByLaser ? "Moving the watch. Release the trigger to place it." : "Moving the watch. Release the grip to place it.";
            }
            else
            {
                ReleaseGrab(save: true);
                relative = poseCache.Get(settings);
                panel = WatchPose.Multiply(wrist.Matrix, relative);
            }
        }
        else if (laserPressed && !laserReleased)
        {
            var holder = v.DevicePose(laserDevice);
            if (!holder.Tracked) { holder = hand; laserDevice = v.HandIndex(pointerHand); }
            if (holder.Tracked)
            {
                StartGrab(holder, panel, relative, byLaser: true, laserDevice);
                if ((uint)laserDownOverlay < (uint)overlays.Count) v.LaserHaptic(overlays[laserDownOverlay], .05f, 160f, .7f); // the grab took hold
            }
        }
        else if (GripStartsGrab(input.Grab.Held, grabWasHeld, input.Grab.Pressed, hand.Tracked, inZone, hit))
            StartGrab(hand, panel, relative, byLaser: false, uint.MaxValue);

        // Arm the grip action (read from the next tick on) while the pointing hand is within reach of the watch or holds it.
        grabArmed = reachable || grabbing && !grabByLaser;
        grabWasHeld = GripStillHeld(input.Grab.Active, input.Grab.Held, inZone, hit);
        if (!grabArmed) armedSinceMs = 0;
        else if (armedSinceMs == 0) armedSinceMs = now;
        if (!grabbing && StatusText is null)
        {
            if (grabArmed && !input.Grab.Active && now - armedSinceMs >= GripNotSetUpMs) StatusText = "Grip is not set up. Press Controller bindings.";
            else if (reachable || laserOver) StatusText = $"Squeeze grip near the watch, or point with your {(pointerHand == Hand.Left ? "left" : "right")} hand and hold the trigger.";
        }
    }

    /// <summary>The grip must have been armed this long without any input before the footer says it is not set up.</summary>
    public const long GripNotSetUpMs = 1000;

    /// <summary>
    /// A grip squeeze starts a grab: it is held and was not held last tick (a fresh squeeze, or a held grip that arrived in the zone), the hand is tracked, and the hand is in the
    /// zone or the ray hits the watch with a real new press (a held grip that only sweeps over the watch from far does not grab).
    /// </summary>
    internal static bool GripStartsGrab(bool held, bool wasHeld, bool pressed, bool handTracked, bool inZone, bool hit) =>
        held && !wasHeld && handTracked && (inZone || hit && pressed);

    /// <summary>
    /// Whether the grip counts as already held next tick: only while the hand is in the zone or on the watch. So a grip held while the hand moves in counts the moment it enters the zone,
    /// and a grip held inside the zone that did not grab needs a new squeeze. An inactive grip (grab set not armed: its state is unknown) counts as held, so the first armed tick
    /// never starts a grab: a grip already held when the dashboard opens near the watch, or when a ray sweep arms it, cannot grab (the arm ring, 0.40 m vs 0.25 m, is passed first).
    /// </summary>
    internal static bool GripStillHeld(bool active, bool held, bool inZone, bool hit) => !active || held && (inZone || hit);

    /// <summary>The grip action is armed: the hand is tracked and the ray hits the watch, or the hand is within max(<see cref="GrabArmMeters"/>, 2.5 x width) of it.</summary>
    internal static bool IsReachable(bool handTracked, bool hit, float distance, float width) =>
        handTracked && (hit || distance < Math.Max(GrabArmMeters, width * 2.5f));

    private void StartGrab(TrackedPose holder, Matrix34 panel, Matrix34 relative, bool byLaser, uint device)
    {
        grabbing = true;
        grabByLaser = byLaser;
        grabDevice = device;
        grabOffset = WatchPose.Multiply(WatchPose.Inverse(holder.Matrix), panel);
        grabRelative = relative;
    }

    /// <summary>
    /// One joystick-resize step in percent (10..250). A resize that just started counts from the saved size, never from a stale or unset <paramref name="exact"/>
    /// (the panel may have changed the size meanwhile); the step is at most 50 ms worth of <see cref="ResizePercentPerSecond"/>.
    /// </summary>
    internal static float NextSize(float exact, int savedPercent, bool wasResizing, int direction, float seconds)
    {
        float start = wasResizing && float.IsFinite(exact) ? exact : Math.Clamp(savedPercent, 10, 250);
        float step = float.IsFinite(seconds) ? Math.Clamp(seconds, 0, .05f) : 0;
        return Math.Clamp(start + Math.Sign(direction) * ResizePercentPerSecond * step, 10, 250);
    }

    /// <summary>The size in pixels a strip reports its laser position in (its part of the texture); this is also its mouse scale.</summary>
    internal static Size StripPixels(WatchStrip strip, Size texture) =>
        new(Math.Max(1, (int)MathF.Round((strip.UMax - strip.UMin) * texture.Width)), Math.Max(1, (int)MathF.Round((strip.VMax - strip.VMin) * texture.Height)));

    /// <summary>A strip-local laser position (pixels in <see cref="StripPixels"/>, y up) as a point of the whole texture (pixels, y down).</summary>
    internal static PointF LaserToTexture(WatchStrip strip, Size texture, float x, float yUp) =>
        new(strip.UMin * texture.Width + x, strip.VMin * texture.Height + StripPixels(strip, texture).Height - yUp);

    /// <summary>
    /// Lets go of the watch. With <paramref name="save"/> the new pose is validated (re-orthonormalised, finite, within 1 m) and kept for the watch hand at once; an invalid one is dropped.
    /// Like the source it is saved (marked changed, <see cref="SettingsChangedByWatch"/>) <see cref="SaveDelayMs"/> later.
    /// </summary>
    private void ReleaseGrab(bool save)
    {
        if (!grabbing) return;
        grabbing = false;
        poseDirty = true;
        if (!save) return;
        if (WatchPose.Sanitize(WatchPose.ToArray(grabRelative)) is not Matrix34 valid) return;
        var settings = store.Current;
        float[] array = WatchPose.ToArray(valid);
        if (settings.WatchHand == WatchHand.Left) settings.WatchPoseLeft = array; else settings.WatchPoseRight = array;
        poseCache.Invalidate();
        savePoseAt = AppClock.Ms + SaveDelayMs;
    }

    public void Dispose()
    {
        link.Changed -= OnLinkChanged;
        if (vr is { } connection)
            try
            {
                foreach (ulong handle in handles) connection.DestroyOverlay(handle);
                if (padHandle != 0) connection.DestroyOverlay(padHandle);
            }
            catch (Exception) { }
        handles.Clear();
        padHandle = 0;
        vr = null;
        bitmap?.Dispose();
        bitmap = null;
    }
}

/// <summary>The saved pose of the watch hand as a validated matrix, parsed again only when the saved array, the hand or an invalidation changes it.</summary>
internal sealed class WatchPoseCache
{
    private float[]? array;
    private WatchHand hand;
    private Matrix34 pose;
    private bool valid;

    public void Invalidate() => valid = false;

    public Matrix34 Get(AppSettings settings)
    {
        float[]? saved = settings.WatchHand == WatchHand.Left ? settings.WatchPoseLeft : settings.WatchPoseRight;
        if (valid && hand == settings.WatchHand && ReferenceEquals(saved, array)) return pose;
        (array, hand, valid) = (saved, settings.WatchHand, true);
        pose = WatchPose.Sanitize(saved) ?? WatchPose.DefaultPose(settings.WatchHand);
        return pose;
    }
}
