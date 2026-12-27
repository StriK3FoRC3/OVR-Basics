// CommandLine: the pure part of the argument parsing (see Program.cs for what each mode does).
namespace OvrBasics;

internal enum CommandMode { Run, SelfTest, Previews, WriteIcon, VrCheck, AdbCheck, Unregister, Invalid }

/// <param name="Argument">Previews: the folder. WriteIcon: the path (null = default). Unregister: the manifest path (null = this exe's own manifest).</param>
/// <param name="NoVr">Run: never connect to SteamVR (--no-vr).</param>
/// <param name="SteamVr">Run: started by SteamVR, stay silent when already running (--steamvr).</param>
internal sealed record CommandLine(CommandMode Mode, string? Argument = null, bool NoVr = false, bool SteamVr = false)
{
    public static CommandLine Parse(string[] args) => args switch
    {
        ["--selftest"] => new CommandLine(CommandMode.SelfTest),
        ["--previews", var folder] => new CommandLine(CommandMode.Previews, folder),
        ["--write-icon"] => new CommandLine(CommandMode.WriteIcon),
        ["--write-icon", var path] => new CommandLine(CommandMode.WriteIcon, path),
        ["--vr-check"] => new CommandLine(CommandMode.VrCheck),
        ["--adb-check"] => new CommandLine(CommandMode.AdbCheck),
        ["--unregister"] => new CommandLine(CommandMode.Unregister),
        ["--unregister-manifest", var manifest] when !string.IsNullOrWhiteSpace(manifest) => new CommandLine(CommandMode.Unregister, manifest),
        ["--unregister-manifest", ..] => new CommandLine(CommandMode.Invalid, "--unregister-manifest needs exactly one manifest path"),
        _ => new CommandLine(CommandMode.Run, null, args.Contains("--no-vr"), args.Contains("--steamvr")),
    };
}
