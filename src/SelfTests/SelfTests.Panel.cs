// Self tests: config panel (geometry of every page, steppers, dependent values, hex typing, discard flow, tabs, switches, hover, press bob, hold repeat, reset look, app services).
using System.Drawing.Imaging;
using System.Reflection;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static readonly Rectangle PanelRect = new(0, 0, ConfigPanel.Width, ConfigPanel.Height);

    /// <summary>A fresh panel on the Look page, where most panel tests work. <see cref="StartedPanel"/> leaves it on the page the app starts on.</summary>
    private static ConfigPanel Panel(Action<AppSettings>? tweak = null)
    {
        var panel = StartedPanel(tweak);
        panel.ShowPage(PanelPage.Look);
        return panel;
    }

    /// <summary>A fresh panel exactly as the app shows it at the start.</summary>
    private static ConfigPanel StartedPanel(Action<AppSettings>? tweak = null)
    {
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        return Previews.NewPanel(tweak);
    }

    private static HitTarget? Find(ConfigPanel panel, string name) => panel.HitTargets.FirstOrDefault(t => t.Name == name);

    /// <summary>Press and release at the centre of the named target; false when there is no such target.</summary>
    private static bool Click(ConfigPanel panel, string name)
    {
        if (Find(panel, name) is not { } target) return false;
        var point = new PointF(target.Bounds.X + target.Bounds.Width / 2f, target.Bounds.Y + target.Bounds.Height / 2f);
        panel.PointerDown(point);
        panel.PointerUp(point);
        return true;
    }

    /// <summary>Opens the Accent color page the way a user does: Settings page, then the Accent color link.</summary>
    private static void OpenAccent(ConfigPanel panel)
    {
        panel.ShowPage(PanelPage.Settings);
        Click(panel, "link:Accent color");
    }

    private static ulong Hash(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            ulong hash = 14695981039346656037;
            var bytes = new byte[data.Stride];
            for (int y = 0; y < data.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, bytes, 0, data.Stride);
                foreach (byte b in bytes) hash = (hash ^ b) * 1099511628211;
            }
            return hash;
        }
        finally { bitmap.UnlockBits(data); }
    }

    /// <summary>Every scalar setting as text (to see which settings a click changed).</summary>
    private static Dictionary<string, string> Snapshot(AppSettings settings) => typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.PropertyType == typeof(bool) || p.PropertyType == typeof(int) || p.PropertyType.IsEnum)
        .ToDictionary(p => p.Name, p => p.GetValue(settings)?.ToString() ?? "");

    private static List<string> Changed(Dictionary<string, string> before, Dictionary<string, string> after) =>
        [.. before.Keys.Where(k => before[k] != after[k])];

    private static void TestPanelGeometry()
    {
        lock (ConfigPanel.TextOverflows) ConfigPanel.TextOverflows.Clear();
        var states = new List<(string Name, ConfigPanel Panel)>();
        void Add(string name, Action<ConfigPanel> prepare, Action<AppSettings>? tweak = null)
        {
            var panel = Panel(tweak);
            prepare(panel);
            states.Add((name, panel));
        }
        Add("Look", _ => { });
        Add("Look reset armed", p => Click(p, "button:Reset look"));
        Add("Look dimmed", p => p.ShowPage(PanelPage.Look), s => { s.ShowTime = false; s.ShowBattery = false; });
        Add("Layout", p => p.ShowPage(PanelPage.Layout));
        Add("Buttons", p => p.ShowPage(PanelPage.Buttons));
        Add("Settings", p => p.ShowPage(PanelPage.Settings));
        Add("Settings reset armed", p => { p.ShowPage(PanelPage.Settings); Click(p, "button:Reset all settings"); });
        Add("Settings all on", p => p.ShowPage(PanelPage.Settings), s => (s.CloseToTray, s.MinimizeToTray, s.StartMinimized) = (true, true, true));
        Add("Accent", p => OpenAccent(p));
        Add("Accent typing", p => { OpenAccent(p); Click(p, "hex:1"); });
        Add("Accent discard", p => { OpenAccent(p); p.SetPickedColor(0x123456); Click(p, "button:Cancel"); });
        foreach (var (name, panel) in states)
        {
            using (panel)
            {
                var picture = panel.Render();
                CheckEqual(picture.Size, new Size(1132, 780), $"{name}: the panel picture is 1132 x 780");
                var targets = panel.HitTargets;
                Check(targets.Count > 0, $"{name}: has hit targets");
                foreach (var card in panel.CardRects) Check(PanelRect.Contains(card), $"{name}: card {card} inside the panel");
                foreach (var t in targets)
                {
                    Check(PanelRect.Contains(t.Bounds), $"{name}: {t.Name} {t.Bounds} inside the panel");
                    Check(t.Bounds.Contains(Rectangle.Inflate(t.Shape, -t.Inset, -t.Inset)), $"{name}: {t.Name} shape inside its hit area");
                    if (!t.Card.IsEmpty) Check(t.Card.Contains(t.Bounds), $"{name}: {t.Name} {t.Bounds} inside its card {t.Card}");
                }
                for (int i = 0; i < targets.Count; i++)
                    for (int j = i + 1; j < targets.Count; j++)
                        Check(!targets[i].Bounds.IntersectsWith(targets[j].Bounds), $"{name}: {targets[i].Name} and {targets[j].Name} overlap");
                CheckEqual(targets.Count(t => t.Name.StartsWith("tab:")), panel.Page == PanelPage.Accent ? 4 : 3, $"{name}: the tabs answer (the lit one does not, except Settings on the Accent page)");
            }
        }
        lock (ConfigPanel.TextOverflows) Check(ConfigPanel.TextOverflows.Count == 0, "No fixed-size panel text is cut off: " + string.Join("; ", ConfigPanel.TextOverflows));
        CheckEqual(ConfigPanel.TabWidth, (1100 - 3 * 10) / 4, "Tab width");
        CheckEqual(ConfigPanel.TabWidth, 267, "Four tabs of 267 px");
        CheckEqual(ConfigPanel.TabBounds(3).Right, ConfigPanel.ContentRight - 2, "The fourth tab ends 2 px short of ContentRight (4 * 267 + 3 * 10 = 1098)");
        var watchCard = ConfigPanel.LookCard(0);
        CheckEqual(ConfigPanel.Row(watchCard, 1).Y - ConfigPanel.Row(watchCard, 0).Y, 66, "Row step 66");
        CheckEqual(ConfigPanel.Row(watchCard, 0).Height, 58, "Row height 58");
        CheckEqual(ConfigPanel.Row(watchCard, 0).Width, 332, "Row width 332 in a 360 card");
    }

    private static void TestLookPageGeometry()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Look);
        panel.Render();
        for (int i = 0; i < 3; i++)
        {
            CheckEqual(ConfigPanel.LookTile(i), new Rectangle(16 + i * 370, 126, 360, 58), $"Look strip tile {i}");
            CheckEqual(ConfigPanel.LookCard(i), new Rectangle(16 + i * 370, 196, 360, 466), $"Look card {i} sits under its tile");
            Check(panel.CardRects.Contains(ConfigPanel.LookCard(i)), $"Look card {i} is drawn");
        }
        CheckEqual(panel.CardRects.Count, 3, "The Look page draws three cards (no Preview card)");
        CheckEqual(ConfigPanel.LookHint, new Rectangle(20, 670, 1092, 34), "Look hint line under the cards");
        Check(Find(panel, "segment:Hand:Right") is not null, "Hand segment is in the strip");
        Check(Find(panel, "button:Reset watch position") is not null && Find(panel, "button:Reset look") is not null, "Both reset buttons are in the strip");
        Check(Find(panel, "tab:Clock & battery") is null, "There is no Clock & battery tab");

        panel.ShowPage(PanelPage.Accent);
        panel.Render();
        Check(panel.CardRects.Contains(ConfigPanel.AccentPreviewCard), "The Accent page still has its Preview card");
    }

    private static void TestPanelSteppers()
    {
        using var panel = Panel(s => { s.WatchSizePercent = 245; s.WatchBendPercent = 0; s.WatchTransparency = 20; s.WatchPointedTransparency = 20; });
        var s = panel.SettingsForTest;
        int changes = 0;
        panel.SettingsChanged += () => changes++;
        Check(Click(panel, "stepper:Size:+"), "Size + answers");
        CheckEqual(s.WatchSizePercent, 250, "Size 245 + 5 = 250");
        Check(Find(panel, "stepper:Size:+") is null, "Size + goes silent at 250");
        Check(Find(panel, "stepper:Size:-") is not null, "Size - still answers at 250");
        CheckEqual(changes, 1, "One change event for one click");
        s.WatchSizePercent = 10;
        panel.Invalidate();
        Check(Find(panel, "stepper:Size:-") is null, "Size - goes silent at 10");
        Check(Find(panel, "stepper:Bend amount:-") is null && Find(panel, "stepper:Bend amount:+") is not null, "Bend amount 0: only + answers");

        Check(Click(panel, "stepper:Transparency:-"), "Transparency - answers");
        CheckEqual(s.WatchTransparency, 15, "Transparency 15");
        CheckEqual(s.WatchPointedTransparency, 15, "Pointed at follows the lowered Transparency");
        for (int i = 0; i < 4; i++) Click(panel, "stepper:Transparency:+");
        CheckEqual(s.WatchTransparency, 35, "Transparency 35");
        CheckEqual(s.WatchPointedTransparency, 15, "Raising Transparency leaves Pointed at");
        s.WatchPointedTransparency = 35;
        panel.Invalidate();
        Check(Find(panel, "stepper:When aimed:+") is null, "When aimed + is silent at Transparency");
        Check(Find(panel, "stepper:Transparency:+") is not null, "Transparency + still answers at 35");

        s.WatchHideAngle = 0;
        panel.Invalidate();
        Check(Find(panel, "stepper:Auto-hide:-") is null, "Hide angle Off: - silent");
        Click(panel, "stepper:Auto-hide:+");
        CheckEqual(s.WatchHideAngle, 10, "Hide angle Off + = 10");
        Click(panel, "stepper:Auto-hide:-");
        CheckEqual(s.WatchHideAngle, 0, "Hide angle 10 - = Off");
        Click(panel, "button:Reset watch position");
        CheckEqual(panel.MessageForTest, "Watch position reset (left hand).", "Reset watch position names the left hand");
        s.WatchHand = WatchHand.Right;
        panel.Invalidate();
        Click(panel, "button:Reset watch position");
        CheckEqual(panel.MessageForTest, "Watch position reset (right hand).", "Reset watch position names the right hand");
        CheckEqual(ConfigPanel.NextHideAngle(90, 1), 90, "Hide angle clamps at 90");
        CheckEqual(ConfigPanel.NextHideAngle(60, -1), 55, "Hide angle steps by 5");

        s.LowBatteryPercent = 20;
        s.CriticalBatteryPercent = 18;
        panel.Invalidate();
        Click(panel, "stepper:Low at:-");
        CheckEqual(s.LowBatteryPercent, 15, "Low 15");
        CheckEqual(s.CriticalBatteryPercent, 15, "Critical follows the lowered Low");
        Check(Find(panel, "stepper:Critical at:+") is null, "Critical + silent at Low");
        s.LowBatteryPercent = 5;
        s.CriticalBatteryPercent = 1;
        panel.Invalidate();
        Check(Find(panel, "stepper:Low at:-") is null, "Low - silent at 5");
        Check(Find(panel, "stepper:Critical at:-") is null, "Critical - silent at 1");
        s.LowBatteryPercent = 50;
        panel.Invalidate();
        Check(Find(panel, "stepper:Low at:+") is null, "Low + silent at 50");
    }

    private static void TestPanelHex()
    {
        string?[] bad = [null, "", "#", "12", "12345", "1234567", "0xFF4689", "GGGGGG", "FF 4689", "#FF46890"];
        foreach (string? text in bad) Check(!HexColor.TryParse(text, out _), $"\"{text}\" is not a hex color");
        Check(HexColor.TryParse("#6000FF", out int a) && a == 0x6000FF, "#6000FF");
        Check(HexColor.TryParse("6000ff", out int b) && b == 0x6000FF, "lower case without #");
        Check(HexColor.TryParse("F0A", out int c) && c == 0xFF00AA, "3 digits double");
        Check(HexColor.TryParse(" #abc ", out int d) && d == 0xAABBCC, "white space around");
        CheckEqual(HexColor.Format(0x0A0B0C), "#0A0B0C", "Format pads to 6 digits");

        // Desktop typing.
        using var panel = Panel();
        var s = panel.SettingsForTest;
        OpenAccent(panel);
        CheckEqual(panel.Page, PanelPage.Accent, "The accent link opens the accent page");
        Check(!panel.KeyPress('a'), "A digit is not used while not typing");
        Click(panel, "hex:1");
        CheckEqual(panel.HexForTest, (true, "6000FF", true), "A click starts typing with the current code, all marked");
        panel.KeyPress('a');
        CheckEqual(panel.HexForTest, (true, "A", false), "The first digit replaces the marked code");
        panel.KeyDown(Keys.Control | Keys.A);
        CheckEqual(panel.HexForTest, (true, "A", true), "Ctrl+A marks all");
        panel.KeyDown(Keys.Back);
        CheckEqual(panel.HexForTest, (true, "", false), "Backspace on a marked code empties it");
        panel.KeyDown(Keys.Control | Keys.A);
        Check(!panel.HexForTest.Marked, "Ctrl+A marks nothing in an empty code");
        Click(panel, "hex:1");
        CheckEqual(panel.HexForTest, (true, "", false), "A click on the typed chip does not restart");
        foreach (char key in "abc") panel.KeyPress(key);
        Click(panel, "hex:1");
        CheckEqual((panel.HexForTest, s.AccentColor1), ((true, "ABC", false), InterfaceStyle.DefaultAccentRgb), "A click on the typed chip only places the caret and applies nothing");
        panel.KeyDown(Keys.Control | Keys.A);
        panel.KeyDown(Keys.Delete);
        CheckEqual(panel.HexForTest, (true, "", false), "Delete on a marked code empties it");
        foreach (char key in "abc") panel.KeyPress(key);
        panel.ClipboardText = () => "nope";
        panel.KeyDown(Keys.Control | Keys.V);
        CheckEqual(panel.HexForTest, (true, "ABC", false), "Ctrl+V without a colour changes nothing");
        Check(panel.KeyDown(Keys.Return), "Enter is used while typing");
        CheckEqual(s.AccentColor1, 0xAABBCC, "3 digits applied (doubled)");
        Click(panel, "hex:2");
        foreach (char key in "12zz34") panel.KeyPress(key);
        panel.KeyDown(Keys.Back);
        panel.KeyDown(Keys.Return);
        CheckEqual(s.AccentColor2, 0x112233, "1234 minus Backspace = 123, doubled; the letters z are ignored");
        Click(panel, "hex:1");
        foreach (char key in "12345") panel.KeyPress(key);
        panel.KeyDown(Keys.Return);
        CheckEqual(s.AccentColor1, 0xAABBCC, "5 digits: colour unchanged");
        Check(panel.MessageForTest == ConfigPanel.HexNeedsDigits, "5 digits: the message line says 3 or 6 digits");
        for (int i = 0; i < 50; i++) panel.Tick(.25);
        Check(panel.MessageForTest == ConfigPanel.HexNeedsDigits, "An error message does not expire");
        panel.ShowMessage("hint");
        CheckEqual(panel.MessageForTest, "hint", "The next message replaces an error");
        panel.ShowMessage("bad", error: true);
        panel.ShowPage(PanelPage.Settings);
        Check(panel.MessageForTest is null, "A page change clears an error message");
        OpenAccent(panel);
        Click(panel, "hex:1");
        foreach (char key in "1234567") panel.KeyPress(key);
        panel.KeyDown(Keys.Escape);
        CheckEqual(s.AccentColor1, 0xAABBCC, "Escape cancels typing");
        Click(panel, "hex:1");
        panel.KeyDown(Keys.Return);
        CheckEqual(s.AccentColor1, 0xAABBCC, "Enter with the untouched code keeps the colour");
        Click(panel, "hex:1");
        panel.ClipboardText = () => "#ff4689";
        panel.KeyDown(Keys.Control | Keys.V);
        panel.KeyDown(Keys.Return);
        CheckEqual(s.AccentColor1, 0xFF4689, "Ctrl+V pastes a hex colour");

        // Ctrl+C: the picked colour's code, or the typed code while typing; always with "#". The test never touches the real clipboard.
        string? copied = null;
        panel.CopyToClipboard = text => { copied = text; return true; };
        Check(panel.KeyDown(Keys.Control | Keys.C) && copied == "#FF4689", "Ctrl+C copies the picked colour's code");
        CheckEqual(panel.MessageForTest, "Copied #FF4689.", "Ctrl+C says what it copied");
        Click(panel, "hex:1");
        copied = null;
        panel.KeyDown(Keys.Control | Keys.C);
        Check(copied == "#FF4689" && panel.HexForTest == (true, "FF4689", true), "Ctrl+C while typing copies the code and keeps the selection");
        foreach (char key in "12a") panel.KeyPress(key);
        panel.KeyDown(Keys.Control | Keys.C);
        Check(copied == "#12A", "Ctrl+C copies the typed digits");
        panel.KeyDown(Keys.Control | Keys.Back);
        copied = null;
        panel.KeyDown(Keys.Control | Keys.C);
        Check(copied is null, "Ctrl+C copies nothing from an empty code");
        panel.KeyDown(Keys.Escape);
        panel.CopyToClipboard = _ => false;
        panel.KeyDown(Keys.Control | Keys.C);
        CheckEqual(panel.MessageForTest, ConfigPanel.HexCopyFailed, "A failed copy says so");
        panel.ShowMessage(null);

        // The edit chooser picks which colour the sliders change.
        Click(panel, "segment:Edit:Color 2");
        var slider = Find(panel, "slider:Red")!;
        panel.PointerDown(new PointF(slider.Bounds.Right - 1, slider.Bounds.Y + 5));
        panel.PointerUp(new PointF(slider.Bounds.Right - 1, slider.Bounds.Y + 5));
        CheckEqual((s.AccentColor2 >> 16) & 255, 255, "Red slider at its end = 255 for Color 2");
        CheckEqual(s.AccentColor1, 0xFF4689, "Color 1 untouched");
        panel.PointerDown(new PointF(slider.Bounds.X + 40, slider.Bounds.Y + 5));
        panel.PointerMove(new PointF(slider.Bounds.X - 100, slider.Bounds.Y + 400)); // dragging outside the track still clamps
        panel.PointerUp(new PointF(slider.Bounds.X - 100, slider.Bounds.Y + 400));
        CheckEqual((s.AccentColor2 >> 16) & 255, 0, "Dragging past the start clamps at 0");

        // The slider target: the whole row height, and the thumb at both ends is inside it.
        var track = ConfigPanel.SliderTrack(ConfigPanel.Row(ConfigPanel.AccentColorCard, 1));
        var row = ConfigPanel.Row(ConfigPanel.AccentColorCard, 1);
        CheckEqual(Find(panel, "slider:Red")!.Bounds, new Rectangle(track.X - 13, row.Y, track.Width + 26, row.Height), "Red slider target");
        var past = new PointF(track.Right + 12, row.Bottom - 1);
        panel.PointerDown(past);
        panel.PointerUp(past);
        CheckEqual((s.AccentColor2 >> 16) & 255, 255, "A press on the thumb's outer half at the end = 255");
        past = new PointF(track.X - 13, row.Y);
        panel.PointerDown(past);
        panel.PointerUp(past);
        CheckEqual((s.AccentColor2 >> 16) & 255, 0, "A press on the thumb's outer half at the start = 0");

        // A typed code is not lost: Save and the Color 1 / Color 2 chooser apply it first.
        using var typed = Panel();
        OpenAccent(typed);
        Click(typed, "hex:1");
        foreach (char key in "12AB56") typed.KeyPress(key);
        Click(typed, "segment:Edit:Color 2");
        CheckEqual((typed.SettingsForTest.AccentColor1, typed.SettingsForTest.AccentColor2), (0x12AB56, InterfaceStyle.DefaultAccent2Rgb), "Typed code, then Color 2: applied to Color 1");
        Click(typed, "hex:2");
        foreach (char key in "654321") typed.KeyPress(key);
        Click(typed, "button:Save");
        CheckEqual((typed.Page, typed.SettingsForTest.AccentColor2), (PanelPage.Settings, 0x654321), "Typed code, then Save: applied");
        OpenAccent(typed);
        Click(typed, "hex:1");
        foreach (char key in "12") typed.KeyPress(key);
        Click(typed, "button:Save");
        CheckEqual((typed.Page, typed.MessageForTest, typed.SettingsForTest.AccentColor1), (PanelPage.Accent, ConfigPanel.HexNeedsDigits, 0x12AB56), "2 digits, then Save: stays on the page with the message");
        Click(typed, "hex:1");
        Click(typed, "button:Save");
        CheckEqual(typed.Page, PanelPage.Settings, "Untouched code, then Save: leaves");
        OpenAccent(typed);
        Click(typed, "hex:1");
        foreach (char key in "ABCDEF") typed.KeyPress(key);
        Click(typed, "hex:2");
        CheckEqual((typed.SettingsForTest.AccentColor1, typed.SettingsForTest.AccentColor2), (0xABCDEF, 0x654321), "Typed code, then the other hex chip: applied to Color 1");

        // An untouched code is no change; a slider used while typing is not overwritten.
        using var untouched = Panel();
        OpenAccent(untouched);
        Click(untouched, "hex:1");
        untouched.KeyDown(Keys.Return);
        Click(untouched, "button:Cancel");
        CheckEqual(untouched.Page, PanelPage.Settings, "Untouched code + Enter, then Cancel: leaves without the question");
        OpenAccent(untouched);
        Click(untouched, "hex:1");
        var red = Find(untouched, "slider:Red")!;
        var end = new PointF(red.Bounds.Right - 1, red.Bounds.Y + 5);
        untouched.PointerDown(end);
        untouched.PointerUp(end);
        Check(!untouched.HexForTest.Typing, "A slider press ends typing");
        Click(untouched, "button:Save");
        CheckEqual((untouched.Page, untouched.SettingsForTest.AccentColor1), (PanelPage.Settings, InterfaceStyle.DefaultAccentRgb | 0xFF0000), "The slider change survives Save");

        // A press on empty space ends typing like any control (a complete code is applied); Cancel drops a typed code.
        OpenAccent(untouched);
        Click(untouched, "hex:1");
        foreach (char key in "0A0B0C") untouched.KeyPress(key);
        var empty = new PointF(600, 650);
        untouched.PointerDown(empty);
        untouched.PointerUp(empty);
        Check(!untouched.HexForTest.Typing && untouched.SettingsForTest.AccentColor1 == 0x0A0B0C, "A press on empty space ends typing and applies the code");
        Click(untouched, "button:Save");
        OpenAccent(untouched);
        Click(untouched, "hex:1");
        foreach (char key in "112233") untouched.KeyPress(key);
        Click(untouched, "button:Cancel");
        CheckEqual((untouched.Page, untouched.SettingsForTest.AccentColor1), (PanelPage.Settings, 0x0A0B0C), "Typed code, then Cancel: dropped, leaves without the question");

        // VR typing: the request, the answer, a bad answer, no keyboard.
        using var vr = Panel();
        OpenAccent(vr);
        TextRequest? seen = null;
        vr.TextInputRequested += request => seen = request;
        var chip = Find(vr, "hex:1")!;
        var centre = new PointF(chip.Bounds.X + 5, chip.Bounds.Y + 5);
        vr.PointerDown(centre, inVr: true);
        vr.PointerUp(centre);
        Check(seen is { MaxLength: 7, Current: "6000FF" }, "A VR press on a hex chip asks for the SteamVR keyboard (6000FF, 7 characters)");
        CheckEqual(vr.HexForTest, (true, "", false), "VR typing starts empty and unmarked");
        Check(!vr.KeyPress('a'), "Desktop keys do nothing while the SteamVR keyboard is open");
        vr.SubmitText("FF4689");
        CheckEqual(vr.SettingsForTest.AccentColor1, 0xFF4689, "SubmitText applies a hex colour");
        vr.PointerDown(centre, inVr: true);
        vr.PointerUp(centre);
        vr.SubmitText("hello");
        CheckEqual(vr.SettingsForTest.AccentColor1, 0xFF4689, "SubmitText with a bad text changes nothing");
        Check(vr.MessageForTest == ConfigPanel.HexNotAColor, "A bad text shows the message");
        vr.PointerDown(centre, inVr: true);
        vr.PointerUp(centre);
        vr.SubmitText(null);
        CheckEqual(vr.SettingsForTest.AccentColor1, 0xFF4689, "A keyboard closed without text changes nothing");
        using var none = Panel();
        OpenAccent(none);
        var noneChip = Find(none, "hex:1")!;
        none.PointerDown(new PointF(noneChip.Bounds.X + 5, noneChip.Bounds.Y + 5), inVr: true);
        none.PointerUp(new PointF(noneChip.Bounds.X + 5, noneChip.Bounds.Y + 5));
        Check(none.MessageForTest == ConfigPanel.HexKeyboardFailed, "No keyboard host: the retry message shows");
    }

    private static void TestPanelDiscardAndTabs()
    {
        using var panel = Panel();
        var s = panel.SettingsForTest;
        OpenAccent(panel);
        // Cancel without a change closes at once.
        Click(panel, "button:Cancel");
        CheckEqual(panel.Page, PanelPage.Settings, "Cancel without a change returns to Settings");
        OpenAccent(panel);
        panel.SetPickedColor(0x00AA55);
        Click(panel, "segment:Edit:Color 2");
        panel.SetPickedColor(0x112233);
        Click(panel, "button:Cancel");
        CheckEqual(panel.Page, PanelPage.Accent, "Cancel after a change asks first");
        Check(Find(panel, "button:Discard") is not null && Find(panel, "button:Keep editing") is not null, "The question has Discard and Keep editing");
        Check(Find(panel, "slider:Red") is null && Find(panel, "hex:1") is null && Find(panel, "switch:Animated") is null, "While the question is open the page does not answer");
        Check(Find(panel, "button:Discard")!.Destructive, "Discard is destructive (red hover)");
        Click(panel, "button:Keep editing");
        Check(Find(panel, "slider:Red") is not null, "Keep editing brings the page back");
        CheckEqual(s.AccentColor1, 0x00AA55, "Keep editing keeps the colours");
        Click(panel, "button:Cancel");
        Click(panel, "button:Discard");
        CheckEqual(panel.Page, PanelPage.Settings, "Discard returns to Settings");
        CheckEqual(s.AccentColor1, InterfaceStyle.DefaultAccentRgb, "Discard restores Color 1");
        CheckEqual(s.AccentColor2, InterfaceStyle.DefaultAccent2Rgb, "Discard restores Color 2");
        // Save keeps.
        OpenAccent(panel);
        panel.SetPickedColor(0x00AA55);
        Click(panel, "button:Save");
        CheckEqual(panel.Page, PanelPage.Settings, "Save returns to Settings");
        CheckEqual(s.AccentColor1, 0x00AA55, "Save keeps the colour");
        // Animated and Speed live on the Settings page only: the accent page has neither, and the colours still Cancel / Save.
        OpenAccent(panel);
        Check(Find(panel, "switch:Animated") is null && Find(panel, "choice:Speed") is null, "The accent page has no Animated and Speed rows");
        Check(Find(panel, "button:Cancel") is not null && Find(panel, "button:Save") is not null, "The accent page has Cancel and Save");
        panel.SetPickedColor(0x010203);
        Click(panel, "button:Cancel");
        Click(panel, "button:Discard");
        CheckEqual(s.AccentColor1, 0x00AA55, "Discard on the shortened accent page restores the saved colour");
        // Escape = Cancel on the accent page.
        OpenAccent(panel);
        panel.SetPickedColor(0x777777);
        Check(panel.KeyDown(Keys.Escape), "Escape is used on the accent page");
        Check(Find(panel, "button:Discard") is not null, "Escape asks the discard question");

        // Tabs.
        using var tabs = StartedPanel();
        CheckEqual(tabs.Page, PanelPage.Layout, "The panel starts on Layout, the first tab");
        Check(Find(tabs, "tab:Layout") is null, "The lit tab does not answer");
        Check(Find(tabs, "tab:Clock & battery") is null, "There is no Clock & battery tab any more");
        Click(tabs, "tab:Look");
        CheckEqual(tabs.Page, PanelPage.Look, "Tab Look, from the start page");
        Check(Find(tabs, "tab:Look") is null, "The lit Look tab does not answer");
        Click(tabs, "tab:Layout");
        CheckEqual(tabs.Page, PanelPage.Layout, "Tab Layout");
        Check(Find(tabs, "tab:Buttons") is null, "No tab is called Buttons any more");
        Click(tabs, "tab:Hotkeys");
        CheckEqual(tabs.Page, PanelPage.Buttons, "Tab Hotkeys opens the button page");
        Click(tabs, "tab:Look");
        CheckEqual(tabs.Page, PanelPage.Look, "Tab Look");
        OpenAccent(tabs);
        Check(Find(tabs, "tab:Look") is not null && Find(tabs, "tab:Layout") is not null, "On the accent page the Look tab is not lit (it belongs to Settings)");
        Check(Find(tabs, "tab:Settings") is not null, "On the accent page the lit Settings tab still answers (back to Settings)");
        Click(tabs, "tab:Look");
        CheckEqual(tabs.Page, PanelPage.Look, "A tab leaves the accent page");
    }

    private static void TestPanelSwitchesAndDim()
    {
        var expected = new (PanelPage Page, string Name, string Property)[]
        {
            (PanelPage.Look, "switch:Background", nameof(AppSettings.WatchPanelBackground)),
            (PanelPage.Look, "switch:Button faces", nameof(AppSettings.WatchButtonFaces)),
            (PanelPage.Settings, "switch:Close to tray", nameof(AppSettings.CloseToTray)),
            (PanelPage.Settings, "switch:Minimize to tray", nameof(AppSettings.MinimizeToTray)),
            (PanelPage.Settings, "switch:Start minimized", nameof(AppSettings.StartMinimized)),
            (PanelPage.Settings, "switch:Battery over ADB", nameof(AppSettings.AdbControllerBattery)),
            (PanelPage.Look, "switch:Show time", nameof(AppSettings.ShowTime)),
            (PanelPage.Look, "switch:Seconds", nameof(AppSettings.ShowSeconds)),
            (PanelPage.Look, "switch:Date", nameof(AppSettings.ShowDate)),
            (PanelPage.Look, "switch:Icons only", nameof(AppSettings.BatteryIconsOnly)),
            (PanelPage.Look, "switch:Headset", nameof(AppSettings.BatteryHeadset)),
            (PanelPage.Look, "switch:Controllers", nameof(AppSettings.BatteryControllers)),
            (PanelPage.Look, "switch:Trackers", nameof(AppSettings.BatteryTrackers)),
        };
        foreach (var (page, name, property) in expected)
        {
            using var panel = Panel();
            if (page == PanelPage.Accent) OpenAccent(panel); else panel.ShowPage(page);
            var before = Snapshot(panel.SettingsForTest);
            Check(Click(panel, name), $"{name} answers");
            CheckEqual(string.Join(",", Changed(before, Snapshot(panel.SettingsForTest))), property, $"A click on {name} flips exactly its setting");
            Click(panel, name);
            CheckEqual(Changed(before, Snapshot(panel.SettingsForTest)).Count, 0, $"A second click on {name} flips it back");
        }
        // Every switch of every page is covered by the list above.
        foreach (var page in new[] { PanelPage.Look, PanelPage.Accent, PanelPage.Settings })
        {
            using var panel = Panel();
            if (page == PanelPage.Accent) OpenAccent(panel); else panel.ShowPage(page);
            foreach (var t in panel.HitTargets.Where(t => t.Name.StartsWith("switch:")))
                Check(expected.Any(e => e.Name == t.Name && e.Page == page), $"Switch {t.Name} is in the switch test");
        }
        // Segments and the format choice.
        using var other = Panel();
        Click(other, "segment:Hand:Right");
        CheckEqual(other.SettingsForTest.WatchHand, WatchHand.Right, "Hand Right");
        Check(Find(other, "segment:Hand:Right") is null && Find(other, "segment:Hand:Left") is not null, "Only the chip that is not picked answers");
        Click(other, "segment:Bend way:Left-right");
        CheckEqual(other.SettingsForTest.WatchBendAxis, WatchBendAxis.Columns, "Bend direction Left-right = Columns");
        Click(other, "choice:Format");
        CheckEqual(other.SettingsForTest.ClockFormat, ClockFormat.H24, "Format System -> 24 hour");
        Click(other, "choice:Format");
        Click(other, "choice:Format");
        CheckEqual(other.SettingsForTest.ClockFormat, ClockFormat.System, "Format wraps to System");

        // Dimmed rows (design 5.10).
        using var dim = Panel(s => { s.ShowTime = false; s.ShowBattery = false; });
        dim.ShowPage(PanelPage.Look);
        Check(Find(dim, "choice:Format") is null && Find(dim, "switch:Seconds") is null, "Show time off dims Format and Seconds");
        Check(Find(dim, "switch:Date") is not null, "Date does not depend on Show time");
        Check(new[] { "switch:Icons only", "stepper:Low at:+", "stepper:Critical at:-" }.All(n => Find(dim, n) is null), "All devices off dims Icons only and the two steppers");
        Check(new[] { "switch:Headset", "switch:Controllers", "switch:Trackers" }.All(n => Find(dim, n) is not null), "The device switches still answer");
    }

    private static void TestPanelMotion()
    {
        using var panel = Panel();
        var first = panel.Render();
        Check(ReferenceEquals(first, panel.Render()), "Render reuses one bitmap");
        Check(!panel.NeedsRedraw, "Nothing to redraw after a render");
        ulong rest = Hash(first);
        Check(!panel.Tick(.01), "An idle tick needs no redraw");

        // Hover: fade over 100 ms, then still.
        var target = Find(panel, "switch:Background")!;
        var point = new PointF(target.Bounds.X + 100, target.Bounds.Y + 20);
        panel.PointerMove(point);
        Check(panel.NeedsRedraw && panel.OverControl, "Hover marks a redraw and the hand cursor");
        ulong start = Hash(panel.Render());
        Check(start != rest, "Hover changes the picture");
        panel.Tick(.05);
        Check(panel.NeedsRedraw, "The hover fade needs redraws");
        ulong half = Hash(panel.Render());
        panel.Tick(.06);
        ulong full = Hash(panel.Render());
        Check(half != start && full != half, "The hover fades in (three different pictures)");
        panel.Tick(.05);
        Check(!panel.NeedsRedraw, "The hover is still after 100 ms");
        panel.PointerLeave();
        Check(Hash(panel.Render()) == rest, "Leaving restores the picture");
        Check(!panel.OverControl, "No hand cursor off the controls");

        // Press bob: the picture moves, then returns to rest.
        var sw = Find(panel, "switch:Background")!;
        var centre = new PointF(sw.Bounds.X + 100, sw.Bounds.Y + 20);
        panel.PointerDown(centre);
        Check(panel.BobActiveForTest, "A press starts the bob");
        for (int i = 0; i < 4; i++) panel.Tick(.03);
        Check(panel.BobActiveForTest && panel.NeedsRedraw, "The bob runs and redraws");
        panel.PointerUp(centre);
        for (int i = 0; i < 100; i++) panel.Tick(.03);
        Check(!panel.BobActiveForTest, "The bob comes to rest");
        panel.PointerLeave();
        panel.Tick(.2);
        CheckEqual(panel.SettingsForTest.WatchPanelBackground, false, "The click toggled the switch");
        panel.Tick(0);
        panel.Render();

        // Hold repeat: first step on press, then after 300 ms every 90 ms; stops on release.
        using var hold = Panel(s => s.WatchSizePercent = 50);
        var plus = Find(hold, "stepper:Size:+")!;
        var p = new PointF(plus.Bounds.X + 25, plus.Bounds.Y + 25);
        hold.PointerDown(p);
        CheckEqual(hold.SettingsForTest.WatchSizePercent, 55, "A press steps once at once");
        hold.Tick(.2);
        CheckEqual(hold.SettingsForTest.WatchSizePercent, 55, "No repeat before 300 ms");
        hold.Tick(.15);
        Check(hold.SettingsForTest.WatchSizePercent > 55, "Repeats after 300 ms");
        hold.PointerUp(p);
        int after = hold.SettingsForTest.WatchSizePercent;
        hold.Tick(.5);
        CheckEqual(hold.SettingsForTest.WatchSizePercent, after, "A release stops the repeat");
        CheckEqual(ConfigPanel.RepeatIntervalMs(0), 90.0, "Repeat 90 ms");
        CheckEqual(ConfigPanel.RepeatIntervalMs(3001), 45.0, "Repeat doubles after 3 s");
        CheckEqual(ConfigPanel.RepeatIntervalMs(6001), 22.5, "Repeat doubles again after 6 s");
        hold.PointerDown(p);
        for (int i = 0; i < 400; i++) hold.Tick(.05); // held to the limit: the target goes away, the repeat ends, nothing throws
        CheckEqual(hold.SettingsForTest.WatchSizePercent, 250, "A long hold stops at 250");
        hold.PointerUp(p);

        // Live data redraws the preview (the Accent page has the only one).
        using var live = Panel();
        OpenAccent(live);
        for (int i = 0; i < 8; i++) { live.Render(); live.Tick(.25); } // let the click highlight settle
        live.Render();
        live.LiveInfo = () => new WatchInfoState(new DateTime(2026, 1, 2, 3, 4, 5), [new BatteryChip(BatteryDeviceKind.Headset, "HMD", 40, false)]);
        Check(live.Tick(.01), "New live data asks for a redraw");
        live.Render();
        Check(!live.Tick(.01), "The same live data does not");

        // Messages expire.
        live.ShowMessage("hello");
        Check(live.MessageForTest == "hello", "Message set");
        live.Render();
        live.Tick(.2);
        for (int i = 0; i < 50; i++) live.Tick(.25);
        Check(live.MessageForTest is null, "A message goes away after a while");
    }

    private static void TestPanelResetAndEvents()
    {
        using var panel = Panel(s => { s.WatchSizePercent = 120; s.WatchHand = WatchHand.Right; s.AccentColor1 = 0x112233; s.WatchBendPercent = 80; s.WatchBendAxis = WatchBendAxis.Columns; s.WatchButtonFaces = false; });
        var s = panel.SettingsForTest;
        int poses = 0, changes = 0;
        panel.ResetPoseRequested += () => poses++;
        panel.SettingsChanged += () => changes++;
        Click(panel, "button:Reset watch position");
        CheckEqual(poses, 1, "Reset watch position raises ResetPoseRequested");
        CheckEqual(changes, 0, "Reset watch position changes no setting");
        Click(panel, "button:Reset look");
        CheckEqual(s.WatchSizePercent, 120, "The first click on Reset look only arms it");
        Check(Find(panel, "button:Click again to reset") is not null, "The armed button says so");
        for (int i = 0; i < 30; i++) panel.Tick(.25);
        Check(Find(panel, "button:Reset look") is not null, "The armed button disarms after a while");
        Click(panel, "button:Reset look");
        Click(panel, "button:Click again to reset");
        var fresh = new AppSettings();
        CheckEqual(s.WatchSizePercent, fresh.WatchSizePercent, "Reset look: Size");
        CheckEqual(s.WatchHand, fresh.WatchHand, "Reset look: Hand");
        CheckEqual(s.AccentColor1, fresh.AccentColor1, "Reset look: Color 1");
        CheckEqual(s.AccentColor2, fresh.AccentColor2, "Reset look: Color 2");
        CheckEqual(s.WatchBendPercent, fresh.WatchBendPercent, "Reset look: Bend");
        CheckEqual(s.WatchBendAxis, fresh.WatchBendAxis, "Reset look: Bend direction");
        Check(s.WatchButtonFaces, "Reset look: Button faces back on");
        CheckEqual(changes, 1, "Reset look raises one change");
        Check(panel.SettingsStoreDirtyForTest, "A change marks the settings dirty");

        // Reset look is the whole Look tab and the colors, and nothing of another tab.
        string[] onLook =
        [
            "WatchHand", "WatchSizePercent", "WatchTransparency", "WatchPointedTransparency", "WatchHideAngle", "WatchBendPercent", "WatchBendAxis",
            "ShowTime", "ClockFormat", "ShowSeconds", "ShowDate", "WatchPanelBackground", "WatchButtonFaces",
            "BatteryHeadset", "BatteryControllers", "BatteryTrackers", "LowBatteryPercent", "CriticalBatteryPercent", "BatteryIconsOnly",
            "AccentColor1", "AccentColor2"
        ];
        s.WatchHand = WatchHand.Right;
        (s.WatchSizePercent, s.WatchTransparency, s.WatchPointedTransparency, s.WatchHideAngle, s.WatchBendPercent, s.WatchBendAxis) = (120, 40, 30, 45, 80, WatchBendAxis.Columns);
        (s.ShowTime, s.ClockFormat, s.ShowSeconds, s.ShowDate, s.WatchPanelBackground, s.WatchButtonFaces) =
            (!fresh.ShowTime, ClockFormat.H12, !fresh.ShowSeconds, !fresh.ShowDate, !fresh.WatchPanelBackground, !fresh.WatchButtonFaces);
        (s.BatteryHeadset, s.BatteryControllers, s.BatteryTrackers, s.LowBatteryPercent, s.CriticalBatteryPercent, s.BatteryIconsOnly) =
            (!fresh.BatteryHeadset, !fresh.BatteryControllers, !fresh.BatteryTrackers, 45, 7, !fresh.BatteryIconsOnly);
        (s.AccentColor1, s.AccentColor2) = (0x112233, 0x445566);
        var other = Enum.GetValues<DatePosition>().First(p => p != fresh.DatePosition);
        (s.DatePosition, s.ClockSizePercent, s.ButtonSizePercent, s.BatterySizePercent) = (other, fresh.ClockSizePercent + 10, fresh.ButtonSizePercent - 10, fresh.BatterySizePercent + 20);
        var defaults = Snapshot(fresh);
        var changed = Snapshot(s);
        foreach (string name in onLook) Check(changed[name] != defaults[name], $"Reset look test changes {name}");
        panel.Invalidate();
        Click(panel, "button:Reset look");
        Click(panel, "button:Click again to reset");
        var after = Snapshot(s);
        foreach (string name in onLook) CheckEqual(after[name], defaults[name], $"Reset look: {name} is back to default");
        CheckEqual((s.DatePosition, s.ClockSizePercent, s.ButtonSizePercent, s.BatterySizePercent), (other, fresh.ClockSizePercent + 10, fresh.ButtonSizePercent - 10, fresh.BatterySizePercent + 20),
            "Reset look leaves the Layout tab's date position and part sizes");

        // Leaving a page clears the armed state.
        Click(panel, "button:Reset look");
        panel.ShowPage(PanelPage.Layout);
        panel.ShowPage(PanelPage.Look);
        Check(Find(panel, "button:Reset look") is not null, "Leaving the page disarms Reset look");

        // The app services own and flush the settings.
        string folder = Path.Combine(Path.GetTempPath(), "OvrBasicsServices-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string path = Path.Combine(folder, "settings.json");
            var services = new AppServices(new SettingsFile(path), offline: true);
            services.Tick(.01);
            services.Store.Current.WatchSizePercent = 135;
            services.Store.MarkDirty();
            services.Dispose();
            Check(File.Exists(path), "AppServices.Dispose flushes the settings");
            CheckEqual(new SettingsFile(path).Load().WatchSizePercent, 135, "The flushed value is on disk");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
