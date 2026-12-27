// The built-in icon set for watch buttons: a stable key (stored in the settings), a short display name and the GlassIcon that draws it.
namespace OvrBasics;

internal static class ButtonIcons
{
    internal readonly record struct Entry(string Key, string Name, GlassIcon Icon);

    private static readonly Entry[] Entries =
    [
        new("play", "Play", GlassIcon.Play),
        new("pause", "Pause", GlassIcon.Pause),
        new("play-pause", "Play / Pause", GlassIcon.PlayPause),
        new("stop", "Stop", GlassIcon.Stop),
        new("previous", "Previous", GlassIcon.Previous),
        new("next", "Next", GlassIcon.Next),
        new("record", "Record", GlassIcon.Record),
        new("music", "Music", GlassIcon.Music),
        new("volume-up", "Volume up", GlassIcon.VolumeUp),
        new("volume-down", "Volume down", GlassIcon.VolumeDown),
        new("volume-mute", "Mute", GlassIcon.VolumeMute),
        new("speaker", "Speaker", GlassIcon.Speaker),
        new("mic", "Mic", GlassIcon.Mic),
        new("mic-off", "Mic off", GlassIcon.MicOff),
        new("headphones", "Headphones", GlassIcon.Headphones),
        new("camera", "Camera", GlassIcon.Camera),
        new("video", "Video", GlassIcon.Video),
        new("window", "Window", GlassIcon.Window),
        new("keyboard", "Keyboard", GlassIcon.Keyboard),
        new("controller", "Controller", GlassIcon.Controller),
        new("vr-controller", "VR controller", GlassIcon.VrController),
        new("monitor", "Monitor", GlassIcon.Monitor),
        new("globe", "Web", GlassIcon.Globe),
        new("folder", "Folder", GlassIcon.Folder),
        new("chat", "Chat", GlassIcon.Chat),
        new("home", "Home", GlassIcon.Home),
        new("search", "Search", GlassIcon.Search),
        new("gear", "Settings", GlassIcon.Gear),
        new("power", "Power", GlassIcon.Power),
        new("lock", "Lock", GlassIcon.Lock),
        new("headset", "Headset", GlassIcon.Headset),
        new("tracker", "Tracker", GlassIcon.Tracker),
        new("recenter", "Recenter", GlassIcon.Target),
        new("eye", "Show", GlassIcon.Eye),
        new("eye-off", "Hide", GlassIcon.EyeOff),
        new("star", "Star", GlassIcon.Star),
        new("heart", "Heart", GlassIcon.Heart),
        new("bolt", "Bolt", GlassIcon.Bolt),
        new("bell", "Bell", GlassIcon.Bell),
        new("bell-off", "Bell off", GlassIcon.BellOff),
        new("sun", "Sun", GlassIcon.Sun),
        new("moon", "Moon", GlassIcon.Moon),
        new("clock", "Clock", GlassIcon.Clock),
        new("flag", "Flag", GlassIcon.Flag),
        new("pin", "Pin", GlassIcon.Pin),
        new("plus", "Plus", GlassIcon.Plus),
        new("minus", "Minus", GlassIcon.Minus),
        new("check", "Check", GlassIcon.Check),
        new("close", "Close", GlassIcon.Close),
        new("refresh", "Refresh", GlassIcon.Reset),
        new("undo", "Undo", GlassIcon.Undo),
        new("redo", "Redo", GlassIcon.Redo),
        new("save", "Save", GlassIcon.Save),
        new("trash", "Trash", GlassIcon.Trash),
        new("copy", "Copy", GlassIcon.Copy),
        new("arrow-left", "Left", GlassIcon.ArrowLeft),
        new("arrow-right", "Right", GlassIcon.ArrowRight),
        new("arrow-up", "Up", GlassIcon.ArrowUp),
        new("arrow-down", "Down", GlassIcon.ArrowDown),
    ];

    private static readonly Dictionary<string, Entry> ByKey = Entries.ToDictionary(e => e.Key, StringComparer.Ordinal);

    /// <summary>All built-in icons in display order.</summary>
    internal static IReadOnlyList<Entry> All => Entries;

    /// <summary>Finds the icon of a built-in key (exact, lower case). False for null, "", unknown keys and own images.</summary>
    internal static bool TryGet(string? key, out GlassIcon icon)
    {
        if (key is not null && ByKey.TryGetValue(key, out var entry)) { icon = entry.Icon; return true; }
        icon = default;
        return false;
    }

    internal static bool IsBuiltIn(string? key) => TryGet(key, out _);

    /// <summary>The display name of a built-in key, or "" when unknown.</summary>
    internal static string NameOf(string? key) => key is not null && ByKey.TryGetValue(key, out var entry) ? entry.Name : "";
}
