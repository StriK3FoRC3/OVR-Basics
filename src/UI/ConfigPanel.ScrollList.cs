// ConfigPanel scrolling lists (shared by the palette of the Layout page, the button list and the key picker): scrollbar with its targets, list items that scroll when dragged, two-step confirm.
// A page has one scrolling list: it sets ScrollMax while it draws (ScrollBar does) and the panel's SmoothScroll does the rest (wheel, thumb, list drag).
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal sealed partial class ConfigPanel
{
    private const int ScrollBarWidth = 14;
    /// <summary>The release that ended a list drag must not count as a click on the item under it.</summary>
    private bool swallowClick;
    private string? armed;
    private double armedUntil;

    /// <summary>Two-step button: the first press arms <paramref name="key"/> for 4 seconds and shows <paramref name="hint"/>; the second press inside that time returns true.</summary>
    private bool Confirm(string key, string hint)
    {
        dirty = true;
        if (armed == key)
        {
            armed = null;
            return true;
        }
        armed = key;
        armedUntil = timeMs + 4000;
        ShowMessage(hint);
        return false;
    }

    /// <summary>The thumb inside <paramref name="track"/> for a list of <paramref name="content"/> pixels seen through <paramref name="viewport"/> pixels, scrolled by <paramref name="offset"/>.</summary>
    internal static Rectangle ScrollThumb(Rectangle track, int viewport, int content, int offset)
    {
        int max = Math.Max(1, content - viewport);
        int height = Math.Clamp(track.Height * viewport / Math.Max(1, content), 30, track.Height);
        return new(track.X, track.Y + (int)Math.Round(Math.Clamp(offset, 0, max) * (track.Height - height) / (double)max), track.Width, height);
    }

    /// <summary>Tells the page how long its list is and, when it does not fit, draws the scrollbar (round track, thumb) and registers its target: press on the thumb drags, press on the track glides there.</summary>
    private void ScrollBar(Graphics g, Rectangle track, int viewport, int content)
    {
        ScrollMax = Math.Max(0, content - viewport);
        if (ScrollMax == 0) return;
        InterfaceStyle.FillRounded(g, track, track.Width / 2f, InterfaceStyle.Background);
        var thumb = ScrollThumb(track, viewport, content, scroll.Pixels);
        InterfaceStyle.FillRounded(g, thumb, thumb.Width / 2f, InterfaceStyle.Knob);
        TopHighlight(g, thumb, thumb.Width / 2f, .15f);
        int max = ScrollMax;
        Target("scrollbar", Rectangle.Inflate(track, 4, 0), radius: track.Width / 2, bobs: false,
            press: () => scroll.PressThumb(pressInVr, pointer.Y, thumb, track, max),
            dragAt: p => scroll.Move(pressInVr, p.Y, track, thumb.Height, max),
            released: _ => scroll.Release(pressInVr));
    }

    /// <summary>A list item that answers a click, and scrolls the list when it is dragged (a drag of more than a few pixels is no click).</summary>
    private void ScrollItemTarget(string name, Rectangle bounds, Rectangle track, Action click, int radius = 12, int inset = 0, Rectangle? shape = null)
    {
        int thumbHeight = ScrollMax > 0 ? ScrollThumb(track, track.Height, track.Height + ScrollMax, 0).Height : track.Height;
        int max = ScrollMax;
        Target(name, bounds, shape: shape, radius: radius, inset: inset, bobs: false,
            click: () => { if (!swallowClick) click(); },
            press: () => { swallowClick = false; scroll.PressList(pressInVr, pointer.Y); },
            dragAt: p => scroll.Move(pressInVr, p.Y, track, thumbHeight, max),
            released: _ => swallowClick = scroll.Release(pressInVr));
    }

    /// <summary>For a page that just opened: scrolls so the current item is in view. Called before <see cref="ScrollBar"/>, so the thumb already stands at the new place.</summary>
    private void OpenScrolledTo(int top, int height, int viewport, int content)
    {
        ScrollMax = Math.Max(0, content - viewport);
        ScrollIntoView(top - 3, top + height + 3, viewport);
    }

    /// <summary>Scrolls (no glide) so that the pixel range top..bottom of the list is inside its viewport; used when a list item was selected or added.</summary>
    private void ScrollIntoView(int top, int bottom, int viewport)
    {
        float offset = scroll.Offset;
        if (top < offset) offset = top;
        else if (bottom > offset + viewport) offset = bottom - viewport;
        scroll.To(offset, ScrollMax, false);
    }
}
