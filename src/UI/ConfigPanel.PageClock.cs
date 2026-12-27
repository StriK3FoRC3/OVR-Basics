// ConfigPanel Look page, the "Clock and faces" card and the "Battery" card: what the info area of the watch shows. A row whose master switch is off is dimmed (design 5.10) and answers nothing.
namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private static string ClockFormatText(ClockFormat format) => format switch { ClockFormat.H24 => "24 hour", ClockFormat.H12 => "12 hour", _ => "System" };

    private void DrawClockAndFacesCard(Graphics g, Rectangle card)
    {
        Card(g, card, "Clock and faces", GlassIcon.Clock);
        bool time = S.ShowTime;
        SwitchRow(g, Row(card, 0), "Show time", S.ShowTime, () => Apply(() => S.ShowTime = !S.ShowTime));
        ChoiceRow(g, Row(card, 1), "Format", ClockFormatText(S.ClockFormat), () => Apply(() => S.ClockFormat = (ClockFormat)(((int)S.ClockFormat + 1) % 3)), enabled: time);
        SwitchRow(g, Row(card, 2), "Seconds", S.ShowSeconds, () => Apply(() => S.ShowSeconds = !S.ShowSeconds), enabled: time);
        SwitchRow(g, Row(card, 3), "Date", S.ShowDate, () => Apply(() => S.ShowDate = !S.ShowDate));
        SwitchRow(g, Row(card, 4), "Background", S.WatchPanelBackground, () => Apply(() => S.WatchPanelBackground = !S.WatchPanelBackground));
        SwitchRow(g, Row(card, 5), "Button faces", S.WatchButtonFaces, () => Apply(() => S.WatchButtonFaces = !S.WatchButtonFaces));
    }

    private void DrawBatteryCard(Graphics g, Rectangle card)
    {
        Card(g, card, "Battery", GlassIcon.Battery);
        bool battery = S.ShowBattery;
        SwitchRow(g, Row(card, 0), "Headset", S.BatteryHeadset, () => Apply(() => S.BatteryHeadset = !S.BatteryHeadset));
        SwitchRow(g, Row(card, 1), "Controllers", S.BatteryControllers, () => Apply(() => S.BatteryControllers = !S.BatteryControllers));
        SwitchRow(g, Row(card, 2), "Trackers", S.BatteryTrackers, () => Apply(() => S.BatteryTrackers = !S.BatteryTrackers));
        IntStepper(g, Row(card, 3), "Low at", () => S.LowBatteryPercent, v =>
        {
            S.LowBatteryPercent = v;
            S.CriticalBatteryPercent = Math.Clamp(S.CriticalBatteryPercent, 1, v);
        }, 5, 50, 5, PercentText, battery);
        IntStepper(g, Row(card, 4), "Critical at", () => S.CriticalBatteryPercent, v => S.CriticalBatteryPercent = v, 1, S.LowBatteryPercent, 1, PercentText, battery);
        SwitchRow(g, Row(card, 5), "Icons only", S.BatteryIconsOnly, () => Apply(() => S.BatteryIconsOnly = !S.BatteryIconsOnly), enabled: battery);
    }
}
