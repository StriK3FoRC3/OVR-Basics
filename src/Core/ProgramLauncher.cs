// ProgramLauncher: starts a program, opens a file or opens an http(s) link for a wrist button. Strict validation; never elevates; never throws.
using System.Diagnostics;

namespace OvrBasics;

internal interface IProgramLauncher
{
    bool Start(string path, string args, out string? error);
}

/// <summary>
/// Shortcuts (.lnk), scripts (.bat/.cmd/.ps1/.vbs) and documents are allowed on purpose: the path comes from the user's own settings
/// (same trust as the user account) and starting a shortcut is a normal use. Nothing is ever started with the "runas" verb; a target whose
/// own manifest asks for admin rights still shows the normal UAC prompt.
/// </summary>
internal sealed class Win32ProgramLauncher : IProgramLauncher
{
    public const int MaxArgs = WatchButton.MaxArgs;

    /// <summary>Legacy DOS device names: "C:\x\CON.txt" opens the console device, not a file.</summary>
    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM\u00B9", "COM\u00B2", "COM\u00B3",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"
    };

    /// <summary>Checks without starting anything. Accepts an existing file with a local drive path (C:\...), or an http/https URL.</summary>
    public static bool Validate(string path, string args, out string? error) => Check(path, args, out _, out _, out error);

    public bool Start(string path, string args, out string? error)
    {
        if (!Check(path, args, out string target, out string? folder, out error)) return false;
        try
        {
            // UseShellExecute with no Verb: runs as the current (non-elevated) user.
            // Links (folder == null) get no arguments: the browser's command line could read them as its own switches.
            using var process = Process.Start(new ProcessStartInfo
            {
                UseShellExecute = true,
                FileName = target,
                Arguments = folder is null ? "" : args.Trim(),
                WorkingDirectory = folder ?? ""
            });
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private static bool HasControlCharacter(string text) => text.Any(char.IsControl);

    private static bool Check(string? path, string? args, out string target, out string? folder, out string? error)
    {
        target = ""; folder = null; error = null;
        path = (path ?? "").Trim();
        args = (args ?? "").Trim();
        if (path.Length == 0) { error = "No program set. Pick one on the Hotkeys tab."; return false; }
        if (path.Length > WatchButton.MaxPath) { error = "Path is too long"; return false; }
        if (args.Length > MaxArgs) { error = "Arguments are too long"; return false; }
        if (HasControlCharacter(args)) { error = "Arguments contain control characters"; return false; }
        if (HasControlCharacter(path) || path.Contains('"')) { error = "Path contains quotes or control characters"; return false; }

        string expanded = Environment.ExpandEnvironmentVariables(path);
        if (expanded.Length > WatchButton.MaxPath || HasControlCharacter(expanded) || expanded.Contains('"'))
        { error = "Path contains quotes or control characters"; return false; }

        // Only "X:" drive paths count as files. UNC (\\server), device and NT paths (\\.\, \\?\, \??\) never get here, and they are no http(s) link either.
        if (expanded.Length >= 2 && char.IsAsciiLetter(expanded[0]) && expanded[1] == ':')
        {
            error = LocalPathProblem(expanded);
            if (error is not null) return false;
            if (!File.Exists(expanded)) { error = "File not found: " + expanded; return false; }
            target = expanded;
            folder = Path.GetDirectoryName(expanded);
            return true;
        }
        if (Uri.TryCreate(expanded, UriKind.Absolute, out var uri))
        {
            if ((uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0)
            {
                target = uri.AbsoluteUri;
                return true;
            }
            error = "Only http and https links are allowed";
            return false;
        }
        error = FullPathHint;
        return false;
    }

    private const string FullPathHint = "Use the full path of a file (like C:\\Tools\\app.exe) or an http/https link";

    /// <summary>
    /// Null when "X:\..." is a plain drive path, else the reason. Rejects drive-relative paths (C:x), alternate data streams (a ':' after the drive),
    /// wildcards, empty, "." and ".." parts, names ending in a dot or space (Windows silently strips those) and DOS device names.
    /// </summary>
    private static string? LocalPathProblem(string path)
    {
        if (path.Length < 4 || (path[2] != '\\' && path[2] != '/')) return FullPathHint;
        if (path.IndexOf(':', 2) >= 0) return "The path may not contain ':' after the drive";
        if (path.IndexOfAny(['*', '?', '<', '>', '|']) >= 0) return "The path contains wildcard characters";
        foreach (string part in path[3..].Split('\\', '/'))
        {
            if (part.Length == 0 || part[^1] is '.' or ' ') return "A folder or file name in the path is empty or ends with a dot or space";
            if (DeviceNames.Contains(part.Split('.')[0].TrimEnd(' '))) return "The path uses a reserved device name";
        }
        return null;
    }
}
