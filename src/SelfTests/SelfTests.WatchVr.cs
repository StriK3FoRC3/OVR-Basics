// Self tests: watch bend geometry (strips, ray cast), pose validation, battery chip order, WatchHost without SteamVR. Pure maths, no OpenVR needed.
using System.Numerics;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private const float PanelWidth = .112f, PanelHeight = .0683f;

    private static void TestWatchBend()
    {
        // Flat.
        var flat = WatchBend.Build(PanelWidth, PanelHeight, 0, WatchBendAxis.Rows);
        CheckEqual(flat.Count, 1, "0 % bend = one strip");
        Check(flat[0].Local == Matrix34.Identity, "Flat strip has the identity pose");
        CheckEqual((flat[0].UMin, flat[0].VMin, flat[0].UMax, flat[0].VMax), (0f, 0f, 1f, 1f), "Flat strip shows the whole texture");
        CheckEqual((flat[0].WidthMeters, flat[0].HeightMeters), (PanelWidth, PanelHeight), "Flat strip has the panel size");

        // Strip count rule: ceil(arc / 6 degrees), 1..16.
        CheckEqual(WatchBend.StripCount(0), 1, "0 % = 1 strip");
        CheckEqual(WatchBend.StripCount(1), 1, "1 % = 1 strip");
        CheckEqual(WatchBend.StripCount(5), 1, "5 % (6 degrees) = 1 strip");
        CheckEqual(WatchBend.StripCount(10), 2, "10 % (12 degrees) = 2 strips");
        CheckEqual(WatchBend.StripCount(35), 7, "35 % (42 degrees) = 7 strips");
        CheckEqual(WatchBend.StripCount(36), 8, "36 % (43.2 degrees) = 8 strips");
        CheckEqual(WatchBend.StripCount(100), 16, "100 % (120 degrees) is capped at 16 strips");

        foreach (var axis in new[] { WatchBendAxis.Rows, WatchBendAxis.Columns })
            foreach (int bend in new[] { 10, 35, 60, 100 })
            {
                string name = $"{axis} {bend} %";
                var strips = WatchBend.Build(PanelWidth, PanelHeight, bend, axis);
                int n = strips.Count;
                CheckEqual(n, WatchBend.StripCount(bend), name + " strip count");
                bool rows = axis == WatchBendAxis.Rows;

                // The bounds tile the texture exactly.
                bool tiled = true;
                for (int i = 0; i < n; i++)
                {
                    float from = i / (float)n, to = (i + 1) / (float)n;
                    var s = strips[i];
                    tiled &= rows ? s.UMin == 0 && s.UMax == 1 && s.VMin == from && s.VMax == to : s.VMin == 0 && s.VMax == 1 && s.UMin == from && s.UMax == to;
                    if (i > 0) tiled &= rows ? s.VMin == strips[i - 1].VMax : s.UMin == strips[i - 1].UMax;
                }
                Check(tiled, name + " texture bounds tile 0..1 without gap or overlap");

                // Sizes: the bent dimension is cut into n equal parts, the other one stays whole.
                float cut = (rows ? PanelHeight : PanelWidth) / n;
                Check(strips.All(s => rows ? Near(s.WidthMeters, PanelWidth, 1e-6f) && Near(s.HeightMeters, cut, 1e-6f)
                    : Near(s.WidthMeters, cut, 1e-6f) && Near(s.HeightMeters, PanelHeight, 1e-6f)), name + " strip sizes");
                Check(Near(strips.Sum(s => rows ? s.HeightMeters : s.WidthMeters), rows ? PanelHeight : PanelWidth, 1e-5f), name + " total arc length = panel size");

                // Neighbours share their edge (both corners), no gap, no overlap.
                float worst = 0;
                for (int i = 1; i < n; i++)
                {
                    foreach (float side in new[] { -.5f, .5f })
                    {
                        var a = strips[i - 1]; var b = strips[i];
                        // rows: the previous strip is above (its bottom edge meets the next strip's top edge); columns: the previous one is left (right edge meets left edge)
                        var pa = rows ? a.Local.Transform(new Vector3(side * a.WidthMeters, -a.HeightMeters / 2, 0)) : a.Local.Transform(new Vector3(a.WidthMeters / 2, side * a.HeightMeters, 0));
                        var pb = rows ? b.Local.Transform(new Vector3(side * b.WidthMeters, b.HeightMeters / 2, 0)) : b.Local.Transform(new Vector3(-b.WidthMeters / 2, side * b.HeightMeters, 0));
                        worst = Math.Max(worst, Vector3.Distance(pa, pb));
                    }
                }
                Check(worst < 1e-5f, name + $" neighbours share their edge (worst gap {worst:0.0e+0} m)");

                // Symmetric about the centre, convex (edges bend away, z < 0), middle touches z = 0.
                bool symmetric = true;
                for (int i = 0; i < n; i++)
                {
                    var p = strips[i].Local.Position; var q = strips[n - 1 - i].Local.Position;
                    symmetric &= rows ? Near(p.Y, -q.Y, 1e-6f) && Near(p.Z, q.Z, 1e-6f) && Near(p.X, 0, 1e-6f) : Near(p.X, -q.X, 1e-6f) && Near(p.Z, q.Z, 1e-6f) && Near(p.Y, 0, 1e-6f);
                }
                Check(symmetric, name + " is symmetric about the centre");
                Check(strips[0].Local.Position.Z < -1e-4f && strips[n - 1].Local.Position.Z < -1e-4f, name + " edges bend away (negative z)");
                float middle = strips[(n - 1) / 2].Local.Position.Z;
                Check(middle <= 1e-6f && middle > -.002f && strips.All(s => s.Local.Position.Z <= middle + 1e-6f), name + " middle strip is the nearest, z near 0");
                Check(strips.All(s => Near(s.Local.Rotate(Vector3.UnitZ).Length(), 1, 1e-5f)), name + " strip axes are unit length");
            }

        // Ray cast. A panel somewhere in the room, turned, so the maths is not accidentally axis aligned.
        var pose = WatchPose.Multiply(Matrix34.FromBasis(new Vector3(0, 0, 1), Vector3.UnitY, new Vector3(-1, 0, 0), new Vector3(.3f, 1.2f, -.4f)), Matrix34.Identity);
        foreach (var axis in new[] { WatchBendAxis.Rows, WatchBendAxis.Columns })
            foreach (int bend in new[] { 0, 35, 100 })
            {
                string name = $"{axis} {bend} %";
                var strips = WatchBend.Build(PanelWidth, PanelHeight, bend, axis);
                var front = pose.Rotate(Vector3.UnitZ);
                // Straight on at the centre.
                bool centre = WatchBend.Raycast(strips, pose, pose.Position + front * .3f, -front, 1.5f, out var uv, out float distance);
                Check(centre && Near(uv.X, .5f, .005f) && Near(uv.Y, .5f, .005f) && Near(distance, .3f, .002f), name + $" centre ray gives (0.5, 0.5), got {uv}");
                // Corners and edges map back.
                int bad = 0;
                foreach (float u in new[] { .02f, .5f, .98f })
                    foreach (float v in new[] { .02f, .5f, .98f })
                    {
                        var (world, normal) = SurfacePoint(strips, pose, axis, u, v);
                        bool hit = WatchBend.Raycast(strips, pose, world + normal * .2f, -normal, 1.5f, out var got, out _);
                        if (!hit || Math.Abs(got.X - u) > .01f || Math.Abs(got.Y - v) > .01f) bad++;
                    }
                CheckEqual(bad, 0, name + " nine surface points map back within 1 %");
                // Back side and reach.
                Check(!WatchBend.Raycast(strips, pose, pose.Position - front * .3f, front, 1.5f, out _, out _), name + " a ray from behind misses");
                Check(!WatchBend.Raycast(strips, pose, pose.Position + front * 1.6f, -front, 1.5f, out _, out _), name + " a hit beyond 1.5 m misses");
                Check(WatchBend.Raycast(strips, pose, pose.Position + front * 1.4f, -front, 1.5f, out _, out _), name + " a hit inside 1.5 m counts");
                Check(!WatchBend.Raycast(strips, pose, pose.Position + front * .3f + pose.Rotate(Vector3.UnitX) * 1f, -front, 1.5f, out _, out _), name + " a ray beside the panel misses");
            }
    }

    private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

    /// <summary>The grab pad (size, depth behind every strip) and the grip rules (arrival, ray sweep, fresh press, re-squeeze).</summary>
    private static void TestWatchGrab()
    {
        foreach (var axis in new[] { WatchBendAxis.Rows, WatchBendAxis.Columns })
            foreach (int bend in new[] { 0, 35, 100 })
            {
                string name = $"{axis} {bend} %";
                var strips = WatchBend.Build(PanelWidth, PanelHeight, bend, axis);
                float depth = WatchBend.BackDepth(strips);
                bool deepEnough = true;
                foreach (var strip in strips)
                    foreach (float sx in new[] { -.5f, .5f })
                        foreach (float sy in new[] { -.5f, .5f })
                            deepEnough &= -strip.Local.Transform(new Vector3(sx * strip.WidthMeters, sy * strip.HeightMeters, 0)).Z <= depth + 1e-7f;
                Check(deepEnough, name + " back depth reaches every strip corner");
                if (bend == 0) CheckEqual(depth, 0f, "Flat watch: back depth 0");
                else
                {
                    double arc = bend / 100.0 * WatchBend.MaxArcDegrees * Math.PI / 180, delta = arc / strips.Count;
                    double length = axis == WatchBendAxis.Rows ? PanelHeight : PanelWidth, radius = length / strips.Count / (2 * Math.Sin(delta / 2));
                    Check(Near(depth, (float)(radius * (1 - Math.Cos(arc / 2))), 1e-5f), name + $" back depth = R (1 - cos(arc / 2)), got {depth:0.00000}");
                }
                // The pad pose lies behind the furthest strip edge.
                Check(WatchHost.PadLocal(depth).Position.Z <= -depth - WatchHost.PadBackGap + 1e-7f && strips.All(s => s.Local.Position.Z > WatchHost.PadLocal(depth).Position.Z), name + " the pad is behind every strip");
            }

        var (padWidth, padHeight) = WatchHost.PadSizeFor(.106f, .063f);
        Check(Near(padWidth, .176f, 1e-6f) && Near(padHeight, .133f, 1e-6f), "Pad size = watch size + 0.07 m");
        CheckEqual(WatchHost.PadTextureFor(padWidth, padHeight), new Size(128, 97), "Pad texture is 128 wide, the height follows the aspect");
        CheckEqual(WatchHost.PadTextureFor(1f, .001f), new Size(128, 1), "Pad texture is at least 1 px high");

        // Grip rules. Held on arrival in the zone starts a grab (the grip was squeezed far away: not counted as held there).
        bool held = WatchHost.GripStillHeld(active: true, held: true, inZone: false, hit: false);
        Check(!held, "A grip held far from the watch does not count as held");
        Check(WatchHost.GripStartsGrab(held: true, wasHeld: held, pressed: false, handTracked: true, inZone: true, hit: false), "Grip held on arrival in the zone starts a grab");
        // Held while only the ray sweeps over the watch: no grab, and it stays 'held' so it never starts later.
        Check(!WatchHost.GripStartsGrab(held: true, wasHeld: false, pressed: false, handTracked: true, inZone: false, hit: true), "Grip held while the ray sweeps over the watch does not grab");
        Check(WatchHost.GripStillHeld(true, true, false, true) && !WatchHost.GripStartsGrab(true, true, false, true, false, true), "...and does not grab on the next tick either");
        // A fresh press with a ray hit grabs.
        Check(WatchHost.GripStartsGrab(held: true, wasHeld: false, pressed: true, handTracked: true, inZone: false, hit: true), "A fresh press with a ray hit grabs");
        Check(!WatchHost.GripStartsGrab(held: true, wasHeld: false, pressed: true, handTracked: true, inZone: false, hit: false), "A fresh press far from the watch without a hit does not grab");
        // Held inside the zone without a grab needs a new squeeze.
        bool stillHeld = WatchHost.GripStillHeld(true, true, inZone: true, hit: false);
        Check(stillHeld && !WatchHost.GripStartsGrab(true, stillHeld, false, true, true, false), "A grip held in the zone that did not grab needs a new squeeze");
        bool released = WatchHost.GripStillHeld(true, false, true, false);
        Check(!released && WatchHost.GripStartsGrab(true, released, true, true, true, false), "...after a release the next squeeze grabs");
        Check(!WatchHost.GripStartsGrab(true, false, true, handTracked: false, true, true), "An untracked hand never grabs");
        // Grab set not armed last tick (dashboard just opened, or a ray sweep just armed it): the grip state was unknown, so it counts as held and the first armed tick never grabs.
        bool unarmed = WatchHost.GripStillHeld(active: false, held: false, inZone: false, hit: false);
        Check(unarmed && !WatchHost.GripStartsGrab(held: true, wasHeld: unarmed, pressed: true, handTracked: true, inZone: true, hit: true), "A grip already held on the first armed tick does not grab");
        // Far away (unarmed), then into the arm ring (held, not in the zone), then into the zone: grabs.
        bool ring = WatchHost.GripStillHeld(active: true, held: true, inZone: false, hit: false);
        Check(!WatchHost.GripStartsGrab(true, unarmed, false, true, false, false) && !ring && WatchHost.GripStartsGrab(true, ring, false, true, true, false), "Grip squeezed far away, then moved in through the arm ring, grabs in the zone");
        // Arming distance.
        Check(WatchHost.IsReachable(true, false, .39f, .1f) && !WatchHost.IsReachable(true, false, .41f, .1f), "Arming within 0.40 m");
        Check(WatchHost.IsReachable(true, false, .6f, .3f) && !WatchHost.IsReachable(true, false, .8f, .3f), "Arming within 2.5 x the width of a big watch");
        Check(WatchHost.IsReachable(true, true, 5f, .1f) && !WatchHost.IsReachable(false, true, .1f, .1f), "A ray hit arms from far; an untracked hand never");
        CheckEqual((WatchHost.GrabNearMeters, WatchHost.GrabArmMeters), (.25f, .40f), "Grab constants");
    }

    /// <summary>The world point and front normal of the strip surface at texture position (u, v), computed forward (the inverse of the ray cast).</summary>
    private static (Vector3 Point, Vector3 Normal) SurfacePoint(IReadOnlyList<WatchStrip> strips, Matrix34 panel, WatchBendAxis axis, float u, float v)
    {
        int n = strips.Count;
        bool rows = axis == WatchBendAxis.Rows;
        int index = Math.Clamp((int)((rows ? v : u) * n), 0, n - 1);
        var strip = strips[index];
        float fx = (u - strip.UMin) / (strip.UMax - strip.UMin), fy = (v - strip.VMin) / (strip.VMax - strip.VMin);
        var world = WatchPose.Multiply(panel, strip.Local);
        return (world.Transform(new Vector3((fx - .5f) * strip.WidthMeters, (.5f - fy) * strip.HeightMeters, 0)), world.Rotate(Vector3.UnitZ));
    }

    private static void TestWatchPose()
    {
        Check(WatchPose.Sanitize(null) is null, "No pose = rejected");
        Check(WatchPose.Sanitize(new float[11]) is null, "Wrong length is rejected");
        var nan = (float[])WatchPose.DefaultLeft.Clone();
        nan[3] = float.NaN;
        Check(WatchPose.Sanitize(nan) is null, "NaN is rejected");
        var far = (float[])WatchPose.DefaultLeft.Clone();
        far[3] = 1.2f;
        Check(WatchPose.Sanitize(far) is null, "More than 1 m away is rejected");
        Check(WatchPose.Sanitize(new float[12]) is null, "All zero (collapsed axes) is rejected");

        foreach (var hand in new[] { WatchHand.Left, WatchHand.Right })
        {
            var back = WatchPose.Sanitize(WatchPose.ToArray(WatchPose.DefaultPose(hand)));
            Check(back is not null && back.Value.Matches(WatchPose.DefaultPose(hand)), $"{hand} default pose is valid and unchanged");
        }

        // A drifted (scaled, skewed) pose is made orthonormal.
        var drift = (float[])WatchPose.DefaultRight.Clone();
        for (int i = 0; i < 3; i++) { drift[i] *= 1.05f; drift[4 + i] *= .97f; }
        drift[0] += .02f;
        var clean = WatchPose.Sanitize(drift);
        bool orthonormal = clean is { } m
            && Near(m.Rotate(Vector3.UnitX).Length(), 1, 1e-4f) && Near(m.Rotate(Vector3.UnitY).Length(), 1, 1e-4f) && Near(m.Rotate(Vector3.UnitZ).Length(), 1, 1e-4f)
            && Near(Vector3.Dot(m.Rotate(Vector3.UnitX), m.Rotate(Vector3.UnitY)), 0, 1e-4f)
            && Near(Vector3.Dot(m.Rotate(Vector3.UnitY), m.Rotate(Vector3.UnitZ)), 0, 1e-4f);
        Check(orthonormal, "A drifted pose is re-orthonormalised");

        var a = WatchPose.DefaultPose(WatchHand.Left);
        Check(WatchPose.Multiply(a, WatchPose.Inverse(a)).Matches(Matrix34.Identity), "M * inverse(M) = identity");
        Check(WatchPose.Multiply(WatchPose.Inverse(a), a).Matches(Matrix34.Identity), "inverse(M) * M = identity");
        // Multiply order: b is relative to a.
        var shift = Matrix34.Identity.Translate(new Vector3(1, 0, 0));
        var turn = Matrix34.FromBasis(new Vector3(0, 0, -1), Vector3.UnitY, new Vector3(1, 0, 0), Vector3.Zero); // 90 degrees about Y
        Check(Vector3.Distance(WatchPose.Multiply(turn, shift).Position, turn.Rotate(new Vector3(1, 0, 0))) < 1e-6f, "Multiply(a, b): b moves inside a's frame");

        CheckEqual(WatchPose.ViewAngle(Matrix34.Identity, new Vector3(0, 0, 1)), 0f, "Facing the eyes = 0 degrees");
        Check(Near(WatchPose.ViewAngle(Matrix34.Identity, new Vector3(1, 0, 0)), 90, .01f), "Eyes at the side = 90 degrees");
    }

    private static DeviceBattery Device(uint index, DeviceClass kind, ControllerRole role, string serial, int percent, bool provides = true, bool charging = false) =>
        new(index, kind, role, provides, percent, charging, serial, "Model", serial);

    private static void TestWatchBatteries()
    {
        var devices = new List<DeviceBattery>
        {
            Device(5, DeviceClass.Tracker, ControllerRole.None, "LHR-CCC", 30),
            Device(3, DeviceClass.Controller, ControllerRole.Right, "R1", 80, charging: true),
            Device(0, DeviceClass.Headset, ControllerRole.None, "H1", 55),
            Device(4, DeviceClass.Tracker, ControllerRole.None, "LHR-AAA", 10),
            Device(2, DeviceClass.Controller, ControllerRole.Left, "L1", 90),
            Device(6, DeviceClass.Controller, ControllerRole.None, "LHR-BBB", 70), // a controller with no hand counts as a tracker
            Device(7, DeviceClass.Tracker, ControllerRole.None, "LHR-DDD", 0, provides: false), // no battery status: not shown
        };
        var chips = WatchHost.BuildChips(devices);
        CheckEqual(string.Join(",", chips.Select(c => c.ShortLabel)), "HMD,L,R,T1,T2,T3", "Chip labels: HMD, L, R, then trackers by serial");
        CheckEqual(string.Join(",", chips.Select(c => c.Percent)), "55,90,80,10,70,30", "Chip percents follow the labels (T1 = AAA, T2 = BBB, T3 = CCC)");
        Check(chips[2].Charging && !chips[1].Charging, "Charging flag is kept");
        CheckEqual(chips[0].Kind, BatteryDeviceKind.Headset, "HMD kind");
        CheckEqual(chips[3].Kind, BatteryDeviceKind.Tracker, "Tracker kind");

        // The same devices in another order and index give the same numbers.
        var shuffled = devices.AsEnumerable().Reverse().Select((d, i) => d with { Index = (uint)(10 + i) }).ToList();
        CheckEqual(string.Join(",", WatchHost.BuildChips(shuffled).Select(c => c.ShortLabel + c.Percent)), string.Join(",", chips.Select(c => c.ShortLabel + c.Percent)), "Tracker numbers do not depend on connect order");

        var many = Enumerable.Range(0, 12).Select(i => Device((uint)(10 + i), DeviceClass.Tracker, ControllerRole.None, "T" + i.ToString("00"), i)).ToList();
        CheckEqual(WatchHost.BuildChips(many).Count, WatchHost.MaxTrackers, "At most nine trackers");
        CheckEqual(WatchHost.BuildChips([]).Count, 0, "No devices, no chips");
    }

    /// <summary>A lit toggle gets a new pattern when it goes off to on (flipped anywhere), never on to off, never on a redraw.</summary>
    private static void TestWatchLitReroll()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ovrbasics-watchlit-" + Guid.NewGuid().ToString("N"));
        LitPattern.ResetVariants();
        try
        {
            var store = new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json")));
            using var host = new WatchHost(new OpenVrLink(), store, new WatchActions(new FakeKeys(), new FakePrograms()));
            var settings = store.Current;
            var button = settings.Buttons.First(b => b.Kind == ButtonKind.Toggle && settings.WatchCells.Take(settings.WatchColumns * settings.WatchRows).Contains(b.Id));
            button.ToggleOn = true; // already on at the first look: only recorded
            host.Tick(.016);
            CheckEqual(LitPattern.Variant(WatchRender.LitScope, button.Id), 0, "Watch lit: a button that is on at the first look keeps its first pattern");
            int seed0 = LitPattern.Seed(WatchRender.LitScope, button.Id);
            host.Invalidate();
            host.Tick(.016);
            CheckEqual(LitPattern.Variant(WatchRender.LitScope, button.Id), 0, "Watch lit: a redraw with the same lit set changes nothing");
            button.ToggleOn = false;
            host.Tick(.016);
            CheckEqual(LitPattern.Variant(WatchRender.LitScope, button.Id), 0, "Watch lit: on to off does not reroll");
            button.ToggleOn = true; // flipped by the settings panel or the Test button: no Invalidate needed
            host.Tick(.016);
            CheckEqual(LitPattern.Variant(WatchRender.LitScope, button.Id), 1, "Watch lit: off to on rerolls");
            Check(LitPattern.Seed(WatchRender.LitScope, button.Id) != seed0, "Watch lit: the new variant is another seed");
            host.Invalidate();
            host.Tick(.016);
            host.Tick(.016);
            CheckEqual(LitPattern.Variant(WatchRender.LitScope, button.Id), 1, "Watch lit: Invalidate and more ticks do not reroll while it stays on");
            button.ToggleOn = false;
            host.Invalidate();
            host.Tick(.016);
            button.ToggleOn = true;
            host.Invalidate();
            host.Tick(.016);
            CheckEqual(LitPattern.Variant(WatchRender.LitScope, button.Id), 2, "Watch lit: off and on again rerolls once more");
            CheckEqual(host.LitRerolls, 2, "Watch lit: two rerolls in all");
        }
        finally
        {
            LitPattern.ResetVariants();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    /// <summary>The strip-local laser position maps back to whole-texture pixels (every strip of a bent watch).</summary>
    private static void TestWatchLaserMap()
    {
        var texture = new Size(723, 600);
        foreach (var axis in new[] { WatchBendAxis.Rows, WatchBendAxis.Columns })
        {
            var strips = WatchBend.Build(.16f, .13f, 35, axis);
            bool ok = true;
            for (int i = 0; i < strips.Count; i++)
            {
                var size = WatchHost.StripPixels(strips[i], texture);
                // The strip's top left (y up: the top is at yUp = height) and its bottom right.
                var topLeft = WatchHost.LaserToTexture(strips[i], texture, 0, size.Height);
                var bottomRight = WatchHost.LaserToTexture(strips[i], texture, size.Width, 0);
                ok &= Math.Abs(topLeft.X - strips[i].UMin * texture.Width) < .01f && Math.Abs(topLeft.Y - strips[i].VMin * texture.Height) < .01f
                    && Math.Abs(bottomRight.X - (strips[i].UMin * texture.Width + size.Width)) < .01f && Math.Abs(bottomRight.Y - (strips[i].VMin * texture.Height + size.Height)) < .01f;
            }
            Check(ok, $"Laser map {axis}: strip corners land on the strip's part of the texture");
            var last = strips[^1];
            var end = WatchHost.LaserToTexture(last, texture, WatchHost.StripPixels(last, texture).Width, 0);
            Check(Math.Abs(end.X - texture.Width) <= (axis == WatchBendAxis.Columns ? 1 : .01f) && Math.Abs(end.Y - texture.Height) <= (axis == WatchBendAxis.Rows ? 1 : .01f), $"Laser map {axis}: the last strip ends at the texture corner");
        }
    }

    /// <summary>VREvent_t decoding of the strip laser: garbage (NaN, infinity) never becomes a position or a scroll; a release is never dropped.</summary>
    private static void TestWatchLaserDecode()
    {
        static uint[] Event(uint type, float x, float y, uint button = 1)
        {
            var data = new uint[16];
            (data[0], data[1], data[4], data[5], data[6]) = (type, 3, BitConverter.SingleToUInt32Bits(x), BitConverter.SingleToUInt32Bits(y), button);
            return data;
        }
        Check(OpenVr.DecodeLaser(Event(300, 10, 20), out var move) && move.Kind == OpenVr.LaserKind.Move && move.X == 10 && move.YUp == 20 && move.Device == 3, "Laser decode: mouse move x@16 y@20");
        Check(!OpenVr.DecodeLaser(Event(300, float.NaN, 20), out _) && !OpenVr.DecodeLaser(Event(300, 1, float.PositiveInfinity), out _), "Laser decode: a non-finite move is dropped");
        Check(!OpenVr.DecodeLaser(Event(309, float.NaN, 0), out _) && !OpenVr.DecodeLaser(Event(309, float.NegativeInfinity, 0), out _), "Laser decode: a non-finite scroll is dropped");
        Check(OpenVr.DecodeLaser(Event(309, -.5f, 0), out var scroll) && scroll.Kind == OpenVr.LaserKind.Scroll && scroll.ScrollX == -.5f, "Laser decode: scroll xdelta@16");
        Check(OpenVr.DecodeLaser(Event(302, float.NaN, float.NaN), out var up) && up.Kind == OpenVr.LaserKind.Up && up.X == 0 && up.YUp == 0, "Laser decode: a release with a garbage position still counts (zeroed)");
        Check(!OpenVr.DecodeLaser(Event(301, 1, 1, button: 2), out _), "Laser decode: only the left mouse button presses");
        Check(!OpenVr.DecodeLaser(new uint[3], out _), "Laser decode: a short buffer is rejected");
        CheckEqual(WatchHost.NextSize(0, 70, wasResizing: false, 1, .016f), 70 + WatchHost.ResizePercentPerSecond * .016f, "Resize: a new resize starts from the saved size, not a stale value");
        CheckEqual(WatchHost.NextSize(float.NaN, 70, wasResizing: true, -1, float.NaN), 70f, "Resize: NaN size or time gives the saved size, no step");
        float size = 245;
        for (int i = 0; i < 1000; i++) size = WatchHost.NextSize(size, 245, true, 1, 10);
        CheckEqual(size, 250f, "Resize: repeated steps stop at 250 %");
        CheckEqual(WatchHost.NextSize(10, 10, true, -7, 1), 10f, "Resize: never under 10 %");
    }

    /// <summary>The red ring of a failed press: one second, only after a failure, part of the picture and of the render signature.</summary>
    private static void TestWatchFailRing()
    {
        var ring = new WatchFailRing();
        CheckEqual(ring.SlotAt(0), -1, "Fail ring: none at rest");
        ring.Start(2, 5000);
        Check(ring.SlotAt(5000) == 2 && ring.SlotAt(5999) == 2 && ring.SlotAt(6000) == -1, "Fail ring: stays for one second");
        ring.Clear(1);
        CheckEqual(ring.SlotAt(5500), 2, "Fail ring: another button that works leaves it");
        ring.Clear(2);
        CheckEqual(ring.SlotAt(5500), -1, "Fail ring: the same button that works takes it off");
        Check(WatchHost.SignatureOf(new WatchRenderState { FailedSlot = 0 }) != WatchHost.SignatureOf(new WatchRenderState()), "Fail ring: changes the render signature");

        string folder = Path.Combine(Path.GetTempPath(), "ovrbasics-watchfail-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json")));
            var keys = new FakeKeys();
            long time = 1000;
            using var host = new WatchHost(new OpenVrLink(), store, new WatchActions(keys, new FakePrograms(), () => time));
            var settings = store.Current;
            var info = new WatchInfoState(DateTime.Now, []);
            var layout = WatchLayout.Create(settings, info);
            int slot = Enumerable.Range(0, layout.Slots.Count).First(i => settings.Buttons.Any(b => b.Id == layout.Slots[i].ButtonId && b.Kind == ButtonKind.KeyCombo && b.Combo.Length > 0));

            host.ShowSendFailed();
            CheckEqual(host.FailedSlot, -1, "Fail ring: a late send failure without a press shows none");
            host.Click(settings, layout, slot);
            Check(host.LastActionError is null && host.FailedSlot == -1, "Fail ring: a press that works shows none");
            time += 10;
            host.Click(settings, layout, slot);
            Check(host.LastActionError == "Pressed too fast" && host.FailedSlot == -1, "Fail ring: a repeat inside the guard shows none");
            (time, keys.Fail) = (time + 1000, true);
            host.Click(settings, layout, slot);
            CheckEqual(host.FailedSlot, slot, "Fail ring: a shortcut that could not be sent shows it on that button");
            (time, keys.Fail) = (time + 1000, false);
            host.Click(settings, layout, slot);
            CheckEqual(host.FailedSlot, -1, "Fail ring: the next press that works takes it off");
            host.ShowSendFailed();
            CheckEqual(host.FailedSlot, slot, "Fail ring: a send that fails later shows it on the button just pressed");
            host.IsButtonBusy = _ => true;
            host.Click(settings, layout, slot);
            CheckEqual(host.FailedSlot, slot, "Fail ring: a button that must not run now shows it too");

            using var plain = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var failed = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            WatchRender.Render(plain, layout, settings, info, new WatchRenderState());
            WatchRender.Render(failed, layout, settings, info, new WatchRenderState { FailedSlot = slot });
            var face = layout.Slots[slot].Face;
            var before = plain.GetPixel(face.X + face.Width / 2, face.Y + 1);
            var after = failed.GetPixel(face.X + face.Width / 2, face.Y + 1);
            var red = InterfaceStyle.PointerRed;
            Check(before != after && Math.Abs(after.R - red.R) < 30 && Math.Abs(after.G - red.G) < 30 && Math.Abs(after.B - red.B) < 30, $"Fail ring: the face edge turns danger red ({before} to {after})");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    /// <summary>The click pulse needs the vibration output in the manifest, and on both hands in every default binding file.</summary>
    private static void TestWatchHapticFiles()
    {
        const string action = "/actions/main/out/haptic";
        string folder = Path.Combine(AppContext.BaseDirectory, "SteamVR");
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "actions.json")));
        Check(manifest.RootElement.GetProperty("actions").EnumerateArray().Any(a => a.GetProperty("name").GetString() == action && a.GetProperty("type").GetString() == "vibration"),
            "Haptic: the manifest declares the vibration output");
        Check(manifest.RootElement.GetProperty("localization")[0].TryGetProperty(action, out _), "Haptic: the output has a name");
        foreach (var binding in manifest.RootElement.GetProperty("default_bindings").EnumerateArray())
        {
            string file = binding.GetProperty("binding_url").GetString()!;
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, file)));
            var paths = document.RootElement.GetProperty("bindings").GetProperty("/actions/main").GetProperty("haptics").EnumerateArray()
                .Where(h => h.GetProperty("output").GetString() == action).Select(h => h.GetProperty("path").GetString());
            CheckEqual(string.Join(",", paths), "/user/hand/left/output/haptic,/user/hand/right/output/haptic", $"Haptic: {file} binds both hands");
        }
    }

    private static void TestWatchHostIdle()
    {
        TestWatchLitReroll();
        TestWatchLaserMap();
        TestWatchLaserDecode();
        TestWatchGrab();
        TestWatchFailRing();
        TestWatchHapticFiles();
        string folder = Path.Combine(Path.GetTempPath(), "ovrbasics-watchvr-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json")));
            var link = new OpenVrLink();
            using var host = new WatchHost(link, store, new WatchActions(new FakeKeys(), new FakePrograms()));
            int changed = 0;
            host.SettingsChangedByWatch += () => changed++;
            host.Tick(.016); // no SteamVR: nothing happens, nothing throws
            host.Invalidate();
            host.Tick(.016);
            Check(host.LastActionError is null, "No error without a click");
            using (var preview = host.RenderPreview(new Size(300, 200)))
                Check(preview is not null && preview.Width <= 300 && preview.Height <= 200 && preview.Width > 0, "Preview fits the requested size");
            using (var small = host.RenderPreview(new Size(100000, 100000)))
                Check(small is not null && small.Size == WatchLayout.Create(store.Current, new WatchInfoState(DateTime.Now, [])).UploadSize, "Preview is never scaled up");
            Check(host.RenderPreview(Size.Empty) is null, "An empty size gives no preview");
            store.Current.WatchPoseLeft = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
            host.ResetPose();
            CheckEqual(store.Current.WatchHand, WatchHand.Left, "Default watch hand is left");
            Check(store.Current.WatchPoseLeft is null, "Reset pose clears the saved pose of the current hand");
            CheckEqual(changed, 1, "Reset pose raises the changed event once");
            Check(store.Dirty, "Reset pose marks the settings dirty");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }
}
