// Preview: the whole built-in button icon set at 24 and 72 px with its key below.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class Previews
{
    /// <summary>icons-sheet.png: every built-in icon in order, small and large, light label colour on the panel background.</summary>
    private static string ButtonIconSheet(string folder)
    {
        var entries = ButtonIcons.All;
        const int columns = 10, cellW = 110, cellH = 150;
        int rows = (entries.Count + columns - 1) / columns;
        using var bitmap = new Bitmap(columns * cellW, rows * cellH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(InterfaceStyle.Background);
            using var font = InterfaceStyle.CreateFont(10);
            using var brush = new SolidBrush(InterfaceStyle.AccentSoft);
            var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            for (int i = 0; i < entries.Count; i++)
            {
                float x = i % columns * cellW, y = i / columns * cellH;
                GlassIcons.Draw(g, entries[i].Icon, new RectangleF(x + 8, y + 12, 24, 24), InterfaceStyle.LitText, 2f);
                GlassIcons.Draw(g, entries[i].Icon, new RectangleF(x + 19, y + 44, 72, 72), InterfaceStyle.LitText, 2f);
                g.DrawString(entries[i].Key, font, brush, new RectangleF(x, y + 122, cellW, 20), centre);
            }
        }
        return Save(bitmap, folder, "icons-sheet.png");
    }
}
