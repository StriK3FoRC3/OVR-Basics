// OpenVR input: the main action set (/actions/main: click = trigger, aim pose, haptic = the click pulse) and the grab set (/actions/watchmove: grab = grip, armed only while the watch can be moved).
// The actions are declared in SteamVR/actions.json with default bindings for Touch, Index (knuckles) and Vive controllers; the user can rebind them in SteamVR.
using System.Runtime.InteropServices;

namespace OvrBasics;

/// <summary>State of one boolean action for one hand: <see cref="Held"/> now, <see cref="Pressed"/> / <see cref="Released"/> only on the update where it changed. <see cref="Active"/> false = no binding or no input delivered (all else false).</summary>
internal readonly record struct ButtonState(bool Active, bool Held, bool Pressed, bool Released);

/// <summary>Trigger (click) and grip (grab) of one hand.</summary>
internal readonly record struct HandInput(ButtonState Click, ButtonState Grab);

internal sealed unsafe partial class OpenVr
{
    // IVRInput_011 slots: 0 SetActionManifestPath, 1 GetActionSetHandle, 2 GetActionHandle, 3 GetInputSourceHandle, 4 UpdateActionState, 5 GetDigitalActionData.
    private const int OverlayGlobalPriority = 0x01000000; // Valve's minimum overlay-global input priority.
    // Slot 7 = GetPoseActionDataRelativeToNow (slot 8 ForNextFrame has no predictedSeconds argument).
    private ulong mainSet, moveSet, clickAction, grabAction, aimAction, hapticAction, leftSource, rightSource;

    /// <summary>Null when the app manifest and actions loaded; else why trigger/grip input is unavailable (the watch can still be shown).</summary>
    public string? InputError { get; private set; }

    private void RegisterInput(bool addManifest)
    {
        try
        {
            if (addManifest) AddOwnManifest(); // OpenVr.Applications.cs: first removes a registration of the same key that points at another exe
            UseString(AppKey, text =>
                Check(((delegate* unmanaged<uint, byte*, int>)Slot(applications, 11))((uint)Environment.ProcessId, text), "Identify SteamVR app"));
            UseString(Path.Combine(Assets, "actions.json"), text =>
                Check(((delegate* unmanaged<byte*, int>)Slot(input, 0))(text), "Load controller actions"));
            mainSet = ReadHandle(1, "/actions/main");
            clickAction = ReadHandle(2, "/actions/main/in/click");
            moveSet = ReadHandle(1, "/actions/watchmove"); // its own set (as /actions/wristmove in OVR Space Control): it runs at overlay-global priority while the dashboard is open
            grabAction = ReadHandle(2, "/actions/watchmove/in/grab");
            aimAction = ReadHandle(2, "/actions/main/in/aim");
            leftSource = ReadHandle(3, "/user/hand/left");
            rightSource = ReadHandle(3, "/user/hand/right");
        }
        catch (InvalidOperationException exception) { InputError = exception.Message; }
        if (InputError is not null) return;
        try { hapticAction = ReadHandle(2, "/actions/main/out/haptic"); }
        catch (InvalidOperationException) { } // no click pulse; clicks work without it
    }

    private ulong ReadHandle(int slot, string path)
    {
        ulong result = 0;
        UseString(path, text =>
        {
            ulong handle = 0;
            Check(((delegate* unmanaged<byte*, ulong*, int>)Slot(input, slot))(text, &handle), "Load " + path);
            result = handle;
        });
        return result;
    }

    /// <summary>
    /// Refreshes the action state; call once per tick before <see cref="ReadHand"/> (the pressed/released flags are relative to the previous call).
    /// <paramref name="takeFromGame"/> runs the main set at overlay-global priority, so a trigger used on the watch does not reach the game.
    /// <paramref name="armGrab"/> (the pointing hand) also runs the grab set (grip) at overlay-global priority, restricted to that hand: needed while the SteamVR dashboard
    /// is open, where normal-priority sets get no input (as OVR Space Control's /actions/wristmove). Armed only while moving the watch is possible, so the grip stays with the game otherwise.
    /// </summary>
    public void UpdateInput(bool takeFromGame, Hand? armGrab = null)
    {
        if (InputError is not null || mainSet == 0) return;
        ActionSet* sets = stackalloc ActionSet[2];
        uint count = 0;
        sets[count++] = new ActionSet { Handle = mainSet, Priority = takeFromGame ? OverlayGlobalPriority : 0 };
        if (armGrab is Hand hand && moveSet != 0)
            sets[count++] = new ActionSet { Handle = moveSet, RestrictedToDevice = hand == Hand.Left ? leftSource : rightSource, Priority = OverlayGlobalPriority };
        Check(((delegate* unmanaged<ActionSet*, uint, uint, int>)Slot(input, 4))(sets, (uint)sizeof(ActionSet), count), "Read controller actions");
    }

    /// <summary>Trigger and grip of a hand as of the last <see cref="UpdateInput"/>. Inactive states when input is unavailable (the grip also while the grab set was not armed).</summary>
    public HandInput ReadHand(Hand hand)
    {
        if (InputError is not null || mainSet == 0) return default;
        ulong source = hand == Hand.Left ? leftSource : rightSource;
        return new HandInput(ReadButton(clickAction, source), ReadButton(grabAction, source));
    }

    /// <summary>Standing-space pose of the controller's aim (pose/tip) action; false when input or the pose is unavailable or untracked (use the raw hand pose then).</summary>
    public bool TryAimPose(Hand hand, out Matrix34 pose)
    {
        pose = default;
        if (InputError is not null || aimAction == 0) return false;
        PoseAction data = default;
        // IVRInput slot 7 GetPoseActionDataRelativeToNow(action, origin, predictedSeconds = 0, data*, size, restrictToDevice); sizeof(InputPoseActionData_t) = 96.
        int error = ((delegate* unmanaged<ulong, int, float, PoseAction*, uint, ulong, int>)Slot(input, 7))
            (aimAction, Standing, 0, &data, (uint)sizeof(PoseAction), hand == Hand.Left ? leftSource : rightSource);
        if (error != 0 || data.Active == 0 || !data.Pose.Tracked) return false;
        pose = data.Pose.Matrix;
        return true;
    }

    /// <summary>
    /// A vibration on the controller of one hand, at once. Returns the SteamVR error code (-1 = not sent). The app ignores a failure: never throws, never drops the link.
    /// IVRInput_011 slot 23 = TriggerHapticVibrationAction(action, startSecondsFromNow, durationSeconds, frequency, amplitude, restrictToDevice). Counted from the field order of
    /// struct IVRInput in Valve's openvr_api.cs (IVRInput_Version "IVRInput_011"): 0 to 5 as above, 6 analog, 7 and 8 pose, 9 skeletal action, 10 and 11 dominant hand,
    /// 12 and 13 eye tracking, 14 to 16 bones, 17 reference transforms, 18 tracking level, 19 to 21 skeletal data, 22 decompress, 23 haptic, 24 to 31 origins and bindings, 32 OpenBindingUI.
    /// </summary>
    public int Haptic(Hand hand, float seconds, float hz, float amplitude)
    {
        if (InputError is not null || hapticAction == 0) return -1;
        try
        {
            return ((delegate* unmanaged<ulong, float, float, float, float, ulong, int>)Slot(input, 23))
                (hapticAction, 0, seconds, hz, amplitude, hand == Hand.Left ? leftSource : rightSource);
        }
        catch (Exception) { return -1; }
    }

    private ButtonState ReadButton(ulong action, ulong source)
    {
        DigitalActionData data = default;
        int error = ((delegate* unmanaged<ulong, DigitalActionData*, uint, ulong, int>)Slot(input, 5))(action, &data, (uint)sizeof(DigitalActionData), source);
        if (error != 0 || data.Active == 0) return default;
        bool held = data.State != 0, changed = data.Changed != 0;
        return new ButtonState(true, held, held && changed, !held && changed);
    }

    // ---- Laser events on the watch strips (the dashboard laser sends them as overlay mouse events) ----

    internal enum LaserKind { Move, Down, Up, Leave, Scroll }

    /// <summary>One laser event of a strip: <see cref="Device"/> = the controller that sent it; <see cref="X"/>, <see cref="YUp"/> = mouse position in strip pixels (y up); <see cref="ScrollX"/> = joystick left/right (Scroll only).</summary>
    internal readonly record struct LaserEvent(LaserKind Kind, uint Device, float X, float YUp, float ScrollX);

    /// <summary>
    /// Turns the laser on for one strip: mouse input with the strip's pixel size as mouse scale (IVROverlay_028 slot 50 SetOverlayInputMethod = 1 mouse, slot 52 SetOverlayMouseScale),
    /// and the SendVRSmoothScrollEvents flag (slot 11 SetOverlayFlag, 131072) so the joystick under the laser arrives as scroll events.
    /// </summary>
    public void EnableWatchLaser(ulong handle, Size stripPixels)
    {
        SetOverlayMouseInput(handle, true, stripPixels);
        SetOverlayFlag(handle, 131072, true);
    }

    /// <summary>
    /// Reads and drops the pending events of every strip (index = position in <paramref name="handles"/>). VREvent_t (64 bytes read, slot 48 PollNextOverlayEvent):
    /// eventType @0, trackedDeviceIndex @4, data union @16: mouse x @16, y @20, button @24; scroll xdelta @16. Only the left mouse button counts (as in the wrist menu of OVR Space Control).
    /// Events: MouseMove 300, MouseButtonDown 301, MouseButtonUp 302, FocusLeave 304, ScrollSmooth 309, OverlayHidden 501.
    /// </summary>
    public void ReadWatchLaser(IReadOnlyList<ulong> handles, List<(int Strip, LaserEvent Event)> events)
    {
        uint* data = stackalloc uint[16];
        for (int strip = 0; strip < handles.Count; strip++)
            for (int read = 0; read < MaxLaserEventsPerStrip
                && ((delegate* unmanaged<ulong, uint*, uint, byte>)Slot(overlay, SlotPollEvent))(handles[strip], data, 64) != 0; read++) // bounded: a runaway queue cannot hang the UI tick
                if (DecodeLaser(new ReadOnlySpan<uint>(data, 16), out var laser)) events.Add((strip, laser));
    }

    /// <summary>Events read per strip and tick at most (the rest stay queued for the next tick).</summary>
    internal const int MaxLaserEventsPerStrip = 256;

    /// <summary>One VREvent_t (as 16 uints) as a laser event; false for other events and for non-finite positions or scroll deltas (never handed on).</summary>
    internal static bool DecodeLaser(ReadOnlySpan<uint> data, out LaserEvent laser)
    {
        laser = default;
        if (data.Length < 7) return false;
        uint type = data[0], device = data[1];
        float x = BitConverter.UInt32BitsToSingle(data[4]), y = BitConverter.UInt32BitsToSingle(data[5]);
        bool finite = float.IsFinite(x) && float.IsFinite(y);
        if (type is 304 or 501) { laser = new LaserEvent(LaserKind.Leave, device, 0, 0, 0); return true; }
        // A press or release always counts (a dropped release would leave the watch held); a garbage position is zeroed.
        if ((type is 301 or 302) && data[6] == 1) { laser = new LaserEvent(type == 301 ? LaserKind.Down : LaserKind.Up, device, finite ? x : 0, finite ? y : 0, 0); return true; }
        if (type == 300 && finite) { laser = new LaserEvent(LaserKind.Move, device, x, y, 0); return true; }
        if (type == 309 && float.IsFinite(x) && x != 0) { laser = new LaserEvent(LaserKind.Scroll, device, 0, 0, x); return true; }
        return false;
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct ActionSet
    {
        [FieldOffset(0)] public ulong Handle;
        [FieldOffset(8)] public ulong RestrictedToDevice;
        [FieldOffset(28)] public int Priority;
    }

    // InputPoseActionData_t (packed 8, 96 bytes): bActive @0, activeOrigin @8, pose (TrackedDevicePose_t, 80 bytes) @16.
    [StructLayout(LayoutKind.Explicit, Size = 96)]
    private struct PoseAction
    {
        [FieldOffset(0)] public byte Active;
        [FieldOffset(16)] public TrackedPose Pose;
    }

    // InputDigitalActionData_t (packed 8): bActive @0, activeOrigin @8, bState @16, bChanged @17, fUpdateTime @20.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct DigitalActionData
    {
        [FieldOffset(0)] public byte Active;
        [FieldOffset(8)] public ulong Origin;
        [FieldOffset(16)] public byte State;
        [FieldOffset(17)] public byte Changed;
    }
}
