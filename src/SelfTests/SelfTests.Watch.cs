// Self tests: watch layout (sizes, cells, spans, hit test, stable geometry), press bob, fade maths, info texts, render sanity.
using System.Globalization;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static readonly WatchInfoState NoChips = new(new DateTime(2026, 12, 20, 14, 35, 12), []);

    private static AppSettings LayoutSettings(int columns, int rows, params string[] cells)
    {
        var settings = new AppSettings { WatchColumns = columns, WatchRows = rows, ShowTime = false, ShowDate = false, ShowBattery = false, ClockSizePercent = 60, BatterySizePercent = 60 };
        settings.Buttons = [.. Enumerable.Range(0, 12).Select(i => new WatchButton { Id = "b" + i, Label = "Button " + i })];
        settings.WatchCells = [.. cells];
        settings.Validate();
        return settings;
    }

    private static void TestWatchLayout()
    {
        var plain = LayoutSettings(3, 3, "b0", "b1", "b2", "b3", "b4", "b5", "b6", "b7", "b8");
        var layout = WatchLayout.Create(plain, NoChips);
        CheckEqual(layout.TextureSize, new Size(723, 441), "3x3 without info = 723 x 441");
        CheckEqual(layout.InfoBounds, Rectangle.Empty, "No info area when all parts are off");
        CheckEqual(layout.GridBounds, new Rectangle(0, 0, 723, 441), "Grid bounds without info");
        CheckEqual(layout.UploadScale, 1f, "Small watch uploads unscaled");
        CheckEqual(layout.Slots.Count, 9, "Nine slots");
        CheckEqual(layout.Slots[0].Cell, new Rectangle(14, 14, 225, 131), "Cell 0");
        CheckEqual(layout.Slots[0].Face, new Rectangle(19, 19, 215, 121), "Face 0 = cell minus 5");
        CheckEqual(layout.Slots[5].Cell, new Rectangle(484, 155, 225, 131), "Cell column 2 row 1");

        var big = WatchLayout.Create(LayoutSettings(10, 10), NoChips);
        CheckEqual(big.TextureSize, new Size(2368, 1428), "10x10 texture");
        Check(Math.Abs(big.UploadScale - .8649f) < .0001f, "10x10 upload scale .8649");
        CheckEqual(big.UploadSize, new Size(2048, 1235), "10x10 upload size");
        CheckEqual(WatchLayout.Create(LayoutSettings(4, 2), NoChips).TextureSize, new Size(958, 300), "4x2 texture");

        // Top to bottom: info glass (time, date), 10 px gap, grid, 10 px gap, battery glass (chips); same width.
        var settings = ClassicDefaults();
        var shown = WatchLayout.Create(settings, FakeChips());
        Check(shown.InfoBounds.Height > 0 && shown.InfoBounds.Width == 723 && shown.InfoBounds.Y == 0, "Info area on top, full width");
        CheckEqual(shown.GridBounds, new Rectangle(0, shown.InfoBounds.Height + 10, 723, 441), "Grid part is 723 x 441 below info + 10 px");
        Check(shown.BatteryBounds.Height > 0 && shown.BatteryBounds.Width == 723, "Battery area has the full width");
        CheckEqual(shown.BatteryBounds.Y, shown.GridBounds.Bottom + 10, "Battery area starts 10 px below the grid");
        CheckEqual(shown.TextureSize.Height, shown.BatteryBounds.Bottom, "Total height ends with the battery area");
        CheckEqual(shown.Slots[0].Cell.Y, shown.GridBounds.Y + 14, "Cells follow the grid top");
        var infoPlan = shown.InfoPlan!;
        Check(infoPlan.Time is { Size: >= 40 }, "Time 40 px or more on a wide watch");
        Check(infoPlan.Glass.Left >= 10 && infoPlan.Glass.Top >= 10 && infoPlan.Glass.Right <= 713, "Info glass keeps its glow room");
        var batteryPlan = shown.BatteryPlan!;
        Check(batteryPlan.ChipScale == 1 && batteryPlan.ChipRects.Count == 5 && batteryPlan.ChipRects.All(r => shown.BatteryBounds.Contains(r)), "Five chips full size, inside the battery area");
        Check(batteryPlan.Glass.Left == 10 && batteryPlan.Glass.Right == 713 && batteryPlan.Glass.Top == shown.BatteryBounds.Top && batteryPlan.Glass.Bottom == shown.BatteryBounds.Bottom - 10,
            "Battery glass touches the gap above and keeps its glow room on the other sides");
        Check(batteryPlan.ChipRects.All(r => batteryPlan.Glass.Contains(r)), "Chips sit inside the battery glass");
        CheckEqual(string.Join("+", batteryPlan.ChipRects.GroupBy(r => r.Y).Select(row => row.Count())), "3+2", "Five chips wrap into two even rows on a 3 column watch, none alone");
        foreach (var row in batteryPlan.ChipRects.GroupBy(r => r.Y))
            Check(Math.Abs(row.Min(r => r.Left) - 10 - (713 - row.Max(r => r.Right))) <= 24, "Chip rows are centred");

        // Each part disappears with its settings.
        var noTime = ClassicDefaults().Tweak(s => (s.ShowTime, s.ShowDate) = (false, false));
        var lonely = WatchLayout.Create(noTime, FakeChips());
        Check(lonely.InfoBounds.IsEmpty && lonely.InfoPlan is null && lonely.GridBounds.Y == 0, "No time and no date: no top glass, the grid starts at 0");
        Check(!lonely.BatteryBounds.IsEmpty, "The battery glass stays without time and date");
        var noBattery = WatchLayout.Create(ClassicDefaults().Tweak(s => s.ShowBattery = false), FakeChips());
        Check(noBattery.BatteryBounds.IsEmpty && noBattery.BatteryPlan is null, "Batteries off: no battery glass");
        CheckEqual(noBattery.TextureSize.Height, noBattery.GridBounds.Bottom, "Batteries off: the texture ends with the grid");
        var noDevices = WatchLayout.Create(ClassicDefaults(), NoChips);
        Check(noDevices.BatteryBounds.IsEmpty && noDevices.TextureSize.Height == noDevices.GridBounds.Bottom, "No chips: no battery glass");
        var allOff = WatchLayout.Create(LayoutSettings(3, 3, "b0", "b1", "b2", "b3", "b4", "b5", "b6", "b7", "b8"), FakeChips());
        CheckEqual(allOff.TextureSize, new Size(723, 441), "Everything off: just the grid");
        var onlyHeadset = WatchLayout.Create(ClassicDefaults().Tweak(s => (s.BatteryControllers, s.BatteryTrackers) = (false, false)), FakeChips());
        CheckEqual(onlyHeadset.BatteryPlan!.ChipRects.Count, 1, "The device switches limit the chips");

        var narrow = WatchLayout.Create(LayoutSettings(1, 4, "b0", "b1", "b2", "b3").Tweak(s => (s.ShowTime, s.ShowDate, s.ShowBattery) = (true, true, true)), FakeChips());
        CheckEqual(narrow.TextureSize.Width, 253, "1 column = 253 px wide");
        Check(narrow.BatteryPlan!.ChipRects.All(r => r.Left >= 10 && r.Right <= 243), "Chips fit a 1 column watch");
        Check(narrow.InfoPlan!.Time is { } t1 && narrow.InfoPlan.Date is { } d1 && d1.Box.Top >= t1.Box.Bottom, "1 column: date stacked under the time");
        var stacked = WatchLayout.Create(LayoutSettings(1, 4, "b0", "b1", "b2", "b3").Tweak(s => (s.ShowTime, s.ShowDate, s.ShowBattery, s.ClockFormat, s.ShowSeconds) = (true, true, true, ClockFormat.H12, true)), FakeChips()).InfoPlan!;
        Check(stacked.Time is { } t2 && stacked.Date is { } d2
            && d2.Box.Top - t2.Box.Bottom >= Math.Max(8, (int)Math.Ceiling(t2.Size * .2)) && d2.Size <= t2.Size * .6, "1 column 12 h with seconds: gap >= 0.2 x time size (min 8), date <= 60 % of the time");

        // (span) rules.
        var wide = WatchLayout.Create(LayoutSettings(3, 2, "b0", "(span)", "b1", "(span)", "b2", "(span)"), NoChips);
        CheckEqual(wide.Slots.Count, 3, "Wide + single + single");
        CheckEqual((wide.Slots[0].Span, wide.Slots[0].Cell.Width, wide.Slots[0].Face.Width), (2, 460, 450), "Wide button 460 wide, face 450");
        CheckEqual((wide.Slots[1].Column, wide.Slots[1].Row, wide.Slots[1].Span), (2, 0, 1), "Next cell after a wide button");
        CheckEqual((wide.Slots[2].Column, wide.Slots[2].Row, wide.Slots[2].Span), (1, 1, 2), "Span in column 0 is dropped, b2 in column 1 is wide");
        var spans = WatchLayout.Create(LayoutSettings(4, 1, "(span)", "b0", "", "(span)"), NoChips);
        CheckEqual(spans.Slots.Count, 1, "Span in column 0 and span after an empty cell are empty");
        var chain = WatchLayout.Create(LayoutSettings(4, 1, "b0", "(span)", "(span)", "b0"), NoChips);
        CheckEqual((chain.Slots.Count, chain.Slots[0].Span), (1, 2), "Second span after a span is dropped, duplicate item ignored");
        CheckEqual(WatchLayout.Create(LayoutSettings(2, 1, "nope", "b1"), NoChips).Slots.Count, 1, "Unknown button id is an empty cell");

        // Hit test: the full cell hits, gaps and empty cells do not.
        var hit = WatchLayout.Create(LayoutSettings(3, 1, "b0", "", "b2"), NoChips);
        CheckEqual(hit.HitTest(new PointF(14, 14)), 0, "Cell corner hits");
        CheckEqual(hit.HitTest(new PointF(16, 140)), 0, "The 5 px face inset still hits (full cell)");
        CheckEqual(hit.HitTest(new PointF(14 + 225 + 4, 60)), -1, "Gap hits nothing");
        CheckEqual(hit.HitTest(new PointF(14 + 235 + 100, 60)), -1, "Empty cell hits nothing");
        CheckEqual(hit.HitTest(new PointF(14 + 470 + 100, 60)), 1, "Third cell is slot 1");
        CheckEqual(hit.HitTest(new PointF(5, 5)), -1, "Margin hits nothing");
        CheckEqual(hit.HitTest(new PointF(14 + 225, 60)), -1, "Right cell edge is outside");

        // The clock text, the percents and the battery levels never move anything; a new device does.
        var settingsClock = ClassicDefaults();
        settingsClock.ShowSeconds = true;
        var a = WatchLayout.Create(settingsClock, FakeChips());
        var morning = FakeChips() with { Now = new DateTime(2026, 1, 5, 9, 5, 1) };
        var evening = new WatchInfoState(new DateTime(2026, 11, 28, 23, 59, 59), [.. FakeChips().Batteries.Select(c => c with { Percent = 100 - c.Percent, Charging = !c.Charging })]);
        Check(a.SameGeometry(WatchLayout.Create(settingsClock, morning)), "Clock text change keeps the geometry");
        Check(a.SameGeometry(WatchLayout.Create(settingsClock, evening)), "Percent and charging change keep the geometry");
        Check(!a.SameGeometry(WatchLayout.Create(settingsClock, new WatchInfoState(a.InfoPlan is null ? DateTime.Now : morning.Now, [.. FakeChips().Batteries.Skip(1)]))), "A device less changes the geometry");
        Check(!a.SameGeometry(WatchLayout.Create(AppSettings.Defaults(), FakeChips())), "Another grid or info setting changes the geometry");
        Check(a.SameGeometry(WatchLayout.Create(settingsClock, FakeChips() with { Batteries = [.. FakeChips().Batteries.Select(c => c with { Percent = 3 })] })), "Percents never move the battery glass");
    }

    private static T Tweak<T>(this T value, Action<T> change) { change(value); return value; }

    /// <summary>The defaults with the Clock and Battery sizes that make their factor against the grid 1 (Clock 60, Buttons 100, Battery 60): the classic geometry the layout tests pin.</summary>
    private static AppSettings ClassicDefaults() => AppSettings.Defaults().Tweak(s => (s.ClockSizePercent, s.ButtonSizePercent, s.BatterySizePercent) = (60, 100, 60));

    private static WatchInfoState FakeChips() => new(new DateTime(2026, 12, 20, 14, 35, 12),
    [
        new BatteryChip(BatteryDeviceKind.Headset, "HMD", 87, false), new BatteryChip(BatteryDeviceKind.LeftController, "L", 54, false),
        new BatteryChip(BatteryDeviceKind.RightController, "R", 18, false), new BatteryChip(BatteryDeviceKind.Tracker, "T1", 6, false),
        new BatteryChip(BatteryDeviceKind.Tracker, "T2", 100, true)
    ]);

    private static void TestWatchText()
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        var now = new DateTime(2026, 12, 20, 14, 35, 12);
        var settings = AppSettings.Defaults();
        settings.ClockFormat = ClockFormat.H24;
        CheckEqual(WatchText.Time(settings, now, culture), "14:35", "24 h");
        settings.ShowSeconds = true;
        CheckEqual(WatchText.Time(settings, now, culture), "14:35:12", "24 h with seconds");
        settings.ClockFormat = ClockFormat.H12;
        CheckEqual(WatchText.Time(settings, now, culture), "2:35:12 PM", "12 h always shows PM");
        CheckEqual(WatchText.Time(settings, new DateTime(2026, 1, 1, 0, 5, 0), culture), "12:05:00 AM", "12 h midnight is AM");
        settings.ClockFormat = ClockFormat.System;
        settings.ShowSeconds = false;
        CheckEqual(WatchText.Time(settings, now, culture), "2:35 PM", "System format of en-US");
        CheckEqual(WatchText.Time(settings, now, CultureInfo.GetCultureInfo("de-DE")), "14:35", "System format of de-DE stays 24 h");
        CheckEqual(WatchText.Date(now, culture), "Sun 20 Dec", "Date text");
        Check(WatchText.WidestTime(settings, culture).Where(char.IsDigit).All(c => c == (char)56), "Widest time uses only 8 as digit");
        Check(WatchText.WidestTime(settings, culture).StartsWith("88:88"), "Widest time starts with 88:88");
    }

    private static void TestWatchPressBob()
    {
        var bob = new WatchPressBob();
        Check(!bob.IsActive && bob.Scale == 1f, "Bob at rest");
        bob.Start(2);
        Check(bob.IsActive && bob.Slot == 2, "Bob runs after Start");
        float lowest = 1f;
        int steps = 0;
        while (bob.IsActive && steps++ < 1000) lowest = Math.Min(lowest, bob.Step(1 / 60f));
        Check(!bob.IsActive && bob.Step(.016f) == 1f && bob.Slot == -1, "Bob returns to rest exactly");
        Check(steps < 400, "Bob settles within a few seconds");
        Check(lowest < .94f && lowest > .9f, $"Bob peaks near 1 - squeeze (lowest {lowest:F3})");
        bob.Start(1);
        bob.Start(1);
        bob.Step(.02f);
        bob.Start(3);
        CheckEqual(bob.Slot, 3, "Another slot takes over");
        CheckEqual(bob.Position, 0f, "Another slot starts clean");
    }

    private static void TestWatchFade()
    {
        CheckEqual(WatchFade.BaseOpacity(50, 10, 0), .5f, "Opacity at transparency 50");
        Check(Math.Abs(WatchFade.BaseOpacity(50, 10, 1) - .9f) < 1e-5f, "Opacity pointed at = .90");
        CheckEqual(WatchFade.Opacity(.5f, 1f), .5f, "Opacity at full fade");
        CheckEqual(WatchFade.AngleFade(0, 80), 1f, "Hide angle off = always 1");
        CheckEqual(WatchFade.AngleFade(60, 50), 1f, "Below the ramp");
        CheckEqual(WatchFade.AngleFade(60, 60), .5f, "Middle of the ramp");
        CheckEqual(WatchFade.AngleFade(60, 70), 0f, "Above the ramp");
        CheckEqual(WatchFade.StepFade(0, 1, .1f), .5f, "Fade 5 per second");
        CheckEqual(WatchFade.StepFade(.9f, 1, .5f), 1f, "Fade lands on the target");
        CheckEqual(WatchFade.StepFade(1, 0, .1f), .5f, "Fade down");
        CheckEqual(WatchFade.StepPointedBlend(0, true, .125f), .5f, "Blend 250 ms: half in 125 ms");
        CheckEqual(WatchFade.StepPointedBlend(.5f, false, .5f), 0f, "Blend lands on 0");
        CheckEqual(WatchFade.LimitPointed(40, 20), 20, "Pointed transparency never above normal");
        CheckEqual(WatchFade.LimitPointed(-5, 20), 0, "Pointed transparency never below 0");

        // Target: 1 in the dashboard whatever the angle; outside it the old rule (held or no head = 1, else the angle fade).
        bool dashboardOne = true, outsideOld = true, heldOne = true, noHeadOne = true;
        foreach (int hide in new[] { 0, 20, 60, 90, 120 })
            foreach (float angle in new[] { 0f, 30f, 59f, 60f, 70f, 90f, 120f, 180f })
            {
                dashboardOne &= WatchFade.Target(hide, angle, false, true, true) == 1f && WatchFade.Target(hide, angle, false, true, false) == 1f;
                outsideOld &= WatchFade.Target(hide, angle, false, false, true) == WatchFade.AngleFade(hide, angle);
                heldOne &= WatchFade.Target(hide, angle, true, false, true) == 1f;
                noHeadOne &= WatchFade.Target(hide, angle, false, false, false) == 1f;
            }
        Check(dashboardOne, "Fade target is 1 in the dashboard for every hide angle and view angle");
        Check(outsideOld, "Fade target outside the dashboard is the angle fade");
        Check(heldOne && noHeadOne, "Fade target is 1 while held and without a tracked head");
        CheckEqual(WatchFade.Target(60, 90, false, false, true), 0f, "Hidden at the side outside the dashboard");
        CheckEqual(WatchFade.DashboardMinOpacity, .5f, "The dashboard keeps the watch at 50 % or more");
    }

    private static void TestWatchRender()
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        var settings = AppSettings.Defaults();
        settings.Buttons[6].ToggleOn = true;
        var info = FakeChips();
        var layout = WatchLayout.Create(settings, info);
        using var first = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
        using var second = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
        var state = new WatchRenderState { HoverSlot = 1, Pointer = new PointF(100, 100) };
        WatchRender.Render(first, layout, settings, info, state);
        WatchRender.Render(second, layout, settings, info, state);
        Check(first.GetPixel(0, 0).A == 0 && first.GetPixel(first.Width - 1, first.Height - 1).A == 0, "Texture corners stay transparent (glow never reaches the edge)");
        var face = layout.Slots[3].Face;
        Check(first.GetPixel(face.X + 30, face.Y + 20).A == 255, "Button face is opaque");
        Check(Enumerable.Range(0, first.Width).All(x => first.GetPixel(x, 0).A == 0 && first.GetPixel(x, first.Height - 1).A == 0), "Top and bottom pixel rows stay empty: " + string.Join(",", Enumerable.Range(0, first.Width).Where(x => first.GetPixel(x, 0).A != 0 || first.GetPixel(x, first.Height - 1).A != 0).Take(5).Select(x => x + ":" + first.GetPixel(x, 0).A + "/" + first.GetPixel(x, first.Height - 1).A)));
        Check(Enumerable.Range(0, first.Height).All(y => first.GetPixel(0, y).A == 0 && first.GetPixel(first.Width - 1, y).A == 0), "Left and right pixel columns stay empty: " + string.Join(",", Enumerable.Range(0, first.Height).Where(y => first.GetPixel(0, y).A != 0 || first.GetPixel(first.Width - 1, y).A != 0).Take(5).Select(y => y + ":" + first.GetPixel(0, y).A + "/" + first.GetPixel(first.Width - 1, y).A)));
        bool same = true;
        for (int y = 0; y < first.Height && same; y += 7)
            for (int x = 0; x < first.Width && same; x += 5) same = first.GetPixel(x, y) == second.GetPixel(x, y);
        Check(same, "Two renders give the same picture (also through the info cache)");

        var big = LayoutSettingsBig();
        var bigLayout = WatchLayout.Create(big, NoChips);
        using var scaled = new Bitmap(bigLayout.UploadSize.Width, bigLayout.UploadSize.Height, PixelFormat.Format32bppArgb);
        WatchRender.Render(scaled, bigLayout, big, NoChips, new WatchRenderState());
        Check(scaled.Width == 2048 && scaled.GetPixel(scaled.Width / 2, scaled.Height / 2).A > 0, "10x10 watch renders at the upload size");
    }

    /// <summary>Renders a 3 x 3 watch (no info) with the given plate / face switches; button 0 can be lit.</summary>
    private static (Bitmap Picture, WatchLayout Layout) RenderLook(bool background, bool faces, bool lit0 = false, int hover = -1)
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        var settings = LayoutSettings(3, 3, "b0", "b1", "b2", "b3", "b4", "b5", "b6", "b7", "b8");
        (settings.WatchPanelBackground, settings.WatchButtonFaces) = (background, faces);
        settings.Buttons[0].Kind = ButtonKind.Toggle;
        settings.Buttons[0].ToggleOn = lit0;
        var layout = WatchLayout.Create(settings, NoChips);
        var picture = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
        WatchRender.Render(picture, layout, settings, NoChips, new WatchRenderState { HoverSlot = hover });
        return (picture, layout);
    }

    private static void TestWatchLooks()
    {
        // Plate (Button background) off: no fill, no edge, no glow behind the buttons.
        var (plain, layout) = RenderLook(background: true, faces: true);
        var (noPlate, _) = RenderLook(background: false, faces: true);
        using (plain)
        using (noPlate)
        {
            var cell0 = layout.Slots[0].Cell;
            var gap = new Point(cell0.Right + 5, cell0.Top + cell0.Height / 2); // the middle of the gap between two buttons
            var gapDown = new Point(cell0.Left + cell0.Width / 2, cell0.Bottom + 5);
            Check(plain.GetPixel(gap.X, gap.Y).A > 0, "With the plate the gap between buttons is covered");
            Check(noPlate.GetPixel(gap.X, gap.Y).A == 0 && noPlate.GetPixel(gapDown.X, gapDown.Y).A == 0, "Plate off: pixels in the gaps between buttons are fully transparent");
            Check(noPlate.GetPixel(5, 5).A == 0 && noPlate.GetPixel(14, 14).A == 0, "Plate off: nothing at the panel corner");
            var face = layout.Slots[0].Face;
            Check(noPlate.GetPixel(face.X + 30, face.Y + 20).A == 255, "Plate off: pixels inside a button face are opaque");
            Check(Enumerable.Range(0, noPlate.Width).Where(x => x % 3 == 0).All(x => noPlate.GetPixel(x, 3).A == 0 && noPlate.GetPixel(x, noPlate.Height - 4).A == 0), "Plate off: the outer margin stays empty");
        }

        // Button faces off: an idle button is only its outline and label.
        var (noFaces, _) = RenderLook(background: false, faces: false);
        using (noFaces)
        {
            var face = layout.Slots[0].Face;
            var inside = new Point(face.X + 20, face.Y + face.Height / 2); // left of the label, in the middle of the button
            CheckEqual(noFaces.GetPixel(inside.X, inside.Y).A, (byte)0, "Faces off, plate off: the inside of an idle button is fully transparent");
            CheckEqual(noFaces.GetPixel(face.X + 60, face.Y + 40).A, (byte)0, "Faces off: no fill and no top light near the top");
            int top = Enumerable.Range(0, 3).Max(d => noFaces.GetPixel(face.X + face.Width / 2, face.Y + d).A), side = Enumerable.Range(0, 3).Max(d => noFaces.GetPixel(face.X + d, face.Y + face.Height / 2).A);
            Check(top > 100 && side > 100, $"Faces off: the outline stays (top {top}, side {side})");
            bool label = false;
            for (int x = face.X + 60; x < face.Right - 60 && !label; x++)
                for (int y = face.Y + 30; y < face.Bottom - 30 && !label; y++) label = noFaces.GetPixel(x, y).A > 100;
            Check(label, "Faces off: the label stays");
        }
        var (noFacesPlate, _) = RenderLook(background: true, faces: false);
        using (noFacesPlate)
        {
            var face = layout.Slots[0].Face;
            Check(noFacesPlate.GetPixel(face.X + 20, face.Y + face.Height / 2).A > 0, "Faces off, plate on: the plate shows through the button");
        }

        // A lit toggle without a face: ring + glow + bright label, no pattern fill; with a face it is filled.
        var (litNoFace, _) = RenderLook(background: false, faces: false, lit0: true);
        var (litFace, _) = RenderLook(background: false, faces: true, lit0: true);
        using (litNoFace)
        using (litFace)
        {
            var face = layout.Slots[0].Face;
            CheckEqual(litNoFace.GetPixel(face.X + 20, face.Y + face.Height / 2).A, (byte)0, "Lit without a face: no pattern fill inside");
            Check(litNoFace.GetPixel(face.X + face.Width / 2, face.Y + 1).A > 200, "Lit without a face: the stronger ring is drawn");
            Check(litFace.GetPixel(face.X + 20, face.Y + face.Height / 2).A == 255, "Lit with a face: the pattern fills the button");
        }

        // Hover keeps its light fill and ring without a face.
        var (hovered, _) = RenderLook(background: false, faces: false, hover: 1);
        using (hovered)
        {
            var face = layout.Slots[1].Face;
            Check(hovered.GetPixel(face.X + 20, face.Y + face.Height / 2).A > 0, "Faces off: a hovered button keeps its light fill");
        }
        TestWatchInfoBackground();
        TestWatchGrabHint();
    }

    private static Bitmap RenderInfoLook(bool background, bool faces, out WatchLayout layout, int grabHint = 0, bool fourByTwo = false)
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        var settings = ClassicDefaults();
        if (fourByTwo) (settings.WatchColumns, settings.WatchRows) = (4, 2);
        (settings.WatchPanelBackground, settings.WatchButtonFaces) = (background, faces);
        settings.Validate();
        layout = WatchLayout.Create(settings, FakeChips());
        var picture = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
        WatchRender.Render(picture, layout, settings, FakeChips(), new WatchRenderState { GrabHint = grabHint });
        return picture;
    }

    private static long AlphaSum(Bitmap picture)
    {
        long sum = 0;
        for (int y = 0; y < picture.Height; y++)
            for (int x = 0; x < picture.Width; x++) sum += picture.GetPixel(x, y).A;
        return sum;
    }

    /// <summary>"Background" off: no plate behind the clock and the chips either (no fill, sheen, edge or glow); clock, date and chips stay; the chip fill follows "Button faces".</summary>
    private static void TestWatchInfoBackground()
    {
        using var plated = RenderInfoLook(true, true, out var layout);
        using var bare = RenderInfoLook(false, true, out var bareLayout);
        using var bareOpen = RenderInfoLook(false, false, out _);
        CheckEqual(bareLayout.TextureSize, layout.TextureSize, "Background off keeps the texture size");
        Check(bareLayout.GridBounds == layout.GridBounds && bareLayout.InfoBounds == layout.InfoBounds && bareLayout.BatteryBounds == layout.BatteryBounds && bareLayout.InfoPlan!.Glass == layout.InfoPlan!.Glass && bareLayout.BatteryPlan!.Glass == layout.BatteryPlan!.Glass, "Background off keeps the layout and the glass positions");
        CheckEqual(layout.UploadScale, 1f, "The info test watch uploads unscaled");

        var info = layout.InfoPlan!;
        var battery = layout.BatteryPlan!;
        var infoText = new[] { info.Time, info.Date }.Where(t => t is not null).Select(t => Rectangle.Inflate(t!.Value.Box, 40, 30)).ToList();
        var chipRects = battery.ChipRects.Select(r => Rectangle.Inflate(r, 9, 9)).ToList();
        int infoAway = 0, infoAwayOn = 0, batteryAway = 0, batteryAwayOn = 0, infoLeak = 0, batteryLeak = 0;
        for (int y = 0; y < layout.TextureSize.Height; y++)
            for (int x = 0; x < layout.TextureSize.Width; x++)
            {
                var point = new Point(x, y);
                if (Rectangle.Inflate(info.Glass, -14, -14).Contains(point) && !infoText.Any(r => r.Contains(point)))
                {
                    infoAway++;
                    if (plated.GetPixel(x, y).A > 0) infoAwayOn++;
                    if (bare.GetPixel(x, y).A != 0) infoLeak++;
                }
                if (Rectangle.Inflate(battery.Glass, -14, -14).Contains(point) && !chipRects.Any(r => r.Contains(point)))
                {
                    batteryAway++;
                    if (plated.GetPixel(x, y).A > 0) batteryAwayOn++;
                    if (bare.GetPixel(x, y).A != 0) batteryLeak++;
                }
            }
        Check(infoAway > 200 && batteryAway > 200, $"Both glass areas have pixels away from the text and the chips (info {infoAway}, battery {batteryAway})");
        CheckEqual(infoAwayOn, infoAway, "Background on: the info glass covers the pixels away from the text");
        CheckEqual(batteryAwayOn, batteryAway, "Background on: the battery glass covers the pixels away from the chips");
        CheckEqual(infoLeak, 0, "Background off: pixels in the info glass away from the text are fully transparent");
        CheckEqual(batteryLeak, 0, "Background off: pixels in the battery glass away from the chips are fully transparent");

        // The clock digits stay (glow and core), the date too, and the chips keep outline, icon and text.
        var digits = info.Time!.Value.Box;
        bool clock = false;
        for (int y = digits.Top; y < digits.Bottom && !clock; y++)
            for (int x = digits.Left; x < digits.Right && !clock; x++) clock = bare.GetPixel(x, y).A > 200;
        Check(clock, "Background off: the clock digits stay (opaque core)");
        var date = info.Date!.Value.Box;
        bool dateInk = false;
        for (int y = date.Top; y < date.Bottom && !dateInk; y++)
            for (int x = date.Left; x < date.Right && !dateInk; x++) dateInk = bare.GetPixel(x, y).A > 200;
        Check(dateInk, "Background off: the date stays");
        double InsideOpaque(Bitmap picture, Rectangle chip)
        {
            var inner = Rectangle.Inflate(chip, -8, -8);
            int total = 0, opaque = 0;
            for (int y = inner.Top; y < inner.Bottom; y++)
                for (int x = inner.Left; x < inner.Right; x++) { total++; if (picture.GetPixel(x, y).A == 255) opaque++; }
            return opaque / (double)total;
        }
        Check(InsideOpaque(bare, battery.ChipRects[0]) > .9, "Background off, faces on: the chip keeps its dark fill");
        Check(InsideOpaque(bareOpen, battery.ChipRects[0]) < .45, "Faces off: the chip has no fill (only icon and text are opaque)");
        Check(AlphaSum(bareOpen) < AlphaSum(bare), "Faces off removes the chip fills");
        for (int i = 0; i < battery.ChipRects.Count; i++)
        {
            var rect = battery.ChipRects[i];
            int best = 0;
            Color edge = default;
            for (int x = rect.Left; x < rect.Left + 4; x++)
                if (bareOpen.GetPixel(x, rect.Top + rect.Height / 2) is { } c && c.A > best) (best, edge) = (c.A, c);
            Check(best > 100, $"Faces and background off: chip {i} keeps its outline (alpha {best})");
            if (FakeChips().Batteries[i].Percent <= 10 && !FakeChips().Batteries[i].Charging) Check(edge.R > edge.B + 40 && edge.R > edge.G + 40, $"Faces and background off: the critical chip stays red ({edge})");
        }
    }

    /// <summary>The grab hint outline: none at 0, drawn at 1 and 2 (2 brighter), also with Background and Button faces off.</summary>
    private static void TestWatchGrabHint()
    {
        using var none = RenderInfoLook(false, false, out var layout, 0, fourByTwo: true);
        using var movable = RenderInfoLook(false, false, out _, 1, fourByTwo: true);
        using var ready = RenderInfoLook(false, false, out _, 2, fourByTwo: true);
        long a0 = AlphaSum(none), a1 = AlphaSum(movable), a2 = AlphaSum(ready);
        Check(a1 > a0 && a2 > a1, $"Grab hint: 0 none < 1 faint < 2 brighter (alpha sums {a0}, {a1}, {a2})");
        var grid = layout.GridBounds;
        int top = grid.Y + WatchLayout.GlowInset + 1;
        int maxAt(Bitmap picture) => Enumerable.Range(grid.X + 100, 200).Max(x => Enumerable.Range(top - 1, 5).Max(y => picture.GetPixel(x, y).A));
        Check(maxAt(none) < 10 && maxAt(movable) > 40 && maxAt(ready) > maxAt(movable), $"Grab hint: the outline line along the panel top ({maxAt(none)}, {maxAt(movable)}, {maxAt(ready)}), without plate and faces");
        var sig0 = WatchHost.SignatureOf(new WatchRenderState());
        Check(sig0 != WatchHost.SignatureOf(new WatchRenderState { GrabHint = 1 }) && WatchHost.SignatureOf(new WatchRenderState { GrabHint = 1 }) != WatchHost.SignatureOf(new WatchRenderState { GrabHint = 2 }), "The grab hint changes the render signature");
        Check(sig0 == WatchHost.SignatureOf(new WatchRenderState { GrabHint = 0 }), "Hint 0 keeps the render signature");
    }

    private static AppSettings LayoutSettingsBig() => LayoutSettings(10, 10, [.. Enumerable.Range(0, 10).Select(i => "b" + i)]);

    private static void TestWatchModel()
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            TestWatchLayout();
            TestWatchText();
            TestWatchPressBob();
            TestWatchFade();
            TestWatchRender();
            TestWatchLooks();
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
