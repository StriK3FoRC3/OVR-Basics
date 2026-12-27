// ConfigPanel text: one Text() for every label (shrinks to fit, records what still does not fit), the font cache and the measuring.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    /// <summary>Fixed-size text that did not fit its box (cut off with an ellipsis). Checked by the self test.</summary>
    internal static readonly List<string> TextOverflows = [];
    private const int MaxRecordedOverflows = 200;

    private static void RecordOverflow(string message)
    {
        lock (TextOverflows)
            if (TextOverflows.Count < MaxRecordedOverflows && !TextOverflows.Contains(message)) TextOverflows.Add(message);
    }

    // GDI+ objects reused by Text(); every access holds the textCache lock.
    private static readonly object textCache = new();
    private static readonly Dictionary<(int Size, FontStyle Style), Font> fontCache = [];
    private static readonly Dictionary<int, SolidBrush> brushCache = [];
    private static readonly Dictionary<(bool Centered, bool Right, bool NoWrap, bool Middle), StringFormat> formatCache = [];

    private static void ClearTextCache()
    {
        lock (textCache)
        {
            foreach (var font in fontCache.Values) font.Dispose();
            foreach (var brush in brushCache.Values) brush.Dispose();
            foreach (var format in formatCache.Values) format.Dispose();
            fontCache.Clear();
            brushCache.Clear();
            formatCache.Clear();
        }
    }

    /// <summary>
    /// The text fitting rule: draws <paramref name="value"/> at <paramref name="size"/>, shrinking one pixel at a time toward <paramref name="minSize"/> until it fits the box (a size of at least
    /// minSize never shrinks: what then does not fit is cut with an ellipsis and recorded in <see cref="TextOverflows"/>). Returns the size used. <paramref name="measureOnly"/> skips the drawing.
    /// </summary>
    private static int Text(Graphics g, string value, Rectangle bounds, int size, Color color,
        bool centered = false, bool bold = false, int minSize = 12, bool right = false, bool wrap = false, bool measureOnly = false, bool middle = false)
    {
        lock (textCache)
        {
            if (brushCache.Count > 64) { foreach (var old in brushCache.Values) old.Dispose(); brushCache.Clear(); }
            if (!brushCache.TryGetValue(color.ToArgb(), out var brush)) brushCache[color.ToArgb()] = brush = new SolidBrush(color);
            var formatKey = (centered, right, noWrap: !wrap && !value.Contains('\n'), middle);
            if (!formatCache.TryGetValue(formatKey, out var format))
            {
                formatCache[formatKey] = format = new StringFormat
                {
                    Alignment = centered ? StringAlignment.Center : right ? StringAlignment.Far : StringAlignment.Near,
                    LineAlignment = centered || middle ? StringAlignment.Center : StringAlignment.Near,
                    Trimming = StringTrimming.EllipsisCharacter
                };
                if (formatKey.noWrap) format.FormatFlags |= StringFormatFlags.NoWrap;
            }
            for (int fontSize = size; ; fontSize--)
            {
                var font = CachedFont(fontSize, bold);
                SizeF measured = g.MeasureString(value, font, new SizeF(bounds.Width, 10000), format, out int fitted, out _);
                bool fits = fitted == value.Length && measured.Width <= bounds.Width && measured.Height <= bounds.Height;
                if (fontSize <= Math.Min(size, minSize) || fits)
                {
                    if (measureOnly) return fontSize;
                    if (!fits && minSize >= size) RecordOverflow($"\"{value}\" at {size}px in {bounds.Width}x{bounds.Height}");
                    g.DrawString(value, font, brush, bounds, format);
                    return fontSize;
                }
            }
        }
    }

    private static Font CachedFont(int size, bool bold)
    {
        var style = bold ? FontStyle.Bold : FontStyle.Regular;
        if (!fontCache.TryGetValue((size, style), out var font)) fontCache[(size, style)] = font = InterfaceStyle.CreateFont(size, bold);
        return font;
    }

    /// <summary>Width of a single line of text without the padding GDI+ adds around it.</summary>
    internal static float TextWidth(Graphics g, string value, int size, bool bold = false)
    {
        lock (textCache) return g.MeasureString(value, CachedFont(size, bold), int.MaxValue, StringFormat.GenericTypographic).Width;
    }
}
