// Previews.AppIcon: the app icon at the sizes Windows uses, each on a dark, a light and a mid grey background (app-icon-sizes.png).
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class Previews
{
    private static string AppIconSizes(string folder)
    {
        int[] sizes = [16, 20, 24, 32, 48, 64, 256];
        Color[] backgrounds = [Color.FromArgb(0x11, 0x13, 0x18), Color.FromArgb(0xF3, 0xF3, 0xF3), Color.FromArgb(0x80, 0x80, 0x80)];
        const int pad = 12;
        int width = pad, height = 0;
        foreach (int size in sizes) width += size + pad;
        height = backgrounds.Length * (256 + 2 * pad);
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            int top = 0;
            foreach (var background in backgrounds)
            {
                using (var brush = new SolidBrush(background)) g.FillRectangle(brush, 0, top, width, 256 + 2 * pad);
                int left = pad;
                foreach (int size in sizes)
                {
                    using var icon = AppIcon.Draw(size);
                    g.DrawImageUnscaled(icon, left, top + pad + (256 - size) / 2);
                    left += size + pad;
                }
                top += 256 + 2 * pad;
            }
        }
        string path = Path.Combine(folder, "app-icon-sizes.png");
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }
}
