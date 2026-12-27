// Self tests of the second security pass: a half-typed program path never runs from the watch, an over-long paste is refused (not cut),
// recording a shortcut stops when the window loses the keyboard, --write-icon only writes a .png or .ico inside the app folder. Offline: no SteamVR, no SendInput, no process.
namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestHardeningPanel()
    {
        using var panel = Panel();
        panel.ShowPage(PanelPage.Buttons);
        var s = panel.SettingsForTest;
        string mic = s.Buttons.First(b => b.Label == "Mic").Id;
        Click(panel, "item:" + mic);
        Click(panel, "segment:Kind:Program");

        // Typing a path: the button counts as busy for the watch until typing ends.
        Check(!panel.IsEditingProgram(mic), "Not busy before typing");
        Click(panel, "field:Program or link");
        foreach (char c in "https://exa") panel.KeyPress(c);
        Check(panel.IsEditingProgram(mic), "A path being typed makes the button busy");
        Check(!panel.IsEditingProgram("other"), "Only the edited button is busy");
        panel.KeyDown(Keys.Return);
        Check(!panel.IsEditingProgram(mic), "Enter ends the busy state");
        Click(panel, "field:Arguments");
        Check(panel.IsEditingProgram(mic), "Typing arguments makes the button busy too");
        panel.KeyDown(Keys.Escape);
        Click(panel, "field:Name");
        Check(!panel.IsEditingProgram(mic), "Typing the name does not block the button");
        panel.KeyDown(Keys.Escape);

        // A paste over the limit is refused whole, never cut into a different valid path.
        panel.SetProgramPath(mic, @"C:\Windows\notepad.exe");
        panel.ClipboardText = () => new string(' ', WatchButton.MaxPath) + "x";
        Click(panel, "field:Program or link");
        panel.KeyDown(Keys.V | Keys.Control);
        CheckEqual(s.Buttons.First(b => b.Id == mic).ProgramPath, @"C:\Windows\notepad.exe", "An over-long paste is refused and the old path stays");
        Check(panel.MessageForTest is { Length: > 0 }, "The refused paste shows a message");
        panel.KeyDown(Keys.Return);

        // Recording stops when the desktop window loses the keyboard focus.
        Click(panel, "segment:Kind:Shortcut");
        Click(panel, "link:Shortcut");
        Click(panel, "button:Record");
        Check(panel.WantsKeys, "Record starts recording");
        panel.KeyboardFocusLost();
        Check(!panel.WantsKeys, "Losing the focus stops recording");
        Check(!panel.KeyPress('a'), "After the focus loss typed characters are not swallowed by the recorder");
    }

    private static void TestHardeningWiring()
    {
        string folder = Path.Combine(Path.GetTempPath(), "OvrBasicsHardening-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using var services = new AppServices(new SettingsFile(Path.Combine(folder, "settings.json")), offline: true);
            Check(services.Watch.IsButtonBusy is not null, "The watch asks the panel whether a button is being edited");
            var panel = services.Panel;
            panel.ShowPage(PanelPage.Buttons);
            string id = panel.SettingsForTest.Buttons[0].Id;
            Click(panel, "item:" + id);
            Click(panel, "segment:Kind:Program");
            Click(panel, "field:Program or link");
            panel.KeyPress('C');
            Check(services.Watch.IsButtonBusy!(id), "While its path is typed the watch treats the button as busy");
            panel.KeyDown(Keys.Return);
            Check(!services.Watch.IsButtonBusy!(id), "After typing the button runs again");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }

        // --write-icon: only a .png inside the app folder.
        string app = Path.GetFullPath(AppContext.BaseDirectory);
        CheckEqual(Program.IconTarget(InterfaceStyle.LogoPath), Path.GetFullPath(InterfaceStyle.LogoPath), "The default icon path is allowed");
        CheckEqual(Program.IconTarget("icon.png"), Path.Combine(app, "icon.png"), "A relative .png counts from the app folder");
        Check(Program.IconTarget(@"..\outside.png") is null, "A path out of the app folder is refused");
        Check(Program.IconTarget(Path.Combine(Path.GetTempPath(), "x.png")) is null || Path.GetTempPath().StartsWith(app, StringComparison.OrdinalIgnoreCase), "An absolute path elsewhere is refused");
        Check(Program.IconTarget("OVR Basics.exe") is null && Program.IconTarget(@"SteamVR\app.vrmanifest") is null, "The exe and the manifest cannot be overwritten");
        Check(Program.IconTarget("a.png:stream.png") is null, "An alternate data stream is refused");
        Check(Program.IconTarget(app.TrimEnd('\\') + "-evil\\x.png") is null, "A sibling folder whose name starts like the app folder is refused");
        CheckEqual(Program.IconTarget("app.ico"), Path.Combine(app, "app.ico"), "A relative .ico counts from the app folder");
        Check(Program.IconTarget(@"..\outside.ico") is null, "An .ico out of the app folder is refused");
        Check(Program.IconTarget("a.ico:stream.ico") is null, "An .ico alternate data stream is refused");
        Check(Program.IconTarget("app.ico.exe") is null && Program.IconTarget("icon.bmp") is null, "Only .png and .ico are allowed");
        // Portable: settings.json and the own icon images live in the app folder too.
        Check(Program.IconTarget("settings.json") is null && Program.IconTarget("settings.json.png") is not null, "settings.json cannot be overwritten (extension)");
        string hex = new string('a', 32);
        foreach (string stored in new[] { @"icons\" + hex + ".png", "icons/" + hex + ".png", @"ICONS\x.png", @"icons\new.ico", @"icons.\x.png", @"icons \x.png", @"icons. .\x.png", @"SteamVR\..\icons\x.png", @"icons\sub\x.png", Path.Combine(app, "icons", hex + ".png") })
            Check(Program.IconTarget(stored) is null, $"The icons folder is refused: '{stored.Replace(app, "<app>\\")}'");
        CheckEqual(Program.IconTarget("icons.png"), Path.Combine(app, "icons.png"), "A file named icons.png in the app folder is fine");
        CheckEqual(Program.IconTarget(@"SteamVR\icons\x.png"), Path.Combine(app, "SteamVR", "icons", "x.png"), "Only the top \"icons\" folder is refused");

        TestIcoFile();
    }

    /// <summary>AppIcon.WriteIco: 8 frames (7 BMP + a 256 px PNG), loadable by Icon, transparent corners and an opaque centre.</summary>
    private static void TestIcoFile()
    {
        string folder = Path.Combine(Path.GetTempPath(), "OvrBasicsIco-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string file = Path.Combine(folder, "app.ico");
            AppIcon.WriteIco(file);
            byte[] bytes = File.ReadAllBytes(file);
            CheckEqual(BitConverter.ToUInt16(bytes, 2), (ushort)1, "The ICO type is 1");
            CheckEqual(BitConverter.ToUInt16(bytes, 4), (ushort)8, "The ICO has 8 frames");
            int[] sizes = [16, 20, 24, 32, 40, 48, 64, 256];
            for (int i = 0; i < sizes.Length; i++)
            {
                int entry = 6 + 16 * i;
                int size = bytes[entry] == 0 ? 256 : bytes[entry];
                CheckEqual(size, sizes[i], $"ICO frame {i} is {sizes[i]} px");
                int length = BitConverter.ToInt32(bytes, entry + 8), offset = BitConverter.ToInt32(bytes, entry + 12);
                Check(offset + length <= bytes.Length, $"ICO frame {sizes[i]} lies inside the file");
                bool png = bytes[offset] == 0x89 && bytes[offset + 1] == 0x50;
                CheckEqual(png, size == 256, $"Only the 256 px frame is a PNG ({size})");
                if (png) continue;
                CheckEqual(BitConverter.ToInt32(bytes, offset), 40, $"BMP frame {size} has a BITMAPINFOHEADER");
                CheckEqual(BitConverter.ToInt32(bytes, offset + 8), size * 2, $"BMP frame {size} has the doubled height");
                CheckEqual(BitConverter.ToUInt16(bytes, offset + 14), (ushort)32, $"BMP frame {size} is 32 bit");
                int mask = (size + 31) / 32 * 4 * size;
                CheckEqual(length, 40 + size * size * 4 + mask, $"BMP frame {size} has pixels and an AND mask");
                CheckEqual(bytes[offset + 40 + 3], (byte)0, $"BMP frame {size}: the bottom-left corner is transparent");
            }
            using (var stream = new MemoryStream(bytes))
            {
                using var icon = new Icon(stream, 32, 32);
                CheckEqual(icon.Width, 32, "Icon loads the 32 px frame");
            }
            int last = 6 + 16 * 7;
            using (var png = new MemoryStream(bytes, BitConverter.ToInt32(bytes, last + 12), BitConverter.ToInt32(bytes, last + 8)))
            using (var image = new Bitmap(png))
            {
                CheckEqual(image.Width, 256, "The 256 px frame decodes as a PNG");
                CheckEqual(image.GetPixel(0, 0).A, (byte)0, "A corner of the 256 px frame has alpha 0");
                CheckEqual(image.GetPixel(255, 255).A, (byte)0, "The opposite corner has alpha 0");
                Check(image.GetPixel(128, 128).A > 0, "The centre is not transparent");
            }
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
