// Self tests: a watch with no button grid (Columns or Rows 0): the settings, the grid edits, the layout of clock and battery alone, the empty watch and the Layout page.
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static WatchLayout NoGridLayout(int columns, int rows, bool time, bool date, bool battery, int clock = 60, int batterySize = 60) =>
        WatchLayout.Create(ClassicDefaults().Tweak(s => (s.WatchColumns, s.WatchRows, s.ShowTime, s.ShowDate, s.ShowBattery, s.ClockSizePercent, s.BatterySizePercent) = (columns, rows, time, date, battery, clock, batterySize)), FakeChips());

    private static void TestNoGrid()
    {
        // ---- Grid edits ----
        var edit = AppSettings.Defaults();
        int placed = edit.Buttons.Count(b => WatchGridEdit.IsOnGrid(edit, b.Id));
        Check(placed > 0, "The defaults have buttons on the grid");
        Check(WatchGridEdit.Resize(edit, 0, 3) && edit.WatchColumns == 0 && edit.WatchRows == 3 && edit.WatchCells.Count == 0, "Resize to 0 columns: no cells");
        CheckEqual(WatchGridEdit.Palette(edit).Count, edit.Buttons.Count, "Resize to 0 takes every button off the grid");
        Check(!WatchGridEdit.Resize(edit, 0, 3), "The same no grid size changes nothing");
        CheckEqual((WatchGridEdit.FirstFree(edit), WatchGridEdit.PlaceFirstFree(edit, edit.Buttons[0].Id), WatchGridEdit.CellOf(edit, edit.Buttons[0].Id)), (-1, -1, -1), "No grid: no free cell, nothing is placed");
        Check(!WatchGridEdit.Move(edit, edit.Buttons[0].Id, 0) && !WatchGridEdit.MakeWide(edit, edit.Buttons[0].Id, 0) && !WatchGridEdit.Swap(edit, 0, 1) && !WatchGridEdit.RemoveToPalette(edit, edit.Buttons[0].Id) && !WatchGridEdit.Clear(edit), "No grid: every cell edit is refused");
        CheckEqual(WatchGridEdit.SpanAt(edit, 0), 1, "No grid: a span of a cell that is not there is 1");
        var added = WatchGridEdit.NewButton(edit, out int newCell);
        Check(added is not null && newCell == -1 && IsValidLayout(edit), "A new button on a watch with no grid waits in the palette");
        Check(WatchGridEdit.Resize(edit, 4, 0) && edit.WatchCells.Count == 0, "From 0 columns to 4 x 0: still no cells");
        Check(WatchGridEdit.Resize(edit, 2, 2) && edit.WatchCells.Count == 4 && edit.WatchCells.All(c => c.Length == 0), "Back to 2 x 2: an empty grid");
        var rowsZero = AppSettings.Defaults();
        Check(WatchGridEdit.Resize(rowsZero, 3, 0) && rowsZero.WatchCells.Count == 0 && WatchGridEdit.Palette(rowsZero).Count == rowsZero.Buttons.Count, "Resize to 0 rows takes every button off, too");
        var deleted = AppSettings.Defaults();
        WatchGridEdit.Resize(deleted, 0, 0);
        Check(WatchGridEdit.DeleteButton(deleted, deleted.Buttons[0].Id) && IsValidLayout(deleted), "Deleting a button of a watch with no grid works");

        // ---- Layout: clock and battery only ----
        var both = NoGridLayout(0, 3, true, true, true);
        var rowsOff = NoGridLayout(3, 0, true, true, true);
        CheckEqual((rowsOff.TextureSize, rowsOff.InfoKey, rowsOff.BatteryKey), (both.TextureSize, both.InfoKey, both.BatteryKey), "0 columns and 0 rows give the same watch");
        Check(!both.HasGrid && !both.IsEmpty && both.Slots.Count == 0 && both.GridBounds == Rectangle.Empty, "No grid: no slots, empty grid bounds, not empty");
        CheckEqual(both.HitTest(new PointF(100, 40)), -1, "No grid: the hit test hits nothing");
        CheckEqual(both.InfoBounds, new Rectangle(0, 0, both.TextureSize.Width, both.InfoPlan!.Height), "The info plate is at the top and spans the texture");
        CheckEqual(both.BatteryBounds.Y, both.InfoBounds.Bottom + WatchLayout.InfoGap, "One gap between the plates");
        CheckEqual((both.BatteryBounds.Width, both.TextureSize.Height), (both.TextureSize.Width, both.BatteryBounds.Bottom), "The battery plate spans the texture and ends it");
        Check(both.InfoPlan.Glass.Left >= WatchLayout.GlowInset && both.InfoPlan.Glass.Right <= both.TextureSize.Width - WatchLayout.GlowInset && both.InfoPlan.Glass.Top >= WatchLayout.GlowInset, "The info glass keeps its glow room");
        var plan = both.BatteryPlan!;
        Check(plan.Glass.Left == WatchLayout.GlowInset && plan.Glass.Right == both.TextureSize.Width - WatchLayout.GlowInset && plan.Glass.Bottom == both.TextureSize.Height - WatchLayout.GlowInset, "The battery glass keeps its glow room");
        Check(plan.ChipRects.All(r => plan.Glass.Contains(r)) && both.InfoPlan.Time!.Value.Box.Left >= both.InfoPlan.Glass.Left && both.InfoPlan.Date!.Value.Box.Right <= both.InfoPlan.Glass.Right, "Chips and clock text sit inside their plates");
        CheckEqual(both.WorldScale, .6f, "No grid: the world scale is still the Buttons size");
        // The plates are fitted to a 3 column grid (the reference width) and the texture hugs them.
        int reference = WatchLayout.TextureWidthFor(3);
        CheckEqual((both.InfoPlan.Time!.Value.Size, both.InfoPlan.Date!.Value.Size, plan.ChipScale), (64, 26, 1f), "Clock 60 and Battery 60: the sizes fitted for 3 columns");
        int widestRow = plan.ChipRects.GroupBy(r => r.Y).Max(row => row.Max(r => r.Right) - row.Min(r => r.Left));
        int needed = both.InfoPlan.Time.Value.Box.Width + 36 + both.InfoPlan.Date.Value.Box.Width + 2 * (WatchLayout.GlowInset + 22);
        CheckEqual(both.TextureSize.Width, Math.Max(needed, widestRow + 2 * (WatchLayout.GlowInset + 22)), "The texture is as wide as the wider of the clock and the widest chip row");
        Check(both.TextureSize.Width < reference, "The texture is narrower than a 3 column grid when the content is");
        Check(plan.ChipRects.Select(r => r.Y).Distinct().Count() >= 1 && plan.ChipRects.GroupBy(r => r.Y).All(row => Math.Abs(row.Min(r => r.Left) - plan.Glass.Left - (plan.Glass.Right - row.Max(r => r.Right))) <= 24), "The chip rows are centred");

        var clockOnly = NoGridLayout(0, 2, true, true, false);
        Check(clockOnly.BatteryPlan is null && clockOnly.BatteryBounds.IsEmpty && !clockOnly.IsEmpty, "Clock only: no battery plate");
        CheckEqual(clockOnly.TextureSize, new Size(clockOnly.InfoPlan!.Glass.Right + WatchLayout.GlowInset, clockOnly.InfoBounds.Height + WatchLayout.GlowInset), "Clock only: the texture hugs the plate and leaves the glow room below it");
        var batteryOnly = NoGridLayout(2, 0, false, false, true);
        Check(batteryOnly.InfoPlan is null && batteryOnly.InfoBounds.IsEmpty && !batteryOnly.IsEmpty, "Battery only: no info plate");
        CheckEqual(batteryOnly.BatteryBounds, new Rectangle(0, WatchLayout.GlowInset, batteryOnly.TextureSize.Width, batteryOnly.BatteryPlan!.Height), "Battery only: the plate starts one glow inset down");
        CheckEqual(batteryOnly.TextureSize.Height, batteryOnly.BatteryBounds.Bottom, "Battery only: the texture ends with the plate");
        Check(batteryOnly.BatteryPlan.Glass.Top >= WatchLayout.GlowInset, "Battery only: the top glow is not cut off");
        var timeOnly = NoGridLayout(0, 0, true, false, false);
        Check(timeOnly.InfoPlan!.Date is null && timeOnly.InfoPlan.Time is not null && timeOnly.TextureSize.Width == timeOnly.InfoBounds.Width, "Time only: one plate, as wide as the texture");
        // A big clock widens the texture; the battery plate follows.
        var bigClock = NoGridLayout(0, 3, true, true, true, clock: 300);
        Check(bigClock.TextureSize.Width > both.TextureSize.Width && bigClock.InfoBounds.Width == bigClock.TextureSize.Width && bigClock.BatteryBounds.Width == bigClock.TextureSize.Width, "A big clock widens the texture and both plates span it");
        var bigBattery = NoGridLayout(0, 3, true, true, true, batterySize: 300);
        Check(bigBattery.BatteryPlan!.ChipScale == 5f && bigBattery.TextureSize.Width > both.TextureSize.Width, "A big battery widens the texture");
        // Chips wrap inside the reference width at a normal size, so the widest row hugs the content.
        Check(both.BatteryPlan!.ChipRects.Max(r => r.Right) - both.BatteryPlan.ChipRects.Min(r => r.Left) <= reference, "The chips wrap inside the reference width");
        RenderWatch(both, ClassicDefaults(), FakeChips());
        RenderWatch(clockOnly, ClassicDefaults(), FakeChips());
        RenderWatch(batteryOnly, ClassicDefaults(), FakeChips());
        foreach (var texture in new[] { 10, 500 })
        {
            var extreme = NoGridLayout(0, 3, true, true, true, texture, texture);
            Check(Math.Max(extreme.TextureSize.Width, extreme.TextureSize.Height) <= WatchLayout.MaxTextureSide, $"No grid: the texture is not longer than {WatchLayout.MaxTextureSide} (sizes {texture})");
        }
        // With the plate background off nothing but the text and the chips is drawn (no grid panel either).
        var bare = ClassicDefaults();
        (bare.WatchColumns, bare.WatchPanelBackground) = (0, false);
        {
            var bareLayout = WatchLayout.Create(bare, FakeChips());
            using var bareBitmap = new Bitmap(bareLayout.UploadSize.Width, bareLayout.UploadSize.Height);
            WatchRender.Render(bareBitmap, bareLayout, bare, FakeChips(), new WatchRenderState { Grabbed = true });
            Check(AlphaSum(bareBitmap) > 0, "A grabbed watch with no grid draws its plate outlines");
        }

        // ---- Nothing at all ----
        var empty = NoGridLayout(0, 3, false, false, false);
        Check(empty.IsEmpty && empty.Slots.Count == 0 && empty.InfoPlan is null && empty.BatteryPlan is null && empty.TextureSize == new Size(1, 1) && empty.UploadSize == new Size(1, 1), "No grid, no clock, no date, no battery: the watch is empty");
        Check(NoGridLayout(2, 0, false, false, true).IsEmpty == false && !WatchLayout.Create(ClassicDefaults(), FakeChips()).IsEmpty, "A grid, a clock or a chip is something to show");
        var noChips = WatchLayout.Create(ClassicDefaults().Tweak(s => (s.WatchColumns, s.ShowTime, s.ShowDate) = (0, false, false)), NoChips);
        Check(noChips.IsEmpty, "Only the battery on, but no device gives a chip: empty");
        var settingsEmpty = ClassicDefaults();
        (settingsEmpty.WatchColumns, settingsEmpty.ShowTime, settingsEmpty.ShowDate, settingsEmpty.ShowBattery) = (0, false, false, false);
        try { RenderWatch(empty, settingsEmpty, FakeChips()); }
        catch (Exception exception) { Check(false, $"The empty watch renders without an exception: {exception.GetType().Name} {exception.Message}"); }
        Check(WatchHost.WorldWidth(100, empty) > 0, "The empty watch still has a world width (nothing divides by zero)");

        // ---- Layout page ----
        using var panel = Panel();
        var s = panel.SettingsForTest;
        panel.ShowPage(PanelPage.Layout);
        for (int i = 0; i < 3; i++) Click(panel, "stepper:Columns:-");
        CheckEqual(s.WatchColumns, 0, "Columns - reaches 0");
        Check(Find(panel, "stepper:Columns:-") is null && Find(panel, "stepper:Columns:+") is not null, "Columns - is silent at 0");
        CheckEqual(WatchGridEdit.Palette(s).Count, s.Buttons.Count, "Columns 0 puts every button into the palette");
        Check(panel.MessageForTest is { } fallen && fallen.Contains("buttons were taken off the watch"), "Going to 0 says that buttons were taken off");
        Check(Find(panel, "stepper:Buttons:+") is null && Find(panel, "stepper:Buttons:-") is null && Find(panel, "stepper:Clock:+") is not null && Find(panel, "stepper:Battery:+") is not null, "The Buttons stepper is dimmed and silent with no grid");
        Check(panel.HitTargets.All(t => !t.Name.StartsWith("cell:")), "No grid: no cell targets");
        Check(Find(panel, "button:Take all off") is null, "No grid: Take all off is unavailable");
        var layout = panel.CurrentLayout();
        Check(!layout.HasGrid && ConfigPanel.LayoutDropAt(new PointF(400, 400), layout) is { Cell: -1 }, "No grid: nothing to drop on");
        Check(ConfigPanel.LayoutPictureArea.Contains(ConfigPanel.LayoutPicture(layout)), "The picture of the plates fits its area");
        var first = Find(panel, "palette:" + s.Buttons[0].Id)!;
        Click(panel, first.Name);
        CheckEqual(panel.MessageForTest, "The watch has no grid. Set Columns and Rows to 1 or more.", "Tapping a palette button with no grid says why nothing happens");
        Check(WatchGridEdit.Palette(s).Count == s.Buttons.Count && IsValidLayout(s), "... and places nothing");
        Previews.DragThrough(panel, CenterOf(first.Bounds), CenterOf(first.Bounds) + new SizeF(40, 10), new PointF(300, 400));
        Check(WatchGridEdit.Palette(s).Count == s.Buttons.Count && IsValidLayout(s), "Dragging a palette button with no grid places nothing");
        Check(Click(panel, "stepper:Columns:+") && s.WatchColumns == 1 && s.WatchCells.Count == 3 && s.WatchCells.All(c => c.Length == 0), "Columns + from 0 gives an empty 1 x 3 grid");
        Check(Find(panel, "stepper:Buttons:+") is not null, "The Buttons stepper answers again with a grid");
        panel.Render();
        // Nothing on the watch: the page still draws.
        (s.WatchColumns, s.WatchRows, s.ShowTime, s.ShowDate, s.ShowBattery) = (0, 0, false, false, false);
        s.Validate();
        panel.Invalidate();
        panel.Render();
        Check(Find(panel, "stepper:Columns:+") is not null && Find(panel, "stepper:Rows:+") is not null && panel.CurrentLayout().IsEmpty, "Nothing on the watch: the page draws and the steppers answer");
        panel.ShowPage(PanelPage.Accent);
        panel.Render();
    }
}
