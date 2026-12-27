// AdbBattery: the data side of the optional "Battery over ADB" feature: the status, the immutable snapshot the worker publishes, and the pure parser of the headset's `dumpsys OVRRemoteService` text.
// SteamVR has no battery value for Meta Quest Pro controllers over Virtual Desktop; the headset knows it. The socket is in AdbClient.cs, the worker in AdbMonitor.cs.
namespace OvrBasics;

/// <summary>Why there are or are not controller values. Off = the feature is off, or its first read is still running.</summary>
internal enum AdbStatus { Off, Ok, NoAdb, NoHeadset, Unauthorized, NoValues }

/// <summary>One finished read: the percent of each controller (null = unknown), the status and the UTC time of the read. Never changed after it is made.</summary>
internal sealed record AdbSnapshot(int? Left, int? Right, AdbStatus Status, DateTime ReadUtc)
{
    /// <summary>A snapshot older than this counts as "no values".</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    public static AdbSnapshot Off { get; } = new(null, null, AdbStatus.Off, default);

    /// <summary>True while the values may be used: status Ok and read at most <see cref="MaxAge"/> before (or after) <paramref name="nowUtc"/>.</summary>
    public bool IsFresh(DateTime nowUtc) => Status == AdbStatus.Ok && (nowUtc - ReadUtc).Duration() <= MaxAge;

    /// <summary>The percent of this side when the snapshot is fresh and has one, else null.</summary>
    public int? For(ControllerRole role, DateTime nowUtc) => !IsFresh(nowUtc) ? null : role switch
    {
        ControllerRole.Left => Left,
        ControllerRole.Right => Right,
        _ => null
    };
}

/// <summary>Reads the controller percents out of the text of `dumpsys OVRRemoteService`. Pure, manual scanning (no regex), every line capped.</summary>
internal static class AdbParser
{
    /// <summary>A longer line is skipped.</summary>
    public const int MaxLineLength = 2000;
    private const string Marker = "Paired device:", TypeKey = ", Type:", BatteryKey = ", Battery:";

    /// <summary>Only lines that start with "Paired device:" count (the history lines with "battery=91" do not). The first Left and the first Right line with a percent of 0..100 win.</summary>
    public static (int? Left, int? Right) Parse(string? text)
    {
        int? left = null, right = null;
        if (string.IsNullOrEmpty(text)) return (null, null);
        int start = 0;
        while (start < text.Length && (left is null || right is null))
        {
            int end = text.IndexOf('\n', start);
            if (end < 0) end = text.Length;
            var line = text.AsSpan(start, end - start).Trim();
            start = end + 1;
            if (line.Length > MaxLineLength || !line.StartsWith(Marker, StringComparison.Ordinal)) continue;
            if (!ReadLine(line, out bool isLeft, out int percent)) continue;
            if (isLeft) left ??= percent;
            else right ??= percent;
        }
        return (left, right);
    }

    private static bool ReadLine(ReadOnlySpan<char> line, out bool isLeft, out int percent)
    {
        isLeft = false;
        percent = 0;
        var type = Field(line, TypeKey);
        if (type.Equals("Left", StringComparison.OrdinalIgnoreCase)) isLeft = true;
        else if (!type.Equals("Right", StringComparison.OrdinalIgnoreCase)) return false;
        var battery = Field(line, BatteryKey);
        if (battery.Length < 2 || battery.Length > 4 || battery[^1] != '%') return false;
        var digits = battery[..^1];
        foreach (char c in digits)
            if (c is < '0' or > '9') return false;
        return int.TryParse(digits, out percent) && percent is >= 0 and <= 100;
    }

    /// <summary>The text after <paramref name="key"/> up to the next comma, without the spaces around it (empty when the key is missing).</summary>
    private static ReadOnlySpan<char> Field(ReadOnlySpan<char> line, string key)
    {
        int at = line.IndexOf(key, StringComparison.Ordinal);
        if (at < 0) return default;
        var rest = line[(at + key.Length)..];
        int comma = rest.IndexOf(',');
        if (comma >= 0) rest = rest[..comma];
        return rest.Trim();
    }
}
