// AppSettings: the settings model (watch, info, layout, buttons), its validation (Validate clamps and repairs every value in place), the JSON file (SettingsFile) and the debounced saver (SettingsStore).
// Combos and program paths are plain strings here: parsing and running them is the actions code.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OvrBasics;

internal enum WatchHand { Left, Right }
internal enum ClockFormat { System, H24, H12 }
/// <summary>Where the date sits next to the time on the watch.</summary>
internal enum DatePosition { Right, Left, Above, Below }
/// <summary>Which way the watch curves round the arm: Rows = the rows stay straight and the watch bends along its width; Columns = bends along its height.</summary>
internal enum WatchBendAxis { Rows, Columns }
internal enum ButtonKind { KeyCombo, Program, Toggle }

/// <summary>One hotkey button. Which cell shows it is the layout's business (<see cref="AppSettings.WatchCells"/>).</summary>
internal sealed class WatchButton
{
    public const int MaxLabel = 40, MaxCombo = KeyCombo.MaxTextLength, MaxPath = 1024, MaxArgs = 1024, MaxId = 64, MaxIcon = 40;
    /// <summary>Unique, never empty, never "(span)". Generated as a short guid.</summary>
    public string Id { get; set; } = AppSettings.NewId();
    /// <summary>1..40 characters.</summary>
    public string Label { get; set; } = "Button";
    public ButtonKind Kind { get; set; } = ButtonKind.KeyCombo;
    /// <summary>Key combo text such as "Ctrl+Shift+M" or "MediaPlayPause"; "" = none. For a Toggle it is the "on" combo.</summary>
    public string Combo { get; set; } = "";
    /// <summary>Toggle only: the "off" combo; "" = same as <see cref="Combo"/>.</summary>
    public string OffCombo { get; set; } = "";
    public string ProgramPath { get; set; } = "";
    public string ProgramArgs { get; set; } = "";
    /// <summary>Toggle only: the button is lit (on).</summary>
    public bool ToggleOn { get; set; }
    /// <summary>"" = no icon; a built-in icon key such as "play-pause"; or an own image "file:" + 32 lowercase hex (see <see cref="ButtonIconStore"/>).</summary>
    public string Icon { get; set; } = "";
    /// <summary>"Show name": true = icon and name, false = the icon only.</summary>
    public bool ShowName { get; set; } = true;

    public WatchButton Clone() => (WatchButton)MemberwiseClone();
}

internal sealed class AppSettings
{
    /// <summary>The cell text of the right half of a wide button.</summary>
    public const string Span = "(span)";
    public const int MaxButtons = 100, MaxGrid = 10;
    /// <summary>The range and step of the three part sizes (clock, buttons, battery), in percent.</summary>
    public const int PartSizeMin = 10, PartSizeMax = 500, PartSizeStep = 5;

    // ---- Accent ----
    public int AccentColor1 { get; set; } = InterfaceStyle.DefaultAccentRgb;
    public int AccentColor2 { get; set; } = InterfaceStyle.DefaultAccent2Rgb;

    // ---- Window (the same three options and defaults as OVR Space Control: all off) ----
    /// <summary>The window's close button hides the window to the tray; off = it quits the app.</summary>
    public bool CloseToTray { get; set; }
    /// <summary>Minimizing the window hides it to the tray.</summary>
    public bool MinimizeToTray { get; set; }
    /// <summary>The app starts minimized (with Minimize to tray: straight into the tray).</summary>
    public bool StartMinimized { get; set; }

    // ---- Watch ----
    public WatchHand WatchHand { get; set; } = WatchHand.Left;
    /// <summary>10..250, step 5.</summary>
    public int WatchSizePercent { get; set; } = 70;
    /// <summary>0..90.</summary>
    public int WatchTransparency { get; set; } = 20;
    /// <summary>0..WatchTransparency: the transparency while the other hand points at the watch.</summary>
    public int WatchPointedTransparency { get; set; }
    /// <summary>0 = never hide, else 10..90 step 5: the watch hides when the wrist is turned further than this away from the eyes.</summary>
    public int WatchHideAngle { get; set; } = 60;
    /// <summary>0..100, step 5.</summary>
    public int WatchBendPercent { get; set; } = 35;
    public WatchBendAxis WatchBendAxis { get; set; } = WatchBendAxis.Rows;
    public bool WatchPanelBackground { get; set; } = true;
    /// <summary>"Button faces" switch: false = no dark fill on the watch buttons, only the neon outline and the text stay.</summary>
    public bool WatchButtonFaces { get; set; } = true;
    /// <summary>Saved grab pose per hand: 3x4 row-major relative to the controller; null = default pose.</summary>
    public float[]? WatchPoseLeft { get; set; }
    public float[]? WatchPoseRight { get; set; }

    // ---- Info ----
    public bool ShowTime { get; set; } = true;
    public ClockFormat ClockFormat { get; set; } = ClockFormat.System;
    public bool ShowSeconds { get; set; }
    public bool ShowDate { get; set; } = true;
    /// <summary>Where the date sits when time and date are both shown.</summary>
    public DatePosition DatePosition { get; set; } = DatePosition.Right;
    /// <summary>10..500, step 5: the physical size of the time and date on the wrist (independent of the other two parts; on top of the watch Size).</summary>
    public int ClockSizePercent { get; set; } = 100;
    /// <summary>10..500, step 5: the physical size of the battery chips on the wrist.</summary>
    public int BatterySizePercent { get; set; } = 100;
    /// <summary>10..500, step 5: the physical size of the button grid on the wrist.</summary>
    public int ButtonSizePercent { get; set; } = 100;
    /// <summary>True while any of the three device switches is on (no master switch any more; an old "ShowBattery" in settings.json is ignored). Setting it sets all three.</summary>
    [JsonIgnore]
    public bool ShowBattery
    {
        get => BatteryHeadset || BatteryControllers || BatteryTrackers;
        set => BatteryHeadset = BatteryControllers = BatteryTrackers = value;
    }
    public bool BatteryHeadset { get; set; } = true;
    public bool BatteryControllers { get; set; } = true;
    public bool BatteryTrackers { get; set; } = true;
    /// <summary>The battery chips show the device icon and the battery only, without the short label (L, R, HMD).</summary>
    public bool BatteryIconsOnly { get; set; }
    /// <summary>5..50: at or under this the battery chip is in the Warning colour.</summary>
    public int LowBatteryPercent { get; set; } = 20;
    /// <summary>1..LowBatteryPercent: at or under this the chip is red.</summary>
    public int CriticalBatteryPercent { get; set; } = 10;

    // ---- Layout ----
    public int WatchColumns { get; set; } = 3;
    public int WatchRows { get; set; } = 3;
    /// <summary>WatchColumns * WatchRows entries, row-major: a button Id, "" (empty) or "(span)" (right half of the wide button to its left).</summary>
    public List<string> WatchCells { get; set; } = [];
    public List<WatchButton> Buttons { get; set; } = [];

    // ---- Quest controllers ----
    /// <summary>Optional: read the Quest controller batteries from the headset over ADB (needs USB debugging); shown on the watch when SteamVR has no value. See AdbClient.</summary>
    public bool AdbControllerBattery { get; set; }
    /// <summary>Optional full path of adb.exe (settings.json only, no UI); empty = look in the usual places.</summary>
    public string AdbPath { get; set; } = "";

    public AppSettings() { }

    /// <summary>A fresh install: 9 media/volume/hotkey buttons in a 3x3 grid.</summary>
    public static AppSettings Defaults()
    {
        var settings = new AppSettings
        {
            Buttons =
            [
                Button("Play / Pause", "MediaPlayPause", "play-pause"), Button("Previous", "MediaPrevTrack", "previous"), Button("Next", "MediaNextTrack", "next"),
                Button("Vol -", "VolumeDown", "volume-down"), Button("Vol +", "VolumeUp", "volume-up"), Button("Mute", "VolumeMute", "volume-mute"),
                Button("Mic", "Ctrl+Shift+M", "mic", ButtonKind.Toggle), Button("Screenshot", "F12", "camera"), Button("Stop", "MediaStop", "stop")
            ]
        };
        settings.WatchCells = [.. settings.Buttons.Select(b => b.Id)];
        return settings;
    }

    private static WatchButton Button(string label, string combo, string icon, ButtonKind kind = ButtonKind.KeyCombo) => new() { Label = label, Combo = combo, Icon = icon, Kind = kind };

    /// <summary>A new button Id: 8 hex characters of a guid.</summary>
    public static string NewId() => Guid.NewGuid().ToString("N")[..8];

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.WatchCells = [.. WatchCells];
        copy.Buttons = [.. Buttons.Select(b => b.Clone())];
        copy.WatchPoseLeft = (float[]?)WatchPoseLeft?.Clone();
        copy.WatchPoseRight = (float[]?)WatchPoseRight?.Clone();
        return copy;
    }

    private static int Step(int value, int step) => (int)(Math.Round(value / (double)step, MidpointRounding.AwayFromZero) * step);

    /// <summary>Clamps and repairs every value in place; never throws. Call after loading and before saving (the editor may call it after every change).</summary>
    public void Validate()
    {
        AccentColor1 &= 0xFFFFFF;
        AccentColor2 &= 0xFFFFFF;
        if (!Enum.IsDefined(WatchHand)) WatchHand = WatchHand.Left;
        WatchSizePercent = Math.Clamp(Step(WatchSizePercent, 5), 10, 250);
        WatchTransparency = Math.Clamp(WatchTransparency, 0, 90);
        WatchPointedTransparency = Math.Clamp(WatchPointedTransparency, 0, WatchTransparency);

        WatchHideAngle = WatchHideAngle < 5 ? 0 : Math.Clamp(Step(WatchHideAngle, 5), 10, 90); // 0 = never, else 10..90
        WatchBendPercent = Math.Clamp(Step(WatchBendPercent, 5), 0, 100);
        if (!Enum.IsDefined(WatchBendAxis)) WatchBendAxis = WatchBendAxis.Rows;
        WatchPoseLeft = FixPose(WatchPoseLeft);
        WatchPoseRight = FixPose(WatchPoseRight);
        if (!Enum.IsDefined(ClockFormat)) ClockFormat = ClockFormat.System;
        if (!Enum.IsDefined(DatePosition)) DatePosition = DatePosition.Right;
        ClockSizePercent = Math.Clamp(Step(ClockSizePercent, PartSizeStep), PartSizeMin, PartSizeMax);
        BatterySizePercent = Math.Clamp(Step(BatterySizePercent, PartSizeStep), PartSizeMin, PartSizeMax);
        ButtonSizePercent = Math.Clamp(Step(ButtonSizePercent, PartSizeStep), PartSizeMin, PartSizeMax);
        LowBatteryPercent = Math.Clamp(LowBatteryPercent, 5, 50);
        CriticalBatteryPercent = Math.Clamp(CriticalBatteryPercent, 1, LowBatteryPercent);
        WatchColumns = Math.Clamp(WatchColumns, 0, MaxGrid); // 0 = no button grid (clock and battery only)
        WatchRows = Math.Clamp(WatchRows, 0, MaxGrid);
        AdbPath = (AdbPath ?? "").Trim();
        if (AdbPath.Length > 260) AdbPath = AdbPath[..260];
        ValidateButtons();
        ValidateCells();
    }

    private static float[]? FixPose(float[]? pose) => pose is { Length: 12 } && pose.All(float.IsFinite) ? pose : null;

    private void ValidateButtons()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<WatchButton>();
        foreach (var button in Buttons ?? [])
        {
            if (button is null) continue;
            string id = (button.Id ?? "").Trim();
            if (id.Length == 0 || id.Length > WatchButton.MaxId || id == Span || !seen.Add(id)) continue;
            button.Id = id;
            string label = (button.Label ?? "").Trim();
            button.Label = label.Length == 0 ? "Button" : label.Length > WatchButton.MaxLabel ? label[..WatchButton.MaxLabel] : label;
            if (!Enum.IsDefined(button.Kind)) button.Kind = ButtonKind.KeyCombo;
            button.Combo = EmptyIfTooLong(button.Combo, WatchButton.MaxCombo);
            button.OffCombo = EmptyIfTooLong(button.OffCombo, WatchButton.MaxCombo);
            button.ProgramPath = EmptyIfTooLong(button.ProgramPath, WatchButton.MaxPath);
            button.ProgramArgs = EmptyIfTooLong(button.ProgramArgs, WatchButton.MaxArgs);
            button.Icon = CleanIcon(button.Icon);
            if (ButtonIconStore.IsBuiltInKeySyntax(button.Icon) && !ButtonIcons.IsBuiltIn(button.Icon)) button.Icon = ""; // a key this version does not know
            kept.Add(button);
            if (kept.Count == MaxButtons) break;
        }
        Buttons = kept;
    }

    /// <summary>
    /// Too long = cleared, never cut: a cut can turn bad text into a different, valid action
    /// (e.g. "C:\app.exe" + 2000 spaces + "x" would become "C:\app.exe"; "A" + spaces + "+B" would become "A").
    /// </summary>
    private static string EmptyIfTooLong(string? text, int max) => text is null || text.Length > max ? "" : text;

    /// <summary>The trimmed icon key when it is "", a built-in key (a-z, 0-9, "-", 1..24) or an own image key ("file:" + 32 lowercase hex); anything else gives "".</summary>
    internal static string CleanIcon(string? icon)
    {
        string text = (icon ?? "").Trim();
        return text.Length <= WatchButton.MaxIcon && (text.Length == 0 || ButtonIconStore.IsBuiltInKeySyntax(text) || ButtonIconStore.IsFileKey(text)) ? text : "";
    }

    private void ValidateCells()
    {
        var ids = new HashSet<string>(Buttons.Select(b => b.Id), StringComparer.Ordinal);
        // No cell list at all (null, e.g. a file with buttons but no layout): the buttons in order.
        var cells = WatchCells is null ? [.. Buttons.Select(b => b.Id)] : new List<string>(WatchCells);
        int count = WatchColumns * WatchRows;
        if (cells.Count > count) cells.RemoveRange(count, cells.Count - count);
        while (cells.Count < count) cells.Add("");
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string cell = cells[i] ?? "";
            if (cell == Span)
                // Valid only right of a button in the same row: never column 0, never after another span, never after an empty cell.
                cell = i % WatchColumns != 0 && cells[i - 1].Length > 0 && cells[i - 1] != Span ? Span : "";
            else if (cell.Length > 0 && (!ids.Contains(cell) || !used.Add(cell))) cell = "";
            cells[i] = cell;
        }
        WatchCells = cells;
    }
}

/// <summary>Reads an enum by name or number; a name or number it does not know gives the default value instead of failing the whole file. Writes the name.</summary>
internal sealed class TolerantEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && Enum.TryParse(reader.GetString(), true, out T named) && Enum.IsDefined(named)) return named;
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int number) && Enum.ToObject(typeof(T), number) is T numbered && Enum.IsDefined(numbered)) return numbered;
        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
        return default;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

/// <summary>
/// The settings file. Load never throws: a missing file gives defaults; an unreadable, broken or too big one gives defaults and is moved
/// (or, when it cannot be moved, copied) to "settings.json.bad-yyyyMMdd-HHmmss" first.
/// </summary>
internal sealed class SettingsFile(string path)
{
    /// <summary>The biggest valid file (100 buttons, longest texts, all escaped as \uXXXX) is under 1.5 MB; anything over 4 MB is not read at all.</summary>
    public const long MaxFileBytes = 4 * 1024 * 1024;
    /// <summary>The real nesting is 3 levels; deeper JSON is a bad file.</summary>
    public const int MaxJsonDepth = 16;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        MaxDepth = MaxJsonDepth,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters =
        {
            new TolerantEnumConverter<WatchHand>(), new TolerantEnumConverter<ClockFormat>(), new TolerantEnumConverter<DatePosition>(),
            new TolerantEnumConverter<WatchBendAxis>(), new TolerantEnumConverter<ButtonKind>()
        }
    };

    public const string FileName = "settings.json", IconFolderName = "icons";

    /// <summary>settings.json in the app folder (next to the exe): the app is portable. No fallback to %APPDATA%.</summary>
    public static SettingsFile ForAppFolder() => new(Path.Combine(AppContext.BaseDirectory, FileName));

    public string FilePath => path;

    /// <summary>The folder "icons" next to the settings file: the own button icon images (<see cref="ButtonIconStore"/>).</summary>
    public string IconFolder => Path.Combine(Path.GetDirectoryName(path) ?? "", IconFolderName);

    /// <summary>The result of <see cref="Load"/>: the settings (always validated) and the name of the ".bad" copy when the file was unreadable.</summary>
    public (AppSettings Settings, string? BadBackup) LoadChecked()
    {
        var (settings, badBackup, _) = LoadFull();
        return (settings, badBackup);
    }

    /// <summary><see cref="LoadChecked"/> plus FromFile: true only when the file existed and was read and parsed without an error (not defaults from a missing or bad file).</summary>
    public (AppSettings Settings, string? BadBackup, bool FromFile) LoadFull()
    {
        string? text = null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length <= MaxFileBytes) // the size is checked before anything is read
                using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) text = reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) { return (AppSettings.Defaults(), null, false); }
        // Locked or not readable: keep the user's file aside, else the next save would overwrite it with the defaults.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return (AppSettings.Defaults(), BackUpBadFile(), false); }
        if (text is null) return (AppSettings.Defaults(), BackUpBadFile(), false); // too big
        try
        {
            var root = JsonNode.Parse(text, null, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = MaxJsonDepth }) as JsonObject
                ?? throw new JsonException("The settings file is not a JSON object.");
            var settings = root.Deserialize<AppSettings>(Json) ?? throw new JsonException("Empty settings.");
            // The built-in lists are empty until the file says otherwise: no buttons in the file = the default buttons and layout; buttons but no layout = the buttons in order.
            if (root[nameof(AppSettings.Buttons)] is null)
            {
                var defaults = AppSettings.Defaults();
                (settings.Buttons, settings.WatchCells) = (defaults.Buttons, defaults.WatchCells);
            }
            else if (root[nameof(AppSettings.WatchCells)] is null) settings.WatchCells = null!;
            settings.Validate();
            return (settings, null, true);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException or ArgumentException or FormatException)
        {
            return (AppSettings.Defaults(), BackUpBadFile(), false);
        }
    }

    public AppSettings Load() => LoadChecked().Settings;

    /// <summary>
    /// Moves the file to "settings.json.bad-yyyyMMdd-HHmmss" next to it (copies it when it cannot be moved), never over an existing file.
    /// Moving, not copying: a huge or broken file is not copied again on every start. Returns the backup file name, or null when it failed.
    /// </summary>
    public string? BackUpBadFile(DateTime? now = null)
    {
        string stamp = (now ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
        for (int attempt = 1; attempt <= 100; attempt++)
        {
            string backup = path + ".bad-" + stamp + (attempt == 1 ? "" : "-" + attempt);
            if (File.Exists(backup)) continue;
            try
            {
                File.Move(path, backup, overwrite: false);
                return Path.GetFileName(backup);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                try
                {
                    File.Copy(path, backup, overwrite: false);
                    return Path.GetFileName(backup);
                }
                catch (Exception copyException) when (copyException is IOException or UnauthorizedAccessException) { return null; }
            }
        }
        return null;
    }

    /// <summary>Writes the validated settings through a temporary file, so a crash never leaves a half file. Throws IO errors.</summary>
    public void Save(AppSettings settings)
    {
        settings.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(settings, Json)));
                file.Flush(flushToDisk: true); // data must be on disk before the rename can commit
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

/// <summary>
/// The live settings plus the debounced save: call <see cref="MarkDirty"/> after every change and <see cref="Tick"/> from the UI timer;
/// the file is written <see cref="DebounceMs"/> after the last change. <see cref="Flush"/> writes at once (on exit).
/// </summary>
internal sealed class SettingsStore
{
    public const int DebounceMs = 250, RetryMs = 3000;
    private readonly SettingsFile file;
    private long? saveAt;

    public AppSettings Current { get; }
    /// <summary>Name of the ".bad" copy made at load (null = the file was fine or absent).</summary>
    public string? BadBackup { get; }
    /// <summary>Short reason of the last failed save (null after a good one); the panel's footer line shows it after "Could not save the settings: ".</summary>
    public string? LastError { get; private set; }
    /// <summary>The file existed and was read without an error (false = defaults from a missing or bad file).</summary>
    public bool LoadedFromFile { get; }

    public SettingsStore(SettingsFile file)
    {
        this.file = file;
        (Current, BadBackup, LoadedFromFile) = file.LoadFull();
    }

    /// <summary>
    /// Start-up: deletes the own icon images in the "icons" folder next to the file that no button uses. Only after a clean load
    /// (<see cref="LoadedFromFile"/>): defaults from a missing or unreadable file never delete anything. Returns the number deleted.
    /// </summary>
    public int CleanUpIcons() => LoadedFromFile ? ButtonIconStore.Cleanup(file.IconFolder, Current.Buttons.Select(b => b.Icon)) : 0;

    public bool Dirty => saveAt is not null;

    /// <summary>Settings changed: restart the debounce.</summary>
    public void MarkDirty() => saveAt = AppClock.Ms + DebounceMs;

    /// <summary>Saves when the debounce is over. True when it wrote the file.</summary>
    public bool Tick() => saveAt is long due && AppClock.Ms >= due && Flush();

    /// <summary>Saves now when there is something to save. A failed write keeps it pending and tries again after <see cref="RetryMs"/>. True when it wrote the file.</summary>
    public bool Flush()
    {
        if (saveAt is null) return false;
        try
        {
            file.Save(Current);
            saveAt = null;
            LastError = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LastError = SaveErrorText(exception);
            saveAt = AppClock.Ms + RetryMs;
            return false;
        }
    }

    public const string ReadOnlyText = "The app folder is read-only.", DiskFullText = "The disk is full.";

    /// <summary>The short reason shown to the user: no access = <see cref="ReadOnlyText"/>, a full disk = <see cref="DiskFullText"/>, else the system text.</summary>
    internal static string SaveErrorText(Exception exception) => exception switch
    {
        UnauthorizedAccessException => ReadOnlyText,
        IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => DiskFullText, // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL
        _ => exception.Message
    };
}
