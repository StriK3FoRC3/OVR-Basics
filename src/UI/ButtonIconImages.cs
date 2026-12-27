// Own button icon images for drawing: a small cache by key over ButtonIconStore.Load. One lock around loading and drawing (a GDI+ bitmap must not be used by two threads at once: the watch and the panel draw on different threads).
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static class ButtonIconImages
{
    /// <summary>All stored images plus a miss per button fit (200 + 100), so the icon page and the watch together never empty the cache on every frame (about 29 MB at most).</summary>
    internal const int MaxEntries = ButtonIconStore.MaxStored + 100;
    private static readonly object gate = new();
    private static readonly Dictionary<string, Bitmap?> cache = [];
    private static string? folder;

    /// <summary>The folder the images are read from; tests and previews point it at a temp folder and set it back.</summary>
    internal static string Folder
    {
        get { lock (gate) return folder ?? ButtonIconStore.DefaultFolder; }
        set
        {
            lock (gate)
            {
                Clear();
                folder = value;
            }
        }
    }

    /// <summary>True when the image of <paramref name="fileKey"/> can be drawn (loads it into the cache; a miss is remembered).</summary>
    internal static bool IsAvailable(string? fileKey)
    {
        if (!ButtonIconStore.IsFileKey(fileKey)) return false;
        lock (gate) return Get(fileKey) is not null;
    }

    /// <summary>Draws the image into <paramref name="box"/> with <paramref name="alpha"/> (0..1); false when it is not available. Never throws.</summary>
    internal static bool Draw(Graphics g, string fileKey, RectangleF box, float alpha = 1f)
    {
        try
        {
            if (!ButtonIconStore.IsFileKey(fileKey)) return false;
            lock (gate)
            {
                var bitmap = Get(fileKey);
                if (bitmap is null) return false;
                var state = g.Save();
                try
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using var attributes = new ImageAttributes();
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    if (alpha < 1f)
                        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Clamp(alpha, 0f, 1f) });
                    g.DrawImage(bitmap, new[] { new PointF(box.Left, box.Top), new PointF(box.Right, box.Top), new PointF(box.Left, box.Bottom) },
                        new RectangleF(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel, attributes);
                }
                finally { g.Restore(state); }
                return true;
            }
        }
        catch (Exception) { return false; }
    }

    /// <summary>Forgets every cached image (and every miss) and disposes the bitmaps.</summary>
    internal static void Invalidate()
    {
        lock (gate) Clear();
    }

    private static void Clear()
    {
        foreach (var bitmap in cache.Values) bitmap?.Dispose();
        cache.Clear();
    }

    /// <summary>The cached bitmap of a key; loads it on the first ask. Call inside the lock.</summary>
    private static Bitmap? Get(string key)
    {
        if (cache.TryGetValue(key, out var found)) return found;
        if (cache.Count >= MaxEntries) Clear();
        var bitmap = ButtonIconStore.Load(key, folder ?? ButtonIconStore.DefaultFolder);
        cache[key] = bitmap;
        return bitmap;
    }
}
