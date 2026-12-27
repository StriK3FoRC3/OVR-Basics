// Self tests: the portable app. The one-time copy from %APPDATA% (PortableMigration, temp folders only), the short save error texts,
// and the guard that the self tests never touch the real settings.json and icons folder next to the exe.
using System.Text;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    /// <summary>
    /// Name, size and last-write time of every "settings.json*" file directly in <paramref name="appFolder"/> and of every entry directly in its "icons" folder.
    /// Only reads the folder listing (never opens a file); never throws.
    /// </summary>
    internal static string RealDataSnapshot(string appFolder)
    {
        var text = new StringBuilder();
        static void Add(StringBuilder text, FileSystemInfo entry) =>
            text.Append(entry.Name).Append('|').Append(entry is FileInfo file ? file.Length : -1).Append('|').Append(entry.LastWriteTimeUtc.Ticks).Append('|').Append((int)entry.Attributes).Append('\n');
        try
        {
            var root = new DirectoryInfo(appFolder);
            if (root.Exists)
                foreach (var entry in root.EnumerateFileSystemInfos(SettingsFile.FileName + "*").OrderBy(e => e.Name, StringComparer.Ordinal)) Add(text, entry);
            text.Append("icons:\n");
            var icons = new DirectoryInfo(Path.Combine(appFolder, SettingsFile.IconFolderName));
            if (icons.Exists)
                foreach (var entry in icons.EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.Ordinal)) Add(text, entry);
        }
        catch (Exception exception) { text.Append("error: ").Append(exception.GetType().Name); }
        return text.ToString();
    }

    private static string PortableHex(int n) => (n.ToString("x4") + new string('c', 28))[..32];

    /// <summary>Name -> bytes and last-write time of the top files of a folder (or empty when it does not exist).</summary>
    private static Dictionary<string, (string Bytes, DateTime Time)> FileState(string folder) =>
        !Directory.Exists(folder) ? [] : Directory.GetFiles(folder).ToDictionary(path => Path.GetFileName(path)!, path => (Convert.ToBase64String(File.ReadAllBytes(path)), File.GetLastWriteTimeUtc(path)));

    private static bool SameState(Dictionary<string, (string Bytes, DateTime Time)> a, Dictionary<string, (string Bytes, DateTime Time)> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && other == pair.Value);

    private static void TestPortable()
    {
        string root = Folder("portable");
        try
        {
            TestPortableCopy(root);
            TestPortableNeverOverwrites(root);
            TestPortableOnlyOnce(root);
            TestPortableLimits(root);
            TestPortableLocked(root);
            TestPortableSaveErrors(root);
            TestPortableSnapshot(root);
        }
        finally
        {
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(root, recursive: true);
        }
    }

    private static void TestPortableCopy(string root)
    {
        string old = Path.Combine(root, "old"), app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        string appSettings = Path.Combine(app, "settings.json"), appIcons = Path.Combine(app, "icons"), oldIcons = Path.Combine(old, "icons");

        // Nothing to copy: no old folder, or bad folder names.
        Check(PortableMigration.Run(old, app) == default && !File.Exists(appSettings) && !Directory.Exists(appIcons), "A missing old folder does nothing");
        Check(PortableMigration.Run(null, app) == default && PortableMigration.Run(old, "") == default && PortableMigration.Run(@"rel\old", app) == default, "Bad folder names do nothing and do not throw");
        Directory.CreateDirectory(oldIcons);
        File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(1) + ".png"), [1, 2, 3]);
        Check(PortableMigration.Run(old, app) == default && !Directory.Exists(appIcons), "Old icons without an old settings.json: nothing is copied");

        // The real copy.
        File.WriteAllText(Path.Combine(old, "settings.json"), "{ \"WatchSizePercent\": 135 }");
        File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(2) + ".png"), [4, 5]);
        File.SetLastWriteTimeUtc(Path.Combine(oldIcons, PortableHex(2) + ".png"), new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc));
        foreach (string other in new[] { "notes.txt", PortableHex(3).ToUpperInvariant() + ".png", PortableHex(4) + ".png.bak", PortableHex(5)[..31] + ".png", PortableHex(6) + ".PNG" })
            File.WriteAllBytes(Path.Combine(oldIcons, other), [9]);
        File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(7) + ".png"), []); // empty: no image
        Directory.CreateDirectory(Path.Combine(oldIcons, PortableHex(8) + ".png")); // a folder with an image name
        Directory.CreateDirectory(Path.Combine(oldIcons, "sub"));
        File.WriteAllBytes(Path.Combine(oldIcons, "sub", PortableHex(9) + ".png"), [1]); // not top-level
        File.WriteAllBytes(Path.Combine(old, "settings.json.bad-20240101-000000"), [1]);
        var oldBefore = FileState(old);
        var oldIconsBefore = FileState(oldIcons);

        var result = PortableMigration.Run(old, app);
        Check(result.SettingsCopied && result.IconsCopied == 2, $"Copies settings.json and the 2 image files (got {result})");
        CheckEqual(File.ReadAllText(appSettings), "{ \"WatchSizePercent\": 135 }", "The copied settings.json has the old bytes");
        CheckEqual(new SettingsFile(appSettings).Load().WatchSizePercent, 135, "The copied settings load");
        CheckEqual(string.Join("|", Directory.GetFileSystemEntries(appIcons).Select(Path.GetFileName).Order(StringComparer.Ordinal)),
            PortableHex(1) + ".png|" + PortableHex(2) + ".png", "Only top-level 32 hex .png files are copied");
        Check(File.ReadAllBytes(Path.Combine(appIcons, PortableHex(2) + ".png")).SequenceEqual(new byte[] { 4, 5 }), "A copied image has the old bytes");
        CheckEqual(File.GetLastWriteTimeUtc(Path.Combine(appIcons, PortableHex(2) + ".png")), new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc), "A copied image keeps its time (order of the icon page)");
        Check(!File.Exists(Path.Combine(app, "settings.json.bad-20240101-000000")), "Old .bad copies are not copied");
        Check(SameState(FileState(old), oldBefore) && SameState(FileState(oldIcons), oldIconsBefore) && Directory.Exists(Path.Combine(oldIcons, "sub")), "The old files are unchanged (bytes and time), nothing is deleted");
        Check(Directory.GetFiles(app, "*.tmp", SearchOption.AllDirectories).Length == 0, "No temp file is left in the app folder");

        // A second run is a no-op, also when an image is missing again.
        File.Delete(Path.Combine(appIcons, PortableHex(1) + ".png"));
        var appBefore = FileState(app);
        Check(PortableMigration.Run(old, app) == default && SameState(FileState(app), appBefore) && !File.Exists(Path.Combine(appIcons, PortableHex(1) + ".png")), "A second run is a no-op");
    }

    private static void TestPortableNeverOverwrites(string root)
    {
        string old = Path.Combine(root, "old"), app = Path.Combine(root, "app2"); // the old folder of TestPortableCopy: settings.json and 2 images
        string appSettings = Path.Combine(app, "settings.json"), appIcons = Path.Combine(app, "icons");
        Directory.CreateDirectory(app);
        foreach (byte[] existing in new[] { Array.Empty<byte>(), "{ broken"u8.ToArray(), "{ \"WatchSizePercent\": 50 }"u8.ToArray() })
        {
            File.WriteAllBytes(appSettings, existing);
            var result = PortableMigration.Run(old, app);
            Check(result == default && File.ReadAllBytes(appSettings).SequenceEqual(existing) && !Directory.Exists(appIcons), $"An existing settings.json ({existing.Length} bytes) is never overwritten, no image copied");
        }
        File.Delete(appSettings);
        Directory.CreateDirectory(appSettings); // a folder named settings.json
        Check(PortableMigration.Run(old, app) == default && Directory.Exists(appSettings), "A folder named settings.json counts as existing");
        Directory.Delete(appSettings);

        // An image that is already there is kept.
        Directory.CreateDirectory(appIcons);
        File.WriteAllBytes(Path.Combine(appIcons, PortableHex(2) + ".png"), [7, 7, 7]);
        var result2 = PortableMigration.Run(old, app);
        Check(result2.SettingsCopied && result2.IconsCopied == 1, $"Copies the missing image only (got {result2})");
        Check(File.ReadAllBytes(Path.Combine(appIcons, PortableHex(2) + ".png")).SequenceEqual(new byte[] { 7, 7, 7 }), "An existing image is never overwritten");
    }

    /// <summary>After one good copy the old settings never come back: not after a reset (settings.json deleted), not after a broken file was moved to ".bad".</summary>
    private static void TestPortableOnlyOnce(string root)
    {
        string old = Path.Combine(root, "old8"), app = Path.Combine(root, "app8"), oldIcons = Path.Combine(old, "icons"), appIcons = Path.Combine(app, "icons");
        string appSettings = Path.Combine(app, "settings.json"), done = Path.Combine(app, PortableMigration.DoneFileName);
        Directory.CreateDirectory(oldIcons);
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(old, "settings.json"), "{ \"WatchSizePercent\": 135 }");
        File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(1) + ".png"), [1]);
        Check(PortableMigration.Run(old, app).SettingsCopied && File.Exists(done), "A good copy leaves the done file");
        CheckEqual(File.ReadAllText(done), PortableMigration.DoneText, "The done file says in easy words what happened");

        // A newer image the user added after the copy, used by the newer settings.
        File.WriteAllText(appSettings, "{ \"Buttons\": [ { \"Id\": \"b1\", \"Label\": \"A\", \"Icon\": \"file:" + PortableHex(2) + "\" } ] }");
        File.WriteAllBytes(Path.Combine(appIcons, PortableHex(2) + ".png"), [2]);
        File.Delete(appSettings); // a reset
        Check(PortableMigration.Run(old, app) == default && !File.Exists(appSettings), "Reset after the copy: the old settings do not come back");

        File.WriteAllText(appSettings, "{ broken");
        var file = new SettingsFile(appSettings);
        Check(!file.LoadFull().FromFile && !File.Exists(appSettings), "A broken settings.json is moved to .bad");
        Check(PortableMigration.Run(old, app) == default && !File.Exists(appSettings), "After a .bad move: the old settings do not come back");
        Check(new SettingsStore(file).CleanUpIcons() == 0 && File.Exists(Path.Combine(appIcons, PortableHex(2) + ".png")), "...so the clean-up deletes no newer image");

        // A broken old settings.json: copied once, moved to .bad once, never again (no new .bad file on every start).
        string app9 = Path.Combine(root, "app9"), old9 = Path.Combine(root, "old9");
        Directory.CreateDirectory(app9);
        Directory.CreateDirectory(old9);
        File.WriteAllText(Path.Combine(old9, "settings.json"), "{ broken");
        Check(PortableMigration.Run(old9, app9).SettingsCopied, "A broken old settings.json is copied as it is");
        new SettingsFile(Path.Combine(app9, "settings.json")).LoadFull();
        Check(PortableMigration.Run(old9, app9) == default && Directory.GetFiles(app9, "settings.json.bad-*").Length == 1, "...and not copied again after it was moved to .bad");

        // A done file alone (no settings.json) also stops the copy.
        string app10 = Path.Combine(root, "app10");
        Directory.CreateDirectory(app10);
        File.WriteAllText(Path.Combine(app10, PortableMigration.DoneFileName), "x");
        Check(PortableMigration.Run(old, app10) == default && Directory.GetFileSystemEntries(app10).Length == 1, "An existing done file: nothing is copied");
    }

    private static void TestPortableLimits(string root)
    {
        string old = Path.Combine(root, "old3"), app = Path.Combine(root, "app3"), oldIcons = Path.Combine(old, "icons"), appIcons = Path.Combine(app, "icons");
        Directory.CreateDirectory(oldIcons);
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(old, "settings.json"), "{}");
        for (int i = 0; i < ButtonIconStore.MaxStored + 1; i++) File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(100 + i) + ".png"), [1]);
        using (var big = File.Create(Path.Combine(oldIcons, PortableHex(1) + ".png"))) big.SetLength(ButtonIconStore.MaxStoredBytes + 1);
        File.SetLastWriteTimeUtc(Path.Combine(oldIcons, PortableHex(1) + ".png"), DateTime.UtcNow.AddDays(1)); // the newest: would be first
        bool linkMade = false;
        try
        {
            File.CreateSymbolicLink(Path.Combine(oldIcons, PortableHex(2) + ".png"), Path.Combine(oldIcons, PortableHex(100) + ".png"));
            linkMade = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { } // no right to make links (no Developer Mode): nothing to test
        var result = PortableMigration.Run(old, app);
        Check(result.SettingsCopied && result.IconsCopied == ButtonIconStore.MaxStored, $"At most {ButtonIconStore.MaxStored} images are copied (got {result})");
        Check(!File.Exists(Path.Combine(appIcons, PortableHex(1) + ".png")), "An image over 2 MB is skipped");
        Check(!linkMade || !File.Exists(Path.Combine(appIcons, PortableHex(2) + ".png")), "A link is skipped" + (linkMade ? "" : " (no link could be made here)"));

        // A settings.json over the size limit of loading (SettingsFile.MaxFileBytes) is not copied, and nothing else either.
        string old4 = Path.Combine(root, "old4"), app4 = Path.Combine(root, "app4");
        Directory.CreateDirectory(Path.Combine(old4, "icons"));
        Directory.CreateDirectory(app4);
        File.WriteAllBytes(Path.Combine(old4, "icons", PortableHex(1) + ".png"), [1]);
        using (var big = File.Create(Path.Combine(old4, "settings.json"))) big.SetLength(SettingsFile.MaxFileBytes + 1);
        Check(PortableMigration.Run(old4, app4) == default && Directory.GetFileSystemEntries(app4).Length == 0, "A too big old settings.json: nothing is copied");
        if (linkMade)
        {
            string old5 = Path.Combine(root, "old5"), app5 = Path.Combine(root, "app5");
            Directory.CreateDirectory(old5);
            Directory.CreateDirectory(app5);
            File.CreateSymbolicLink(Path.Combine(old5, "settings.json"), Path.Combine(old, "settings.json"));
            Check(PortableMigration.Run(old5, app5) == default && !File.Exists(Path.Combine(app5, "settings.json")), "A linked old settings.json is not copied");
        }
    }

    private static void TestPortableLocked(string root)
    {
        string old = Path.Combine(root, "old6"), app = Path.Combine(root, "app6"), oldIcons = Path.Combine(old, "icons"), appIcons = Path.Combine(app, "icons");
        Directory.CreateDirectory(oldIcons);
        Directory.CreateDirectory(app);
        string oldSettings = Path.Combine(old, "settings.json"), appSettings = Path.Combine(app, "settings.json");
        File.WriteAllText(oldSettings, "{}");
        File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(1) + ".png"), [1]);
        File.WriteAllBytes(Path.Combine(oldIcons, PortableHex(2) + ".png"), [2]);
        PortableMigration.Result result = default;
        bool threw = false;
        using (new FileStream(oldSettings, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(Path.Combine(oldIcons, PortableHex(2) + ".png"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try { result = PortableMigration.Run(old, app); }
            catch (Exception) { threw = true; }
        }
        Check(!threw && !result.SettingsCopied && !File.Exists(appSettings), "A locked old settings.json: no exception, nothing in place");
        Check(File.Exists(Path.Combine(appIcons, PortableHex(1) + ".png")) && !File.Exists(Path.Combine(appIcons, PortableHex(2) + ".png")), "A locked old image is skipped, the others are copied");
        Check(Directory.GetFiles(app, "*.tmp", SearchOption.AllDirectories).Length == 0, "No temp file is left after a failed copy");
        var again = PortableMigration.Run(old, app);
        Check(again.SettingsCopied && again.IconsCopied == 1 && File.Exists(appSettings), "The next start finishes a copy that was cut short");

        // An app folder that cannot be written: nothing throws, the old file stays.
        string app7 = Path.Combine(root, "app7");
        File.WriteAllText(app7, "a file, not a folder");
        threw = false;
        try { result = PortableMigration.Run(old, app7); }
        catch (Exception) { threw = true; }
        Check(!threw && result == default && File.Exists(oldSettings), "An app folder that cannot be written: no exception, old file kept");
    }

    private static void TestPortableSaveErrors(string root)
    {
        CheckEqual(SettingsStore.SaveErrorText(new UnauthorizedAccessException("Access to the path 'C:\\x' is denied.")), "The app folder is read-only.", "No access: a short text");
        CheckEqual(SettingsStore.SaveErrorText(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070))), "The disk is full.", "Disk full: a short text");
        CheckEqual(SettingsStore.SaveErrorText(new IOException("Other")), "Other", "Other IO errors keep the system text");

        string folder = Path.Combine(root, "readonly");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "settings.json");
        File.WriteAllText(path, "{ \"WatchSizePercent\": 90 }");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        long? savedClock = AppClock.TestNow;
        try
        {
            AppClock.TestNow = 50_000;
            var store = new SettingsStore(new SettingsFile(path));
            store.Current.WatchSizePercent = 120;
            store.MarkDirty();
            Check(!store.Flush() && store.Dirty, "A read-only settings.json: the save fails, the change stays pending");
            CheckEqual(store.LastError, SettingsStore.ReadOnlyText, "The panel shows the short read-only text");
            CheckEqual(store.Current.WatchSizePercent, 120, "The app keeps running with the changed settings");
            Check(File.ReadAllText(path).Contains("90") && !File.Exists(path + ".tmp"), "The read-only file is unchanged, no temp file left");
            File.SetAttributes(path, FileAttributes.Normal);
            Check(store.Flush() && store.LastError is null, "Writable again: the next save works and the text goes away");
        }
        finally
        {
            AppClock.TestNow = savedClock;
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    private static void TestPortableSnapshot(string root)
    {
        string app = Path.Combine(root, "snapshot");
        Directory.CreateDirectory(app);
        string empty = RealDataSnapshot(app);
        CheckEqual(RealDataSnapshot(app), empty, "Snapshot: the same folder gives the same text");
        File.WriteAllText(Path.Combine(app, "settings.json"), "{}");
        string withFile = RealDataSnapshot(app);
        Check(withFile != empty, "Snapshot: a new settings.json is seen");
        File.SetLastWriteTimeUtc(Path.Combine(app, "settings.json"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Check(RealDataSnapshot(app) != withFile, "Snapshot: a new time is seen");
        string before = RealDataSnapshot(app);
        Directory.CreateDirectory(Path.Combine(app, "icons"));
        File.WriteAllBytes(Path.Combine(app, "icons", PortableHex(1) + ".png"), [1]);
        Check(RealDataSnapshot(app) != before, "Snapshot: a new image is seen");
        before = RealDataSnapshot(app);
        File.WriteAllBytes(Path.Combine(app, "settings.json.tmp"), [1]);
        Check(RealDataSnapshot(app) != before, "Snapshot: a left temp file is seen");
        before = RealDataSnapshot(app);
        File.Delete(Path.Combine(app, "icons", PortableHex(1) + ".png"));
        Check(RealDataSnapshot(app) != before, "Snapshot: a deleted image is seen");
        before = RealDataSnapshot(app);
        var time = File.GetLastWriteTimeUtc(Path.Combine(app, "settings.json"));
        File.WriteAllText(Path.Combine(app, "settings.json"), "{ }");
        File.SetLastWriteTimeUtc(Path.Combine(app, "settings.json"), time);
        Check(RealDataSnapshot(app) != before, "Snapshot: a new size with the old time is seen");
        before = RealDataSnapshot(app);
        File.WriteAllText(Path.Combine(app, PortableMigration.DoneFileName), "x");
        Check(RealDataSnapshot(app) != before, "Snapshot: the done file of the one-time copy is seen");
        Check(RealDataSnapshot(Path.Combine(root, "missing")).Length > 0, "Snapshot of a missing folder does not throw");
    }
}
