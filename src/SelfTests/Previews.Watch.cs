// Watch previews (stage 2): the neon wrist watch with fixed fake data, each on a dark grey background, plus the editor miniatures.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class Previews
{
    private static readonly Color WatchBackdrop = Color.FromArgb(0x30, 0x32, 0x3A);
    private static readonly DateTime FakeNow = new(2026, 12, 20, 14, 35, 12);

    private static IEnumerable<string> WatchPreviews(string folder)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var saved = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.DefaultThreadCurrentCulture);
        System.Globalization.CultureInfo.CurrentCulture = culture;
        try
        {
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
            var info = FakeInfo();

            var main = AppSettings.Defaults();
            main.Buttons[6].ToggleOn = true; // Mic is lit
            yield return WatchPicture(folder, "watch-default.png", main, info, new WatchRenderState { HoverSlot = 1, Pointer = new PointF(520, 330) });
            // A failed press: the red ring, under the pointer that is still on the button.
            yield return WatchPicture(folder, "watch-failed.png", main, info, new WatchRenderState { HoverSlot = 1, FailedSlot = 1, Pointer = new PointF(520, 330) });

            // Clock size and Battery size scale only the clock text and the chips (the watch Size stays).
            var partsBig = AppSettings.Defaults();
            partsBig.ClockSizePercent = partsBig.BatterySizePercent = 150;
            yield return WatchPicture(folder, "watch-parts-150.png", partsBig, info, new WatchRenderState());
            var partsSmall = AppSettings.Defaults();
            partsSmall.ClockSizePercent = partsSmall.BatterySizePercent = 50;
            yield return WatchPicture(folder, "watch-parts-50.png", partsSmall, info, new WatchRenderState());

            var oneColumn = AppSettings.Defaults();
            oneColumn.WatchColumns = 1;
            oneColumn.WatchRows = 4;
            oneColumn.Buttons[5].ToggleOn = true;
            oneColumn.WatchCells = [.. oneColumn.Buttons.Take(4).Select(b => b.Id)];
            oneColumn.ShowSeconds = true;
            yield return WatchPicture(folder, "watch-1col.png", oneColumn, info, new WatchRenderState());

            var twoColumns = AppSettings.Defaults();
            twoColumns.WatchColumns = 2;
            twoColumns.WatchRows = 3;
            twoColumns.WatchCells = [.. twoColumns.Buttons.Take(6).Select(b => b.Id)];
            yield return WatchPicture(folder, "watch-2col.png", twoColumns, info, new WatchRenderState());

            var wide = AppSettings.Defaults();
            wide.WatchColumns = 6;
            wide.WatchRows = 2;
            wide.Buttons[5].ToggleOn = true;
            var ids = wide.Buttons.Select(b => b.Id).ToArray();
            wide.WatchCells = [ids[0], AppSettings.Span, ids[1], ids[2], "", ids[3], ids[4], ids[5], ids[6], ids[7], ids[8], ""];
            wide.ClockFormat = ClockFormat.H12;
            wide.ShowSeconds = true;
            yield return WatchPicture(folder, "watch-6x2-wide.png", wide, info, new WatchRenderState { HoverSlot = 3, PressedSlot = 0, PressScale = .93f });

            var noInfo = AppSettings.Defaults();
            noInfo.ShowTime = noInfo.ShowDate = noInfo.ShowBattery = false;
            noInfo.WatchPanelBackground = false;
            noInfo.Buttons[4].ToggleOn = true;
            noInfo.Buttons[4].Kind = ButtonKind.Toggle;
            yield return WatchPicture(folder, "watch-no-info.png", noInfo, info, new WatchRenderState { Grabbed = true });

            // Button background off: no plate behind the buttons; the info glass above and the battery glass below stay.
            var noBackground = AppSettings.Defaults();
            noBackground.WatchPanelBackground = false;
            noBackground.Buttons[6].ToggleOn = true;
            yield return WatchPicture(folder, "watch-no-background.png", noBackground, info, new WatchRenderState { HoverSlot = 4 });

            // Button faces off: outline and label only (plate on, then both off with a lit toggle and a hovered button).
            var noFaces = AppSettings.Defaults();
            noFaces.WatchButtonFaces = false;
            yield return WatchPicture(folder, "watch-no-faces.png", noFaces, info, new WatchRenderState());

            var noFacesNoBackground = AppSettings.Defaults();
            noFacesNoBackground.WatchButtonFaces = false;
            noFacesNoBackground.WatchPanelBackground = false;
            noFacesNoBackground.Buttons[6].ToggleOn = true;
            yield return WatchPicture(folder, "watch-no-faces-no-background.png", noFacesNoBackground, info, new WatchRenderState { HoverSlot = 1 });

            // Dashboard open, laser on the watch (hint 2): the faint grab outline is the only sign of the watch's area with Background and Button faces off (the user's 4 x 2 setup).
            var grabHint = AppSettings.Defaults();
            (grabHint.WatchColumns, grabHint.WatchRows) = (4, 2);
            grabHint.WatchButtonFaces = false;
            grabHint.WatchPanelBackground = false;
            yield return WatchPicture(folder, "watch-grab-hint.png", grabHint, info, new WatchRenderState { GrabHint = 2 });

            // No grid (Columns 0): the clock plate and the battery plate one gap apart, each as wide as the texture.
            var noGrid = AppSettings.Defaults();
            WatchGridEdit.Resize(noGrid, 0, noGrid.WatchRows);
            yield return WatchPicture(folder, "watch-no-grid.png", noGrid, info, new WatchRenderState());

            // The battery chips: the number inside the battery, charging with the bolt, low, critical and a lit tracker (shaken).
            var chipsInfo = new WatchInfoState(FakeNow,
            [
                new BatteryChip(BatteryDeviceKind.Headset, "HMD", 100, true),
                new BatteryChip(BatteryDeviceKind.LeftController, "L", 87, false),
                new BatteryChip(BatteryDeviceKind.RightController, "R", 18, false),
                new BatteryChip(BatteryDeviceKind.Tracker, "T1", 72, false),
                new BatteryChip(BatteryDeviceKind.Tracker, "T2", 5, false),
                new BatteryChip(BatteryDeviceKind.Tracker, "T3", 64, false, Lit: 1f),
                new BatteryChip(BatteryDeviceKind.Tracker, "T4", 50, false, Lit: .5f)
            ]);
            yield return WatchPicture(folder, "watch-chips.png", AppSettings.Defaults(), chipsInfo, new WatchRenderState());
            yield return TrackerIconPicture(folder);
            yield return VrControllerIconPicture(folder);

            InterfaceStyle.SetAccent(0x00E5FF, 0xFF2BD6);
            var teal = AppSettings.Defaults();
            teal.Buttons[6].ToggleOn = true;
            teal.Buttons[5].ToggleOn = true;
            yield return WatchPicture(folder, "watch-teal.png", teal, info, new WatchRenderState { HoverSlot = 7 });
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);

            yield return WatchMini(folder);
            foreach (string path in WatchIconPictures(folder, info)) yield return path;
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved.CurrentCulture; }
    }

    /// <summary>The tracker icon large (144 px) and at the chip size (26 px) and the button size (20 px) for a look at how it reads.</summary>
    private static string TrackerIconPicture(string folder)
    {
        using var bitmap = new Bitmap(280, 170, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(WatchBackdrop);
            GlassIcons.Draw(g, GlassIcon.Tracker, new RectangleF(10, 10, 144, 144), InterfaceStyle.AccentSoft, 2f);
            GlassIcons.Draw(g, GlassIcon.Tracker, new RectangleF(180, 20, 26, 26), InterfaceStyle.AccentSoft, 2f);
            GlassIcons.Draw(g, GlassIcon.Tracker, new RectangleF(220, 20, 20, 20), InterfaceStyle.AccentSoft, 2f);
        }
        return Save(bitmap, folder, "icon-tracker.png");
    }

    /// <summary>The VR controller icon large (144 px, right hand) and mirrored (left hand), at the chip size (26 px) and the button size (20 px), next to the gamepad icon for comparison.</summary>
    private static string VrControllerIconPicture(string folder)
    {
        using var bitmap = new Bitmap(520, 170, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(WatchBackdrop);
            var colour = InterfaceStyle.AccentSoft;
            GlassIcons.Draw(g, GlassIcon.VrController, new RectangleF(10, 10, 144, 144), colour, 2f);
            GlassIcons.Draw(g, GlassIcon.VrController, new RectangleF(164, 10, 144, 144), colour, 2f, mirror: true);
            GlassIcons.Draw(g, GlassIcon.VrController, new RectangleF(330, 20, 26, 26), colour, 2f);
            GlassIcons.Draw(g, GlassIcon.VrController, new RectangleF(366, 20, 26, 26), colour, 2f, mirror: true);
            GlassIcons.Draw(g, GlassIcon.VrController, new RectangleF(410, 20, 20, 20), colour, 2f);
            GlassIcons.Draw(g, GlassIcon.VrController, new RectangleF(436, 20, 20, 20), colour, 2f, mirror: true);
            GlassIcons.Draw(g, GlassIcon.Controller, new RectangleF(330, 70, 26, 26), colour, 2f);
        }
        return Save(bitmap, folder, "icon-vr-controller.png");
    }

    private static WatchInfoState FakeInfo() => new(FakeNow,
    [
        new BatteryChip(BatteryDeviceKind.Headset, "HMD", 87, false),
        new BatteryChip(BatteryDeviceKind.LeftController, "L", 54, false),
        new BatteryChip(BatteryDeviceKind.RightController, "R", 18, false),
        new BatteryChip(BatteryDeviceKind.Tracker, "T1", 6, false),
        new BatteryChip(BatteryDeviceKind.Tracker, "T2", 100, true)
    ]);

    private static string WatchPicture(string folder, string name, AppSettings settings, WatchInfoState info, WatchRenderState state)
    {
        settings.Validate();
        var layout = WatchLayout.Create(settings, info);
        using var watch = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
        WatchRender.Render(watch, layout, settings, info, state);
        using var picture = new Bitmap(watch.Width + 40, watch.Height + 40, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(picture))
        {
            g.Clear(WatchBackdrop);
            g.DrawImage(watch, 20, 20, watch.Width, watch.Height);
        }
        return Save(picture, folder, name);
    }

    /// <summary>Panel, a button, a dimmed button, a drop frame, an empty cell shape and a wide button, at two scales.</summary>
    private static string WatchMini(string folder)
    {
        using var bitmap = new Bitmap(760, 330, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(WatchBackdrop);
            float scale = .4f;
            var panel = new RectangleF(20, 20, WatchLayout.TextureWidthFor(3) * scale, WatchLayout.GridHeightFor(2) * scale);
            WatchRender.DrawMiniPanel(g, panel, 3, 2);
            float cellW = WatchLayout.CellWidth * scale, cellH = WatchLayout.CellHeight * scale, step = (WatchLayout.CellWidth + WatchLayout.Gap) * scale;
            float left = panel.X + WatchLayout.Margin * scale, top = panel.Y + WatchLayout.Margin * scale;
            WatchRender.DrawMiniButton(g, new RectangleF(left, top, cellW, cellH), 1, "Mute", false, scale, 10);
            WatchRender.DrawMiniButton(g, new RectangleF(left + step, top, cellW, cellH), 1, "Dragging", true, scale, 10);
            WatchRender.DrawMiniButton(g, new RectangleF(left + 2 * step, top, cellW, cellH), 1, "Screenshot long name", false, scale, 10);
            var drop = new RectangleF(left, top + step * .6f, cellW * 2 + 10 * scale, cellH);
            WatchRender.DrawMiniButton(g, drop, 2, "Wide", false, scale, 10);
            WatchRender.DrawMiniFrame(g, drop, 2, true);
            var empty = new RectangleF(left + 2 * step, top + step * .6f, cellW, cellH);
            using var path = WatchRender.MiniFacePath(empty, scale);
            using var dashed = new Pen(Color.FromArgb(0x7D, 0x82, 0x96), 1.5f) { DashPattern = [4, 3] };
            g.DrawPath(dashed, path);

            // Icon tiles: icon and name, icon only, dragged away, wide, an unknown key (name only) and a small card (the name is dropped).
            float row = top + step * 1.3f;
            WatchRender.DrawMiniButton(g, new RectangleF(left, row, cellW, cellH), 1, "Play / Pause", false, scale, 10, "play-pause");
            WatchRender.DrawMiniButton(g, new RectangleF(left + step, row, cellW, cellH), 1, "Mute", false, scale, 10, "volume-mute", false);
            WatchRender.DrawMiniButton(g, new RectangleF(left + 2 * step, row, cellW, cellH), 1, "Dragging", true, scale, 10, "camera");
            WatchRender.DrawMiniButton(g, new RectangleF(left, row + step * .6f, cellW * 2 + 10 * scale, cellH), 2, "Browser", false, scale, 10, "globe");
            WatchRender.DrawMiniButton(g, new RectangleF(left + 2 * step, row + step * .6f, cellW, cellH), 1, "Unknown", false, scale, 10, "no-such-icon");
            float small = 96f / WatchLayout.CellWidth;
            WatchRender.DrawMiniButton(g, new RectangleF(panel.Right + 20, 20, 96, 56), 1, "Mic", false, small, 8, "mic");
            WatchRender.DrawMiniButton(g, new RectangleF(panel.Right + 20, 90, 96, 56), 1, "Mic", true, small, 8, "mic");
        }
        return Save(bitmap, folder, "watch-mini.png");
    }

    /// <summary>The watch with icons (4 x 2: icon and name, icon only, long name, lit toggle, wide, own image, no icon), and the same with Button faces and Background off.</summary>
    private static IEnumerable<string> WatchIconPictures(string folder, WatchInfoState info)
    {
        string temp = Path.Combine(Path.GetTempPath(), "ovrbasics-preview-" + Guid.NewGuid().ToString("N")[..8]);
        string saved = ButtonIconImages.Folder;
        var paths = new List<string>();
        try
        {
            Directory.CreateDirectory(temp);
            string source = Path.Combine(temp, "own.png");
            using (var own = new Bitmap(300, 300, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(own))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using var brush = new LinearGradientBrush(new Rectangle(0, 0, 300, 300), Color.OrangeRed, Color.Gold, 45f);
                    g.FillEllipse(brush, 10, 10, 280, 280);
                    using var dot = new SolidBrush(Color.FromArgb(255, 40, 60, 160));
                    g.FillEllipse(dot, 90, 90, 120, 120);
                }
                own.Save(source, ImageFormat.Png);
            }
            string iconFolder = Path.Combine(temp, "icons");
            var import = ButtonIconStore.Import(source, iconFolder);
            ButtonIconImages.Folder = iconFolder;
            string ownKey = import.Ok ? import.Key : "";

            AppSettings Make()
            {
                var settings = new AppSettings { WatchColumns = 4, WatchRows = 2 };
                settings.Buttons =
                [
                    new() { Id = "a", Label = "Play / Pause", Icon = "play-pause", Combo = "MediaPlayPause" },
                    new() { Id = "b", Label = "Mute", Icon = "volume-mute", ShowName = false, Combo = "VolumeMute" },
                    new() { Id = "c", Label = "Screenshot of the game", Icon = "camera", Combo = "F12" },
                    new() { Id = "d", Label = "Mic", Icon = "mic", Kind = ButtonKind.Toggle, ToggleOn = true, Combo = "Ctrl+Shift+M" },
                    new() { Id = "e", Label = "Browser", Icon = "globe", Combo = "F10" },
                    new() { Id = "f", Label = "Game", Icon = ownKey, Combo = "F9" },
                    new() { Id = "g", Label = "Stop", Combo = "MediaStop" }
                ];
                settings.WatchCells = ["a", "b", "c", "d", "e", AppSettings.Span, "f", "g"];
                return settings;
            }
            paths.Add(WatchPicture(folder, "watch-icons.png", Make(), info, new WatchRenderState { HoverSlot = 1 }));
            var plain = Make();
            plain.WatchButtonFaces = false;
            plain.WatchPanelBackground = false;
            paths.Add(WatchPicture(folder, "watch-icons-no-faces.png", plain, info, new WatchRenderState()));
        }
        finally
        {
            ButtonIconImages.Folder = saved;
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
        return paths;
    }
}
