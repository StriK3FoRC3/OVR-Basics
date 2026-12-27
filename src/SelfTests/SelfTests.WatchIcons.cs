// Self tests: icons on the watch buttons (content layout, drawing modes, own image cache, key check).
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static byte[] WatchIconPicture(Action<Graphics> draw)
    {
        using var bitmap = new Bitmap(450, 140, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(0x30, 0x32, 0x3A));
            draw(g);
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static void TestWatchIcons()
    {
        // The layout of a face: no icon = the name gets the face; icon and name = both boxes inside, icon above the name, centred; icon only = bigger icon, centred.
        foreach (int span in new[] { 1, 2 })
        {
            RectangleF face = WatchLayout.FaceOf(new Rectangle(0, 0, span * WatchLayout.CellWidth + (span - 1) * WatchLayout.Gap, WatchLayout.CellHeight));
            var none = WatchRender.ContentLayout(face, false, true, false);
            Check(!none.HasIcon && none.HasLabel && none.Label == face, $"No icon: the name gets the whole face (span {span})");
            var both = WatchRender.ContentLayout(face, true, true, false);
            Check(both.HasIcon && both.HasLabel, $"Icon and name: both boxes (span {span})");
            Check(RectangleF.Union(both.Icon, both.Label) is var group && face.Contains(group), $"Icon and name stay inside the face (span {span})");
            Check(both.Icon.Bottom <= both.Label.Top && both.Icon.Width == both.Icon.Height, $"The name is below a square icon (span {span})");
            Check(Math.Abs(both.Icon.Width - face.Height * .46f) < .01f && Math.Abs(both.Icon.X + both.Icon.Width / 2 - (face.X + face.Width / 2)) < .01f, $"Icon: 46 % of the height, centred (span {span})");
            Check(Math.Abs(both.Icon.Y - face.Y - (face.Bottom - both.Label.Bottom)) < .01f, $"Icon and name are centred as one group (span {span})");
            Check(Math.Abs(both.Label.Height - face.Height * .32f) < .01f && WatchRender.IconLabelPixels == 30, $"The name line: 32 % of the height, 30 px start size (span {span})");
            foreach (var only in new[] { WatchRender.ContentLayout(face, true, false, false), WatchRender.ContentLayout(face, true, true, true) })
            {
                Check(only.HasIcon && !only.HasLabel && face.Contains(only.Icon), $"Icon only: one box inside the face (span {span})");
                Check(Math.Abs(only.Icon.Width - face.Height * .6f) < .01f && Math.Abs(only.Icon.X + only.Icon.Width / 2 - (face.X + face.Width / 2)) < .01f && Math.Abs(only.Icon.Y + only.Icon.Height / 2 - (face.Y + face.Height / 2)) < .01f, $"Icon only: 60 % of the height, centred (span {span})");
            }
        }

        string folder = Folder("watchicons");
        string saved = ButtonIconImages.Folder;
        try
        {
            string iconFolder = Path.Combine(folder, "icons");
            string source = IconStoreFile(folder, "own.png", 64, 64, Color.OrangeRed, ImageFormat.Png);
            var import = ButtonIconStore.Import(source, iconFolder);
            Check(import.Ok, "Own icon imported into the temp folder");
            ButtonIconImages.Folder = iconFolder;
            string missing = "file:" + new string('7', 32);

            // ButtonIconImages: draw, miss, invalidate.
            var none = WatchIconPicture(_ => { });
            Check(WatchIconPicture(g => Check(ButtonIconImages.Draw(g, import.Key, new RectangleF(10, 10, 100, 100)), "An own image draws")).SequenceEqual(none) == false, "An own image changes the picture");
            Check(!WatchIconPicture(g => ButtonIconImages.Draw(g, import.Key, new RectangleF(10, 10, 100, 100), .45f)).SequenceEqual(WatchIconPicture(g => ButtonIconImages.Draw(g, import.Key, new RectangleF(10, 10, 100, 100)))), "Alpha 0.45 draws fainter");
            WatchIconPicture(g => Check(!ButtonIconImages.Draw(g, missing, new RectangleF(10, 10, 100, 100)), "A missing key gives false"));
            WatchIconPicture(g => Check(!ButtonIconImages.Draw(g, "play-pause", new RectangleF(10, 10, 100, 100)) && !ButtonIconImages.Draw(g, null!, new RectangleF(10, 10, 100, 100)), "A bad key gives false"));
            Check(ButtonIconImages.IsAvailable(import.Key) && !ButtonIconImages.IsAvailable(missing), "IsAvailable: stored yes, missing no");
            // A miss is remembered; the file only shows up after Invalidate.
            string hex = missing["file:".Length..];
            File.Copy(Path.Combine(iconFolder, import.Key["file:".Length..] + ".png"), Path.Combine(iconFolder, hex + ".png"));
            Check(!ButtonIconImages.IsAvailable(missing), "A miss is cached");
            ButtonIconImages.Invalidate();
            Check(ButtonIconImages.IsAvailable(missing), "Invalidate forgets the miss");
            File.Delete(Path.Combine(iconFolder, hex + ".png"));
            ButtonIconImages.Invalidate();
            Check(!ButtonIconImages.IsAvailable(missing), "Invalidate forgets the image");

            // Every mode draws without an exception, and an icon changes the picture.
            var plain = WatchIconPicture(g => WatchRender.DrawMiniButton(g, new RectangleF(10, 10, 225, 131), 1, "Mute", false, 1f, 10));
            foreach (var (icon, name) in new[] { ("volume-mute", true), ("volume-mute", false), (import.Key, true), (import.Key, false) })
                foreach (bool dimmed in new[] { false, true })
                    foreach (float scale in new[] { 1f, .4f, .2f })
                    {
                        byte[]? picture = null;
                        try { picture = WatchIconPicture(g => WatchRender.DrawMiniButton(g, new RectangleF(10, 10, 225 * scale, 131 * scale), 1, "Mute", dimmed, scale, 10, icon, name)); }
                        catch (Exception exception) { Check(false, $"Mini button draws ({icon}, name {name}, dimmed {dimmed}, scale {scale}): {exception.Message}"); }
                        if (scale == 1f && picture is not null && !dimmed) Check(!picture.SequenceEqual(plain), $"An icon changes the button ({icon}, name {name})");
                    }
            foreach (string notAvailable in new[] { "no-such-icon", missing, "", "../x" })
                Check(WatchIconPicture(g => WatchRender.DrawMiniButton(g, new RectangleF(10, 10, 225, 131), 1, "Mute", false, 1f, 10, notAvailable, false)).SequenceEqual(plain), $"No icon or one that is not available: drawn as before ({notAvailable})");
            Check(WatchIconPicture(g => WatchRender.DrawMiniButton(g, new RectangleF(10, 10, 225, 131), 2, "", false, 1f, 10, "mic")).Length > 0, "An empty name with an icon draws");

            // The watch itself: idle, lit, dimmed faces off, wide.
            var settings = AppSettings.Defaults();
            settings.Buttons[0].Icon = import.Key;
            settings.Buttons[1].Icon = missing;
            settings.Buttons[2].Icon = "no-such-icon";
            settings.Buttons[6].ToggleOn = true;
            settings.Buttons[3].ShowName = false;
            settings.WatchCells = [settings.Buttons[0].Id, AppSettings.Span, settings.Buttons[1].Id, settings.Buttons[2].Id, settings.Buttons[3].Id, settings.Buttons[4].Id, settings.Buttons[5].Id, settings.Buttons[6].Id, settings.Buttons[7].Id];
            settings.Validate();
            CheckEqual(settings.Buttons[2].Icon, "", "Validate clears a built-in key this version does not know");
            CheckEqual(settings.Buttons[0].Icon, import.Key, "Validate keeps an own image key");
            foreach (bool faces in new[] { true, false })
            {
                settings.WatchButtonFaces = faces;
                var layout = WatchLayout.Create(settings, NoChips);
                using var watch = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
                try { WatchRender.Render(watch, layout, settings, NoChips, new WatchRenderState { HoverSlot = 1 }); Check(true, "The watch with icons renders"); }
                catch (Exception exception) { Check(false, "The watch with icons renders: " + exception.Message); }
            }
        }
        finally
        {
            ButtonIconImages.Folder = saved;
            Directory.Delete(folder, recursive: true);
        }
        var unknown = AppSettings.Defaults();
        unknown.Buttons[0].Icon = "play-pause-2";
        unknown.Buttons[1].Icon = "mic";
        unknown.Validate();
        Check(unknown.Buttons[0].Icon == "" && unknown.Buttons[1].Icon == "mic", "Unknown built-in key cleared, known key kept");
        Check(AppSettings.Defaults().Buttons.All(b => ButtonIcons.IsBuiltIn(b.Icon)), "Every default button has a built-in icon");
    }
}
