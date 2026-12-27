// ConfigPanel page "Look" (one tab for the watch, clock and battery): a strip of Hand, Reset watch position and Reset look, and under it three cards: Watch, Clock and faces (PageClock.cs), Battery. No preview.
// Accent color and Start with SteamVR live on the Settings page (ConfigPanel.PageSettings.cs).
namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    /// <summary>The top strip of three tiles and the three cards under them: 360 wide, 10 apart (3 * 360 + 2 * 10 = 1100).</summary>
    internal const int LookColumnWidth = (ContentRight - ContentLeft - 2 * 10) / 3, LookCardTop = ContentTop + RowHeight + 12;
    internal static Rectangle LookTile(int column) => new(ContentLeft + column * (LookColumnWidth + 10), ContentTop, LookColumnWidth, RowHeight);
    internal static Rectangle LookCard(int column) => new(ContentLeft + column * (LookColumnWidth + 10), LookCardTop, LookColumnWidth, CardHeightFor(6));
    /// <summary>One muted line under the cards.</summary>
    /// <summary>The Watch card steppers are 164 wide (not 184) so "Transparency" fits next to them in a 332 px row.</summary>
    private const int WatchChipWidth = 164;
    internal static readonly Rectangle LookHint = new(ContentLeft + 4, LookCardTop + CardHeightFor(6) + 8, ContentRight - ContentLeft - 8, 34);

    /// <summary>"Start with SteamVR" (SteamVR's auto-launch of the app): the host reads and sets it; while SteamVR is not connected the row is dimmed and says Needs SteamVR.</summary>
    public Func<bool>? AutoLaunchGet { get; set; }
    public Action<bool>? AutoLaunchSet { get; set; }

    private bool resetLookArmed;
    private double resetLookUntil;

    private static string PercentText(int percent) => $"{percent}%";

    /// <summary>A stepper over an int setting: -/+ move it by <paramref name="step"/> inside min..max (clamped, the button at the limit goes dim).</summary>
    private void IntStepper(Graphics g, Rectangle tile, string label, Func<int> get, Action<int> set, int min, int max, int step, Func<int, string> text, bool enabled = true, int chipWidth = 0, int labelSize = ControlTextSize) =>
        StepperRow(g, tile, label, text(get()), dir => Apply(() => set(Math.Clamp(get() + dir * step, min, max))), get() <= min, get() >= max, enabled, chipWidth, labelSize);

    /// <summary>Hide at angle: Off, then 10 to 90 in steps of 5.</summary>
    internal static int NextHideAngle(int angle, int direction) =>
        direction > 0 ? (angle <= 0 ? 10 : Math.Min(90, angle + 5)) : (angle <= 10 ? 0 : angle - 5);

    private void DrawPageLook(Graphics g)
    {
        SegmentRow(g, LookTile(0), "Hand", ["Left", "Right"], (int)S.WatchHand, i => Apply(() => S.WatchHand = (WatchHand)i));
        ButtonTile(g, LookTile(1), "Reset watch position", () =>
        {
            ResetPoseRequested?.Invoke();
            ShowMessage(S.WatchHand == WatchHand.Left ? "Watch position reset (left hand)." : "Watch position reset (right hand).");
        }, GlassIcon.Move);
        ButtonTile(g, LookTile(2), resetLookArmed ? "Click again to reset" : "Reset look", ResetLookClicked, GlassIcon.Reset, destructive: true);

        var card = LookCard(0);
        Card(g, card, "Watch", GlassIcon.Wrist);
        IntStepper(g, Row(card, 0), "Size", () => S.WatchSizePercent, v => S.WatchSizePercent = v, 10, 250, 5, PercentText, chipWidth: WatchChipWidth);
        IntStepper(g, Row(card, 1), "Transparency", () => S.WatchTransparency, v =>
        {
            S.WatchTransparency = v;
            S.WatchPointedTransparency = WatchFade.LimitPointed(S.WatchPointedTransparency, v);
        }, 0, 90, 5, PercentText, chipWidth: WatchChipWidth);
        IntStepper(g, Row(card, 2), "When aimed", () => S.WatchPointedTransparency, v => S.WatchPointedTransparency = v, 0, S.WatchTransparency, 5, PercentText, chipWidth: WatchChipWidth);
        StepperRow(g, Row(card, 3), "Auto-hide", S.WatchHideAngle <= 0 ? "Off" : $"{S.WatchHideAngle}°",
            dir => Apply(() => S.WatchHideAngle = NextHideAngle(S.WatchHideAngle, dir)), S.WatchHideAngle <= 0, S.WatchHideAngle >= 90, chipWidth: WatchChipWidth);
        IntStepper(g, Row(card, 4), "Bend amount", () => S.WatchBendPercent, v => S.WatchBendPercent = v, 0, 100, 5, PercentText, chipWidth: WatchChipWidth);
        SegmentRow(g, Row(card, 5), "Bend way", ["Up-down", "Left-right"], (int)S.WatchBendAxis, i => Apply(() => S.WatchBendAxis = (WatchBendAxis)i));

        DrawClockAndFacesCard(g, LookCard(1));
        DrawBatteryCard(g, LookCard(2));
        Text(g, "Background: plates behind buttons, clock, battery. Faces: dark fill of each button.", LookHint, 18, InterfaceStyle.Muted, middle: true, minSize: 15);
    }

    /// <summary>Two steps: the first click arms the button for 4 seconds, the second restores the look.</summary>
    private void ResetLookClicked()
    {
        if (!resetLookArmed)
        {
            resetLookArmed = true;
            resetLookUntil = timeMs + 4000;
            ShowMessage("Click again: the Look tab and colors reset.");
            return;
        }
        resetLookArmed = false;
        Apply(RestoreLookDefaults);
        ShowMessage("The Look tab and colors are back to default.");
    }

    /// <summary>Puts every setting the Look tab edits (Hand and its three cards) and the two accent colors back to a fresh install's value. What other tabs edit (date position, part sizes, layout, buttons) and the watch pose stay.</summary>
    private void RestoreLookDefaults()
    {
        var fresh = new AppSettings();
        S.WatchHand = fresh.WatchHand;
        S.WatchSizePercent = fresh.WatchSizePercent;
        S.WatchTransparency = fresh.WatchTransparency;
        S.WatchPointedTransparency = fresh.WatchPointedTransparency;
        S.WatchHideAngle = fresh.WatchHideAngle;
        S.WatchBendPercent = fresh.WatchBendPercent;
        S.WatchBendAxis = fresh.WatchBendAxis;
        S.WatchPanelBackground = fresh.WatchPanelBackground;
        S.WatchButtonFaces = fresh.WatchButtonFaces;
        S.ShowTime = fresh.ShowTime;
        S.ClockFormat = fresh.ClockFormat;
        S.ShowSeconds = fresh.ShowSeconds;
        S.ShowDate = fresh.ShowDate;
        S.BatteryHeadset = fresh.BatteryHeadset;
        S.BatteryControllers = fresh.BatteryControllers;
        S.BatteryTrackers = fresh.BatteryTrackers;
        S.LowBatteryPercent = fresh.LowBatteryPercent;
        S.CriticalBatteryPercent = fresh.CriticalBatteryPercent;
        S.BatteryIconsOnly = fresh.BatteryIconsOnly;
        S.AccentColor1 = fresh.AccentColor1;
        S.AccentColor2 = fresh.AccentColor2;
    }
}
