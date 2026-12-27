// Self tests: key combo text, button actions with fake sender/launcher, program validation. Never sends real input or starts a process.
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private sealed class FakeKeys : IKeySender
    {
        public readonly List<string> Sent = [];
        public bool Fail;
        public bool Send(KeyCombo combo, out string? error)
        {
            error = Fail ? "boom" : null;
            if (!Fail) Sent.Add(combo.Format());
            return !Fail;
        }
    }

    private sealed class FakePrograms : IProgramLauncher
    {
        public readonly List<string> Started = [];
        public bool Start(string path, string args, out string? error) { Started.Add(path + "|" + args); error = null; return true; }
    }

    private static void TestKeyComboText()
    {
        Check(KeyCombo.KeyNames.Count > 100, "Key table is filled");
        Check(KeyCombo.KeyNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() == KeyCombo.KeyNames.Count, "Key names are unique");
        foreach (string name in KeyCombo.KeyNames)
        {
            foreach (string text in new[] { name, "Ctrl+Shift+Alt+Win+" + name })
            {
                bool ok = KeyCombo.TryParse(text, out var combo);
                Check(ok, "Parses " + text);
                CheckEqual(combo.Format(), text, "Round trip " + text);
            }
        }
        Check(KeyCombo.TryParse(" control + esc ", out var alias), "Aliases parse");
        CheckEqual(alias.Format(), "Ctrl+Escape", "Alias canonical");
        Check(KeyCombo.TryParse("win+SHIFT+f13", out var mixed) && mixed.Format() == "Shift+Win+F13", "Order and case free");
        CheckEqual(new KeyCombo(true, false, false, false, 0x41).Format(), "Ctrl+A", "Format");
        CheckEqual(new KeyCombo(true, false, false, false, 0).Format(), "", "Format of no key");
        foreach (string bad in new[] { "", "   ", "Ctrl", "Ctrl+", "+A", "A+B", "Ctrl+Ctrl+A", "Nope", "Ctrl+Nope", "Ctrl+Shift", new string('A', 65), "Ctrl+" + new string(' ', 70) + "A" })
            Check(!KeyCombo.TryParse(bad, out _), "Rejects '" + bad.Trim() + "'");
        Check(!KeyCombo.TryParse(null, out _), "Rejects null");

        Check(KeyCombo.FromKeys(Keys.ControlKey | Keys.Control) is null, "Only Ctrl held");
        Check(KeyCombo.FromKeys(Keys.ShiftKey | Keys.Shift) is null, "Only Shift held");
        Check(KeyCombo.FromKeys(Keys.Menu | Keys.Alt) is null, "Only Alt held");
        Check(KeyCombo.FromKeys(Keys.None) is null, "No key");
        CheckEqual(KeyCombo.FromKeys(Keys.M | Keys.Control | Keys.Shift)?.Format(), "Ctrl+Shift+M", "Ctrl+Shift+M");
        CheckEqual(KeyCombo.FromKeys(Keys.F13)?.Format(), "F13", "F13");
        CheckEqual(KeyCombo.FromKeys(Keys.Alt | Keys.Return)?.Format(), "Alt+Enter", "Alt+Enter");
        CheckEqual(KeyCombo.FromKeys(Keys.MediaPlayPause)?.Format(), "MediaPlayPause", "Media key");
        Check(KeyCombo.FromKeys(Keys.LButton) is null, "Mouse button is no key");
        CheckEqual(Marshal.SizeOf<Win32KeySender.INPUT>(), 40, "INPUT is 40 bytes");
    }

    private static void TestWatchActions()
    {
        var keys = new FakeKeys();
        var programs = new FakePrograms();
        long time = 1000;
        var actions = new WatchActions(keys, programs, () => time);

        var combo = new WatchButton { Id = "k", Combo = "ctrl+shift+m" };
        var result = actions.Execute(combo);
        Check(result.Ok && !result.SettingsChanged, "Key combo ok");
        CheckEqual(string.Join(",", keys.Sent), "Ctrl+Shift+M", "Key combo sent");
        time += 200;
        Check(!actions.Execute(new WatchButton { Id = "k", Combo = "" }).Ok, "Empty combo is an error");
        time += 200;
        var bad = actions.Execute(new WatchButton { Id = "k", Combo = "Ctrl+" });
        CheckEqual(bad.Error, "No shortcut set. Pick one on the Hotkeys tab.", "Invalid combo message");

        time += 200;
        var program = new WatchButton { Id = "p", Kind = ButtonKind.Program, ProgramPath = "x", ProgramArgs = "y" };
        Check(actions.Execute(program).Ok, "Program ok");
        CheckEqual(programs.Started[0], "x|y", "Program started with args");

        keys.Sent.Clear();
        time += 200;
        var toggle = new WatchButton { Id = "t", Kind = ButtonKind.Toggle, Combo = "F1", OffCombo = "F2" };
        result = actions.Execute(toggle);
        Check(result.Ok && result.SettingsChanged && toggle.ToggleOn, "Toggle on");
        time += 200;
        result = actions.Execute(toggle);
        Check(result.Ok && result.SettingsChanged && !toggle.ToggleOn, "Toggle off");
        CheckEqual(string.Join(",", keys.Sent), "F1,F2", "On then off combo");

        keys.Sent.Clear();
        var same = new WatchButton { Id = "s", Kind = ButtonKind.Toggle, Combo = "F3" };
        time += 200; actions.Execute(same);
        time += 200; actions.Execute(same);
        CheckEqual(string.Join(",", keys.Sent), "F3,F3", "Empty off combo reuses combo");

        keys.Sent.Clear();
        var marker = new WatchButton { Id = "m", Kind = ButtonKind.Toggle };
        time += 200; result = actions.Execute(marker);
        Check(result.Ok && result.SettingsChanged && marker.ToggleOn && keys.Sent.Count == 0, "Toggle without combo is a marker");

        keys.Fail = true;
        time += 200; result = actions.Execute(toggle);
        Check(!result.Ok && !result.SettingsChanged && !toggle.ToggleOn && result.Error == "boom", "Failed toggle reverts");
        keys.Fail = false;

        keys.Sent.Clear();
        time += 200;
        var fast = new WatchButton { Id = "f", Combo = "A" };
        actions.Execute(fast);
        time += 100;
        Check(!actions.Execute(fast).Ok, "Second press within 150 ms is dropped");
        time += 50;
        Check(actions.Execute(fast).Ok, "Press after 150 ms works");
        CheckEqual(keys.Sent.Count, 2, "Only two sends");
        Check(actions.Execute(new WatchButton { Id = "other", Combo = "B" }).Ok, "Other button is not limited");
        Check(actions.Execute(new WatchButton { Id = null!, Combo = "C" }).Ok, "A null id does not throw");

        // The Test text of the Hotkeys tab says what happened (the toggle is read after the press).
        CheckEqual(AppServices.TestDoneText(new WatchButton { Label = "Shot", Combo = "ctrl+shift+m" }), "Sent Ctrl+Shift+M.", "Test text: a shortcut says what was sent, in the canonical form");
        CheckEqual(AppServices.TestDoneText(new WatchButton { Label = "Pad", Kind = ButtonKind.Program }), "Started \"Pad\".", "Test text: a program says it started");
        var lit = new WatchButton { Label = "Mic", Kind = ButtonKind.Toggle, Combo = "F1", OffCombo = "F2", ToggleOn = true };
        CheckEqual(AppServices.TestDoneText(lit), "Sent F1. \"Mic\" is now lit.", "Test text: a toggle that is lit sent the On shortcut");
        lit.ToggleOn = false;
        CheckEqual(AppServices.TestDoneText(lit), "Sent F2. \"Mic\" is now off.", "Test text: a toggle that is off sent the Off shortcut");
        lit.OffCombo = "";
        CheckEqual(AppServices.TestDoneText(lit), "Sent F1. \"Mic\" is now off.", "Test text: without an Off shortcut the On shortcut was sent");
    }

    /// <summary>Only paths that never inject: an unknown key and a closed sender are refused before anything is queued.</summary>
    private static void TestKeySenderSafety()
    {
        var sender = new Win32KeySender();
        try
        {
            Check(!sender.Send(new KeyCombo(true, false, false, false, 0x07), out string? unknown) && unknown is not null, "Unknown key is not queued");
            sender.Failed += _ => throw new InvalidOperationException("handler bug");
            bool contained = true;
            try { sender.RaiseFailed("x"); } catch (Exception) { contained = false; }
            Check(contained, "A throwing Failed handler cannot kill the worker");
        }
        finally { sender.Dispose(); }
        Check(!sender.Send(new KeyCombo(true, false, false, false, 0x41), out string? closed) && closed == "Key sender is closed", "A closed sender queues nothing");
        sender.Dispose(); // twice is fine
    }

    private static void TestProgramValidate()
    {
        string file = Path.Combine(Path.GetTempPath(), "ovrbasics-selftest-" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        File.WriteAllText(file, "x");
        try
        {
            Check(Win32ProgramLauncher.Validate(file, "", out _), "Existing file ok");
            Check(Win32ProgramLauncher.Validate("  " + file + "  ", "-a b", out _), "Trimmed path and args ok");
            Check(Win32ProgramLauncher.Validate("%TEMP%\\" + Path.GetFileName(file), "", out _), "Environment variable expanded");
            Check(Win32ProgramLauncher.Validate("http://example.com/a", "", out _), "http ok");
            Check(Win32ProgramLauncher.Validate("https://example.com/a?b=1", "", out _), "https ok");
            foreach (string bad in new[] { "", "   ", "file:///C:/Windows/notepad.exe", "javascript:alert(1)", "ms-settings:display", "ftp://example.com/a", "http://",
                "notepad.exe", @"sub\app.exe", @"\app.exe", @"\\server\share\app.exe", file + ".missing", "\"" + file + "\"", file + "\nx", new string('a', 600) })
                Check(!Win32ProgramLauncher.Validate(bad, "", out string? error) && !string.IsNullOrEmpty(error), "Rejects '" + (bad.Length > 40 ? bad[..40] : bad).Trim() + "'");
            string folder = Path.GetDirectoryName(file)!, name = Path.GetFileName(file);
            foreach (string bad in new[] { @"\??\" + file, @"\\?\" + file, @"\\.\" + file, @"\\?\UNC\server\share\app.exe", "//server/share/app.exe",
                file + ":stream", file + ".", folder + @"\.\" + name, folder + @"\..\" + Path.GetFileName(folder) + @"\" + name, folder + @"\\" + name,
                Path.Combine(folder, "CON"), Path.Combine(folder, "nul.txt"), Path.Combine(folder, "COM1 .exe"), Path.Combine(folder, "*.txt"),
                file[..2] + name, "mailto:a@example.com", "steam://run/1", "HTTP://" })
                Check(!Win32ProgramLauncher.Validate(bad, "", out string? error) && !string.IsNullOrEmpty(error), "Rejects path trick '" + bad.Replace(folder, "%TEMP%") + "'");
            Check(Win32ProgramLauncher.Validate(file.Replace('\\', '/'), "", out _), "Forward slashes ok");
            Check(Win32ProgramLauncher.Validate(file, "\"quoted arg\" --x", out _), "Quotes in args ok (no shell parses them)");
            Check(!Win32ProgramLauncher.Validate(file, "a\nb", out _), "Rejects control characters in args");
            Check(!Win32ProgramLauncher.Validate(file, new string('a', 1025), out _), "Rejects long args");
            Check(Win32ProgramLauncher.Validate(file, new string('a', 1024), out _), "Accepts 1024 char args");
        }
        finally { File.Delete(file); }
    }
}
