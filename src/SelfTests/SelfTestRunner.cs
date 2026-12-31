// Self-test runner: lightweight, no framework. A topic is a method that calls Check; a failed Check is recorded and the topic goes on, an exception fails the topic.
// To add a test: write a static method in a SelfTests.*.cs file and add it to Topics.
using System.Text;

namespace OvrBasics;

internal readonly record struct SelfTestResult(int Passed, int Failed, string Report);

internal static partial class SelfTestRunner
{
    private static int passed;
    private static readonly List<string> failures = [];

    /// <summary>One check: the condition and what it proves (shown when it fails).</summary>
    private static void Check(bool condition, string what)
    {
        if (condition) passed++;
        else failures.Add(what);
    }

    private static void CheckEqual<T>(T actual, T expected, string what) =>
        Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{what}: expected {expected}, got {actual}");

    private static readonly (string Name, Action Run)[] Topics =
    [
        ("InterfaceStyle", TestInterfaceStyle),
        ("LitPattern", TestLitPattern),
        ("Settings defaults and clamps", TestSettingsClamps),
        ("Settings cells and spans", TestSettingsCells),
        ("Settings file", TestSettingsFile),
        ("Settings debounce", TestSettingsDebounce),
        ("Own icon images: import", TestIconStoreImport),
        ("Own icon images: keys, load, list, cleanup", TestIconStoreFiles),
        ("Key combo text", TestKeyComboText),
        ("Watch actions", TestWatchActions),
        ("Program validation", TestProgramValidate),
        ("Key sender safety", TestKeySenderSafety),
        ("Watch model and render", TestWatchModel),
        ("Watch button icons", TestWatchIcons),
        ("Watch bend geometry", TestWatchBend),
        ("Watch pose validation", TestWatchPose),
        ("Watch battery chips", TestWatchBatteries),
        ("Shake detector", TestShakeDetector),
        ("Shake level and redraws", TestShakeLevel),
        ("Watch chips: number inside, lit", TestWatchChipsShake),
        ("Watch host without SteamVR", TestWatchHostIdle),
        ("Panel geometry", TestPanelGeometry),
        ("Look page geometry", TestLookPageGeometry),
        ("Panel steppers", TestPanelSteppers),
        ("Panel hex typing", TestPanelHex),
        ("Text editing model", TestTextEdit),
        ("Hex chips as text fields", TestPanelHexField),
        ("Button text fields", TestPanelTextFields),
        ("Text field safety and focus", TestPanelTextFieldSafety),
        ("Panel discard and tabs", TestPanelDiscardAndTabs),
        ("Panel switches and dimmed rows", TestPanelSwitchesAndDim),
        ("Panel hover, press bob, repeat", TestPanelMotion),
        ("Panel reset and app services", TestPanelResetAndEvents),
        ("Panel Settings page and footer", TestPanelSettingsPage),
        ("Panel Reset all settings", TestPanelResetAll),
        ("Tray settings, fixed window, mouse mapping", TestTraySettingsAndWindow),
        ("Panel lit pattern reroll", TestPanelLitReroll),
        ("Watch grid edits", TestWatchGridEdit),
        ("Watch grid buttons", TestWatchGridButtons),
        ("Panel layout page", TestPanelLayoutPage),
        ("Watch with no grid", TestNoGrid),
        ("Clock, Buttons and Battery size", TestPartSizes),
        ("Date position, sizes in the layout, palette centring", TestWatchSizes),
        ("Panel buttons page", TestPanelButtonsPage),
        ("Panel shortcut page", TestPanelShortcutPage),
        ("Panel button tiles", TestPanelButtonTiles),
        ("Panel Hotkeys tab: names, fields, editors", TestPanelHotkeyTab),
        ("Panel icon page", TestPanelIconPage),
        ("Panel Layout and Buttons geometry", TestPanelPagesGeometry),
        ("Wiring: services, watch, dashboard", TestWiringServices),
        ("Wiring: laser events", TestWiringPointer),
        ("Wiring: SteamVR keyboard answers", TestWiringKeyboard),
        ("Wiring: app manifest", TestWiringManifest),
        ("Command line and old manifest path", TestCommandLine),
        ("App version text", TestAppVersion),
        ("Hardening: panel typing and recording", TestHardeningPanel),
        ("Hardening: watch busy wiring, icon path", TestHardeningWiring),
        ("Button icons", TestButtonIcons),
        ("Portable: one-time copy, save errors", TestPortable),
        ("ADB battery: parser", TestAdbParser),
        ("ADB battery: protocol against a fake server", TestAdbProtocol),
        ("ADB battery: server start rule", TestAdbServerStart),
        ("ADB battery: worker, off switch, snapshot age", TestAdbMonitor),
        ("ADB battery: watch chips", TestAdbChips),
        ("ADB battery: settings", TestAdbSettings),
        ("ADB battery: settings card", TestAdbPanel),
    ];

    public static SelfTestResult RunAll()
    {
        var text = new StringBuilder();
        passed = 0;
        failures.Clear();
        // The tests run from the user's real app folder, right next to his real settings.json and icons: note them now, compare at the end.
        string realBefore = RealDataSnapshot(AppContext.BaseDirectory);
        // Never the real icons folder: pages that list or draw own images read this temp folder (made only by a test that imports into it).
        string icons = Path.Combine(Path.GetTempPath(), "ovrbasics-selftest-icons-" + Guid.NewGuid().ToString("N")[..8]);
        ButtonIconImages.Folder = icons;
        RunTopics(text);
        try { if (Directory.Exists(icons)) Directory.Delete(icons, recursive: true); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        int failedBefore = failures.Count;
        Check(RealDataSnapshot(AppContext.BaseDirectory) == realBefore, "Self tests leave the real settings alone");
        text.AppendLine($"{(failures.Count == failedBefore ? "PASS" : "FAIL")}  Self tests leave the real settings alone (settings.json and icons next to the exe)");
        foreach (string failure in failures) text.AppendLine("  failed: " + failure);
        text.AppendLine($"{passed} passed, {failures.Count} failed");
        return new SelfTestResult(passed, failures.Count, text.ToString());
    }

    private static void RunTopics(StringBuilder text)
    {
        foreach (var (name, run) in Topics)
        {
            int passedBefore = passed, failedBefore = failures.Count;
            long? savedClock = AppClock.TestNow;
            try { run(); }
            catch (Exception exception) { failures.Add($"{name}: threw {exception.GetType().Name}: {exception.Message}"); }
            finally { AppClock.TestNow = savedClock; }
            text.AppendLine($"{(failures.Count == failedBefore ? "PASS" : "FAIL")}  {name} ({passed - passedBefore} checks ok)");
        }
    }
}
