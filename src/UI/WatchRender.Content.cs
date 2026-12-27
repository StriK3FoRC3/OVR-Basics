// WatchRender, button content: the label alone (as always), or an icon with or without the name. One routine for the idle, the lit and the editor button.
namespace OvrBasics;

/// <summary>Where the icon and the name go in a face: <see cref="HasIcon"/> / <see cref="HasLabel"/> say which boxes count.</summary>
internal readonly record struct ButtonBoxes(RectangleF Icon, RectangleF Label, bool HasIcon, bool HasLabel);

internal static partial class WatchRender
{
    /// <summary>Icon side as a part of the face height: with a name under it, and alone.</summary>
    internal const float IconWithNameSide = .46f, IconOnlySide = .60f;
    /// <summary>With an icon the name is one smaller line: start size in pixels (scale 1), line height and gap to the icon as parts of the face height.</summary>
    internal const int IconLabelPixels = 30;
    private const float IconLabelLine = .32f, IconLabelGap = .03f;
    private const float IconShadowOffset = 1, IconMinStroke = 1.5f, OwnImageDimmedAlpha = .45f;

    /// <summary>
    /// The boxes of a button face. No icon: the name gets the whole face. Icon and name: the icon (46 % of the face height) and a one line name below it, the group centred.
    /// Icon only (no name wanted or an empty name): the icon is 60 % of the face height, centred.
    /// </summary>
    internal static ButtonBoxes ContentLayout(RectangleF face, bool hasIcon, bool showName, bool labelEmpty)
    {
        if (!hasIcon) return new ButtonBoxes(RectangleF.Empty, face, false, true);
        float centre = face.X + face.Width / 2;
        if (!showName || labelEmpty)
        {
            float only = Math.Min(IconOnlySide * face.Height, face.Width);
            return new ButtonBoxes(new RectangleF(centre - only / 2, face.Y + (face.Height - only) / 2, only, only), RectangleF.Empty, true, false);
        }
        float side = Math.Min(IconWithNameSide * face.Height, face.Width), gap = IconLabelGap * face.Height, line = IconLabelLine * face.Height;
        float top = face.Y + (face.Height - (side + gap + line)) / 2;
        return new ButtonBoxes(new RectangleF(centre - side / 2, top, side, side), new RectangleF(face.X, top + side + gap, face.Width, line), true, true);
    }

    /// <summary>True when the key names an icon that can be drawn now: a built-in one or an own image that loads.</summary>
    internal static bool IconAvailable(string? icon) => ButtonIcons.TryGet(icon, out _) || ButtonIconStore.IsFileKey(icon) && ButtonIconImages.IsAvailable(icon);

    /// <summary>
    /// The content of one button face in <paramref name="ink"/> (the label colour of its state). Without an icon (or when it is not available) this is exactly the label as before.
    /// <paramref name="dimmed"/> = the unavailable look (own images at 45 %). <paramref name="minPixels"/> keeps the name readable: when its start size would be smaller, the icon stays alone.
    /// </summary>
    private static void DrawContent(Graphics g, string label, string icon, bool showName, RectangleF face, Color ink, bool dimmed, float scale = 1, float minPixels = 0)
    {
        using var text = new SolidBrush(ink);
        if (!IconAvailable(icon))
        {
            DrawLabel(g, label, face, text, scale, minPixels);
            return;
        }
        bool named = showName && IconLabelPixels * scale >= minPixels;
        var boxes = ContentLayout(face, true, named, label.Length == 0);
        if (ButtonIcons.TryGet(icon, out var glass))
        {
            float stroke = Math.Max(24f / 11, IconMinStroke * 24 / boxes.Icon.Width); // design units: side / 11 pixels, at least 1.5 pixels
            if (ink != DarkLabel) // a shadow would only smear a dark icon
            {
                var shadow = boxes.Icon;
                shadow.Y += Math.Max(IconShadowOffset, MathF.Round(scale));
                GlassIcons.Draw(g, glass, shadow, Color.FromArgb(LabelShadowAlpha, Rgb(0x07080D)), stroke);
            }
            GlassIcons.Draw(g, glass, boxes.Icon, ink, stroke);
        }
        else ButtonIconImages.Draw(g, icon, boxes.Icon, dimmed ? OwnImageDimmedAlpha : 1f);
        if (boxes.HasLabel) DrawLabel(g, label, boxes.Label, text, scale, minPixels, IconLabelPixels);
    }
}
