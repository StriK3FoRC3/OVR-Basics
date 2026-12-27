// PortableMigration: the one-time copy of settings.json and the own icon images from the old place (%APPDATA%\OVR Basics) into the app folder.
// Runs only while the app folder has no settings.json and no DoneFileName (written after the copy). The old files are only read, never changed or deleted; nothing in the app folder is
// ever overwritten (every copy goes through a temp file and a move without overwrite). Links are skipped. Nothing here throws.
namespace OvrBasics;

internal static class PortableMigration
{
    /// <summary>Where versions before the portable one kept settings.json and the "icons" folder.</summary>
    internal static string OldFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OVR Basics");

    /// <summary>What <see cref="Run"/> copied.</summary>
    internal readonly record struct Result(bool SettingsCopied, int IconsCopied);

    private const string TempSuffix = ".tmp";

    /// <summary>
    /// Written next to the copied settings.json: the copy is done for good. Without it, a settings.json that is later deleted (a reset) or moved
    /// to ".bad" would bring the old settings back on the next start, and the icon clean-up would then delete the images only the newer settings used.
    /// </summary>
    internal const string DoneFileName = "settings.json.copied-from-appdata.txt";
    internal const string DoneText = "OVR Basics copied your old settings from %APPDATA%\\OVR Basics to this folder once.\r\nWhile this file is here, it will not copy them again.\r\n";

    /// <summary>
    /// When <paramref name="appFolder"/>\settings.json does not exist (not even empty or broken), the copy was not done before (<see cref="DoneFileName"/>) and <paramref name="oldFolder"/>\settings.json does:
    /// copies the stored icon images (only top-level "32 hex.png" files, at most <see cref="ButtonIconStore.MaxStored"/>, each at most
    /// <see cref="ButtonIconStore.MaxStoredBytes"/>, no links; existing ones are kept) and then settings.json (at most <see cref="SettingsFile.MaxFileBytes"/>,
    /// the limit loading has). Settings last: a copy cut short is finished on the next start. Never throws.
    /// </summary>
    internal static Result Run(string? oldFolder, string? appFolder)
    {
        bool settingsCopied = false;
        int icons = 0;
        try
        {
            if (!IsFullPath(oldFolder) || !IsFullPath(appFolder)) return default;
            string target = Path.Combine(appFolder, SettingsFile.FileName);
            string done = Path.Combine(appFolder, DoneFileName);
            if (Path.Exists(target) || IsLink(target) || Path.Exists(done) || IsLink(done)) return default;
            var source = new FileInfo(Path.Combine(oldFolder, SettingsFile.FileName));
            if (!source.Exists || IsLink(source) || source.Length > SettingsFile.MaxFileBytes) return default;

            icons = CopyIcons(Path.Combine(oldFolder, SettingsFile.IconFolderName), Path.Combine(appFolder, SettingsFile.IconFolderName));
            settingsCopied = CopyFile(source, target, SettingsFile.MaxFileBytes);
            if (settingsCopied) WriteDoneFile(done);
        }
        catch (Exception) { }
        return new(settingsCopied, icons);
    }

    /// <summary>Never over an existing file. A failure only means the next start checks again (settings.json is there, so it copies nothing).</summary>
    private static void WriteDoneFile(string done)
    {
        try
        {
            using var file = new FileStream(done, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(System.Text.Encoding.UTF8.GetBytes(DoneText));
        }
        catch (Exception) { }
    }

    private static int CopyIcons(string oldIcons, string newIcons)
    {
        int copied = 0;
        try
        {
            var folder = new DirectoryInfo(oldIcons);
            if (!folder.Exists || IsLink(folder)) return 0;
            var files = folder.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = 0, MatchType = MatchType.Simple })
                .Where(file => ButtonIconStore.IsStoredName(file.Name) && !IsLink(file) && file.Length is >= 1 and <= ButtonIconStore.MaxStoredBytes)
                .OrderByDescending(file => file.LastWriteTimeUtc).ThenBy(file => file.Name, StringComparer.Ordinal) // the newest first, like the icon page
                .Take(ButtonIconStore.MaxStored).ToList();
            if (files.Count == 0) return 0;
            Directory.CreateDirectory(newIcons);
            foreach (var file in files)
            {
                string target = Path.Combine(newIcons, file.Name);
                if (Path.Exists(target) || IsLink(target)) continue;
                if (CopyFile(file, target, ButtonIconStore.MaxStoredBytes))
                {
                    copied++;
                    try { File.SetLastWriteTimeUtc(target, file.LastWriteTimeUtc); } // keeps the order of the icon page
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception) { }
        return copied;
    }

    /// <summary>Reads the source (at most <paramref name="maxBytes"/>) and writes it to a temp file next to the target, then moves it into place without overwrite.</summary>
    private static bool CopyFile(FileInfo source, string target, long maxBytes)
    {
        string temporary = target + "." + Guid.NewGuid().ToString("N") + TempSuffix;
        try
        {
            byte[] data;
            using (var stream = new FileStream(source.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length > maxBytes) return false; // checked again on the open file: it may have grown
                data = new byte[stream.Length];
                stream.ReadExactly(data);
            }
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(data);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: false);
            return true;
        }
        catch (Exception) { return false; }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception) { }
        }
    }

    private static bool IsFullPath([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? folder)
    {
        try { return !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder); }
        catch (ArgumentException) { return false; }
    }

    private static bool IsLink(FileSystemInfo info) => info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0;

    /// <summary>Also a link whose target is gone (Path.Exists follows the link and says false).</summary>
    private static bool IsLink(string path)
    {
        try { return new FileInfo(path).LinkTarget is not null; }
        catch (Exception) { return true; } // cannot tell: treat it as taken
    }
}
