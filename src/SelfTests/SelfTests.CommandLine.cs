// Self tests: command line parsing, the old-manifest path rule and the SteamVR session rule. Pure: nothing here connects to SteamVR.
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestCommandLine()
    {
        CheckEqual(CommandLine.Parse([]), new CommandLine(CommandMode.Run), "No arguments start the app");
        CheckEqual(CommandLine.Parse(["--no-vr"]), new CommandLine(CommandMode.Run, null, NoVr: true), "--no-vr starts the app offline");
        CheckEqual(CommandLine.Parse(["--steamvr", "--no-vr"]), new CommandLine(CommandMode.Run, null, NoVr: true, SteamVr: true), "--steamvr and --no-vr combine");
        CheckEqual(CommandLine.Parse(["--selftest"]).Mode, CommandMode.SelfTest, "--selftest");
        CheckEqual(CommandLine.Parse(["--previews", "x"]), new CommandLine(CommandMode.Previews, "x"), "--previews <dir>");
        CheckEqual(CommandLine.Parse(["--write-icon"]), new CommandLine(CommandMode.WriteIcon), "--write-icon without a path");
        CheckEqual(CommandLine.Parse(["--write-icon", "a.png"]), new CommandLine(CommandMode.WriteIcon, "a.png"), "--write-icon with a path");
        CheckEqual(CommandLine.Parse(["--write-icon", "app.ico"]), new CommandLine(CommandMode.WriteIcon, "app.ico"), "--write-icon with an .ico path");
        CheckEqual(CommandLine.Parse(["--vr-check"]).Mode, CommandMode.VrCheck, "--vr-check");
        CheckEqual(CommandLine.Parse(["--adb-check"]).Mode, CommandMode.AdbCheck, "--adb-check");
        CheckEqual(CommandLine.Parse(["--unregister"]), new CommandLine(CommandMode.Unregister), "--unregister = this exe's own manifest");
        CheckEqual(CommandLine.Parse(["--unregister-manifest", @"C:\a b\app.vrmanifest"]), new CommandLine(CommandMode.Unregister, @"C:\a b\app.vrmanifest"), "--unregister-manifest <path>");
        CheckEqual(CommandLine.Parse(["--unregister-manifest"]).Mode, CommandMode.Invalid, "--unregister-manifest without a path is refused");
        CheckEqual(CommandLine.Parse(["--unregister-manifest", "a", "b"]).Mode, CommandMode.Invalid, "--unregister-manifest with two paths is refused");
        CheckEqual(CommandLine.Parse(["--unregister-manifest", " "]).Mode, CommandMode.Invalid, "--unregister-manifest with a blank path is refused");

        // The old registration of the same app key: its manifest is SteamVR\app.vrmanifest in the old exe's folder.
        const string own = @"C:\New\OVR Basics.exe";
        CheckEqual(OpenVr.ManifestPathForBinary(@"C:\Old\bin\OVR Basics.exe"), @"C:\Old\bin\SteamVR\app.vrmanifest", "The manifest sits in SteamVR next to the exe");
        CheckEqual(OpenVr.StaleManifestPath(@"C:\Old\bin\OVR Basics.exe", own), @"C:\Old\bin\SteamVR\app.vrmanifest", "Another exe: its manifest is stale");
        CheckEqual(OpenVr.StaleManifestPath(@"C:\New\OVR Basics.exe", own), null, "The same exe: nothing to remove");
        CheckEqual(OpenVr.StaleManifestPath(@"c:\new\ovr basics.EXE", own), null, "The same exe in another letter case: nothing to remove");
        CheckEqual(OpenVr.StaleManifestPath(@"C:\New\.\sub\..\OVR Basics.exe", own), null, "The same exe through dots: nothing to remove");
        CheckEqual(OpenVr.StaleManifestPath(null, own), null, "No known binary: nothing to remove");
        CheckEqual(OpenVr.StaleManifestPath("", own), null, "Empty binary: nothing to remove");
        CheckEqual(OpenVr.StaleManifestPath(@"..\OVR Basics.exe", own), null, "A relative binary path cannot be placed: nothing to remove");
        CheckEqual(OpenVr.StaleManifestPath(@"C:\Old\OVR Basics.exe", null), null, "Own path unknown: nothing to remove");

        // The app must never start SteamVR: it joins as Background, and only a full session (vrserver + vrmonitor) counts as running.
        CheckEqual(OpenVr.ApplicationType, 3, "The app joins SteamVR as Background (Overlay and Utility would start SteamVR)");
        Check(OpenVr.IsSession(true, true) && !OpenVr.IsSession(true, false) && !OpenVr.IsSession(false, true) && !OpenVr.IsSession(false, false), "A bare vrserver without vrmonitor is not a SteamVR session");
    }
}
