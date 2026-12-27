// WatchActions: what a wrist button press does (send a shortcut, start a program, flip a toggle). Pure logic over fakeable senders.
namespace OvrBasics;

internal readonly record struct ActionResult(bool Ok, string? Error, bool SettingsChanged);

internal sealed class WatchActions(IKeySender keys, IProgramLauncher programs, Func<long>? clock = null)
{
    /// <summary>The same button cannot run again within this many milliseconds.</summary>
    public const int MinRepeatMilliseconds = 150;

    private readonly Func<long> now = clock ?? (() => Environment.TickCount64);
    private readonly Dictionary<string, long> lastRun = [];

    public ActionResult Execute(WatchButton button)
    {
        long time = now();
        string id = button.Id ?? ""; // a null key would throw in the dictionary
        lock (lastRun) // the VR loop and the desktop UI may both press buttons
        {
            if (lastRun.TryGetValue(id, out long last) && time - last >= 0 && time - last < MinRepeatMilliseconds)
                return new ActionResult(false, "Pressed too fast", false);
            lastRun[id] = time;
        }

        switch (button.Kind)
        {
            case ButtonKind.KeyCombo:
                return Fail(SendText(button.Combo, required: true));
            case ButtonKind.Program:
                return programs.Start(button.ProgramPath, button.ProgramArgs, out string? programError)
                    ? new ActionResult(true, null, false)
                    : new ActionResult(false, programError ?? "Could not start the program", false);
            case ButtonKind.Toggle:
                bool on = !button.ToggleOn;
                string text = on || string.IsNullOrWhiteSpace(button.OffCombo) ? button.Combo : button.OffCombo;
                string? error = SendText(text, required: false);
                if (error is not null) return new ActionResult(false, error, false);
                button.ToggleOn = on;
                return new ActionResult(true, null, true);
            default:
                return new ActionResult(false, "Unknown button kind", false);
        }
    }

    private static ActionResult Fail(string? error) => error is null ? new ActionResult(true, null, false) : new ActionResult(false, error, false);

    /// <summary>Sends the combo text. Returns an error text or null. An empty text is an error only when required.</summary>
    private string? SendText(string? text, bool required)
    {
        if (string.IsNullOrWhiteSpace(text)) return required ? "No shortcut set. Pick one on the Hotkeys tab." : null;
        if (!KeyCombo.TryParse(text, out var combo)) return "No shortcut set. Pick one on the Hotkeys tab.";
        return keys.Send(combo, out string? error) ? null : error ?? "Could not send the shortcut";
    }
}
