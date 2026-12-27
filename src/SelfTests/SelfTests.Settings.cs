// Self tests: settings validation, the settings file and the debounced save.
using System.Text.Json;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static string Json(AppSettings settings) => JsonSerializer.Serialize(settings);

    /// <summary>A 3x2 layout with buttons a, b, c, d for the cell tests.</summary>
    private static AppSettings Layout(int columns, int rows, params string[] cells)
    {
        var settings = new AppSettings
        {
            WatchColumns = columns,
            WatchRows = rows,
            Buttons = [.. new[] { "a", "b", "c", "d" }.Select(id => new WatchButton { Id = id, Label = id })],
            WatchCells = [.. cells]
        };
        settings.Validate();
        return settings;
    }

    private static string Folder(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), "ovrbasics-selftest-" + name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TestSettingsClamps()
    {
        var defaults = AppSettings.Defaults();
        string before = Json(defaults);
        defaults.Validate();
        CheckEqual(Json(defaults), before, "Defaults are already valid");
        CheckEqual(defaults.Buttons.Count, 9, "Nine default buttons");
        CheckEqual(defaults.Buttons[0].Label, "Play / Pause", "First default button");
        CheckEqual((defaults.Buttons[5].Label, defaults.Buttons[5].Kind, defaults.Buttons[5].Combo), ("Mute", ButtonKind.KeyCombo, "VolumeMute"), "Mute is a plain shortcut button that sends VolumeMute");
        CheckEqual(defaults.Buttons[6].Kind, ButtonKind.Toggle, "Mic stays a toggle");
        CheckEqual(defaults.Buttons[6].Combo, "Ctrl+Shift+M", "Mic combo");
        CheckEqual((defaults.Buttons[8].Label, defaults.Buttons[8].Kind, defaults.Buttons[8].Combo), ("Stop", ButtonKind.KeyCombo, "MediaStop"), "The last default button is Stop (media stop)");
        Check(KeyCombo.TryParse(defaults.Buttons[8].Combo, out _) && KeyCombo.TryParse(defaults.Buttons[5].Combo, out _), "The new default combos are valid keys");
        CheckEqual(defaults.Buttons.Count(b => b.Kind == ButtonKind.Toggle), 1, "Only Mic is a toggle by default");
        CheckEqual(string.Join(",", defaults.WatchCells), string.Join(",", defaults.Buttons.Select(b => b.Id)), "Default cells = buttons row-major");
        Check(defaults.Buttons.All(b => b.Id.Length == 8), "Ids are short guids");
        Check(defaults.AccentColor1 == 0x6000FF && defaults.AccentColor2 == 0xCC00FF && defaults.WatchSizePercent == 70 && defaults.WatchBendPercent == 35 && defaults.WatchHideAngle == 60, "Default values");

        var wild = AppSettings.Defaults();
        wild.AccentColor1 = unchecked((int)0xFF123456);
        wild.WatchSizePercent = 7; wild.WatchTransparency = 200; wild.WatchPointedTransparency = 150;
        wild.WatchHideAngle = 3; wild.WatchBendPercent = 99;
        wild.LowBatteryPercent = 99; wild.CriticalBatteryPercent = 80;
        wild.WatchColumns = -1; wild.WatchRows = 50;
        wild.WatchHand = (WatchHand)9; wild.ClockFormat = (ClockFormat)9;
        wild.WatchPoseLeft = [1, 2, 3]; wild.WatchPoseRight = [.. Enumerable.Repeat(float.NaN, 12)];
        wild.Validate();
        CheckEqual(wild.AccentColor1, 0x123456, "Accent masked to 24 bits");
        CheckEqual(wild.WatchSizePercent, 10, "Size clamped to 10");
        CheckEqual(wild.WatchTransparency, 90, "Transparency clamped to 90");
        CheckEqual(wild.WatchPointedTransparency, 90, "Pointed transparency clamped to transparency");
        CheckEqual(wild.WatchHideAngle, 0, "Hide angle 3 -> 0");
        CheckEqual(wild.WatchBendPercent, 100, "Bend 99 -> 100");
        CheckEqual(wild.LowBatteryPercent, 50, "Low battery clamped to 50");
        CheckEqual(wild.CriticalBatteryPercent, 50, "Critical battery clamped to low");
        CheckEqual(wild.WatchColumns, 0, "Columns -1 clamped to 0 (no grid)");
        CheckEqual(wild.WatchRows, 10, "Rows clamped to 10");
        CheckEqual(wild.WatchCells.Count, 0, "Cell list matches 0 x 10 (empty)");
        CheckEqual(wild.WatchHand, WatchHand.Left, "Unknown hand -> Left");
        CheckEqual(wild.ClockFormat, ClockFormat.System, "Unknown clock format -> System");
        Check(wild.WatchPoseLeft is null && wild.WatchPoseRight is null, "Bad poses dropped");

        var steps = AppSettings.Defaults();
        steps.WatchSizePercent = 252; steps.WatchHideAngle = 12; steps.WatchTransparency = 10; steps.WatchPointedTransparency = 30;
        steps.WatchPoseLeft = new float[12];
        steps.Validate();
        CheckEqual(steps.WatchSizePercent, 250, "Size 252 -> 250");
        CheckEqual(steps.WatchHideAngle, 10, "Hide angle 12 -> 10");
        CheckEqual(steps.WatchPointedTransparency, 10, "Pointed transparency never above transparency");
        Check(steps.WatchPoseLeft is { Length: 12 }, "A good pose stays");
        steps.WatchHideAngle = 400; steps.Validate();
        CheckEqual(steps.WatchHideAngle, 90, "Hide angle clamped to 90");

        // 0 columns or 0 rows is a valid "no grid": the cell list is empty, the buttons wait in the palette.
        var noGrid = AppSettings.Defaults();
        noGrid.WatchColumns = 0;
        noGrid.Validate();
        CheckEqual((noGrid.WatchColumns, noGrid.WatchRows, noGrid.WatchCells.Count), (0, 3, 0), "Validate allows 0 columns (3 rows stay, no cells)");
        var noRows = AppSettings.Defaults();
        (noRows.WatchColumns, noRows.WatchRows) = (4, 0);
        noRows.Validate();
        CheckEqual((noRows.WatchColumns, noRows.WatchRows, noRows.WatchCells.Count), (4, 0, 0), "Validate allows 0 rows");
        (noRows.WatchColumns, noRows.WatchRows) = (2, -7);
        noRows.Validate();
        CheckEqual((noRows.WatchRows, noRows.WatchCells.Count), (0, 0), "Rows -7 clamped to 0");
        (noGrid.WatchColumns, noGrid.WatchRows) = (2, 2);
        noGrid.Validate();
        CheckEqual((noGrid.WatchCells.Count, noGrid.WatchCells.Count(c => c.Length > 0)), (4, 0), "Back to 2 x 2: an empty grid of 4 cells");

        var buttons = AppSettings.Defaults();
        buttons.Buttons[1].Id = buttons.Buttons[0].Id;      // duplicate
        buttons.Buttons[2].Id = "  ";                       // empty
        buttons.Buttons[3].Id = AppSettings.Span;           // reserved
        buttons.Buttons[4].Label = new string('x', 90);
        buttons.Buttons[5].Label = "";
        buttons.Buttons[6].Kind = (ButtonKind)7;
        buttons.Validate();
        CheckEqual(buttons.Buttons.Count, 6, "Duplicate, empty and reserved ids dropped");
        CheckEqual(buttons.Buttons.Select(b => b.Id).Distinct().Count(), 6, "Ids unique");
        CheckEqual(buttons.Buttons.First(b => b.Label.Length > 0 && b.Label[0] == 'x').Label.Length, WatchButton.MaxLabel, "Long label cut to 40");
        Check(buttons.Buttons.All(b => b.Label.Length is >= 1 and <= WatchButton.MaxLabel), "Every label 1..40");
        Check(buttons.Buttons.All(b => Enum.IsDefined(b.Kind)), "Every kind defined");
        Check(buttons.WatchCells.Count(c => c.Length > 0) == 6, "Cells of dropped buttons emptied");

        // Too long action texts are cleared, never cut (a cut could make a different valid action).
        string longCombo = "A" + new string(' ', 70) + "+B";
        Check(KeyCombo.TryParse(longCombo[..WatchButton.MaxCombo], out _), "(why: the cut combo would parse as 'A')");
        var limits = AppSettings.Defaults();
        limits.Buttons[0].Combo = longCombo;
        limits.Buttons[1].OffCombo = new string('x', WatchButton.MaxCombo + 1);
        limits.Buttons[2].ProgramPath = @"C:\Windows\notepad.exe" + new string(' ', WatchButton.MaxPath) + "x";
        limits.Buttons[3].ProgramArgs = new string('a', WatchButton.MaxArgs + 1);
        limits.Buttons[4].ProgramArgs = new string('a', WatchButton.MaxArgs);
        limits.Buttons[5].Id = new string('i', WatchButton.MaxId + 1);
        limits.Buttons.AddRange(Enumerable.Range(0, 150).Select(i => new WatchButton { Id = "n" + i }));
        limits.Validate();
        CheckEqual(limits.Buttons[0].Combo, "", "Too long combo cleared, not cut");
        CheckEqual(limits.Buttons[1].OffCombo, "", "Too long off combo cleared");
        CheckEqual(limits.Buttons[2].ProgramPath, "", "Too long path cleared, not cut");
        CheckEqual(limits.Buttons[3].ProgramArgs, "", "Too long args cleared");
        CheckEqual(limits.Buttons[4].ProgramArgs.Length, WatchButton.MaxArgs, "1024 char args kept");
        Check(limits.Buttons.All(b => b.Id.Length <= WatchButton.MaxId), "Too long id dropped");
        CheckEqual(limits.Buttons.Count, AppSettings.MaxButtons, "Button list capped at 100");
        Check(WatchButton.MaxCombo == 64 && WatchButton.MaxPath == 1024 && WatchButton.MaxArgs == 1024 && WatchButton.MaxLabel == 40, "Text limits");

        // Icons: "", a built-in key or an own image key stay (trimmed); anything else is cleared.
        Check(defaults.Buttons.All(b => ButtonIcons.IsBuiltIn(b.Icon) && b.ShowName), "Default buttons: a built-in icon, name shown");
        CheckEqual(WatchButton.MaxIcon, 40, "Icon key limit");
        string hash = new string('0', 31) + "f";
        string[] goodIcons = ["", "play-pause", "volume-up", "headphones", "file:" + hash];
        var icons = AppSettings.Defaults();
        for (int i = 0; i < goodIcons.Length; i++) icons.Buttons[i].Icon = goodIcons[i];
        icons.Buttons[5].Icon = "  play-pause  ";
        icons.Buttons[6].Icon = null!;
        icons.Buttons[7].ShowName = false;
        icons.Validate();
        Check(goodIcons.Select((icon, i) => icons.Buttons[i].Icon == icon).All(same => same), "Valid icon keys stay");
        CheckEqual(icons.Buttons[5].Icon, "play-pause", "Icon key trimmed");
        CheckEqual(icons.Buttons[6].Icon, "", "Null icon becomes empty");
        Check(!icons.Buttons[7].ShowName && icons.Buttons[7].Clone().ShowName == false, "Show name off stays and is cloned");
        string[] badIcons =
        [
            new string('a', 41), new string('a', 25), "Play-Pause", "play_pause", "play pause", @"..\x", "a/b", @"C:\x.png", "file:" + hash.ToUpperInvariant(),
            "file:" + hash[..31], "file:" + hash + "0", "file:../../" + new string('0', 26), "FILE:" + hash, "file:" + hash.Replace('f', 'g'), "file:" + hash + " x"
        ];
        foreach (string bad in badIcons)
        {
            var one = AppSettings.Defaults();
            one.Buttons[0].Icon = bad;
            one.Validate();
            CheckEqual(one.Buttons[0].Icon, "", "Bad icon cleared: " + bad);
        }
    }

    private static void TestSettingsCells()
    {
        // 3 columns, 2 rows: a wide, b; c, d, d again.
        var ok = Layout(3, 2, "a", AppSettings.Span, "b", "c", "d", "");
        CheckEqual(string.Join("|", ok.WatchCells), "a|(span)|b|c|d|", "A valid layout stays");

        var unknown = Layout(3, 2, "a", "zzz", "b", "c", "c", "d");
        CheckEqual(string.Join("|", unknown.WatchCells), "a||b|c||d", "Unknown and repeated ids become empty");

        var column0 = Layout(3, 2, AppSettings.Span, "a", "b", "c", AppSettings.Span, AppSettings.Span);
        CheckEqual(string.Join("|", column0.WatchCells), "|a|b|c|(span)|", "Span in column 0 and after another span dropped");

        var wrap = Layout(2, 2, "a", "b", AppSettings.Span, "c");
        CheckEqual(string.Join("|", wrap.WatchCells), "a|b||c", "Span in column 0 of row 2 dropped (not the right half of the row above)");

        var afterEmpty = Layout(3, 1, "", AppSettings.Span, "a");
        CheckEqual(string.Join("|", afterEmpty.WatchCells), "||a", "Span after an empty cell dropped");

        var afterBad = Layout(3, 1, "zzz", AppSettings.Span, "a");
        CheckEqual(string.Join("|", afterBad.WatchCells), "||a", "Span after an unknown id dropped");

        var shortList = Layout(3, 2, "a", "b");
        CheckEqual(shortList.WatchCells.Count, 6, "Short cell list padded");
        var longList = Layout(2, 1, "a", "b", "c", "d");
        CheckEqual(string.Join("|", longList.WatchCells), "a|b", "Long cell list cut");

        // Shrinking the grid cuts the list; a span left at the cut start is checked again.
        var shrink = Layout(3, 1, "a", AppSettings.Span, "b");
        shrink.WatchColumns = 1;
        shrink.Validate();
        CheckEqual(string.Join("|", shrink.WatchCells), "a", "Grid shrunk to one cell");
        var nullCells = new AppSettings { WatchColumns = 2, WatchRows = 1, Buttons = [new WatchButton { Id = "a" }, new WatchButton { Id = "b" }, new WatchButton { Id = "c" }], WatchCells = null! };
        nullCells.Validate();
        CheckEqual(string.Join("|", nullCells.WatchCells), "a|b", "No cell list: the buttons in order");
    }

    private static void TestSettingsFile()
    {
        string folder = Folder("file");
        try
        {
            var file = new SettingsFile(Path.Combine(folder, "sub", "settings.json"));
            var fresh = file.Load();
            CheckEqual(fresh.Buttons.Count, 9, "Missing file gives defaults");

            var settings = AppSettings.Defaults();
            settings.WatchHand = WatchHand.Right; settings.WatchSizePercent = 125; settings.ClockFormat = ClockFormat.H12; settings.WatchBendAxis = WatchBendAxis.Columns;
            settings.WatchPoseRight = [1, 0, 0, .1f, 0, 1, 0, .2f, 0, 0, 1, .3f];
            settings.Buttons[0].Kind = ButtonKind.Program; settings.Buttons[0].ProgramPath = @"C:\Tools\a.exe"; settings.Buttons[0].ProgramArgs = "--x";
            settings.Buttons[6].ToggleOn = true; settings.Buttons[6].OffCombo = "Ctrl+Alt+M";
            settings.Buttons[2].Icon = "play-pause"; settings.Buttons[3].Icon = "file:" + new string('a', 32); settings.Buttons[3].ShowName = false;
            settings.WatchCells[1] = AppSettings.Span; settings.WatchCells[0] = settings.Buttons[0].Id; // (button 1 now unplaced)
            file.Save(settings);
            var back = file.Load();
            CheckEqual(Json(back), Json(settings), "Settings survive a save and load");
            Check(!File.Exists(file.FilePath + ".tmp"), "No temporary file left");

            // Unknown enum names fall back to the default instead of failing the file.
            string text = File.ReadAllText(file.FilePath).Replace("\"Right\"", "\"Sideways\"");
            File.WriteAllText(file.FilePath, text);
            CheckEqual(file.Load().WatchHand, WatchHand.Left, "Unknown enum name -> default");

            // Only some keys: the rest are defaults, buttons come from the defaults.
            File.WriteAllText(file.FilePath, "{ \"WatchSizePercent\": 90, // comment\n \"WatchBendPercent\": 500 }");
            var partial = file.Load();
            CheckEqual(partial.WatchSizePercent, 90, "Partial file: value kept");
            CheckEqual(partial.WatchBendPercent, 100, "Partial file: value clamped");
            CheckEqual(partial.Buttons.Count, 9, "Partial file: default buttons");
            Check(partial.WatchCells.All(c => c.Length > 0), "Partial file: default cells match the default buttons");

            // Buttons without a layout: placed in order.
            File.WriteAllText(file.FilePath, "{ \"WatchColumns\": 2, \"WatchRows\": 1, \"Buttons\": [ { \"Id\": \"x1\", \"Label\": \"One\" }, { \"Id\": \"x2\", \"Label\": \"Two\" } ] }");
            CheckEqual(string.Join("|", file.Load().WatchCells), "x1|x2", "Buttons without a layout are placed in order");

            // A file from before button icons (no Icon, no ShowName): no icon, name shown. Null and bad icons are cleared, not a bad file.
            File.WriteAllText(file.FilePath, "{ \"Buttons\": [ { \"Id\": \"o1\", \"Label\": \"Old\", \"Kind\": \"KeyCombo\", \"Combo\": \"F5\" } ] }");
            var (old, oldBackup, oldFromFile) = file.LoadFull();
            Check(old.Buttons is [{ Id: "o1", Icon: "", ShowName: true }] && oldBackup is null && oldFromFile, "Old file without icon fields loads: no icon, name shown");
            File.WriteAllText(file.FilePath, "{ \"Buttons\": [ { \"Id\": \"o1\", \"Icon\": null, \"ShowName\": false }, { \"Id\": \"o2\", \"Icon\": \"..\\\\..\\\\x.png\" }, { \"Id\": \"o3\", \"Icon\": \" volume-mute \" } ] }");
            var hand = file.LoadChecked();
            Check(hand.BadBackup is null && hand.Settings.Buttons is [{ Icon: "", ShowName: false }, { Icon: "", ShowName: true }, { Icon: "volume-mute" }], "Hand-edited icons: null and path cleared, key trimmed");

            // A bad file: defaults and a .bad copy next to it.
            File.WriteAllText(file.FilePath, "{ this is not json");
            var (bad, backup) = file.LoadChecked();
            CheckEqual(bad.Buttons.Count, 9, "Bad file gives defaults");
            Check(backup is not null && File.Exists(Path.Combine(folder, "sub", backup)) && backup.StartsWith("settings.json.bad-"), "Bad file kept as a .bad copy");
            CheckEqual(File.ReadAllText(Path.Combine(folder, "sub", backup!)), "{ this is not json", "The .bad copy has the old text");
            Check(!File.Exists(file.FilePath), "The bad file is moved aside (not copied again on every start)");
            File.WriteAllText(file.FilePath, "[1,2]");
            Check(file.LoadChecked().BadBackup is not null, "A JSON array is a bad file too");
            File.WriteAllText(file.FilePath, "{ \"WatchSizePercent\": \"big\" }");
            Check(file.LoadChecked().BadBackup is not null, "A wrong value type is a bad file");
            File.WriteAllText(file.FilePath, "{ \"Buttons\": " + new string('[', 200) + new string(']', 200) + " }");
            Check(file.LoadChecked().BadBackup is not null, "Too deep JSON is a bad file");
            using (var big = File.Create(file.FilePath)) big.SetLength(SettingsFile.MaxFileBytes + 1);
            var (bigSettings, bigBackup) = file.LoadChecked();
            Check(bigBackup is not null && bigSettings.Buttons.Count == 9 && !File.Exists(file.FilePath), "Too big file: not read, defaults, moved aside");
            File.WriteAllText(file.FilePath, "{ \"WatchSizePercent\": 90 }");
            using (new FileStream(file.FilePath, FileMode.Open, FileAccess.Write, FileShare.Read | FileShare.Delete))
            {
                var (locked, lockedBackup) = file.LoadChecked();
                Check(locked.Buttons.Count == 9 && lockedBackup is not null, "Unreadable (locked) file: defaults and kept aside, so a save cannot overwrite it");
            }

            // Portable: the real settings.json and icons folder sit next to the exe (only their paths are compared here, never opened).
            string real = SettingsFile.ForAppFolder().FilePath;
            CheckEqual(real, Path.Combine(AppContext.BaseDirectory, "settings.json"), "Settings live in the app folder, next to the exe");
            CheckEqual(ButtonIconStore.DefaultFolder, Path.Combine(AppContext.BaseDirectory, "icons"), "Own icons live in the folder \"icons\" next to settings.json");
            Check(!real.Contains(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || AppContext.BaseDirectory.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), StringComparison.OrdinalIgnoreCase), "No settings in %APPDATA%");

            // Start-up clean-up of own icons: only after a clean load of an existing file.
            string cleanFolder = Path.Combine(folder, "clean");
            var cleanFile = new SettingsFile(Path.Combine(cleanFolder, "settings.json"));
            CheckEqual(cleanFile.IconFolder, Path.Combine(cleanFolder, "icons"), "Icon folder next to the settings file");
            Directory.CreateDirectory(cleanFile.IconFolder);
            string usedHex = new string('1', 32), unusedHex = new string('2', 32);
            void PlaceIcons() { foreach (string hex in new[] { usedHex, unusedHex }) File.WriteAllBytes(Path.Combine(cleanFile.IconFolder, hex + ".png"), [1]); }
            PlaceIcons();
            Check(!cleanFile.LoadFull().FromFile && new SettingsStore(cleanFile).CleanUpIcons() == 0 && File.Exists(Path.Combine(cleanFile.IconFolder, unusedHex + ".png")), "Missing settings file: no icon is deleted");
            File.WriteAllText(cleanFile.FilePath, "{ broken");
            Check(new SettingsStore(cleanFile).CleanUpIcons() == 0 && File.Exists(Path.Combine(cleanFile.IconFolder, unusedHex + ".png")), "Unreadable settings file: no icon is deleted");
            var withIcon = AppSettings.Defaults();
            withIcon.Buttons[0].Icon = "file:" + usedHex;
            cleanFile.Save(withIcon);
            var cleanStore = new SettingsStore(cleanFile);
            Check(cleanStore.LoadedFromFile && cleanStore.CleanUpIcons() == 1, "Clean load: the unused icon is deleted");
            Check(File.Exists(Path.Combine(cleanFile.IconFolder, usedHex + ".png")) && !File.Exists(Path.Combine(cleanFile.IconFolder, unusedHex + ".png")), "The used icon stays");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void TestSettingsDebounce()
    {
        string folder = Folder("debounce");
        try
        {
            AppClock.TestNow = 10_000;
            var store = new SettingsStore(new SettingsFile(Path.Combine(folder, "settings.json")));
            string path = Path.Combine(folder, "settings.json");
            Check(!store.Tick() && !File.Exists(path), "Nothing dirty: nothing written");
            store.Current.WatchSizePercent = 100;
            store.MarkDirty();
            AppClock.TestNow = 10_200;
            Check(!store.Tick() && !File.Exists(path), "Not written before 250 ms");
            store.MarkDirty(); // a new change restarts the wait
            AppClock.TestNow = 10_400;
            Check(!store.Tick(), "Restarted debounce not over yet");
            AppClock.TestNow = 10_450;
            Check(store.Tick() && File.Exists(path) && !store.Dirty, "Written 250 ms after the last change");
            CheckEqual(new SettingsFile(path).Load().WatchSizePercent, 100, "The saved value is on disk");
            store.Current.WatchSizePercent = 150;
            store.MarkDirty();
            Check(store.Flush(), "Flush writes at once");
            CheckEqual(new SettingsFile(path).Load().WatchSizePercent, 150, "Flushed value is on disk");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
