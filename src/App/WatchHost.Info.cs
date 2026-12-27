// WatchHost, info side: the clock, the battery chips (read every 5 s) and the layout that follows them. Plus the pure battery chip builder.
namespace OvrBasics;

internal sealed partial class WatchHost
{
    /// <summary>Milliseconds between battery reads.</summary>
    public const long BatteryReadMs = 5000;
    /// <summary>The info area has room for this many tracker chips (T1..T9).</summary>
    public const int MaxTrackers = 9;

    /// <summary>The clock and battery chips the watch shows now (read-only; the config panel preview uses it while SteamVR is connected).</summary>
    public WatchInfoState CurrentInfo => info;

    private WatchLayout? layout;
    private WatchInfoState info = new(DateTime.Now, []);
    private long timeKey = long.MinValue, nextBatteryRead;

    /// <summary>Clock and batteries. A new shown minute (second with seconds) or a changed percent / charging mark redraws; a changed chip set also lays out again.</summary>
    private void UpdateInfo(OpenVr v, AppSettings settings, long now)
    {
        var time = DateTime.Now;
        long key = time.Ticks / (settings.ShowSeconds ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute);
        var chips = info.Batteries;
        IReadOnlyList<BatteryChip> Rebuild(IReadOnlyList<BatteryChip> current)
        {
            watched.Clear();
            var read = BuildChips(devicesRead, adbRead, DateTime.UtcNow, litSet, watched);
            shake.Retain(watched);
            if (read.SequenceEqual(current)) return current;
            if (!read.Select(IdentityOf).SequenceEqual(current.Select(IdentityOf))) layoutDirty = true;
            contentDirty = true;
            return read;
        }
        if (!settings.ShowBattery)
        {
            if (chips.Count > 0) { chips = []; layoutDirty = true; }
            if (watched.Count > 0) { watched.Clear(); shake.Retain(watched); litSet.Clear(); }
        }
        else
        {
            bool rebuild = false;
            if (now >= nextBatteryRead)
            {
                nextBatteryRead = now + BatteryReadMs;
                devicesRead = v.ReadBatteries();
                adbRead = settings.AdbControllerBattery ? AdbSnapshotGet?.Invoke() : null;
                rebuild = true;
            }
            if (rebuild) chips = Rebuild(chips);
            if (UpdateShake(v, settings, now)) chips = Rebuild(chips);
        }
        if (key != timeKey || !ReferenceEquals(chips, info.Batteries))
        {
            if (key != timeKey) contentDirty = true;
            timeKey = key;
            info = new WatchInfoState(time, chips);
        }
    }

    private readonly ShakeDetector shake = new();
    private readonly List<uint> watched = [];
    private readonly Dictionary<uint, float> litSet = [];
    private readonly TrackedPose[] shakePoses = new TrackedPose[64];
    private IReadOnlyList<DeviceBattery> devicesRead = [];
    private AdbSnapshot? adbRead;

    /// <summary>
    /// Feeds the positions of the tracker chips' devices (one native call per pass, none without such a device) to the shake detector and works out how lit each one is.
    /// True when a level changed (the chips must be built again): only while a fade runs, never while all levels stay 0 or 1. Never throws: a failed read just means nothing is lit.
    /// </summary>
    private bool UpdateShake(OpenVr v, AppSettings settings, long now)
    {
        try
        {
            if (watched.Count > 0 && settings.BatteryTrackers)
            {
                int count = 0;
                foreach (uint index in watched) count = Math.Max(count, (int)index + 1);
                v.DevicePoses(shakePoses, count);
                foreach (uint index in watched)
                {
                    ref var pose = ref shakePoses[index];
                    if (pose.Tracked) shake.Feed(index, pose.Matrix.TX, pose.Matrix.TY, pose.Matrix.TZ, now);
                }
            }
            return shake.UpdateLevels(settings.BatteryTrackers ? watched : [], now, litSet);
        }
        catch { return false; }
    }

    private static string IdentityOf(BatteryChip chip) => chip.Kind + ":" + chip.ShortLabel;

    private void RebuildLayout(AppSettings settings)
    {
        var next = WatchLayout.Create(settings, info);
        if (layout is null || !layout.SameGeometry(next))
        {
            stripsDirty = poseDirty = textureDirty = true;
            lastSig = default;
        }
        layout = next;
        layoutDirty = false;
        contentDirty = true;
        UpdateLit(settings);
    }

    private HashSet<string> litIds = [], litScratch = [];
    private bool litTracked;

    /// <summary>How often a lit button got a new pattern (self tests).</summary>
    internal int LitRerolls { get; private set; }

    /// <summary>
    /// Works out which toggle buttons on the watch are on (drawn with the lit pattern). Every button that is lit now and was not at the last call
    /// gets a new pattern (<see cref="LitPattern.Reroll"/>, scope <see cref="WatchRender.LitScope"/>): off to on only, whoever flipped it (a click, the Test button, the settings panel);
    /// on to off and a redraw with the same set do nothing. The first call only records (port of OVR Space Control's TrackWristLit). Cheap: called every tick, before anything is drawn.
    /// </summary>
    private void UpdateLit(AppSettings settings)
    {
        litScratch.Clear();
        if (layout is not null)
            foreach (var slot in layout.Slots)
                foreach (var button in settings.Buttons)
                    if (button.Id == slot.ButtonId)
                    {
                        if (button.Kind == ButtonKind.Toggle && button.ToggleOn) litScratch.Add(button.Id);
                        break;
                    }
        if (litTracked)
        {
            foreach (string id in litScratch)
                if (!litIds.Contains(id))
                {
                    LitPattern.Reroll(WatchRender.LitScope, id);
                    LitRerolls++;
                    contentDirty = true;
                }
            if (!litIds.SetEquals(litScratch)) contentDirty = true;
        }
        (litIds, litScratch) = (litScratch, litIds);
        litTracked = true;
    }

    /// <summary>The newest ADB read (Battery over ADB); set by AppServices. Only asked while the setting is on.</summary>
    public Func<AdbSnapshot>? AdbSnapshotGet { get; set; }

    /// <summary>
    /// The battery chips from the connected devices; only devices that provide battery status. Labels: HMD, L, R (controllers by role), T1..T9 for trackers and for controllers
    /// without a left/right role, ordered by serial number (then device index) so the numbers stay the same when devices connect in another order.
    /// A Left or Right controller without a battery of its own gets the value of its side from a fresh <paramref name="adb"/> snapshot (not charging); SteamVR's own value always wins.
    /// </summary>
    internal static List<BatteryChip> BuildChips(IReadOnlyList<DeviceBattery> devices, AdbSnapshot? adb = null, DateTime? nowUtc = null, IReadOnlyDictionary<uint, float>? lit = null, List<uint>? watched = null)
    {
        var chips = new List<BatteryChip>();
        DeviceBattery? headset = null, left = null, right = null;
        var trackers = new List<DeviceBattery>();
        var now = nowUtc ?? DateTime.UtcNow;
        foreach (var listed in devices.OrderBy(d => d.Index))
        {
            var device = listed;
            if (!device.ProvidesBattery)
            {
                if (device.Class != DeviceClass.Controller || adb?.For(device.Role, now) is not { } adbPercent) continue;
                device = device with { ProvidesBattery = true, Percent = adbPercent, IsCharging = false };
            }
            switch (device.Class)
            {
                case DeviceClass.Headset: headset ??= device; break;
                case DeviceClass.Controller when device.Role == ControllerRole.Left: left ??= device; break;
                case DeviceClass.Controller when device.Role == ControllerRole.Right: right ??= device; break;
                case DeviceClass.Controller or DeviceClass.Tracker: trackers.Add(device); break;
            }
        }
        if (headset is { } h) chips.Add(new BatteryChip(BatteryDeviceKind.Headset, "HMD", h.Percent, h.IsCharging));
        if (left is { } l) chips.Add(new BatteryChip(BatteryDeviceKind.LeftController, "L", l.Percent, l.IsCharging));
        if (right is { } r) chips.Add(new BatteryChip(BatteryDeviceKind.RightController, "R", r.Percent, r.IsCharging));
        int number = 1;
        foreach (var tracker in trackers.OrderBy(t => t.Serial, StringComparer.Ordinal).ThenBy(t => t.Index).Take(MaxTrackers))
        {
            chips.Add(new BatteryChip(BatteryDeviceKind.Tracker, "T" + number++, tracker.Percent, tracker.IsCharging, lit is not null && lit.TryGetValue(tracker.Index, out float level) ? level : 0));
            watched?.Add(tracker.Index);
        }
        return chips;
    }
}
