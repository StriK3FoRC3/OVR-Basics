// KeyCombo: a keyboard shortcut (modifiers + one main key) with text parse/format and one key-name table. Pure; never throws.
using System.Windows.Forms;

namespace OvrBasics;

internal readonly record struct KeyCombo(bool Ctrl, bool Shift, bool Alt, bool Win, ushort VirtualKey)
{
    /// <summary>Longest text that is looked at.</summary>
    public const int MaxTextLength = 64;

    /// <summary>One entry of the key table: the canonical name, its virtual-key code and whether SendInput needs the extended flag.</summary>
    private readonly record struct KeyInfo(string Name, ushort Vk, bool Extended);

    private static readonly List<KeyInfo> Table = BuildTable();
    private static readonly Dictionary<string, ushort> ByName = BuildByName();
    private static readonly Dictionary<ushort, KeyInfo> ByVk = Table.ToDictionary(k => k.Vk);
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase) { ["Esc"] = "Escape" };

    /// <summary>All canonical key names, for a UI picker.</summary>
    public static IReadOnlyList<string> KeyNames { get; } = Table.Select(k => k.Name).ToArray();

    public static bool IsKnownKey(ushort virtualKey) => ByVk.ContainsKey(virtualKey);

    /// <summary>True when the key needs KEYEVENTF_EXTENDEDKEY.</summary>
    public static bool IsExtendedKey(ushort virtualKey) => ByVk.TryGetValue(virtualKey, out var info) && info.Extended;

    private static List<KeyInfo> BuildTable()
    {
        var list = new List<KeyInfo>();
        void Add(string name, int vk, bool extended = false) => list.Add(new KeyInfo(name, (ushort)vk, extended));
        for (char c = 'A'; c <= 'Z'; c++) Add(c.ToString(), c);
        for (char c = '0'; c <= '9'; c++) Add(c.ToString(), c);
        for (int i = 1; i <= 24; i++) Add("F" + i, 0x6F + i);
        Add("Space", 0x20); Add("Enter", 0x0D); Add("Tab", 0x09); Add("Escape", 0x1B); Add("Backspace", 0x08);
        Add("Delete", 0x2E, true); Add("Insert", 0x2D, true); Add("Home", 0x24, true); Add("End", 0x23, true);
        Add("PageUp", 0x21, true); Add("PageDown", 0x22, true);
        Add("Up", 0x26, true); Add("Down", 0x28, true); Add("Left", 0x25, true); Add("Right", 0x27, true);
        Add("PrintScreen", 0x2C, true); Add("Pause", 0x13); Add("CapsLock", 0x14); Add("NumLock", 0x90, true); Add("ScrollLock", 0x91);
        for (int i = 0; i <= 9; i++) Add("Num" + i, 0x60 + i);
        Add("NumMultiply", 0x6A); Add("NumAdd", 0x6B); Add("NumSubtract", 0x6D); Add("NumDecimal", 0x6E); Add("NumDivide", 0x6F, true);
        Add("Minus", 0xBD); Add("Plus", 0xBB); Add("Comma", 0xBC); Add("Period", 0xBE); Add("Semicolon", 0xBA); Add("Slash", 0xBF);
        Add("Backslash", 0xDC); Add("Backquote", 0xC0); Add("BracketLeft", 0xDB); Add("BracketRight", 0xDD); Add("Quote", 0xDE);
        Add("MediaPlayPause", 0xB3, true); Add("MediaNextTrack", 0xB0, true); Add("MediaPrevTrack", 0xB1, true); Add("MediaStop", 0xB2, true);
        Add("VolumeUp", 0xAF, true); Add("VolumeDown", 0xAE, true); Add("VolumeMute", 0xAD, true);
        Add("BrowserBack", 0xA6, true); Add("BrowserForward", 0xA7, true);
        return list;
    }

    private static Dictionary<string, ushort> BuildByName()
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in Table) map[key.Name] = key.Vk;
        return map;
    }

    /// <summary>
    /// "Ctrl+Shift+M": parts joined by '+', spaces around parts allowed, case-insensitive. Modifiers Ctrl|Control, Shift, Alt, Win in any order
    /// (each at most once) and exactly one main key from <see cref="KeyNames"/> (or "Esc"). Anything else, or text over 64 characters, is false.
    /// </summary>
    public static bool TryParse(string? text, out KeyCombo combo)
    {
        combo = default;
        if (text is null || text.Length == 0 || text.Length > MaxTextLength) return false;
        bool ctrl = false, shift = false, alt = false, win = false;
        ushort key = 0;
        foreach (string raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0) return false;
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            { if (ctrl) return false; ctrl = true; }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) { if (shift) return false; shift = true; }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) { if (alt) return false; alt = true; }
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase)) { if (win) return false; win = true; }
            else
            {
                if (key != 0) return false;
                if (Aliases.TryGetValue(part, out string? canonical)) part = canonical;
                if (!ByName.TryGetValue(part, out key)) return false;
            }
        }
        if (key == 0) return false;
        combo = new KeyCombo(ctrl, shift, alt, win, key);
        return true;
    }

    /// <summary>Canonical text, order Ctrl+Shift+Alt+Win+Key. An unknown key code gives "".</summary>
    public string Format()
    {
        if (!ByVk.TryGetValue(VirtualKey, out var info)) return "";
        return (Ctrl ? "Ctrl+" : "") + (Shift ? "Shift+" : "") + (Alt ? "Alt+" : "") + (Win ? "Win+" : "") + info.Name;
    }

    /// <summary>For a recorder: the combo of a key event's KeyData, or null while only modifier keys (or an unknown key) are held. Win is not part of KeyData.</summary>
    public static KeyCombo? FromKeys(Keys keyData)
    {
        int code = (int)(keyData & Keys.KeyCode);
        if (code <= 0 || code > ushort.MaxValue || !ByVk.ContainsKey((ushort)code)) return null;
        return new KeyCombo((keyData & Keys.Control) != 0, (keyData & Keys.Shift) != 0, (keyData & Keys.Alt) != 0, false, (ushort)code);
    }
}
