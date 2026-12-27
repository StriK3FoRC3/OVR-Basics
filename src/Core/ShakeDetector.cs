// Shake detector: tells which tracker the user shakes (it lights up on the watch). Pure: no OpenVR types, the time comes in with every sample.
// It works from positions (the velocity of tracker drivers differs too much) and gives the lit state as a level 0..1 that fades in and out.
namespace OvrBasics;

internal sealed class ShakeDetector
{
    /// <summary>A sample at or above this speed (m/s) counts.</summary>
    public const float StrongSpeed = .35f;
    public const int ReversalsNeeded = 3;
    /// <summary>The reversals must fall into this time (ms).</summary>
    public const long WindowMs = 900;
    /// <summary>A device without a strong sample for this long (ms) starts over.</summary>
    public const long ForgetMs = 1500;
    /// <summary>How long a shaken device stays lit (ms); another shake extends it.</summary>
    public const long LitMs = 3000;
    /// <summary>The lit level goes 0 to 1 in this time (ms) after a shake, and 1 to 0 in the last <see cref="FadeOutMs"/> of <see cref="LitMs"/>.</summary>
    public const long FadeInMs = 250, FadeOutMs = 600;
    /// <summary>Two positions closer in time than <see cref="MinStepMs"/> or further than <see cref="MaxStepMs"/> (ms) give no velocity.</summary>
    public const long MinStepMs = 2, MaxStepMs = 250;

    private sealed class State
    {
        public bool HasSample;
        public float Px, Py, Pz;
        public long PrevMs;
        public float Dx, Dy, Dz;
        public bool HasDirection;
        public long LastStrong;
        public readonly List<long> Reversals = [];
        public long LitUntil = long.MinValue, RiseStart;
        public float RiseLevel;
    }

    private readonly Dictionary<uint, State> states = [];
    private readonly Dictionary<uint, float> scratch = [];

    /// <summary>One position (metres) of a device at <paramref name="nowMs"/>; the velocity is the step from the device's previous sample.</summary>
    public void Feed(uint device, float x, float y, float z, long nowMs)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return;
        if (!states.TryGetValue(device, out var state)) states[device] = state = new State();
        bool had = state.HasSample;
        float px = state.Px, py = state.Py, pz = state.Pz;
        long step = nowMs - state.PrevMs;
        (state.Px, state.Py, state.Pz, state.PrevMs, state.HasSample) = (x, y, z, nowMs, true);
        if (!had || step < MinStepMs || step > MaxStepMs) return;
        float perSecond = 1000f / step;
        Step(state, (x - px) * perSecond, (y - py) * perSecond, (z - pz) * perSecond, nowMs);
    }

    private static void Step(State state, float x, float y, float z, long nowMs)
    {
        if (state.HasDirection && nowMs - state.LastStrong > ForgetMs) { state.HasDirection = false; state.Reversals.Clear(); }
        if (x * x + y * y + z * z < StrongSpeed * StrongSpeed) return;
        if (state.HasDirection && state.Dx * x + state.Dy * y + state.Dz * z < 0)
        {
            state.Reversals.RemoveAll(t => nowMs - t > WindowMs);
            state.Reversals.Add(nowMs);
            if (state.Reversals.Count >= ReversalsNeeded)
            {
                state.Reversals.Clear();
                // Rise from wherever the level is now (a shake during the fade out does not jump).
                (state.RiseLevel, state.RiseStart, state.LitUntil) = (LevelOf(state, nowMs), nowMs, nowMs + LitMs);
            }
        }
        (state.Dx, state.Dy, state.Dz, state.HasDirection, state.LastStrong) = (x, y, z, true, nowMs);
    }

    /// <summary>The level of the curve: rises from where it was at the last shake by 1 per <see cref="FadeInMs"/>, falls to 0 at the end of the lit time by 1 per <see cref="FadeOutMs"/>; the lower one counts.</summary>
    private static float LevelOf(State state, long nowMs)
    {
        if (nowMs >= state.LitUntil) return 0;
        float rise = state.RiseLevel + Math.Max(0, nowMs - state.RiseStart) / (float)FadeInMs, fall = (state.LitUntil - nowMs) / (float)FadeOutMs;
        return Math.Clamp(Math.Min(rise, fall), 0f, 1f);
    }

    /// <summary>How lit a device is (0 = normal chip, 1 = fully lit).</summary>
    public float Level(uint device, long nowMs) => states.TryGetValue(device, out var state) ? LevelOf(state, nowMs) : 0;

    /// <summary>True from the shake until the lit time is over (the level is 0 at both ends).</summary>
    public bool IsLit(uint device, long nowMs) => states.TryGetValue(device, out var state) && state.LitUntil > nowMs;

    /// <summary>
    /// Puts the lit level of every device in <paramref name="devices"/> that is above 0 into <paramref name="levels"/> (the others are left out).
    /// True when that is different from what <paramref name="levels"/> held, so the chips must be drawn again: never while all levels stay the same (0 or 1).
    /// </summary>
    public bool UpdateLevels(IReadOnlyList<uint> devices, long nowMs, Dictionary<uint, float> levels)
    {
        scratch.Clear();
        foreach (uint device in devices)
        {
            float level = Level(device, nowMs);
            if (level > 0) scratch[device] = level;
        }
        bool same = scratch.Count == levels.Count;
        if (same)
            foreach (var (device, level) in scratch)
                if (!levels.TryGetValue(device, out float old) || old != level) { same = false; break; }
        if (same) return false;
        levels.Clear();
        foreach (var (device, level) in scratch) levels[device] = level;
        return true;
    }

    /// <summary>The device is gone (disconnected or no longer watched): drop its state.</summary>
    public void Forget(uint device) => states.Remove(device);

    /// <summary>Drops the state of every device that is not in <paramref name="keep"/>.</summary>
    public void Retain(IReadOnlyCollection<uint> keep)
    {
        if (states.Count == 0) return;
        foreach (uint device in states.Keys.Where(d => !keep.Contains(d)).ToList()) states.Remove(device);
    }

    /// <summary>True while any device has state (the host can skip the work when nothing is watched).</summary>
    public bool HasState => states.Count > 0;
}
