// Previews: renders sample PNGs without SteamVR (run with --previews <dir>). Each stage adds its renderer to the list in RenderAll.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class Previews
{
    /// <summary>Renders every preview into <paramref name="folder"/> (created) and returns the file paths. Fixed seeds and time 0: the same pictures every run.</summary>
    public static IEnumerable<string> RenderAll(string folder)
    {
        Directory.CreateDirectory(folder);
        InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
        // Never the real icons folder next to the exe (previews may run from the user's app folder): an empty temp folder unless a preview sets its own.
        string savedIcons = ButtonIconImages.Folder, icons = PreviewIconFolder();
        ButtonIconImages.Folder = icons;
        try
        {
            yield return LitTile(folder);
            yield return IconSheet(folder);
            yield return ButtonIconSheet(folder);
            yield return AppIconSizes(folder);
            foreach (string path in WatchPreviews(folder)) yield return path;
            foreach (string path in BendPreviews(folder)) yield return path;
            foreach (string path in PanelPreviews(folder)) yield return path;
            foreach (string path in PanelPagePreviews(folder)) yield return path;
            // Later stages add their previews here.
        }
        finally
        {
            ButtonIconImages.Folder = savedIcons;
            try { if (Directory.Exists(icons)) Directory.Delete(icons, recursive: true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>A fresh temp folder name for the previews' own icon images (not created here).</summary>
    internal static string PreviewIconFolder() => Path.Combine(Path.GetTempPath(), "ovrbasics-previews-icons-" + Guid.NewGuid().ToString("N")[..8]);

    /// <summary>A lit tile (LitPattern fill, accent outline, label) on the dark background.</summary>
    private static string LitTile(string folder)
    {
        const int width = 420, height = 180;
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(InterfaceStyle.Background);
            var tile = new RectangleF(20, 20, 380, 140);
            using (var path = InterfaceStyle.Rounded(tile, 22))
            {
                LitPattern.Fill(g, path, tile, LitPattern.Seed("preview"), InterfaceStyle.LitStart, InterfaceStyle.LitEnd, 0);
                using var outline = new Pen(InterfaceStyle.AccentBright, 3);
                g.DrawPath(outline, path);
            }
            using var font = InterfaceStyle.CreateFont(30, semibold: true);
            using var brush = new SolidBrush(InterfaceStyle.LitText);
            var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Mic", font, brush, tile, centre);
        }
        return Save(bitmap, folder, "lit-tile.png");
    }

    /// <summary>Every icon of GlassIcons in a row of boxes.</summary>
    private static string IconSheet(string folder)
    {
        var icons = Enum.GetValues<GlassIcon>();
        const int cell = 72, columns = 8;
        int rows = (icons.Length + columns - 1) / columns;
        using var bitmap = new Bitmap(cell * columns, cell * rows, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(InterfaceStyle.Background);
            for (int i = 0; i < icons.Length; i++)
            {
                var box = new RectangleF(i % columns * cell + 16, i / columns * cell + 16, 40, 40);
                GlassIcons.Draw(g, icons[i], box, InterfaceStyle.AccentSoft, 2f);
            }
        }
        return Save(bitmap, folder, "icons.png");
    }

    private static string Save(Bitmap bitmap, string folder, string name)
    {
        string path = Path.Combine(folder, name);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }
}
