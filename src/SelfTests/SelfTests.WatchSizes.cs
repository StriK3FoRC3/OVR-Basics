// Self tests: date position (four places, fallback), the three independent sizes in the watch layout (world scale, wider texture, centred grid, texture guard), the palette centring and old settings keys.
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static WatchLayout DateLayout(DatePosition position, int columns = 3) =>
        WatchLayout.Create(LayoutSettings(columns, 2, "b0", "b1", "b2", "b3", "b4", "b5").Tweak(s => (s.ShowTime, s.ShowDate, s.DatePosition) = (true, true, position)), NoChips);

    private static void RenderWatch(WatchLayout layout, AppSettings settings, WatchInfoState info)
    {
        using var bitmap = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
        WatchRender.Render(bitmap, layout, settings, info, new WatchRenderState());
    }

    private static void TestWatchSizes()
    {
        // ---- Date position ----
        var right = DateLayout(DatePosition.Right).InfoPlan!; var left = DateLayout(DatePosition.Left).InfoPlan!;
        var below = DateLayout(DatePosition.Below).InfoPlan!; var above = DateLayout(DatePosition.Above).InfoPlan!;
        var (rt, rd) = (right.Time!.Value, right.Date!.Value); var (lt, ld) = (left.Time!.Value, left.Date!.Value);
        var (bt, bd) = (below.Time!.Value, below.Date!.Value); var (at, ad) = (above.Time!.Value, above.Date!.Value);
        Check(rd.Box.Left >= rt.Box.Right && Math.Abs(rd.Box.Y + rd.Box.Height / 2 - (rt.Box.Y + rt.Box.Height / 2)) <= 1, "Right: the date is right of the time, level with its middle");
        Check(ld.Box.Right <= lt.Box.Left && Math.Abs(ld.Box.Y + ld.Box.Height / 2 - (lt.Box.Y + lt.Box.Height / 2)) <= 1, "Left: the date is left of the time, level with its middle");
        CheckEqual((lt.Size, ld.Size, lt.Box.Width, ld.Box.Width, lt.Box.Left - ld.Box.Right), (rt.Size, rd.Size, rt.Box.Width, rd.Box.Width, rd.Box.Left - rt.Box.Right), "Left uses the same sizes and gap as Right");
        Check(bd.Box.Top >= bt.Box.Bottom && Math.Abs(bd.Box.X + bd.Box.Width / 2 - (bt.Box.X + bt.Box.Width / 2)) <= 1, "Below: the date is under the time, centred");
        Check(at.Box.Top >= ad.Box.Bottom && Math.Abs(ad.Box.X + ad.Box.Width / 2 - (at.Box.X + at.Box.Width / 2)) <= 1, "Above: the date is over the time, centred");
        CheckEqual((at.Size, ad.Size, at.Box.Top - ad.Box.Bottom), (bt.Size, bd.Size, bd.Box.Top - bt.Box.Bottom), "Above uses the same sizes and gap as Below");
        Check(rt.Size == 64 && rd.Size == 26 && rd.Box.Left - rt.Box.Right == 36, "Right on a 3 column watch is the old side by side (time 64, date 26, gap 36)");
        Check(below.Height > right.Height && above.Height == below.Height, "A stacked plate is higher than a side by side one");
        Check(new[] { right.Key, left.Key, below.Key, above.Key }.Distinct().Count() == 4, "Every date position gives its own plan (no stale memo)");
        var differs = DateLayout(DatePosition.Right); var other = DateLayout(DatePosition.Below);
        Check(!differs.SameGeometry(other) && differs.SameGeometry(DateLayout(DatePosition.Right)), "SameGeometry sees the date position");

        // A 1 column watch has no room side by side: Right and Left fall back to the date below the time.
        foreach (var position in new[] { DatePosition.Right, DatePosition.Left })
        {
            var narrow = DateLayout(position, 1).InfoPlan!;
            Check(narrow.Time!.Value.Box.Bottom <= narrow.Date!.Value.Box.Top, $"1 column, {position}: the date is under the time");
        }
        var narrowAbove = DateLayout(DatePosition.Above, 1).InfoPlan!;
        Check(narrowAbove.Date!.Value.Box.Bottom <= narrowAbove.Time!.Value.Box.Top, "1 column, Above: the date is over the time");
        // Only the time or only the date: the position changes nothing.
        foreach (var position in new[] { DatePosition.Left, DatePosition.Above })
        {
            var onlyTime = WatchLayout.Create(LayoutSettings(3, 2).Tweak(s => (s.ShowTime, s.DatePosition) = (true, position)), NoChips);
            var onlyDate = WatchLayout.Create(LayoutSettings(3, 2).Tweak(s => (s.ShowDate, s.DatePosition) = (true, position)), NoChips);
            Check(onlyTime.InfoPlan!.Date is null && onlyTime.InfoPlan.Time is { Size: 64 }, $"Only the time ({position}): unchanged");
            Check(onlyDate.InfoPlan!.Time is null && onlyDate.InfoPlan.Date is { Size: 36 }, $"Only the date ({position}): unchanged");
        }

        // ---- Clock 60, Buttons 100, Battery 60 is the classic geometry (factor 1 against the grid); Buttons 100 is the old Buttons 60 ----
        var plain = WatchLayout.Create(ClassicDefaults(), FakeChips());
        CheckEqual((plain.TextureSize.Width, plain.GridBounds.X, plain.WorldScale, plain.InfoBounds.Height), (723, 0, .6f, 93), "60 / 100 / 60: 723 wide, grid at x 0, world scale .6, info plate 93 high");
        CheckEqual((plain.InfoPlan!.Time!.Value.Size, plain.InfoPlan.Date!.Value.Size, plain.BatteryPlan!.ChipScale), (64, 26, 1f), "60 / 100 / 60: time 64, date 26, chip scale 1");
        CheckEqual(plain.Slots[0].Cell.X, 14, "60 / 100 / 60: the first cell is 14 px from the left");
        CheckEqual(WatchLayout.ButtonBaseScale, .6f, "Buttons 100 is 60 % of the old unit");
        foreach (int part in new[] { 10, 30, 60, 100, 250, 500 })
            CheckEqual(WatchLayout.PartFactor(part, 100), part / 60f, $"Buttons 100 gives the old Buttons 60 factor (part {part} / 60)");
        // The defaults (100 / 100 / 100): the clock and the chips are 100 / 60 of the grid, the watch is .6 of the old world size.
        var defaults = WatchLayout.Create(AppSettings.Defaults(), FakeChips());
        CheckEqual((defaults.WorldScale, defaults.InfoPlan!.Time!.Value.Size, defaults.InfoPlan.Date!.Value.Size, defaults.GridBounds.Size), (.6f, 107, 43, plain.GridBounds.Size), "100 / 100 / 100: world scale .6, time 107, date 43, grid unchanged");
        Check(Math.Abs(defaults.BatteryPlan!.ChipScale - 100 / 60f) < .001f, "100 / 100 / 100: chip scale 100 / 60");
        // Buttons x 2 with both parts x 2 is the same layout in a world 2 x as big: the part sizes are measured against the buttons.
        var half = PartSizesLayout(90, 45, buttons: 100); var twice = PartSizesLayout(180, 90, buttons: 200);
        CheckEqual((twice.TextureSize, twice.InfoKey, twice.BatteryKey, twice.GridBounds), (half.TextureSize, half.InfoKey, half.BatteryKey, half.GridBounds), "Buttons 200 with Clock and Battery doubled: the same texture");
        Check(Math.Abs(twice.WorldScale / half.WorldScale - 2f) < 1e-5f, "... in a world twice as big");

        // ---- World scale: the three sizes are independent ----
        var button200 = PartSizesLayout(100, 100, buttons: 200);
        Check(Math.Abs(button200.WorldScale - 1.2f) < 1e-5f, "Buttons 200 gives world scale 1.2 (2 x .6)");
        CheckEqual((button200.GridBounds.Size, button200.Slots[0].Cell.Size), (plain.GridBounds.Size, plain.Slots[0].Cell.Size), "The grid keeps its pixel size when Buttons changes");
        float timeWorld = button200.InfoPlan!.Time!.Value.Size * button200.WorldScale, chipWorld = button200.BatteryPlan!.ChipScale * button200.WorldScale;
        Check(Math.Abs(timeWorld - defaults.InfoPlan.Time.Value.Size * defaults.WorldScale) < 1 && Math.Abs(chipWorld - defaults.BatteryPlan.ChipScale * defaults.WorldScale) < .01f,
            "Clock and Battery keep their world size when Buttons doubles (time 53 px x 1.2, chips .83 x 1.2 = the 107 px x .6 and 1.67 x .6 of Buttons 100)");
        Check(Math.Abs(WatchHost.WorldWidth(100, button200) / WatchHost.WorldWidth(100, plain) - 2f * button200.TextureSize.Width / plain.TextureSize.Width) < 1e-4f, "The world width follows the world scale");
        var clock50 = PartSizesLayout(30, 60);
        CheckEqual(clock50.TextureSize.Width, 723, "A small clock keeps the texture as wide as the grid");
        CheckEqual((clock50.WorldScale, clock50.BatteryPlan!.ChipScale, clock50.GridBounds.Size), (.6f, 1f, plain.GridBounds.Size), "Clock size changes neither the Battery size nor the grid");
        var battery300 = PartSizesLayout(60, 300, buttons: 100); // the chips are narrower now (number inside the battery): 3 x no longer outgrows the grid, 5 x does
        Check(battery300.BatteryPlan!.ChipScale == 5f && battery300.TextureSize.Width > 723, "A big battery makes the texture wider");
        var part10 = PartSizesLayout(10, 10, buttons: 500);
        Check(part10.InfoPlan!.Time!.Value.Size == 6 && part10.BatteryPlan!.ChipScale > 0 && part10.BatteryPlan.ChipRects.All(r => r.Width > 0 && r.Height > 0), "Clock and Battery 10 against Buttons 500 give tiny (factor .1) but real boxes");

        // ---- A big clock widens the texture; the grid stays centred and answers clicks ----
        var wide = PartSizesLayout(300, 60);
        int gridWidth = WatchLayout.TextureWidthFor(3);
        Check(wide.TextureSize.Width > gridWidth, "A big clock makes the texture wider than the grid");
        CheckEqual(wide.GridBounds, new Rectangle((wide.TextureSize.Width - gridWidth) / 2, wide.InfoBounds.Height + 10, gridWidth, 441), "The grid is centred in the wider texture");
        CheckEqual((wide.InfoBounds.Width, wide.BatteryBounds.Width), (wide.TextureSize.Width, wide.TextureSize.Width), "Info and battery plates span the whole texture");
        CheckEqual(wide.Slots[0].Cell, new Rectangle(wide.GridBounds.X + 14, wide.GridBounds.Y + 14, 225, 131), "The cells follow the centred grid");
        for (int i = 0; i < wide.Slots.Count; i++)
        {
            var cell = wide.Slots[i].Cell;
            CheckEqual(wide.HitTest(new PointF(cell.X + cell.Width / 2f, cell.Y + cell.Height / 2f)), i, $"The centre of cell {i} hits it");
        }
        CheckEqual(wide.HitTest(new PointF(wide.GridBounds.X - 5, wide.GridBounds.Y + 70)), -1, "Left of the grid hits nothing");
        Check(wide.InfoPlan!.Time!.Value.Box.Left >= wide.InfoPlan.Glass.Left && wide.InfoPlan.Date!.Value.Box.Right <= wide.InfoPlan.Glass.Right, "The big clock fits its plate");
        var wideInfo = wide.InfoPlan;
        Check(wideInfo.Time!.Value.Box.Left > wideInfo.Glass.Left && Math.Abs((wideInfo.Time.Value.Box.Left - wideInfo.Glass.Left) - (wideInfo.Glass.Right - wideInfo.Date!.Value.Box.Right)) <= 2, "The clock content is centred in the wide plate");
        CheckEqual(ConfigPanel.LayoutCell(wide, 0).X - ConfigPanel.LayoutPicture(wide).X, (int)MathF.Round(wide.Slots[0].Cell.X * ConfigPanel.LayoutScale(wide)), "The Layout page puts the cell where the centred grid is");
        Check(!wide.SameGeometry(plain), "A wider texture is another geometry");
        // A wide battery plate grows the texture too, and the grid is centred then as well.
        var wideBattery = PartSizesLayout(60, 300);
        Check(wideBattery.TextureSize.Width > gridWidth && wideBattery.GridBounds.X == (wideBattery.TextureSize.Width - gridWidth) / 2, "A big battery widens the texture and the grid is centred");
        Check(wideBattery.BatteryPlan!.ChipRects.All(r => wideBattery.BatteryPlan.Glass.Contains(r)), "The big chips sit inside the battery glass");

        // ---- Texture guard ----
        foreach (var (clock, buttons, battery, grid) in new[] { (500, 10, 500, 10), (500, 10, 500, 1), (500, 100, 500, 3), (10, 500, 10, 3), (10, 500, 10, 10), (500, 500, 500, 10) })
        {
            var settings = AppSettings.Defaults();
            (settings.ClockSizePercent, settings.ButtonSizePercent, settings.BatterySizePercent, settings.WatchColumns, settings.WatchRows) = (clock, buttons, battery, grid, grid);
            settings.Validate();
            var extreme = WatchLayout.Create(settings, FakeChips());
            string what = $"clock {clock} / buttons {buttons} / battery {battery}, {grid}x{grid}";
            Check(Math.Max(extreme.TextureSize.Width, extreme.TextureSize.Height) <= WatchLayout.MaxTextureSide, $"The texture is not longer than {WatchLayout.MaxTextureSide} ({what}: {extreme.TextureSize.Width}x{extreme.TextureSize.Height})");
            CheckEqual(extreme.GridBounds.Size, new Size(WatchLayout.TextureWidthFor(grid), WatchLayout.GridHeightFor(grid)), $"The grid is never scaled ({what})");
            Check(Math.Abs(extreme.WorldScale - buttons * WatchLayout.ButtonBaseScale / 100f) < 1e-5f, $"The world scale is the Buttons size times the base scale ({what})");
            try { RenderWatch(extreme, settings, FakeChips()); }
            catch (Exception exception) { Check(false, $"The extreme layout renders ({what}): {exception.GetType().Name} {exception.Message}"); }
        }

        // ---- Palette centring ----
        var card = ConfigPanel.LayoutListCard;
        using (var few = Panel(t => Previews.FillButtons(t, 9, 3, 3)))
        {
            few.SettingsForTest.WatchCells = [.. few.SettingsForTest.WatchCells.Select(_ => "")];
            WatchGridEdit.PlaceFirstFree(few.SettingsForTest, few.SettingsForTest.Buttons[0].Id);
            few.ShowPage(PanelPage.Layout);
            Check(Find(few, "scrollbar") is null && !ConfigPanel.PaletteScrolls(8), "8 buttons fit the palette: no scrollbar");
            var first = Find(few, "palette:" + few.SettingsForTest.Buttons[1].Id)!.Bounds;
            var second = Find(few, "palette:" + few.SettingsForTest.Buttons[2].Id)!.Bounds;
            int paletteLeft = first.X, paletteRight = second.Right;
            CheckEqual(paletteRight - paletteLeft, 264, "The palette is 264 wide");
            Check(Math.Abs((paletteLeft - card.X) - (card.Right - paletteRight)) <= 1, "Without a scrollbar the palette is centred in its card");
            CheckEqual(first, ConfigPanel.PaletteCard(0, 0, 8) with { Height = first.Height }, "The palette card helper gives the target's place");
            CheckEqual(ConfigPanel.LayoutListAreaFor(8).X, paletteLeft, "The palette area helper gives the same left edge");
            // Dragging a centred card onto the grid works.
            Previews.DragThrough(few, CenterOf(first), CenterOf(first) + new SizeF(30, 0), CenterOf(Find(few, "cell:0") is { } c0 ? c0.Bounds : Rectangle.Empty));
            Check(few.SettingsForTest.WatchCells.Count(c => c.Length > 0) >= 1, "A drag from the centred palette still works");
        }
        using (var many = Panel(t => Previews.FillButtons(t, 40, 1, 1)))
        {
            many.ShowPage(PanelPage.Layout);
            Check(Find(many, "scrollbar") is not null && ConfigPanel.PaletteScrolls(39), "A long palette has its scrollbar");
            var first = Find(many, "palette:" + many.SettingsForTest.Buttons[1].Id)!.Bounds;
            CheckEqual(first.X, ConfigPanel.LayoutListArea.X, "With a scrollbar the palette keeps its place at the left");
            CheckEqual(ConfigPanel.LayoutListAreaFor(39), ConfigPanel.LayoutListArea, "The scrolling area is the old area");
            CheckEqual(ConfigPanel.LayoutListArea.X - card.X, 14, "The scrolling palette is 14 px from the card's left edge");
        }
        using (var none = Panel(t => Previews.FillButtons(t, 9, 3, 3)))
        {
            none.ShowPage(PanelPage.Layout);
            Check(none.HitTargets.All(t => !t.Name.StartsWith("palette:")), "With every button on the watch the palette is empty");
        }

        // ---- The date position tile ----
        using (var panel = Panel())
        {
            panel.ShowPage(PanelPage.Layout);
            var s = panel.SettingsForTest;
            int tile = (ConfigPanel.ContentRight - ConfigPanel.ContentLeft - 30) / 4;
            var choice = Find(panel, "choice:Date")!.Bounds;
            CheckEqual(choice, new Rectangle(ConfigPanel.ContentLeft + 2 * (tile + 10), ConfigPanel.ContentTop, tile, ConfigPanel.RowHeight), "Date is the third of four equal tiles, 10 apart");
            CheckEqual(Find(panel, "button:Take all off")!.Bounds, new Rectangle(ConfigPanel.ContentLeft + 3 * (tile + 10), ConfigPanel.ContentTop, tile, ConfigPanel.RowHeight), "Take all off is the fourth tile");
            CheckEqual(Find(panel, "stepper:Rows:+")!.Bounds.Right <= choice.X, true, "Rows is left of Date");
            var seen = new List<DatePosition> { s.DatePosition };
            for (int i = 0; i < 4; i++) { Click(panel, "choice:Date"); seen.Add(s.DatePosition); }
            CheckEqual(string.Join(",", seen), "Right,Below,Left,Above,Right", "A click cycles Right, Below, Left, Above");
            s.ShowDate = false; panel.Invalidate();
            Check(Find(panel, "choice:Date") is null, "Date is dimmed without the date");
            s.ShowDate = true; s.ShowTime = false; panel.Invalidate();
            Check(Find(panel, "choice:Date") is null, "Date is dimmed without the time");
        }

        // ---- Old settings keys ----
        string folder = Path.Combine(Path.GetTempPath(), "ovrbasics-oldkeys-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var file = new SettingsFile(Path.Combine(folder, "settings.json"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(file.FilePath, "{ \"AnimatePatterns\": true, \"PatternSpeedPercent\": 200, \"WatchSizePercent\": 85, \"ClockSizePercent\": 140 }");
            var (loaded, bad, fromFile) = file.LoadFull();
            Check(fromFile && bad is null && !Directory.GetFiles(folder, "*.bad-*").Any(), "A file with the removed Animated patterns keys loads, and is not treated as unreadable");
            CheckEqual((loaded.WatchSizePercent, loaded.ClockSizePercent), (85, 140), "The other values of such a file are kept");
            file.Save(loaded);
            Check(!File.ReadAllText(file.FilePath).Contains("AnimatePatterns") && !File.ReadAllText(file.FilePath).Contains("PatternSpeed"), "The removed keys are not written again");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
