// AppIcon: the app icon, drawn at run time (a neon watch, no background). Used for the window, the tray, the panel header and SteamVR/dashboard-icon.png (--write-icon).
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace OvrBasics;

internal static class AppIcon
{
    /// <summary>How much the watch (drawn in a 256 unit box) is scaled up to fill the canvas.</summary>
    private const float Fill = 1.24f;

    /// <summary>The header logo (96 px, drawn down to 48).</summary>
    public static readonly Bitmap Logo = Draw(96);

    /// <summary>A neon watch icon of <paramref name="size"/> px (square, no background: only the watch is drawn, the corners are transparent). Always in the default purple, so the icon file does not change with the user's accent.</summary>
    public static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = size / 256f;
        g.ScaleTransform(s, s);
        // The watch fills the canvas (about 4 % margin), centred.
        g.TranslateTransform(128, 128);
        g.ScaleTransform(Fill, Fill);
        g.TranslateTransform(-128, -128);
        var one = InterfaceStyle.Blend(Color.FromArgb(0x60, 0x00, 0xFF), Color.White, .30f);
        var two = InterfaceStyle.Blend(Color.FromArgb(0xCC, 0x00, 0xFF), Color.White, .30f);

        // Straps above and below the case.
        foreach (var strap in new[] { new RectangleF(88, 36, 80, 56), new RectangleF(88, 164, 80, 56) })
        {
            using var path = InterfaceStyle.Rounded(strap, 18);
            using var fill = new SolidBrush(InterfaceStyle.Card);
            g.FillPath(fill, path);
            using var pen = new Pen(Color.FromArgb(200, one), 5);
            g.DrawPath(pen, path);
        }

        // The case ring: a soft glow, then the gradient stroke.
        var ring = new RectangleF(128 - 74, 128 - 74, 148, 148);
        for (int i = 5; i >= 1; i--)
        {
            using var glow = new Pen(Color.FromArgb(20 + (5 - i) * 6, two), 14 + i * 7);
            g.DrawEllipse(glow, ring);
        }
        using (var face = new SolidBrush(Color.FromArgb(0x14, 0x15, 0x1C))) g.FillEllipse(face, ring);
        using (var gradient = new LinearGradientBrush(ring, one, two, LinearGradientMode.ForwardDiagonal))
        using (var pen = new Pen(gradient, 14)) g.DrawEllipse(pen, ring);

        // Ticks and hands.
        using (var tick = new Pen(Color.FromArgb(160, Color.White), 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            for (int i = 0; i < 4; i++)
            {
                double angle = i * Math.PI / 2;
                float cx = 128 + (float)Math.Sin(angle) * 52, cy = 128 - (float)Math.Cos(angle) * 52;
                float dx = (float)Math.Sin(angle) * 6, dy = -(float)Math.Cos(angle) * 6;
                g.DrawLine(tick, cx, cy, cx + dx, cy + dy);
            }
        using (var hand = new Pen(Color.White, 9) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(hand, 128, 128, 128, 84);
            g.DrawLine(hand, 128, 128, 156, 146);
        }
        using (var dot = new SolidBrush(two)) g.FillEllipse(dot, 128 - 9, 128 - 9, 18, 18);
        return bitmap;
    }

    /// <summary>Writes the 256 px icon as a PNG (creates the folder).</summary>
    public static void WritePng(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var bitmap = Draw(256);
        bitmap.Save(path, ImageFormat.Png);
    }

    /// <summary>Writes a real .ico (creates the folder): 16, 20, 24, 32, 40, 48 and 64 px as 32-bit BMP frames, 256 px as a PNG frame.</summary>
    public static void WriteIco(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 256];
        var frames = new List<byte[]>();
        foreach (int size in sizes)
        {
            using var bitmap = Draw(size);
            frames.Add(size >= 256 ? PngBytes(bitmap) : DibBytes(bitmap));
        }
        using var file = File.Create(path);
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(frames[i].Length);
            writer.Write(offset);
            offset += frames[i].Length;
        }
        foreach (var frame in frames) writer.Write(frame);
    }

    private static byte[] PngBytes(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>An ICO BMP frame: BITMAPINFOHEADER (height doubled), bottom-up BGRA pixels, then the 1-bit AND mask (all 0: the alpha channel does the work) padded to 32 bits per row.</summary>
    private static byte[] DibBytes(Bitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[w * 4 * h];
        try
        {
            for (int y = 0; y < h; y++) Marshal.Copy(data.Scan0 + (h - 1 - y) * data.Stride, pixels, y * w * 4, w * 4);
        }
        finally { bitmap.UnlockBits(data); }
        int maskRow = (w + 31) / 32 * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);
        writer.Write(w);
        writer.Write(h * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(pixels.Length + maskRow * h);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(pixels);
        writer.Write(new byte[maskRow * h]);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>An <see cref="Icon"/> with 16, 32, 48 and 256 px frames (PNG inside ICO). The caller owns it. Falls back to the system icon when the stream is refused.</summary>
    public static Icon CreateIcon()
    {
        try
        {
            int[] sizes = [16, 32, 48, 256];
            var pngs = new List<byte[]>();
            foreach (int size in sizes)
            {
                using var bitmap = Draw(size);
                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                pngs.Add(stream.ToArray());
            }
            using var ico = new MemoryStream();
            using var writer = new BinaryWriter(ico);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(pngs[i].Length);
                writer.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (var png in pngs) writer.Write(png);
            writer.Flush();
            ico.Position = 0;
            return new Icon(ico);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or ExternalException)
        {
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
