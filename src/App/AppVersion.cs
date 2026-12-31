// The version the app shows next to its name.
using System.Reflection;

namespace OvrBasics;

/// <summary>
/// The version text of this build, written the way OVR Space Control writes it: "V0.2.1" for a release, "V0.2.1-dev V3" for the third local test build.
/// It comes from the informational version of the assembly, which the project file sets: "0.2.1", or "0.2.1-dev.3" when the project folder has dev-build.txt.
/// </summary>
internal static class AppVersion
{
    public static readonly string Text = Format(typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>"0.2.1" gives "V0.2.1"; "0.2.1-dev.3" gives "V0.2.1-dev V3"; build metadata after a "+" is dropped; nothing gives "".</summary>
    internal static string Format(string? informational)
    {
        string text = (informational ?? "").Trim();
        int metadata = text.IndexOf('+');
        if (metadata >= 0) text = text[..metadata];
        if (text.Length == 0) return "";
        const string mark = "-dev.";
        int dev = text.IndexOf(mark, StringComparison.Ordinal);
        return dev < 0 ? "V" + text : $"V{text[..dev]}-dev V{text[(dev + mark.Length)..]}";
    }
}
