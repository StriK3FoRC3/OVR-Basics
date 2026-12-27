// Self tests: the built-in button icon set (list, lookups, drawing inside the box).
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static void TestButtonIcons()
    {
        var all = ButtonIcons.All;
        CheckEqual(all.Count, 59, "Built-in icon count");
        CheckEqual(all.Select(e => e.Key).Distinct().Count(), all.Count, "Icon keys are unique");
        foreach (var entry in all)
        {
            bool syntax = entry.Key.Length is >= 1 and <= 24 && entry.Key.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
            Check(syntax, $"Icon key syntax: {entry.Key}");
            Check(!entry.Key.StartsWith("file", StringComparison.Ordinal), $"Icon key not like an own image: {entry.Key}");
            Check(entry.Name.Length is >= 1 and <= 16, $"Icon name short: {entry.Name}");
            Check(ButtonIcons.IsBuiltIn(entry.Key) && ButtonIcons.TryGet(entry.Key, out var icon) && icon == entry.Icon, $"Icon lookup: {entry.Key}");
            CheckEqual(ButtonIcons.NameOf(entry.Key), entry.Name, $"Icon name of {entry.Key}");
        }
        foreach (string? bad in new string?[] { null, "", "nope", "PLAY", "Play-Pause", "file:0123456789abcdef0123456789abcdef" })
        {
            Check(!ButtonIcons.TryGet(bad, out _) && !ButtonIcons.IsBuiltIn(bad) && ButtonIcons.NameOf(bad) == "", $"Icon lookup misses: {bad ?? "null"}");
        }

        foreach (int size in new[] { 20, 96 })
        {
            const int margin = 24;
            float strokePixels = 2f * size / 24f;
            foreach (var entry in all)
            {
                try
                {
                    using var bitmap = new Bitmap(size + margin * 2, size + margin * 2, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        GlassIcons.Draw(g, entry.Icon, new RectangleF(margin, margin, size, size), Color.White, 2f);
                    }
                    int inside = 0, outside = 0;
                    float low = margin - strokePixels, high = margin + size + strokePixels;
                    for (int y = 0; y < bitmap.Height; y++)
                    {
                        for (int x = 0; x < bitmap.Width; x++)
                        {
                            if (bitmap.GetPixel(x, y).A < 40) continue;
                            if (x >= margin && x < margin + size && y >= margin && y < margin + size) inside++;
                            if (x < low || x >= high || y < low || y >= high) outside++;
                        }
                    }
                    Check(inside > size / 2, $"Icon {entry.Key} draws pixels at {size}px");
                    Check(outside == 0, $"Icon {entry.Key} stays in its box at {size}px ({outside} outside)");
                }
                catch (Exception ex)
                {
                    Check(false, $"Icon {entry.Key} draws at {size}px: {ex.Message}");
                }
            }
        }
    }
}
