// Self tests: the Layout and Buttons pages (stage 5b): WatchGridEdit rules, new and deleted buttons, drag and drop on the Layout page, the Buttons page (selection, typing, kinds, Test, Browse, Delete),
// the Shortcut sub-page (modifiers, key picker, Save, Cancel, Clear, Record) and the geometry of every state (hit rects inside the panel and its cards, no overlap, no cut-off text).
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    /// <summary>A settings object from a cell string: "." empty, "=" right half of a wide button, anything else a button Id. <paramref name="extra"/> buttons are in no cell.</summary>
    private static AppSettings Grid(int columns, int rows, string cells, params string[] extra)
    {
        var tokens = cells.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => t == "." ? "" : t == "=" ? AppSettings.Span : t).ToList();
        var ids = tokens.Where(t => t.Length > 0 && t != AppSettings.Span).Concat(extra).ToList();
        return new AppSettings { WatchColumns = columns, WatchRows = rows, WatchCells = tokens, Buttons = [.. ids.Select(id => new WatchButton { Id = id, Label = id })] };
    }

    private static string CellsOf(AppSettings s) => string.Join(" ", s.WatchCells.Select(c => c.Length == 0 ? "." : c == AppSettings.Span ? "=" : c));
    private static string PaletteOf(AppSettings s) => string.Join(" ", WatchGridEdit.Palette(s).Select(b => b.Id));

    /// <summary>True when Validate would change nothing: the layout is already valid.</summary>
    private static bool IsValidLayout(AppSettings s)
    {
        var copy = s.Clone();
        copy.Validate();
        return copy.WatchColumns == s.WatchColumns && copy.WatchRows == s.WatchRows && copy.WatchCells.SequenceEqual(s.WatchCells) && copy.Buttons.Count == s.Buttons.Count;
    }

    private static void TestWatchGridEdit()
    {
        var s = Grid(3, 1, "a b c");
        Check(WatchGridEdit.Swap(s, 0, 2), "Swap two buttons");
        CheckEqual(CellsOf(s), "c b a", "Swap result");

        s = Grid(3, 1, "a b .", "x");
        Check(WatchGridEdit.Move(s, "x", 1), "Palette to an occupied cell");
        CheckEqual(CellsOf(s), "a x .", "The occupant leaves the grid");
        CheckEqual(PaletteOf(s), "b", "The occupant is in the palette");
        s = Grid(3, 1, "a . .", "x");
        Check(WatchGridEdit.Move(s, "x", 2) && CellsOf(s) == "a . x", "Palette to an empty cell");
        Check(WatchGridEdit.Move(s, "a", 1) && CellsOf(s) == ". a x", "Move on the grid to an empty cell");
        Check(!WatchGridEdit.Move(s, "a", 1), "Dropping on its own cell changes nothing");
        Check(!WatchGridEdit.Move(s, "a", 9) && !WatchGridEdit.Move(s, "zzz", 0), "A cell that does not exist and an unknown button are refused");

        s = Grid(3, 2, "a b c d e f");
        Check(!WatchGridEdit.MakeWide(s, "c", 2) && CellsOf(s) == "a b c d e f", "Make wide at the end of a row is refused and changes nothing");
        Check(WatchGridEdit.MakeWide(s, "a", 0), "Make wide");
        CheckEqual(CellsOf(s), "a = c d e f", "Wide result");
        CheckEqual(PaletteOf(s), "b", "The button under the second cell goes to the palette");
        CheckEqual(WatchGridEdit.SpanAt(s, 0), 2, "Span of a wide button");
        Check(WatchGridEdit.Move(s, "a", 4), "A wide button dragged out");
        CheckEqual(CellsOf(s), "e . c d a f", "It becomes single and the displaced one takes its cell");
        s = Grid(3, 2, "a = c d e f");
        Check(WatchGridEdit.RemoveToPalette(s, "a") && CellsOf(s) == ". . c d e f", "Removing a wide button clears its span cell too");
        Check(!WatchGridEdit.RemoveToPalette(s, "a"), "Removing a button that is not on the grid changes nothing");
        s = Grid(3, 2, "a b c d e f");
        Check(WatchGridEdit.Swap(s, 1, 4) && CellsOf(s) == "a e c d b f", "Swap in another row");
        s = Grid(3, 1, "a = c");
        Check(WatchGridEdit.Swap(s, 1, 2), "A swap may start on the right half of a wide button");
        Check(IsValidLayout(s), "Still valid after that");

        // Resize keeps every button's row and column.
        s = Grid(3, 3, "a b c d e f g h i");
        Check(WatchGridEdit.Resize(s, 4, 2), "Resize");
        CheckEqual(CellsOf(s), "a b c . d e f .", "Columns grow and rows shrink: row and column kept");
        CheckEqual(PaletteOf(s), "g h i", "Buttons in removed cells go back to the palette");
        Check(WatchGridEdit.Resize(s, 2, 2) && CellsOf(s) == "a b d e", "Shrinking columns");
        Check(!WatchGridEdit.Resize(s, 2, 2), "Same size changes nothing");
        CheckEqual((s.WatchColumns, s.WatchRows), (2, 2), "Columns and rows are stored");
        s = Grid(3, 1, "a = c");
        WatchGridEdit.Resize(s, 1, 1);
        CheckEqual(CellsOf(s), "a", "A wide button that lost its right cell becomes single");
        s = Grid(3, 1, ". a =");
        WatchGridEdit.Resize(s, 2, 1);
        CheckEqual(CellsOf(s), ". a", "A wide button cut by the new width becomes single");
        s = Grid(3, 1, "a b c");
        WatchGridEdit.Resize(s, 99, 99);
        CheckEqual((s.WatchColumns, s.WatchRows, s.WatchCells.Count), (10, 10, 100), "Resize is limited to 10 x 10");

        s = Grid(2, 2, "a = c .", "x");
        Check(WatchGridEdit.Clear(s) && CellsOf(s) == ". . . ." && PaletteOf(s) == "a c x", "Clear all sends every button to the palette");
        Check(!WatchGridEdit.Clear(s), "Clearing an empty grid changes nothing");
        s = Grid(2, 1, "a .", "x");
        CheckEqual(WatchGridEdit.PlaceFirstFree(s, "x"), 1, "Place on the first free cell");
        CheckEqual(WatchGridEdit.PlaceFirstFree(s, "x"), -1, "A button on the grid is not placed twice");
        s = Grid(1, 1, "a", "x");
        CheckEqual(WatchGridEdit.PlaceFirstFree(s, "x"), -1, "A full grid places nothing");

        // Whatever is done, the layout stays valid and no button is on the grid twice.
        var random = new Random(7);
        s = Grid(4, 3, "a b c d e f g h . . . .", "i", "j", "k");
        string[] ids = [.. s.Buttons.Select(b => b.Id)];
        for (int step = 0; step < 600; step++)
        {
            int cells = s.WatchColumns * s.WatchRows;
            switch (random.Next(7))
            {
                case 0: WatchGridEdit.Move(s, ids[random.Next(ids.Length)], random.Next(cells + 2) - 1); break;
                case 1: WatchGridEdit.MakeWide(s, ids[random.Next(ids.Length)], random.Next(cells + 2) - 1); break;
                case 2: WatchGridEdit.Swap(s, random.Next(cells), random.Next(cells)); break;
                case 3: WatchGridEdit.Resize(s, random.Next(0, 12), random.Next(0, 12)); break;
                case 4: WatchGridEdit.RemoveToPalette(s, ids[random.Next(ids.Length)]); break;
                case 5: WatchGridEdit.PlaceFirstFree(s, ids[random.Next(ids.Length)]); break;
                default: if (random.Next(12) == 0) WatchGridEdit.Clear(s); break;
            }
            if (!IsValidLayout(s)) { Check(false, $"Random edit {step} left an invalid layout: {CellsOf(s)} ({s.WatchColumns}x{s.WatchRows})"); break; }
            if (WatchGridEdit.Palette(s).Count + s.WatchCells.Count(c => c.Length > 0 && c != AppSettings.Span) != ids.Length) { Check(false, $"Random edit {step} lost a button: {CellsOf(s)}"); break; }
        }
    }

    private static void TestWatchGridButtons()
    {
        var s = AppSettings.Defaults();
        var first = s.Buttons[0].Id;
        var added = WatchGridEdit.NewButton(s, out int cell);
        Check(added is not null && added.Label == "Button 1" && added.Kind == ButtonKind.KeyCombo && added.Combo == "", "A new button is \"Button 1\", a shortcut button without a shortcut");
        CheckEqual(cell, -1, "The default 3 x 3 grid is full: the new button waits in the palette");
        CheckEqual(s.Buttons.Count, 10, "Ten buttons");
        Check(WatchGridEdit.RemoveToPalette(s, first), "Make room");
        var second = WatchGridEdit.NewButton(s, out cell);
        CheckEqual((second?.Label, cell), ("Button 2", 0), "The next label is the first free number and the button takes the first free cell");
        s.Buttons[1].Label = "Button 3";
        CheckEqual(WatchGridEdit.NewLabel(s), "Button 4", "A used number is skipped");
        Check(s.Buttons.Select(b => b.Id).Distinct().Count() == s.Buttons.Count && IsValidLayout(s), "Ids are unique and the layout is valid");

        s = AppSettings.Defaults();
        WatchGridEdit.MakeWide(s, s.Buttons[0].Id, 0);
        string wide = s.Buttons[0].Id;
        Check(s.WatchCells.Contains(AppSettings.Span), "A wide button has a span cell");
        Check(WatchGridEdit.DeleteButton(s, wide), "Delete");
        Check(!s.WatchCells.Contains(AppSettings.Span) && !s.WatchCells.Contains(wide) && s.Buttons.All(b => b.Id != wide), "Deleting clears the cells of a wide button, its span cell too");
        Check(IsValidLayout(s), "The layout is valid after a delete");
        Check(!WatchGridEdit.DeleteButton(s, "nope"), "An unknown Id is refused");

        s = new AppSettings();
        for (int i = 0; i < AppSettings.MaxButtons; i++) Check(WatchGridEdit.NewButton(s, out _) is not null, $"Button {i + 1} can be added");
        Check(WatchGridEdit.NewButton(s, out _) is null && s.Buttons.Count == 100, "The 101st button is refused");
        CheckEqual(s.Buttons.Select(b => b.Id).Distinct().Count(), 100, "100 unique Ids");
        Check(IsValidLayout(s), "100 buttons: valid layout");
    }

    private static bool ClickVr(ConfigPanel panel, string name)
    {
        if (Find(panel, name) is not { } target) return false;
        var point = new PointF(target.Bounds.X + target.Bounds.Width / 2f, target.Bounds.Y + target.Bounds.Height / 2f);
        panel.PointerDown(point, inVr: true);
        panel.PointerUp(point);
        return true;
    }

    private static PointF CenterOf(Rectangle rect) => new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);

    /// <summary>Scrolls the page list by wheel notches (negative = down) and lets the glide finish.</summary>
    private static void ScrollBy(ConfigPanel panel, int notches)
    {
        panel.Render(); // the page sets how far it scrolls while it draws
        AppClock.TestNow = (AppClock.TestNow ?? 1000) + 1000;
        for (int i = 0; i < Math.Abs(notches); i++) panel.Wheel(Math.Sign(notches));
        AppClock.TestNow += 1000;
        panel.Tick(.1);
        panel.Render();
    }

    /// <summary>The messages of a drop that pushes buttons off the watch: a long name is not quoted, two buttons are counted, a swap says nothing.</summary>
    private static void TestLayoutDropMessages()
    {
        using var panel = Panel(t => Previews.FillButtons(t, 9, 3, 3));
        panel.ShowPage(PanelPage.Layout);
        var s = panel.SettingsForTest;
        void Drag(string from, PointF to) => Previews.DragThrough(panel, CenterOf(Find(panel, from)!.Bounds), CenterOf(Find(panel, from)!.Bounds) + new SizeF(20, 20), to);
        PointF Cell(int cell) => CenterOf(ConfigPanel.LayoutCell(panel.CurrentLayout(), cell));
        Drag("cell:0", Cell(1));
        CheckEqual(panel.MessageForTest, null, "A swap says nothing");
        string last = s.WatchCells[8];
        Drag("cell:8", new PointF(900, 400));
        s.Buttons.First(x => x.Id == s.WatchCells[3]).Label = "Long button name";
        Drag("palette:" + last, Cell(3));
        CheckEqual(panel.MessageForTest, "1 button was taken off the watch.", "A long name is not quoted");
        string waiting = WatchGridEdit.Palette(s)[0].Id;
        var (left, right) = (ConfigPanel.LayoutCell(panel.CurrentLayout(), 4), ConfigPanel.LayoutCell(panel.CurrentLayout(), 5));
        Drag("palette:" + waiting, new PointF((left.Right + right.Left) / 2f, left.Y + left.Height / 2f));
        CheckEqual(panel.MessageForTest, "2 buttons were taken off the watch.", "A wide drop on two buttons counts both");
    }

    private static void TestPanelLayoutPage()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Layout);
        var s = panel.SettingsForTest;
        string[] start = [.. s.WatchCells];
        int changes = 0;
        panel.SettingsChanged += () => changes++;
        Check(Find(panel, "cell:0") is not null && Find(panel, "cell:8") is not null && Find(panel, "cell:9") is null, "Nine cells answer in the default grid");

        // A drag between two cells swaps them.
        Previews.DragThrough(panel, CenterOf(Find(panel, "cell:0")!.Bounds), CenterOf(Find(panel, "cell:0")!.Bounds) + new SizeF(20, 20), CenterOf(Find(panel, "cell:4")!.Bounds));
        CheckEqual((s.WatchCells[0], s.WatchCells[4]), (start[4], start[0]), "Dragging cell 0 onto cell 4 swaps them");
        Check(changes >= 1 && panel.SettingsStoreDirtyForTest, "The swap is a settings change");

        // Press, small wiggle, release on the same cell: nothing happens.
        int before = changes;
        Previews.DragThrough(panel, CenterOf(Find(panel, "cell:2")!.Bounds), CenterOf(Find(panel, "cell:2")!.Bounds) + new SizeF(2, 2));
        CheckEqual(changes, before, "A tap on a grid cell changes nothing");
        CheckEqual(panel.MessageForTest, "Drag it to move it.", "A tap on a placed button says how to move it");

        // A release that is neither on a cell nor on the list card cancels the drag.
        string[] kept = [.. s.WatchCells];
        foreach (var miss in new[] { CenterOf(ConfigPanel.LayoutSizeTiles[0]), CenterOf(ConfigPanel.TabBounds(1)), new PointF(ConfigPanel.LayoutListCard.X - 6, 400) })
            Previews.DragThrough(panel, CenterOf(Find(panel, "cell:1")!.Bounds), CenterOf(Find(panel, "cell:1")!.Bounds) + new SizeF(20, 20), miss);
        Check(s.WatchCells.SequenceEqual(kept) && changes == before && panel.Page == PanelPage.Layout, "Releasing outside the cells and the list leaves the button where it was");

        // Drag to the list: off the grid.
        string removed = s.WatchCells[1];
        Previews.DragThrough(panel, CenterOf(Find(panel, "cell:1")!.Bounds), new PointF(900, 400), new PointF(900, 420));
        CheckEqual(s.WatchCells[1], "", "Dragging a cell onto the list takes the button off the grid");
        Check(Find(panel, "palette:" + removed) is not null, "It shows in the palette");

        // Palette onto an occupied cell: the occupant goes to the palette.
        string occupant = s.WatchCells[4];
        Previews.DragThrough(panel, CenterOf(Find(panel, "palette:" + removed)!.Bounds), CenterOf(Find(panel, "cell:4")!.Bounds) + new SizeF(5, 5), CenterOf(Find(panel, "cell:4")!.Bounds));
        CheckEqual(s.WatchCells[4], removed, "A palette button lands on the cell");
        Check(Find(panel, "palette:" + occupant) is not null && !s.WatchCells.Contains(occupant), "The occupant went to the palette");

        CheckEqual(panel.MessageForTest, $"\"{s.Buttons.First(x => x.Id == occupant).Label}\" was taken off the watch.", "A drop that pushes a button off names it");

        // A tap on a palette button puts it on the first free cell.
        string tapped = occupant;
        Check(s.WatchCells[1] == "", "Cell 1 is free");
        Previews.DragThrough(panel, CenterOf(Find(panel, "palette:" + tapped)!.Bounds));
        CheckEqual(s.WatchCells[1], tapped, "A tap on a palette button places it on the first free cell");

        // The line between two cells: wide.
        string wideId = s.WatchCells[2];
        var wl = panel.CurrentLayout();
        var c0 = ConfigPanel.LayoutCell(wl, 0);
        var c1 = ConfigPanel.LayoutCell(wl, 1);
        var edge = new PointF((c0.Right + c1.Left) / 2f, c0.Y + c0.Height / 2f);
        CheckEqual(ConfigPanel.LayoutDropAt(edge, wl), (0, true), "The line between cell 0 and 1 is a wide drop on cell 0");
        CheckEqual(ConfigPanel.LayoutDropAt(CenterOf(c1), wl), (1, false), "The middle of a cell is a single drop");
        CheckEqual(ConfigPanel.LayoutDropAt(new PointF(900, 400), wl).Cell, -1, "The list is no cell");
        var c2 = ConfigPanel.LayoutCell(wl, 2);
        Check(ConfigPanel.LayoutDropAt(new PointF(c2.Right + 3, c2.Y + c2.Height / 2f), wl).Wide == false, "The right edge of the last cell of a row is no wide drop");
        Previews.DragThrough(panel, CenterOf(Find(panel, "cell:2")!.Bounds), CenterOf(Find(panel, "cell:2")!.Bounds) + new SizeF(-20, 0), edge);
        CheckEqual((s.WatchCells[0], s.WatchCells[1]), (wideId, AppSettings.Span), "Dropping on the line makes a wide button");
        Check(IsValidLayout(s), "The layout is valid after all those drags");
        Check(Find(panel, "cell:1") is null, "The right half of a wide button has no target of its own");

        // A wide button dragged out becomes single.
        Previews.DragThrough(panel, CenterOf(Find(panel, "cell:0")!.Bounds), CenterOf(Find(panel, "cell:0")!.Bounds) + new SizeF(30, 0), CenterOf(ConfigPanel.LayoutCell(wl, 8)));
        Check(s.WatchCells[8] == wideId && !s.WatchCells.Contains(AppSettings.Span), "A wide button dragged to another cell is single again");

        TestLayoutDropMessages();

        // The dragged button is drawn above its target; elsewhere it is centred on the pointer.
        var over = ConfigPanel.LayoutCell(wl, 4);
        var ghost = ConfigPanel.LayoutGhost(CenterOf(over), wl);
        CheckEqual((ghost.Bottom, ghost.X + ghost.Width / 2), (over.Top - 4, (int)CenterOf(over).X), "Over a cell the dragged button sits just above it");
        var away = ConfigPanel.LayoutGhost(new PointF(900, 400), wl);
        CheckEqual((away.X + away.Width / 2, away.Y + away.Height / 2), (900, 400), "Away from the cells it is centred on the pointer");

        // The hover ring is off while a button is dragged.
        panel.PointerDown(CenterOf(Find(panel, "cell:3")!.Bounds));
        panel.PointerMove(CenterOf(Find(panel, "cell:3")!.Bounds) + new SizeF(40, 40));
        Check(!panel.OverControl, "No hover ring while a button is dragged");
        panel.PointerUp(CenterOf(ConfigPanel.LayoutCell(wl, 3)));

        // The picture is the real watch: it fits its area at every grid size, with and without the plates; the cells sit in the grid below the clock plate.
        var geometry = new AppSettings();
        foreach (int size in new[] { 1, AppSettings.MaxGrid })
            foreach (bool plates in new[] { true, false })
            {
                geometry.WatchColumns = geometry.WatchRows = size;
                geometry.ShowTime = geometry.ShowDate = geometry.ShowBattery = plates;
                var info = new WatchInfoState(new DateTime(2026, 1, 2, 3, 4, 5), [new BatteryChip(BatteryDeviceKind.Headset, "HMD", 87, false), new BatteryChip(BatteryDeviceKind.LeftController, "L", 54, false), new BatteryChip(BatteryDeviceKind.RightController, "R", 18, false), new BatteryChip(BatteryDeviceKind.Tracker, "T1", 72, false)]);
                var fit = WatchLayout.Create(geometry, info);
                var picture = ConfigPanel.LayoutPicture(fit);
                string at = $"{size}x{size}, plates {(plates ? "on" : "off")}";
                Check(ConfigPanel.LayoutPictureArea.Contains(picture) && ConfigPanel.LayoutScale(fit) <= .65f + 1e-4f, $"The watch picture fits its area ({at})");
                var last = ConfigPanel.LayoutCell(fit, size * size - 1);
                var first = ConfigPanel.LayoutCell(fit, 0);
                Check(picture.Contains(first) && picture.Contains(last), $"The cells are inside the picture ({at})");
                Check(first.Top >= picture.Top + (int)(fit.GridBounds.Y * ConfigPanel.LayoutScale(fit)), $"The cells sit below the clock plate ({at})");
                Check(plates == fit.GridBounds.Y > 0 && plates == (fit.BatteryBounds.Height > 0), $"The plates are in the layout only when shown ({at})");
            }
        {
            using var withTime = Panel();
            withTime.ShowPage(PanelPage.Layout);
            var before2 = ConfigPanel.LayoutCell(withTime.CurrentLayout(), 0);
            withTime.SettingsForTest.ShowTime = false;
            withTime.SettingsForTest.ShowDate = false;
            withTime.Invalidate();
            Check(ConfigPanel.LayoutCell(withTime.CurrentLayout(), 0) != before2, "Turning Show time and Date off moves the grid in the picture");
            Check(Find(withTime, "cell:0") is { } follow && follow.Bounds == ConfigPanel.LayoutCell(withTime.CurrentLayout(), 0), "The cell:0 target follows the grid");
        }
        {
            using var live = Panel();
            live.ShowPage(PanelPage.Layout);
            for (int i = 0; i < 8; i++) { live.Render(); live.Tick(.25); }
            live.Render();
            live.LiveInfo = () => new WatchInfoState(new DateTime(2026, 1, 2, 3, 4, 5), [new BatteryChip(BatteryDeviceKind.Headset, "HMD", 40, false)]);
            Check(live.Tick(.01), "New live data on the Layout page asks for a redraw");
            live.Render();
            Check(!live.Tick(.01), "The same live data does not");
        }

        // Steppers resize; Clear all needs two clicks.
        Check(Click(panel, "stepper:Columns:+") && s.WatchColumns == 4 && s.WatchCells.Count == 12, "Columns + gives 4 x 3");
        int onBefore = s.Buttons.Count(b => WatchGridEdit.IsOnGrid(s, b.Id));
        Check(Click(panel, "stepper:Rows:-") && s.WatchRows == 2 && s.WatchCells.Count == 8 && IsValidLayout(s), "Rows - gives 4 x 2");
        int fell = onBefore - s.Buttons.Count(b => WatchGridEdit.IsOnGrid(s, b.Id));
        Check(fell > 0, "A smaller grid takes buttons off the watch");
        CheckEqual(panel.MessageForTest, fell == 1 ? "1 button was taken off the watch. It is in Not on the watch." : $"{fell} buttons were taken off the watch. They are in Not on the watch.", "Rows - says how many buttons were taken off");
        Check(changes > 0 && panel.SettingsStoreDirtyForTest, "The smaller grid went through the normal save path");
        Check(Click(panel, "button:Take all off") && s.WatchCells.Any(c => c.Length > 0), "The first click on Take all off only arms it");
        CheckEqual(panel.MessageForTest, "Click Take all off again. The buttons stay in the list.", "The armed Take all off says the buttons stay in the list");
        Check(Click(panel, "button:Click again") && s.WatchCells.All(c => c.Length == 0), "The second click clears the grid");
        CheckEqual(panel.MessageForTest, "Every button is off the watch. Tap or drag them back in from the list.", "The done text says how to bring them back");
        Check(WatchGridEdit.Palette(s).Count == s.Buttons.Count && Find(panel, "button:Take all off") is null, "Everything is in the palette; Clear all is unavailable");
        Click(panel, "stepper:Rows:-");
        Check(panel.MessageForTest is not { } afterEmpty || !afterEmpty.Contains("taken off the watch"), "Shrinking an empty grid says nothing about buttons taken off");
        for (int i = 0; i < 10; i++) Click(panel, "stepper:Columns:+");
        CheckEqual(s.WatchColumns, 10, "The grid has at most 10 columns");
        Check(Find(panel, "stepper:Columns:+") is null, "Columns + is silent at 10");

        // A long palette scrolls (scrollbar and wheel); every button stays reachable.
        using var many = Panel(t => Previews.FillButtons(t, 40, 1, 1));
        many.ShowPage(PanelPage.Layout);
        Check(Find(many, "scrollbar") is not null, "A long palette has a scrollbar");
        int top = Find(many, "palette:" + many.SettingsForTest.Buttons[1].Id)!.Bounds.Y;
        ScrollBy(many, -1);
        Check(Find(many, "palette:" + many.SettingsForTest.Buttons[1].Id) is not { } moved || moved.Bounds.Y < top, "The wheel scrolls the palette");
        ScrollBy(many, 1);
        var seen = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            foreach (var target in many.HitTargets.Where(t => t.Name.StartsWith("palette:"))) seen.Add(target.Name);
            ScrollBy(many, -1);
        }
        var missing = many.SettingsForTest.Buttons.Skip(1).Select((b, i) => (b, i)).Where(x => !seen.Contains("palette:" + x.b.Id)).Select(x => x.i + 1);
        CheckEqual(seen.Count, 39, "All 39 palette buttons can be scrolled to (missing " + string.Join(",", missing) + ")");
    }

    private static void TestPanelButtonsPage()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Buttons);
        var s = panel.SettingsForTest;
        string Id(string label) => s.Buttons.First(b => b.Label == label).Id;
        WatchButton Get(string id) => s.Buttons.First(b => b.Id == id);
        Check(s.Buttons.All(b => Find(panel, "item:" + b.Id) is not null) || Find(panel, "scrollbar") is not null, "Every button is in the list (or the list scrolls)");

        // Select, kind switch keeps the other fields.
        Click(panel, "item:" + Id("Mic"));
        Check(Find(panel, "link:On shortcut") is not null && Find(panel, "link:Off shortcut") is not null && Find(panel, "switch:Lit now") is not null, "A toggle shows On shortcut, Off shortcut and Lit now");
        string mic = Id("Mic");
        Click(panel, "segment:Kind:Program");
        CheckEqual(Get(mic).Kind, ButtonKind.Program, "Kind Program");
        CheckEqual(Get(mic).Combo, "Ctrl+Shift+M", "Switching to Program keeps the shortcut");
        Check(Find(panel, "field:Program or link") is not null && Find(panel, "field:Arguments") is not null && Find(panel, "button:Browse") is not null, "Program shows its fields and Browse");
        Click(panel, "field:Program or link");
        foreach (char c in @"C:\no\such.exe") panel.KeyPress(c);
        CheckEqual(Get(mic).ProgramPath, @"C:\no\such.exe", "Typing stores the path live");
        Check(panel.MessageForTest is { Length: > 0 } && panel.WantsKeys, "A path that does not exist shows an error while typing");
        panel.KeyDown(Keys.Back);
        CheckEqual(Get(mic).ProgramPath, @"C:\no\such.ex", "Backspace");
        panel.KeyDown(Keys.Return);
        Check(!panel.WantsKeys, "Enter ends typing");
        Click(panel, "field:Arguments");
        foreach (char c in "-x 1") panel.KeyPress(c);
        CheckEqual(Get(mic).ProgramArgs, "-x 1", "Arguments are typed");
        Click(panel, "segment:Kind:Toggle");
        CheckEqual((Get(mic).Combo, Get(mic).ProgramPath, Get(mic).ProgramArgs), ("Ctrl+Shift+M", @"C:\no\such.ex", "-x 1"), "Switching back keeps every field");
        Check(!panel.WantsKeys, "A press elsewhere ended typing");

        // Lit now switch.
        Click(panel, "switch:Lit now");
        Check(Get(mic).ToggleOn, "The Lit now switch flips ToggleOn");

        // Name: typing, empty refused, limit 40.
        Click(panel, "item:" + Id("Screenshot"));
        string shot = Id("Screenshot");
        Click(panel, "field:Name");
        for (int i = 0; i < 12; i++) panel.KeyDown(Keys.Back);
        CheckEqual(Get(shot).Label, "S", "An empty name is not stored: the last good name stays");
        panel.KeyDown(Keys.Return);
        Check(panel.MessageForTest is { Length: > 0 }, "An empty name shows a message");
        CheckEqual(Get(shot).Label, "S", "...and keeps the old name");
        Click(panel, "field:Name");
        for (int i = 0; i < 50; i++) panel.KeyPress('x');
        CheckEqual(Get(shot).Label.Length, WatchButton.MaxLabel, "A name has at most 40 characters");
        panel.KeyDown(Keys.Escape);
        Check(!panel.WantsKeys, "Escape ends typing");

        // VR typing asks for the SteamVR keyboard.
        TextRequest? request = null;
        panel.TextInputRequested += r => request = r;
        ClickVr(panel, "field:Name");
        Check(request is { MaxLength: 40, Field: "Button name" }, "A VR press on Name asks for the keyboard");
        panel.KeyPress('q');
        Check(Get(shot).Label.Length == WatchButton.MaxLabel && !Get(shot).Label.EndsWith('q'), "Desktop keys do not type while the VR keyboard is open");
        panel.SubmitText("Via VR");
        CheckEqual(Get(shot).Label, "Via VR", "The keyboard text becomes the name");
        ClickVr(panel, "field:Name");
        panel.SubmitText(null);
        CheckEqual(Get(shot).Label, "Via VR", "Closing the keyboard without text changes nothing");

        // Test, Browse.
        string? tested = null, browsed = null;
        panel.TestRequested += id => tested = id;
        panel.BrowseRequested += id => browsed = id;
        Click(panel, "button:Test");
        CheckEqual(tested, shot, "Test raises TestRequested with the button Id");
        Click(panel, "segment:Kind:Program");
        ClickVr(panel, "button:Browse");
        Check(browsed is null && panel.MessageForTest == "Browse works in the desktop window", "Browse in VR only shows a message");
        Click(panel, "button:Browse");
        CheckEqual(browsed, shot, "Browse on the desktop raises BrowseRequested");
        panel.SetProgramPath(shot, "C:\\x\ny.exe");
        CheckEqual(Get(shot).ProgramPath, "", "A path with a control character is refused");
        panel.SetProgramPath(shot, @"C:\Windows\notepad.exe");
        CheckEqual(Get(shot).ProgramPath, @"C:\Windows\notepad.exe", "The dialog's path is stored");
        panel.SetProgramPath(shot, new string('a', 1025));
        CheckEqual(Get(shot).ProgramPath, @"C:\Windows\notepad.exe", "A path over 1024 characters is refused");

        // New button: first free number, selected, placed on the first free cell or told it is in the list.
        int count = s.Buttons.Count;
        Click(panel, "button:New button");
        CheckEqual(s.Buttons.Count, count + 1, "New button adds one");
        Check(s.Buttons[^1].Label == "Button 1" && s.Buttons[^1].Kind == ButtonKind.KeyCombo && s.Buttons[^1].Combo == "", "It is \"Button 1\", a shortcut without combo");
        Check(!s.WatchCells.Contains(s.Buttons[^1].Id) && panel.MessageForTest!.Contains("full"), "The 3 x 3 grid is full: it stays in the palette and the message says so");
        Check(panel.MessageForTest == "Added \"Button 1\". Now pick its shortcut. The watch is full.", "The full-watch message names the button and the next step");
        Check(Find(panel, "link:Shortcut") is not null, "The new button is selected");
        Check(!IsOnWatchFor(s, s.Buttons[^1].Id), "...and is not on the watch");
        WatchGridEdit.RemoveToPalette(s, s.Buttons[3].Id);
        Click(panel, "button:New button");
        Check(s.Buttons[^1].Label == "Button 2" && s.WatchCells[3] == s.Buttons[^1].Id, "With a free cell the new button is placed there");
        CheckEqual(panel.MessageForTest, "Added \"Button 2\" to the watch. Now pick its shortcut.", "The placed-button message says what to do next");

        // Delete: two clicks, cells cleared.
        string doomed = s.Buttons[^1].Id;
        Click(panel, "button:Delete");
        Check(s.Buttons.Any(b => b.Id == doomed), "The first Delete click only arms it");
        CheckEqual(panel.MessageForTest, "Click again to delete \"Button 2\" for good.", "The delete question names the button");
        Click(panel, "button:Click again to delete");
        Check(s.Buttons.All(b => b.Id != doomed) && !s.WatchCells.Contains(doomed) && IsValidLayout(s), "The second click deletes the button and clears its cell");

        // 100 buttons: New button is unavailable.
        using var full = Panel(t => Previews.FillButtons(t, 100, 10, 10));
        full.ShowPage(PanelPage.Buttons);
        Check(Find(full, "button:New button") is null, "New button is unavailable at 100 buttons");
        Check(!full.HitTargets.Any(t => t.Name.StartsWith("item:") && !t.Bounds.IsEmpty && t.Bounds.Width <= 0), "List items have a size");

        // The list scrolls to every button.
        var names = new HashSet<string>();
        for (int i = 0; i < 70; i++)
        {
            foreach (var t in full.HitTargets.Where(t => t.Name.StartsWith("item:"))) names.Add(t.Name);
            ScrollBy(full, -1);
        }
        CheckEqual(names.Count, 100, "All 100 buttons can be reached in the list");

        // No buttons at all.
        using var none = Panel(t => { t.Buttons = []; t.WatchCells = []; });
        none.ShowPage(PanelPage.Buttons);
        Check(Find(none, "button:New button") is not null && Find(none, "field:Name") is null, "With no buttons only New button answers");
        Click(none, "button:New button");
        Check(none.SettingsForTest.Buttons.Count == 1 && none.SettingsForTest.WatchCells[0] == none.SettingsForTest.Buttons[0].Id, "The first button goes on cell 0");
    }

    private static bool IsOnWatchFor(AppSettings s, string id) => s.WatchCells.Contains(id);

    private static void TestPanelShortcutPage()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Buttons);
        var s = panel.SettingsForTest;
        string Id(string label) => s.Buttons.First(b => b.Label == label).Id;
        WatchButton Get(string label) => s.Buttons.First(b => b.Label == label);

        // Buttons -> Shortcut -> Ctrl + M -> Save.
        Click(panel, "item:" + Id("Screenshot"));
        Check(Click(panel, "link:Shortcut"), "The shortcut row opens the sub-page");
        CheckEqual(panel.Page, PanelPage.Shortcut, "Shortcut page");
        Click(panel, "switch:Ctrl");
        Click(panel, "key:M");
        CheckEqual(Get("Screenshot").Combo, "F12", "Nothing is stored before Save");
        Click(panel, "button:Save");
        CheckEqual(panel.Page, PanelPage.Buttons, "Save returns to the Buttons page");
        CheckEqual(Get("Screenshot").Combo, "Ctrl+M", "Save stores Ctrl+M");

        // Cancel stores nothing.
        Click(panel, "link:Shortcut");
        Click(panel, "switch:Alt");
        Click(panel, "key:X");
        Click(panel, "button:Cancel");
        CheckEqual((panel.Page, Get("Screenshot").Combo), (PanelPage.Buttons, "Ctrl+M"), "Cancel stores nothing");

        // The editor starts from the stored shortcut; Clear and Save stores nothing.
        Click(panel, "link:Shortcut");
        Check(Find(panel, "switch:Ctrl") is not null, "Modifier switches answer");
        Click(panel, "button:Clear");
        Click(panel, "button:Save");
        CheckEqual(Get("Screenshot").Combo, "", "Clear and Save: no shortcut");

        // Toggle: the off shortcut.
        Click(panel, "item:" + Id("Mic"));
        Click(panel, "link:Off shortcut");
        ScrollBy(panel, -5);
        Click(panel, "key:F5");
        Click(panel, "switch:Win");
        Click(panel, "button:Save");
        CheckEqual((Get("Mic").OffCombo, Get("Mic").Combo), ("Win+F5", "Ctrl+Shift+M"), "The off shortcut is stored, the on shortcut stays");
        CheckEqual(KeyCombo.TryParse(Get("Mic").OffCombo, out _), true, "What is stored parses");

        // Record (desktop): the next key press with its modifiers; Escape cancels; modifiers alone are swallowed.
        Click(panel, "link:On shortcut");
        Check(!panel.WantsKeys, "Not recording yet");
        Click(panel, "button:Record");
        Check(panel.WantsKeys, "Record starts recording");
        Check(panel.KeyDown(Keys.ControlKey | Keys.Control) && panel.WantsKeys, "A modifier alone is swallowed and recording goes on");
        Check(panel.KeyPress('x'), "Typed characters are swallowed while recording");
        Check(panel.KeyDown(Keys.Escape) && !panel.WantsKeys && panel.Page == PanelPage.Shortcut, "Escape stops recording and stays on the page");
        Click(panel, "button:Record");
        Check(panel.KeyDown(Keys.K | Keys.Control | Keys.Shift) && !panel.WantsKeys, "A key press is recorded");
        Click(panel, "button:Save");
        CheckEqual(Get("Mic").Combo, "Ctrl+Shift+K", "The recorded shortcut is stored");

        // Record in VR: only a message.
        Click(panel, "link:On shortcut");
        ClickVr(panel, "button:Record");
        Check(!panel.WantsKeys && panel.MessageForTest == "Record works with the real keyboard in the desktop window", "Record in VR shows the message");
        Check(panel.KeyDown(Keys.Escape) && panel.Page == PanelPage.Buttons, "Escape leaves the page like Cancel");

        // Modifiers without a key store nothing.
        Click(panel, "link:On shortcut");
        Click(panel, "button:Clear");
        Click(panel, "switch:Ctrl");
        Click(panel, "button:Save");
        CheckEqual(Get("Mic").Combo, "", "Modifiers without a key store no shortcut");
        CheckEqual(panel.MessageForTest, ConfigPanel.NoKeyPicked, "Saving modifiers without a key says that no key was picked");

        // An empty shortcut says so; an empty Off shortcut is fine ("Same as on").
        Click(panel, "link:On shortcut");
        Click(panel, "button:Clear");
        Click(panel, "button:Save");
        CheckEqual(panel.MessageForTest, ConfigPanel.NoKeyPicked, "Saving an empty On shortcut says that no key was picked");
        Click(panel, "link:Off shortcut");
        Click(panel, "button:Clear");
        Click(panel, "button:Save");
        CheckEqual((Get("Mic").OffCombo, panel.MessageForTest), ("", null), "Saving an empty Off shortcut shows no message");
        Click(panel, "link:On shortcut");
        Click(panel, "key:K");
        Click(panel, "button:Save");
        CheckEqual((Get("Mic").Combo, panel.MessageForTest), ("K", null), "Saving a key shows no message");
        Click(panel, "link:On shortcut");
        Click(panel, "button:Clear");
        Click(panel, "button:Save");

        // Every key in the table can be reached with the pointer alone.
        Click(panel, "link:On shortcut");
        var reached = new HashSet<string>();
        for (int i = 0; i < 40; i++)
        {
            foreach (var t in panel.HitTargets.Where(t => t.Name.StartsWith("key:"))) reached.Add(t.Name[4..]);
            ScrollBy(panel, -1);
        }
        Check(reached.SetEquals(KeyCombo.KeyNames), $"All {KeyCombo.KeyNames.Count} keys can be scrolled to ({reached.Count} reached)");
        Check(Find(panel, "scrollbar") is not null, "The key picker has a scrollbar");
        // Picking a key far down the list works.
        Click(panel, "key:VolumeMute");
        Click(panel, "button:Save");
        CheckEqual(Get("Mic").Combo, "VolumeMute", "A far key is picked");
    }

    private static void TestPanelHotkeyTab()
    {
        // Nice key names wherever a shortcut is shown; the stored text stays.
        CheckEqual(ConfigPanel.ShownCombo("MediaPlayPause"), "Play/Pause", "Shown: a media key");
        CheckEqual(ConfigPanel.ShownCombo("ctrl+pageup"), "Ctrl+Page Up", "Shown: modifiers and the nice key name");
        CheckEqual((ConfigPanel.ShownCombo("Ctrl+Plus"), ConfigPanel.ShownCombo("Ctrl+Minus"), ConfigPanel.ShownCombo("Plus")), ("Ctrl+Plus", "Ctrl+Minus", "+"), "Shown: never \"Ctrl++\"");
        CheckEqual(ConfigPanel.ShownCombo("Nope"), "Nope", "Shown: text that does not parse stays");
        CheckEqual(AppServices.TestDoneText(new WatchButton { Combo = "MediaPlayPause" }), "Sent Play/Pause.", "Test text uses the nice names");

        // A long path keeps its end; a web link is not cut at the front.
        using (var bitmap = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bitmap))
        {
            string cut = ConfigPanel.FrontCut(g, @"C:\" + new string('p', 300) + @"\steam.exe", 300);
            Check(cut.StartsWith("...") && cut.EndsWith(@"\steam.exe") && ConfigPanel.TextWidth(g, cut, 18) <= 300, "A long path is cut at the front: " + cut);
            CheckEqual(ConfigPanel.FrontCut(g, "a.exe", 300), "a.exe", "A short path stays whole");
        }
        Check(ConfigPanel.IsWebLink("https://a.b") && ConfigPanel.IsWebLink("HTTP://a.b") && !ConfigPanel.IsWebLink(@"C:\http.exe"), "Web links are told from files");

        // Ctrl+A marks the whole field; the next character, paste or delete replaces it.
        using var panel = Panel();
        panel.ShowPage(PanelPage.Buttons);
        var s = panel.SettingsForTest;
        var button = s.Buttons.First(b => b.Label == "Screenshot");
        Click(panel, "item:" + button.Id);
        Click(panel, "field:Name");
        Check(panel.KeyDown(Keys.Control | Keys.A), "Ctrl+A is used while typing");
        panel.KeyPress('Z');
        panel.KeyPress('z');
        CheckEqual(button.Label, "Zz", "After Ctrl+A a character replaces the whole name, and the mark ends");
        panel.ClipboardText = () => "Pasted\r\nname";
        panel.KeyDown(Keys.Control | Keys.A);
        panel.KeyDown(Keys.Control | Keys.V);
        CheckEqual(button.Label, "Pastedname", "After Ctrl+A a paste replaces, cleaned as always");
        panel.ClipboardText = () => new string('x', WatchButton.MaxLabel + 1);
        panel.KeyDown(Keys.Control | Keys.A);
        panel.KeyDown(Keys.Control | Keys.V);
        CheckEqual(button.Label, "Pastedname", "A paste over the limit is refused, also over a mark");
        panel.ClipboardText = () => "\r\n";
        panel.KeyDown(Keys.Control | Keys.V);
        CheckEqual(button.Label, "Pastedname", "A paste of only line breaks changes nothing");
        panel.KeyDown(Keys.Delete);
        panel.KeyDown(Keys.Return);
        CheckEqual((button.Label, panel.MessageForTest), ("Pastedname", "A button needs a name. The old name stays."), "An emptied name keeps the old one");
        Click(panel, "field:Name");
        panel.KeyDown(Keys.Control | Keys.Back);
        panel.KeyPress('N');
        CheckEqual(button.Label, "N", "Ctrl+Backspace clears the field");
        panel.KeyDown(Keys.Control | Keys.A);
        panel.KeyDown(Keys.Return);
        Click(panel, "field:Name");
        panel.KeyPress('o');
        CheckEqual(button.Label, "No", "The mark ends when typing ends");
        panel.KeyDown(Keys.Return);
        Click(panel, "segment:Kind:Program");
        Click(panel, "field:Program or link");
        foreach (char c in "abc") panel.KeyPress(c);
        panel.KeyDown(Keys.Control | Keys.A);
        panel.KeyDown(Keys.Back);
        CheckEqual(button.ProgramPath, "", "After Ctrl+A Backspace clears the path");
        foreach (char c in "abc") panel.KeyPress(c);
        panel.KeyDown(Keys.Control | Keys.A);
        Click(panel, "field:Arguments");
        panel.KeyPress('1');
        panel.KeyPress('2');
        CheckEqual((button.ProgramPath, button.ProgramArgs), ("abc", "12"), "The mark ends when the field changes");
        panel.KeyDown(Keys.Return);

        // The delete question stays short for a long name.
        button.Label = new string('W', 40);
        Click(panel, "button:Delete");
        CheckEqual(panel.MessageForTest, "Click again to delete \"" + new string('W', 16) + "...\" for good.", "A long name is cut in the delete question");

        // A button without an icon: the disabled "Show name" switch shows On (dim, knob right) whatever is stored.
        button.Icon = "";
        button.ShowName = false;
        Click(panel, "link:Icon");
        Check(Find(panel, "switch:Show name") is null, "The dimmed switch answers nothing");
        var card = ConfigPanel.IconRightCard;
        using (var on = new Bitmap(panel.Render()))
        {
            button.ShowName = true;
            panel.Invalidate();
            CheckEqual(Hash(panel.Render()), Hash(on), "Without an icon the page looks the same whatever Show name stores");
            int knobX = card.Right - 14 - 26, faint = InterfaceStyle.Faint.ToArgb();
            Check(Enumerable.Range(card.Y, card.Height).Any(y => on.GetPixel(knobX, y).ToArgb() == faint), "The dimmed knob sits on the right");
        }

        // The editors open at the current choice.
        panel.KeyDown(Keys.Escape);
        Click(panel, "segment:Kind:Shortcut");
        button.Combo = "VolumeMute";
        panel.Invalidate();
        Click(panel, "link:Shortcut");
        Check(Find(panel, "key:VolumeMute") is not null, "The Shortcut page opens with the current key in view");
        ScrollBy(panel, 40);
        Check(Find(panel, "key:VolumeMute") is null, "...and then scrolls freely");
        panel.KeyDown(Keys.Escape);
        button.Icon = ButtonIcons.All[^1].Key;
        panel.Invalidate();
        Click(panel, "link:Icon");
        Check(Find(panel, "icon:" + button.Icon) is not null, "The Button icon page opens with the current icon in view");
        ScrollBy(panel, 40);
        Check(Find(panel, "icon::none") is not null, "...and then scrolls freely");
    }

    private static void TestPanelPagesGeometry()
    {
        lock (ConfigPanel.TextOverflows) ConfigPanel.TextOverflows.Clear();
        var states = new List<(string Name, ConfigPanel Panel)>();
        void Add(string name, Action<ConfigPanel> prepare, Action<AppSettings>? tweak = null)
        {
            var panel = Panel(tweak);
            prepare(panel);
            states.Add((name, panel));
        }
        Add("Layout 3x3", p => p.ShowPage(PanelPage.Layout));
        Add("Layout 1x1", p => p.ShowPage(PanelPage.Layout), t => { Previews.FillButtons(t, 12, 1, 1); });
        Add("Layout 6x4 wide", p => p.ShowPage(PanelPage.Layout), t => { Previews.FillButtons(t, 17, 6, 4); WatchGridEdit.MakeWide(t, t.Buttons[2].Id, 2); });
        Add("Layout 10x10", p => p.ShowPage(PanelPage.Layout), t => Previews.FillButtons(t, 70, 10, 10));
        Add("Layout long palette scrolled", p => { p.ShowPage(PanelPage.Layout); ScrollBy(p, -3); }, t => Previews.FillButtons(t, 60, 3, 3));
        Add("Layout dragging", p =>
        {
            p.ShowPage(PanelPage.Layout);
            p.PointerDown(CenterOf(Find(p, "cell:0")!.Bounds));
            p.PointerMove(CenterOf(Find(p, "cell:4")!.Bounds));
        });
        Add("Layout empty grid", p => p.ShowPage(PanelPage.Layout), t => WatchGridEdit.Clear(t));
        Add("Layout armed", p => { p.ShowPage(PanelPage.Layout); Click(p, "button:Take all off"); });
        Add("Buttons shortcut", p => p.ShowPage(PanelPage.Buttons));
        Add("Buttons toggle", p => { p.ShowPage(PanelPage.Buttons); Click(p, "item:" + p.SettingsForTest.Buttons[6].Id); });
        Add("Buttons program", p => { p.ShowPage(PanelPage.Buttons); p.SelectButton(p.SettingsForTest.Buttons[^1].Id); },
            t => t.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe", ProgramArgs = "a b" }));
        Add("Buttons long texts", p => { p.ShowPage(PanelPage.Buttons); p.SelectButton(p.SettingsForTest.Buttons[0].Id); Click(p, "field:Name"); },
            t => { t.Buttons[0].Label = new string('W', 40); t.Buttons[0].Kind = ButtonKind.Program; t.Buttons[0].ProgramPath = @"C:\" + new string('p', 300) + ".exe"; });
        Add("Buttons delete armed", p => { p.ShowPage(PanelPage.Buttons); Click(p, "button:Delete"); });
        Add("Buttons delete armed long name", p => { p.ShowPage(PanelPage.Buttons); Click(p, "button:Delete"); }, t => t.Buttons[0].Label = new string('W', 12));
        Add("Buttons delete armed name over the limit", p => { p.ShowPage(PanelPage.Buttons); Click(p, "button:Delete"); }, t => t.Buttons[0].Label = new string('W', 40));
        Add("Buttons new button, watch full", p => { p.ShowPage(PanelPage.Buttons); Click(p, "button:New button"); });
        Add("Layout fewer rows", p => { p.ShowPage(PanelPage.Layout); Click(p, "stepper:Rows:-"); });
        Add("Buttons many scrolled", p => { p.ShowPage(PanelPage.Buttons); p.SelectButton(p.SettingsForTest.Buttons[25].Id); }, t => Previews.FillButtons(t, 100, 10, 10));
        Add("Buttons none", p => p.ShowPage(PanelPage.Buttons), t => { t.Buttons = []; t.WatchCells = []; });
        Add("Shortcut", p => { p.ShowPage(PanelPage.Buttons); Click(p, "link:Shortcut"); });
        Add("Shortcut recording", p => { p.ShowPage(PanelPage.Buttons); Click(p, "link:Shortcut"); Click(p, "button:Record"); });
        Add("Shortcut scrolled", p => { p.ShowPage(PanelPage.Buttons); Click(p, "link:Shortcut"); ScrollBy(p, 40); });
        Add("Shortcut middle", p => { p.ShowPage(PanelPage.Buttons); Click(p, "link:Shortcut"); ScrollBy(p, 40); ScrollBy(p, -9); });
        Check(Find(states[^1].Panel, "key:ScrollLock") is not null && Find(states[^1].Panel, "key:PageDown") is not null, "Shortcut middle: the navigation keys are drawn");
        Add("Buttons grid 30 with icons", p => { p.ShowPage(PanelPage.Buttons); p.SelectButton(p.SettingsForTest.Buttons[22].Id); }, t => { Previews.FillButtons(t, 30, 6, 4); for (int i = 0; i < 30; i += 2) t.Buttons[i].Icon = "star"; });
        Add("Buttons toggle with icon", p => { p.ShowPage(PanelPage.Buttons); Click(p, "item:" + p.SettingsForTest.Buttons[6].Id); }, t => t.Buttons[6].Icon = "mic");
        Add("Buttons program with icon", p => { p.ShowPage(PanelPage.Buttons); p.SelectButton(p.SettingsForTest.Buttons[^1].Id); },
            t => t.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe", Icon = "window" }));
        Add("Icon page", p => { p.ShowPage(PanelPage.Buttons); Click(p, "link:Icon"); }, t => t.Buttons[0].Icon = "volume-up");
        Add("Icon page no icon", p => { p.ShowPage(PanelPage.Buttons); Click(p, "link:Icon"); }, t => t.Buttons[0].Icon = "");
        Add("Icon page scrolled", p => { p.ShowPage(PanelPage.Buttons); p.SelectButton(p.SettingsForTest.Buttons[^1].Id); Click(p, "link:Icon"); ScrollBy(p, -30); },
            t => t.Buttons.Add(new WatchButton { Label = "Notepad", Kind = ButtonKind.Program, ProgramPath = @"C:\Windows\notepad.exe" }));
        foreach (var (name, panel) in states)
        {
            using (panel)
            {
                var picture = panel.Render();
                CheckEqual(picture.Size, new Size(1132, 780), $"{name}: the panel picture is 1132 x 780");
                var targets = panel.HitTargets;
                Check(targets.Count > 0, $"{name}: has hit targets");
                foreach (var card in panel.CardRects) Check(PanelRect.Contains(card), $"{name}: card {card} inside the panel");
                foreach (var t in targets)
                {
                    Check(PanelRect.Contains(t.Bounds) && t.Bounds.Width > 0 && t.Bounds.Height > 0, $"{name}: {t.Name} {t.Bounds} inside the panel");
                    if (!t.Card.IsEmpty) Check(t.Card.Contains(t.Bounds), $"{name}: {t.Name} {t.Bounds} inside its card {t.Card}");
                }
                for (int i = 0; i < targets.Count; i++)
                    for (int j = i + 1; j < targets.Count; j++)
                        Check(!targets[i].Bounds.IntersectsWith(targets[j].Bounds), $"{name}: {targets[i].Name} and {targets[j].Name} overlap");
            }
        }
        lock (ConfigPanel.TextOverflows) Check(ConfigPanel.TextOverflows.Count == 0, "No fixed-size text of the Layout and Buttons pages is cut off: " + string.Join("; ", ConfigPanel.TextOverflows));
    }
}
