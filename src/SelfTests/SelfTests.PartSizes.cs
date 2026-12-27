// Self tests: Clock, Buttons and Battery size (settings 10..500, the clock and battery plans, the three Layout steppers, the picture above them, the resets).
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static WatchInfoState PartSizesInfo() => new(new DateTime(2026, 1, 2, 3, 4, 5), [
        new BatteryChip(BatteryDeviceKind.Headset, "HMD", 87, false), new BatteryChip(BatteryDeviceKind.LeftController, "L", 54, false),
        new BatteryChip(BatteryDeviceKind.RightController, "R", 18, false), new BatteryChip(BatteryDeviceKind.Tracker, "T1", 72, false)]);

    private static WatchLayout PartSizesLayout(int clock, int battery, int grid = 3, int buttons = 100)
    {
        var settings = AppSettings.Defaults();
        settings.ClockSizePercent = clock;
        settings.BatterySizePercent = battery;
        settings.ButtonSizePercent = buttons;
        settings.WatchColumns = settings.WatchRows = grid;
        settings.Validate();
        return WatchLayout.Create(settings, PartSizesInfo());
    }

    private static void TestPartSizes()
    {
        // Settings: defaults, clamp, step, round trip, an old file.
        var fresh = AppSettings.Defaults();
        CheckEqual((fresh.ClockSizePercent, fresh.ButtonSizePercent, fresh.BatterySizePercent), (100, 100, 100), "Clock, Buttons and Battery size default to 100");
        CheckEqual((AppSettings.PartSizeMin, AppSettings.PartSizeMax, AppSettings.PartSizeStep), (10, 500, 5), "The part sizes run 10..500 in steps of 5");
        var wild = AppSettings.Defaults();
        wild.ClockSizePercent = 3; wild.BatterySizePercent = 900; wild.ButtonSizePercent = -40;
        wild.Validate();
        CheckEqual((wild.ClockSizePercent, wild.ButtonSizePercent, wild.BatterySizePercent), (10, 10, 500), "The three sizes clamp to 10..500");
        wild.ClockSizePercent = 102; wild.BatterySizePercent = 148; wild.ButtonSizePercent = 497;
        wild.Validate();
        CheckEqual((wild.ClockSizePercent, wild.ButtonSizePercent, wild.BatterySizePercent), (100, 495, 150), "The three sizes snap to steps of 5");
        wild.ClockSizePercent = 30; wild.ButtonSizePercent = 25; wild.BatterySizePercent = 300;
        wild.Validate();
        CheckEqual((wild.ClockSizePercent, wild.ButtonSizePercent, wild.BatterySizePercent), (30, 25, 300), "Sizes under 50 and over 200 are kept (no 50..200 limit any more)");
        string folder = Path.Combine(Path.GetTempPath(), "ovrbasics-partsizes-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var file = new SettingsFile(Path.Combine(folder, "settings.json"));
            var saved = AppSettings.Defaults();
            saved.ClockSizePercent = 135; saved.BatterySizePercent = 65; saved.ButtonSizePercent = 345; saved.DatePosition = DatePosition.Above;
            file.Save(saved);
            Check(File.ReadAllText(file.FilePath).Contains("\"DatePosition\": \"Above\""), "The date position is written by name");
            var back = file.Load();
            CheckEqual((back.ClockSizePercent, back.BatterySizePercent, back.ButtonSizePercent, back.DatePosition), (135, 65, 345, DatePosition.Above), "Clock, Buttons and Battery size and the date position survive a save and load");
            File.WriteAllText(file.FilePath, "{ \"WatchSizePercent\": 90 }");
            var old = file.Load();
            CheckEqual((old.ClockSizePercent, old.BatterySizePercent, old.ButtonSizePercent, old.DatePosition), (100, 100, 100, DatePosition.Right), "An old settings file without them loads the defaults");
            File.WriteAllText(file.FilePath, "{ \"DatePosition\": \"Sideways\", \"ClockSizePercent\": 140 }");
            CheckEqual(file.Load().DatePosition, DatePosition.Right, "An unknown date position name loads as Right");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }

        // The clock plan: text size follows the factor (64 at 100 on a 3 column watch), the plate grows, a new plan when the percent changes.
        // Clock 60 against Buttons 100 is factor 1; 30, 90 and 120 are .5, 1.5 and 2.
        var l50 = PartSizesLayout(30, 60); var l100 = PartSizesLayout(60, 60); var l150 = PartSizesLayout(90, 60); var l200 = PartSizesLayout(120, 60);
        int t50 = l50.InfoPlan!.Time!.Value.Size, t100 = l100.InfoPlan!.Time!.Value.Size, t150 = l150.InfoPlan!.Time!.Value.Size, t200 = l200.InfoPlan!.Time!.Value.Size;
        Console.WriteLine($"      time size 50/100/150/200: {t50}/{t100}/{t150}/{t200}");
        CheckEqual((t50, t100, t150, t200), ((int)MathF.Round(t100 * .5f), 64, (int)MathF.Round(t100 * 1.5f), t100 * 2), "The time size is the base size times the Clock size");
        Check(l150.InfoPlan.Height > l100.InfoPlan.Height && l50.InfoPlan.Height < l100.InfoPlan.Height, "The clock plate follows the text");
        Check(l50.InfoPlan.Key != l100.InfoPlan.Key && l150.InfoPlan.Key != l100.InfoPlan.Key, "Changing Clock size gives a new plan (no stale memo)");
        foreach (var layout in new[] { l50, l100, l150, l200 })
        {
            var plan = layout.InfoPlan!;
            Check(plan.Time!.Value.Box.Left >= plan.Glass.Left && plan.Time.Value.Box.Right <= plan.Glass.Right && plan.Date!.Value.Box.Left >= plan.Glass.Left && plan.Date.Value.Box.Right <= plan.Glass.Right,
                $"The clock text stays inside the plate (texture {layout.TextureSize.Width})");
        }
        CheckEqual(PartSizesLayout(60, 60).InfoKey, PartSizesLayout(60, 60).InfoKey, "The same settings give the same plan");
        CheckEqual(WatchInfoPlan.PadTopFor(1), 18, "The plate padding is 18 at factor 1");
        CheckEqual((WatchInfoPlan.PadTopFor(.1f), WatchInfoPlan.PadTopFor(50)), (8, 48), "The plate padding stays between 8 and 48");

        // The battery plan: scale 0.5 at 50, double at 200, chips inside the plate, a new plan per percent.
        var b50 = PartSizesLayout(60, 30); var b100 = PartSizesLayout(60, 60); var b150 = PartSizesLayout(60, 90); var b200 = PartSizesLayout(60, 120);
        Console.WriteLine($"      chip scale 50/100/150/200: {b50.BatteryPlan!.ChipScale}/{b100.BatteryPlan!.ChipScale}/{b150.BatteryPlan!.ChipScale}/{b200.BatteryPlan!.ChipScale}");
        CheckEqual((b50.BatteryPlan.ChipScale, b100.BatteryPlan.ChipScale, b150.BatteryPlan.ChipScale, b200.BatteryPlan.ChipScale), (.5f, 1f, 1.5f, 2f), "The chip scale is the Battery size");
        foreach (var layout in new[] { b50, b100, b150, b200 })
        {
            var plan = layout.BatteryPlan!;
            Check(plan.ChipRects.All(r => r.Left >= plan.Glass.Left && r.Right <= plan.Glass.Right && r.Top >= plan.Glass.Top && r.Bottom <= plan.Glass.Bottom), $"Every chip is inside the battery plate (scale {plan.ChipScale})");
        }
        Check(b50.BatteryPlan.Key != b100.BatteryPlan.Key && b200.BatteryPlan.Key != b100.BatteryPlan.Key, "Changing Battery size gives a new plan (no stale memo)");
        Check(b200.BatteryBounds.Height > b100.BatteryBounds.Height && b50.BatteryBounds.Height < b100.BatteryBounds.Height, "The battery plate follows the chips");

        // The Layout size steppers.
        using var panel = Panel();
        var s = panel.SettingsForTest;
        panel.ShowPage(PanelPage.Layout);
        var tiles = ConfigPanel.LayoutSizeTiles;
        Check(tiles.Length == 3 && tiles.All(t => t.Height == ConfigPanel.RowHeight && t.Width == tiles[0].Width && t.Y == tiles[0].Y), "Three equal stepper tiles, one row high, in one row");
        CheckEqual((tiles[1].X - tiles[0].Right, tiles[2].X - tiles[1].Right), (10, 10), "The stepper tiles are 10 apart");
        CheckEqual(tiles[0].X, ConfigPanel.LayoutMenuCard.X + 14, "The first stepper tile keeps the card's 14 px side inset");
        Check(tiles[2].Right <= ConfigPanel.LayoutMenuCard.Right - 14 && tiles[0].Bottom == ConfigPanel.LayoutMenuCard.Bottom - ConfigPanel.CardBottomPad, "The stepper tiles sit inside the Watch card");
        CheckEqual(ConfigPanel.LayoutPictureArea.Bottom + 10, tiles[0].Y, "The picture area ends 10 px above the steppers");
        CheckEqual(ConfigPanel.LayoutPictureArea.Height, 362, "The picture area is 362 high");
        for (int i = 0; i < 3; i++)
        {
            string name = new[] { "Clock", "Buttons", "Battery" }[i];
            var minus = Find(panel, $"stepper:{name}:-")!.Bounds; var plus = Find(panel, $"stepper:{name}:+")!.Bounds;
            Check(tiles[i].Contains(minus) && tiles[i].Contains(plus) && minus.Right < plus.X, $"The {name} buttons lie in the tile, - left of +");
        }
        Check(Click(panel, "stepper:Clock:+") && s.ClockSizePercent == 105, "Clock + steps 5");
        Check(Click(panel, "stepper:Battery:-") && s.BatterySizePercent == 95, "Battery - steps 5");
        Check(Click(panel, "stepper:Buttons:+") && s.ButtonSizePercent == 105, "Buttons + steps 5");
        Check(panel.SettingsStoreDirtyForTest, "A size change marks the settings dirty (saved once, after the debounce)");
        s.ClockSizePercent = 500; s.BatterySizePercent = 10; s.ButtonSizePercent = 100; panel.Invalidate();
        Check(Find(panel, "stepper:Clock:+") is null && Find(panel, "stepper:Battery:-") is null && Find(panel, "stepper:Clock:-") is not null && Find(panel, "stepper:Battery:+") is not null, "A stepper button at its limit is silent");

        // Dimmed steppers.
        s.ClockSizePercent = s.BatterySizePercent = 100; s.ShowTime = s.ShowDate = false; panel.Invalidate();
        Check(Find(panel, "stepper:Clock:+") is null && Find(panel, "stepper:Clock:-") is null && Find(panel, "stepper:Buttons:+") is not null && Find(panel, "stepper:Battery:+") is not null, "Clock is dimmed without time and date");
        s.ShowDate = true; panel.Invalidate();
        Check(Find(panel, "stepper:Clock:+") is not null, "Clock answers with the date alone");
        s.ShowBattery = false; panel.Invalidate();
        Check(Find(panel, "stepper:Battery:+") is null && Find(panel, "stepper:Battery:-") is null && Find(panel, "stepper:Buttons:+") is not null && Find(panel, "stepper:Buttons:-") is not null, "Battery is dimmed without the battery, Buttons never");

        // The picture fits above the steppers at every grid size and size setting.
        foreach (int grid in new[] { 1, AppSettings.MaxGrid })
            foreach (int percent in new[] { 10, 50, 200, 500 })
            {
                var fit = PartSizesLayout(percent, percent, grid);
                var picture = ConfigPanel.LayoutPicture(fit);
                Check(ConfigPanel.LayoutPictureArea.Contains(picture) && picture.Bottom <= tiles[0].Y - 10, $"The picture ends above the steppers ({grid}x{grid}, sizes {percent})");
                Check(tiles.All(t => !picture.IntersectsWith(t)), $"The picture does not touch the steppers ({grid}x{grid}, sizes {percent})");
            }

        // The resets.
        using var look = Panel(t => { t.ClockSizePercent = 150; t.BatterySizePercent = 60; t.ButtonSizePercent = 300; t.DatePosition = DatePosition.Left; });
        Click(look, "button:Reset look");
        Click(look, "button:Click again to reset");
        var lookSettings = look.SettingsForTest;
        CheckEqual((lookSettings.ClockSizePercent, lookSettings.ButtonSizePercent, lookSettings.BatterySizePercent, lookSettings.DatePosition), (150, 300, 60, DatePosition.Left), "Reset look leaves the three sizes and the date position (Layout tab)");
        using var all = Panel(t => { t.ClockSizePercent = 150; t.BatterySizePercent = 60; t.ButtonSizePercent = 300; t.DatePosition = DatePosition.Above; });
        all.ShowPage(PanelPage.Settings);
        Click(all, "button:Reset all settings");
        Click(all, "button:Click again to reset everything");
        var allSettings = all.SettingsForTest;
        CheckEqual((allSettings.ClockSizePercent, allSettings.ButtonSizePercent, allSettings.BatterySizePercent, allSettings.DatePosition), (100, 100, 100, DatePosition.Right), "Reset all restores the three sizes and the date position");
    }
}
