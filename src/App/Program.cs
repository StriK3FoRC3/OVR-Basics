// Program entry point. Command line:
//   (none)              start the app (single instance)
//   --selftest          run all self tests; report to stdout and to selftest-report.txt next to the exe; exit code 0 = all passed
//   --previews <dir>    render the preview PNGs into <dir> (see Previews.cs; later stages add theirs)
//   --steamvr           started by SteamVR: start like a normal start; stay silent when already running
//   --write-icon [path] write the app icon: a 256 px PNG or (path ends in .ico) a multi-size ICO (default: SteamVR/dashboard-icon.png next to the exe) and exit
//   --no-vr             start the normal app but never connect to SteamVR (smoke tests must not touch a live SteamVR)
//   --vr-check          connect to SteamVR without registering the manifest, exercise every OpenVR call the app makes, write vr-check.txt next to the exe; exit code 0 = no errors
//   --adb-check         one real read of the Quest controller batteries over ADB (setting ignored, never starts an adb server); prints the status and percents; exit code 0 = at least one value
//   --unregister-manifest <path>   connect (no overlays, no manifest add), RemoveApplicationManifest(path), write the result to stdout and vr-check.txt, exit
//   --unregister        same for this exe's own manifest (SteamVR\app.vrmanifest next to the exe), for uninstalling
using System.Runtime.InteropServices;

namespace OvrBasics;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [STAThread]
    private static int Main(string[] args)
    {
        var command = CommandLine.Parse(args);
        switch (command.Mode)
        {
            case CommandMode.SelfTest: return RunSelfTests();
            case CommandMode.Previews: return RunPreviews(command.Argument!);
            case CommandMode.WriteIcon: return WriteIcon(command.Argument ?? InterfaceStyle.LogoPath);
            case CommandMode.VrCheck: AttachParentConsole(); return VrCheck.Run();
            case CommandMode.AdbCheck: AttachParentConsole(); return AdbCheck.Run();
            case CommandMode.Unregister: AttachParentConsole(); return VrCheck.Unregister(command.Argument);
            case CommandMode.Invalid: AttachParentConsole(); Console.Error.WriteLine(command.Argument); return 2;
        }

        LitPattern.Randomize();
        using var instance = new Mutex(true, "Local\\StriK3.OVRBasics", out bool first);
        // A named event lets a second launch ask the running copy to show its window.
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\StriK3.OVRBasics.Show");
        if (!first)
        {
            if (!command.SteamVr) showSignal.Set();
            return 0;
        }
        // Portable: settings.json and icons live next to the exe. Once, while there is none yet, the old ones from %APPDATA% are copied (never moved).
        PortableMigration.Run(PortableMigration.OldFolder, AppContext.BaseDirectory);
        ApplicationConfiguration.Initialize();
        var window = new MainWindow(services: command.NoVr ? new AppServices(offline: true) : null);
        var listener = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => window.ShowFromSecondLaunch(), null, Timeout.Infinite, executeOnlyOnce: false);
        Application.Run(window);
        listener.Unregister(null);
        return 0;
    }

    /// <summary>The exe is a WinExe (no console): attach to the parent console when there is one, so stdout shows up in the shell. The report file is always written.</summary>
    private static void AttachParentConsole()
    {
        if (AttachConsole(-1)) Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
    }

    private static int RunSelfTests()
    {
        AttachParentConsole();
        var result = SelfTestRunner.RunAll();
        Console.WriteLine(result.Report);
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "selftest-report.txt"), result.Report); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("Could not write selftest-report.txt: " + exception.Message); }
        return result.Failed == 0 ? 0 : 1;
    }

    private static int WriteIcon(string path)
    {
        AttachParentConsole();
        if (IconTarget(path) is not { } target)
        {
            Console.Error.WriteLine("The icon can only be written as a .png or .ico file inside the app folder.");
            return 1;
        }
        try
        {
            if (target.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) AppIcon.WriteIco(target);
            else AppIcon.WritePng(target);
            Console.WriteLine(target);
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not write the icon: " + exception.Message);
            return 1;
        }
    }

    /// <summary>
    /// The full path for --write-icon: a .png or .ico file inside the app folder (a relative path counts from there), else null. The switch never writes anywhere else
    /// and never over the exe, its DLLs, the SteamVR manifests, settings.json (by extension) or the own icon images (the "icons" folder is refused).
    /// </summary>
    internal static string? IconTarget(string path)
    {
        string root = Path.GetFullPath(AppContext.BaseDirectory);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
        string full;
        try { full = Path.GetFullPath(path, root); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        bool inside = full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && full.IndexOf(':', 2) < 0;
        bool icon = full.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || full.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);
        return inside && icon && !InIconFolder(full[root.Length..]) ? full : null;
    }

    /// <summary>The first folder of the relative path is "icons" (any case; Windows ignores trailing dots and spaces in a name).</summary>
    private static bool InIconFolder(string relative)
    {
        int slash = relative.IndexOfAny(['\\', '/']);
        return slash >= 0 && relative[..slash].TrimEnd('.', ' ').Equals(SettingsFile.IconFolderName, StringComparison.OrdinalIgnoreCase);
    }

    private static int RunPreviews(string folder)
    {
        AttachParentConsole();
        try
        {
            foreach (string file in Previews.RenderAll(Path.GetFullPath(folder))) Console.WriteLine(file);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
