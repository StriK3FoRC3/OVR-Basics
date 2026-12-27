// Self tests: the shake detector (a shaken tracker lights up on the watch, fading in and out) and the battery chips (fixed width with the number inside, lit level).
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    /// <summary>
    /// A start position, then <paramref name="moves"/> steps of <paramref name="stepMs"/> along x with the speed alternating + - + - (the first move sets the direction, each later one is a reversal).
    /// The positions are metres; the detector works out the velocity itself.
    /// </summary>
    private static void Swing(ShakeDetector detector, uint device, long start, int moves, int stepMs, float speed = 1.5f)
    {
        float x = 0;
        long t = start;
        detector.Feed(device, x, 0, 0, t);
        for (int i = 1; i <= moves; i++) Move(detector, device, ref x, ref t, i % 2 == 1 ? speed : -speed, stepMs);
    }

    /// <summary>One step along x at <paramref name="speed"/> (m/s): the position and the time advance and the sample goes in.</summary>
    private static void Move(ShakeDetector detector, uint device, ref float x, ref long t, float speed, int stepMs = 50)
    {
        x += speed * stepMs / 1000f;
        t += stepMs;
        detector.Feed(device, x, 0, 0, t);
    }

    /// <summary>A sine along x (amplitude in metres) sampled every <paramref name="stepMs"/>; true when the device was lit at any sample.</summary>
    private static bool Wave(ShakeDetector detector, uint device, long start, long durationMs, int stepMs, float amplitude, float hz)
    {
        bool lit = false;
        for (long t = 0; t <= durationMs; t += stepMs)
        {
            detector.Feed(device, amplitude * MathF.Sin(2 * MathF.PI * hz * t / 1000f), 0, 0, start + t);
            lit |= detector.IsLit(device, start + t);
        }
        return lit;
    }

    private static bool Close(float a, float b, float tolerance = .01f) => MathF.Abs(a - b) <= tolerance;

    private static void TestShakeDetector()
    {
        var d = new ShakeDetector();
        Swing(d, 1, 0, 4, 50); // the third reversal at 200 ms
        Check(d.IsLit(1, 200), "A real shake lights the device");
        Check(d.IsLit(1, 3199) && !d.IsLit(1, 3200), "Lit for 3 s");

        d = new ShakeDetector();
        Check(Wave(d, 1, 0, 3000, 16, .03f, 3), "A gentle shake (3 cm at 3 Hz) lights the device");
        d = new ShakeDetector();
        Check(Wave(d, 1, 0, 3000, 16, .04f, 2), "A slow shake (4 cm at 2 Hz) lights the device");
        d = new ShakeDetector();
        Check(!Wave(d, 1, 0, 10000, 16, .25f, 1), "Walking-like swinging (one reversal every 0.5 s) never lights");
        d = new ShakeDetector();
        Check(!Wave(d, 1, 0, 10000, 16, .04f, 1), "A calm 1 Hz wave never lights");

        d = new ShakeDetector();
        float x = 0;
        long t = 0;
        d.Feed(1, x, 0, 0, t);
        bool drifted = false;
        for (int i = 0; i < 600; i++)
        {
            Move(d, 1, ref x, ref t, .2f, 16);
            drifted |= d.IsLit(1, t);
        }
        Check(!drifted, "A slow drift (0.2 m/s) never lights");

        d = new ShakeDetector();
        Swing(d, 1, 0, 40, 50, .3f);
        Check(!d.IsLit(1, 2000), "Slow motion never lights");
        Swing(d, 1, 2100, 8, 50, .34f);
        Check(!d.IsLit(1, 2600), "Just under 0.35 m/s is not a strong sample");
        Swing(d, 1, 3000, 4, 50, .37f);
        Check(d.IsLit(1, 3200), "Just over 0.35 m/s is a strong sample");

        d = new ShakeDetector();
        Swing(d, 1, 0, 3, 50); // + - +: two reversals
        Check(!d.IsLit(1, 150), "Two reversals do not light");
        d.Feed(1, .075f, 0, 0, 170); // a pause in the middle does not reset it
        d.Feed(1, 0, 0, 0, 220);
        Check(d.IsLit(1, 220), "The third reversal (after a slow sample) lights");

        d = new ShakeDetector();
        x = 0;
        t = 0;
        d.Feed(1, x, 0, 0, t);
        for (int reversal = 0; reversal < 8; reversal++)
        {
            Move(d, 1, ref x, ref t, reversal % 2 == 0 ? 1.5f : -1.5f); // one strong sample ...
            for (int pause = 0; pause < 9; pause++) Move(d, 1, ref x, ref t, 0); // ... and 450 ms of standing still: a reversal every 500 ms
        }
        Check(!d.IsLit(1, t), "Reversals spread over more than 0.9 s do not light");

        d = new ShakeDetector();
        Swing(d, 1, 0, 4, 300, 1.5f);
        Check(!d.IsLit(1, 1200), "Samples more than 250 ms apart do not count (the gap hides the speed)");
        d = new ShakeDetector();
        for (int i = 0; i < 40; i++) d.Feed(1, i % 2 == 0 ? 0 : .5f, 0, 0, i); // 1 ms apart: too close to tell a speed
        Check(!d.IsLit(1, 40), "Samples less than 2 ms apart do not count");
        d = new ShakeDetector();
        Swing(d, 1, 0, 3, 50); // two reversals, the last move is +
        d.Feed(1, -.425f, 0, 0, 450); // 300 ms later and 0.5 m back: as a speed (1.7 m/s) it would be the third reversal
        d.Feed(1, -.35f, 0, 0, 500); // + again, the same way as before the gap
        Check(!d.IsLit(1, 500), "A gap over 250 ms gives no velocity for its pair");

        d = new ShakeDetector();
        Swing(d, 1, 0, 4, 50);
        Swing(d, 1, 2000, 4, 50); // a second shake while lit
        Check(d.IsLit(1, 5199) && !d.IsLit(1, 5200), "A shake while lit extends the time (to 3 s after the second shake)");

        d = new ShakeDetector();
        Swing(d, 1, 0, 4, 50);
        Swing(d, 2, 1000, 2, 50);
        Check(d.IsLit(1, 1000) && !d.IsLit(2, 1000), "Two devices are independent (one shaken, one not)");
        Swing(d, 2, 1100, 4, 50);
        Check(d.IsLit(2, 1300) && d.IsLit(1, 1300), "The second device lights on its own shake");

        d = new ShakeDetector();
        Swing(d, 1, 0, 3, 50); // two reversals, then silence
        Swing(d, 1, 3000, 2, 50); // + - : one reversal now; without forgetting it would be the third
        Check(!d.IsLit(1, 3100), "State is forgotten after 1.5 s without a strong sample");
        d = new ShakeDetector();
        Swing(d, 1, 0, 3, 50);
        d.Forget(1);
        Swing(d, 1, 100, 2, 50);
        Check(!d.IsLit(1, 200), "State is forgotten when the device disconnects");
        d = new ShakeDetector();
        Swing(d, 1, 0, 4, 50);
        d.Forget(1);
        Check(!d.IsLit(1, 200) && d.Level(1, 300) == 0, "A disconnect clears a lit device");
        d.Feed(1, float.NaN, 0, 0, 300);
        d.Feed(1, float.PositiveInfinity, 0, 0, 350);
        Check(!d.IsLit(1, 400), "Bad numbers are ignored");
        d = new ShakeDetector();
        Swing(d, 5, 0, 3, 50);
        d.Retain([7]);
        Check(!d.HasState, "Retain drops devices that are not watched");
    }

    private static void TestShakeLevel()
    {
        var d = new ShakeDetector();
        Check(d.Level(1, 0) == 0, "An unknown device has level 0");
        Swing(d, 1, 0, 4, 50); // the shake at 200 ms, lit until 3200 ms
        Check(Close(d.Level(1, 200), 0) && Close(d.Level(1, 325), .5f) && Close(d.Level(1, 450), 1) && Close(d.Level(1, 500), 1), "The level goes 0 to 1 in 0.25 s");
        Check(Close(d.Level(1, 1500), 1) && Close(d.Level(1, 2599), 1), "The level stays at 1 until the last 0.6 s");
        Check(Close(d.Level(1, 2900), .5f) && Close(d.Level(1, 3199), 0, .01f) && d.Level(1, 3200) == 0 && d.Level(1, 5000) == 0, "The level goes 1 to 0 in the last 0.6 s");

        // A shake during the fade out continues from the current level: no jump, then up to 1.
        Swing(d, 1, 2750, 3, 50); // the third reversal comes with the next move
        float before = d.Level(1, 2950);
        float x = .075f;
        long t = 2900;
        Move(d, 1, ref x, ref t, -1.5f); // t = 2950: the shake
        Check(Close(d.Level(1, 2950), before, .001f) && before > .3f && before < .5f, $"A shake during the fade out starts from the current level ({before:0.###})");
        Check(Close(d.Level(1, 3000), before + .2f) && Close(d.Level(1, 3150), 1), "... and goes up from there");
        Check(Close(d.Level(1, 5949), 0, .01f) && d.Level(1, 5950) == 0, "... and is lit for 3 s again");

        // A shake at level 0 and one at level 1 start from 0 and from 1.
        d = new ShakeDetector();
        Swing(d, 1, 0, 4, 50);
        Swing(d, 1, 1000, 4, 50); // level is 1 here: it stays 1
        Check(Close(d.Level(1, 1200), 1) && Close(d.Level(1, 1000), 1), "A shake at full level keeps it at 1");

        bool inside = true;
        foreach (long time in Enumerable.Range(-100, 700).Select(i => i * 17L))
            inside &= d.Level(1, time) is >= 0 and <= 1;
        Check(inside, "The level is never outside 0..1");

        // UpdateLevels: reports a change only while a level changes.
        d = new ShakeDetector();
        var levels = new Dictionary<uint, float>();
        uint[] watched = [1, 2];
        Check(!d.UpdateLevels(watched, 0, levels) && levels.Count == 0, "Nothing lit: no redraw");
        Swing(d, 1, 0, 4, 50);
        Check(d.UpdateLevels(watched, 300, levels) && d.UpdateLevels(watched, 316, levels), "A fade in needs a redraw every pass");
        Check(Close(levels[1], .464f, .02f) && !levels.ContainsKey(2), "The levels hold the lit devices only");
        Check(d.UpdateLevels(watched, 450, levels) && levels[1] == 1, "The pass that reaches 1 needs a redraw");
        Check(!d.UpdateLevels(watched, 466, levels) && !d.UpdateLevels(watched, 1500, levels) && !d.UpdateLevels(watched, 2599, levels), "No redraw while the level stays at 1");
        Check(d.UpdateLevels(watched, 2700, levels) && d.UpdateLevels(watched, 2716, levels), "A fade out needs a redraw every pass");
        Check(d.UpdateLevels(watched, 3200, levels) && levels.Count == 0, "The pass that reaches 0 needs a redraw");
        Check(!d.UpdateLevels(watched, 3216, levels) && !d.UpdateLevels(watched, 9000, levels), "No redraw while the level stays at 0");
    }

    private static void TestWatchChipsShake()
    {
        // ---- BuildChips: only the shaken tracker is lit ----
        var devices = new List<DeviceBattery>
        {
            Device(0, DeviceClass.Headset, ControllerRole.None, "H1", 55),
            Device(2, DeviceClass.Controller, ControllerRole.Left, "L1", 90),
            Device(4, DeviceClass.Tracker, ControllerRole.None, "LHR-AAA", 10),
            Device(5, DeviceClass.Tracker, ControllerRole.None, "LHR-CCC", 30),
            Device(6, DeviceClass.Controller, ControllerRole.None, "LHR-BBB", 70),
        };
        var watched = new List<uint>();
        var chips = WatchHost.BuildChips(devices, lit: new Dictionary<uint, float> { [6] = .5f }, watched: watched);
        CheckEqual(string.Join(",", chips.Select(c => c.ShortLabel + (c.Lit > 0 ? "*" : ""))), "HMD,L,T1,T2*,T3", "Only the shaken tracker is lit");
        Check(chips.Single(c => c.Lit > 0).Lit == .5f, "The level goes into the chip");
        CheckEqual(string.Join(",", watched), "4,6,5", "Only the devices of T chips are watched");
        Check(WatchHost.BuildChips(devices, lit: new Dictionary<uint, float> { [0] = 1, [2] = 1 }).All(c => c.Lit == 0), "Headset and hand controllers are never lit");
        Check(WatchHost.BuildChips(devices).All(c => c.Lit == 0), "No lit levels, nothing lit");

        // ---- Chip sizes: one fixed width per label, the number fits inside the body ----
        var plain = new BatteryChip(BatteryDeviceKind.Tracker, "T1", 87, false);
        foreach (var other in new[] { plain with { Percent = 0 }, plain with { Percent = 5 }, plain with { Percent = 100 }, plain with { Percent = 100, Charging = true }, plain with { Percent = 0, Charging = true }, plain with { Lit = 1 }, plain with { Lit = .5f } })
            CheckEqual(WatchChipMetrics.Width(other, 1f), WatchChipMetrics.Width(plain, 1f), $"Chip width does not depend on the level ({other.Percent}, charging {other.Charging}, lit {other.Lit})");
        Check(Near(new WatchChipMetrics(1f).NumberFont, 24f, 0), "The number is 24 px at scale 1");
        foreach (float scale in new[] { .7f, 1f, 1.5f, 3f })
        {
            var m = new WatchChipMetrics(scale);
            foreach (int percent in new[] { 0, 5, 87, 100 })
            {
                float width = WatchFonts.MeasureNumber(percent.ToString(), m.NumberFont);
                Check(width + 2 * scale <= m.GlyphWidth, $"The number {percent} fits the body at scale {scale} ({width:0.#} of {m.GlyphWidth})");
            }
            Check(m.GlyphHeight <= m.Height && m.Height == (int)MathF.Round(46 * scale), $"The body is inside the chip at scale {scale}");
        }
        int oldWidth = new WatchChipMetrics(1f) is var m1
            ? m1.Pad + m1.Icon + m1.GapIcon + WatchChipMetrics.LabelWidth(plain, 1f) + m1.GapGlyph + 40 + 4 + 8 + (int)MathF.Ceiling(WatchFonts.Measure("100%", 22)) + 2 + m1.Pad : 0;
        Check(WatchChipMetrics.Width(plain, 1f) < oldWidth, $"Chips are narrower than with the percent text ({WatchChipMetrics.Width(plain, 1f)} < {oldWidth})");
        var iconsOnly = WatchInfoPlan.VisibleChips(new AppSettings { BatteryIconsOnly = true }, new WatchInfoState(DateTime.Now, [plain])).Single();
        Check(iconsOnly.ShortLabel.Length == 0 && WatchChipMetrics.Width(iconsOnly, 1f) < WatchChipMetrics.Width(plain, 1f), $"Icons only: the chip has no label and is narrower ({WatchChipMetrics.Width(iconsOnly, 1f)} < {WatchChipMetrics.Width(plain, 1f)})");
        foreach (float scale in new[] { .001f, .02f, .1f, .5f, 1f, 3f, 10f })
        {
            var m = new WatchChipMetrics(scale);
            Check(m.Height >= 1 && m.GlyphWidth >= 1 && m.GlyphHeight >= 1 && m.Nub >= 1 && m.GapNub >= 1 && m.NumberFont > 0 && WatchChipMetrics.Width(plain, scale) > 0, $"Chip sizes are all positive at scale {scale}");
        }

        // ---- Drawing at every size and level never throws; lit does not move anything ----
        foreach (int size in new[] { AppSettings.PartSizeMin, 100, AppSettings.PartSizeMax })
        {
            var settings = ClassicDefaults().Tweak(s => s.BatterySizePercent = size);
            var levels = new WatchInfoState(new DateTime(2026, 12, 20, 14, 35, 12),
                [new BatteryChip(BatteryDeviceKind.Headset, "HMD", 100, true), new BatteryChip(BatteryDeviceKind.LeftController, "L", 0, false), new BatteryChip(BatteryDeviceKind.RightController, "R", 100, true),
                    new BatteryChip(BatteryDeviceKind.Tracker, "T1", 5, false, 1f), new BatteryChip(BatteryDeviceKind.Tracker, "T2", 100, true, .5f)]);
            var layout = WatchLayout.Create(settings, levels);
            try
            {
                using var picture = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
                WatchRender.Render(picture, layout, settings, levels, new WatchRenderState());
                Check(true, "");
            }
            catch (Exception exception) { Check(false, $"Drawing chips at battery size {size} threw {exception.GetType().Name}"); }
        }
        var info = FakeChips();
        var same = ClassicDefaults();
        var unlit = WatchLayout.Create(same, info);
        foreach (float level in new[] { .3f, .5f, 1f })
        {
            var lit = WatchLayout.Create(same, info with { Batteries = [.. info.Batteries.Select(c => c.Kind == BatteryDeviceKind.Tracker ? c with { Lit = level } : c)] });
            Check(unlit.SameGeometry(lit) && unlit.BatteryKey == lit.BatteryKey, $"Lit level {level} changes neither the battery key nor the geometry");
        }

        // ---- The picture: level 0 is the normal chip, a higher level looks different (each step), every level is a picture of its own ----
        byte[] Picture(float level)
        {
            var withLevel = info with { Batteries = [.. info.Batteries.Select(c => c.Kind == BatteryDeviceKind.Tracker ? c with { Lit = level } : c)] };
            var layout = WatchLayout.Create(same, withLevel);
            using var picture = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
            WatchRender.Render(picture, layout, same, withLevel, new WatchRenderState());
            var data = picture.LockBits(new Rectangle(Point.Empty, picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var bytes = new byte[Math.Abs(data.Stride) * data.Height];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { picture.UnlockBits(data); }
        }
        var normal = Picture(0);
        Check(normal.SequenceEqual(Picture(-1f)) && normal.SequenceEqual(Picture(float.NaN)), "Level 0 (or a bad level) draws the normal chips");
        var quarter = Picture(.25f);
        var half = Picture(.5f);
        var full = Picture(1f);
        Check(!normal.SequenceEqual(quarter) && !quarter.SequenceEqual(half) && !half.SequenceEqual(full) && full.SequenceEqual(Picture(2f)), "Every level draws its own picture, 1 and above the lit one");

        // ---- The number is centred in the body (by its ink, found by a pixel scan) ----
        var chipSettings = ClassicDefaults();
        foreach (float scale in new[] { 1f, 1.67f, 2.5f })
            foreach (var (percent, charging) in new[] { (5, false), (18, false), (72, false), (87, false), (100, false), (100, true) })
            {
                var chip = new BatteryChip(BatteryDeviceKind.Tracker, "T1", percent, charging);
                var m = new WatchChipMetrics(scale);
                const int margin = 20;
                var rect = new Rectangle(margin, margin, WatchChipMetrics.Width(chip, scale), m.Height);
                using var picture = new Bitmap(rect.Width + 2 * margin, rect.Height + 2 * margin, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(picture))
                {
                    g.Clear(Color.Black);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    WatchRender.DrawChip(g, rect, chip, scale, chipSettings);
                }
                float bodyX = rect.X + m.Pad + m.Icon + m.GapIcon + WatchChipMetrics.LabelWidth(chip, scale) + m.GapGlyph, bodyY = rect.Y + rect.Height / 2 - m.GlyphHeight / 2f;
                int inset = (int)MathF.Ceiling(m.GlyphHeight * .3f), x0 = (int)MathF.Round(bodyX) + inset, x1 = (int)MathF.Round(bodyX + m.GlyphWidth) - inset, y0 = (int)MathF.Round(bodyY), y1 = (int)MathF.Round(bodyY + m.GlyphHeight), midY = (y0 + y1) / 2;
                // Edges are measured to a fraction of a pixel: a pixel's coverage is how far its colour is from the background towards the shape (GDI+ does not put edges on pixel borders).
                // The body is the fill left of the split and the dim rest right of it, so the references are taken on each side; the number is dark on it, or white on the green while charging and on the red when critical.
                bool critical = !charging && percent <= chipSettings.CriticalBatteryPercent, white = charging || critical;
                int Bright(int x, int y) { var c = picture.GetPixel(x, y); return Math.Max(c.R, Math.Max(c.G, c.B)); }
                int splitX = (int)MathF.Round(bodyX + m.GlyphWidth * percent / 100f), back = Bright(x0, y0 - 3), refFill = Bright(x0, midY), refDim = percent >= 100 ? refFill : Bright(x1 - 1, midY);
                double Body(int x, int y, int reference) => Math.Clamp((Bright(x, y) - back) / (double)(reference - back), 0, 1);
                int Level(Color c) => charging ? c.R : critical ? c.G : Math.Max(c.R, Math.Max(c.G, c.B));
                int redFill = Level(picture.GetPixel(x0, midY)), redDim = percent >= 100 ? redFill : Level(picture.GetPixel(x1 - 1, midY));
                double Number(int x, int y)
                {
                    int reference = x < splitX ? redFill : redDim, ink = white ? 255 : 0x16;
                    return Math.Clamp((Level(picture.GetPixel(x, y)) - reference) / (double)(ink - reference), 0, 1);
                }
                // First and last position of something along a line, as (index + 1 - coverage of the first, index + coverage of the last), ignoring traces under 10 %.
                (double First, double Last) Span(int from, int to, Func<int, double> coverage)
                {
                    double first = double.NaN, last = double.NaN;
                    for (int i = from; i <= to; i++)
                    {
                        double c = coverage(i);
                        if (c < .1) continue;
                        if (double.IsNaN(first)) first = i + 1 - c;
                        last = i + c;
                    }
                    return (first, last);
                }
                var (bodyTop, bodyBottom) = Span(y0 - 3, y1 + 2, y => Body(x0, y, refFill));
                var (bodyLeft, _) = Span((int)MathF.Round(bodyX) - 4, x0, x => Body(x, midY, refFill));
                var (_, bodyRight) = Span(x1 - 1, (int)MathF.Round(bodyX + m.GlyphWidth) + 1, x => Body(x, midY, refDim));
                var (inkTop, inkBottom) = Span(y0 + 2, y1 - 3, y => Enumerable.Range(x0, x1 - x0).Max(x => Number(x, y)));
                var (inkLeft, inkRight) = Span(x0, x1 - 1, x => Enumerable.Range(y0 + 2, y1 - y0 - 4).Max(y => Number(x, y)));
                string what = $"{percent}{(charging ? " charging" : "")} at chip scale {scale}";
                const double tolerance = 1.5; // 1 px plus the error of reading a thin curve or the flat top of a "5" (the reference top is the round overshoot of the 0) off a few pixels
                double above = inkTop - bodyTop, below = bodyBottom - inkBottom, left = inkLeft - bodyLeft, right = bodyRight - inkRight;
                Check(Math.Abs(above - below) <= tolerance, $"The number {what} is centred vertically (air {above:0.0} above, {below:0.0} below)");
                Check(Math.Abs(left - right) <= tolerance, $"The number {what} is centred horizontally (air {left:0.0} left, {right:0.0} right)");
                if (critical)
                    Check(Enumerable.Range(x0, x1 - x0).Any(x => Enumerable.Range(y0 + 2, y1 - y0 - 4).Any(y => picture.GetPixel(x, y) is { R: > 235, G: > 235, B: > 235 })), $"The number {what} is white");
            }
    }
}
