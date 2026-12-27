// Glass icons for the watch buttons (media, devices, symbols, arrows), same style as GlassIcons: 24-unit box, outlines.
using System.Drawing.Drawing2D;

namespace OvrBasics;

internal static partial class GlassIcons
{
    private const string SpeakerBody = "M3 9h4l5-4v14l-5-4H3z";
    private const string Slash = "M4 4l16 16";

    /// <summary>Filled parts of the button icons (only the record dot so far).</summary>
    private static void DrawFills(Graphics g, GlassIcon icon, Color color)
    {
        if (icon != GlassIcon.Record) return;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, 12 - 4.5f, 12 - 4.5f, 9, 9);
    }

    private static IEnumerable<GraphicsPath> ButtonPaths(GlassIcon icon)
    {
        switch (icon)
        {
            case GlassIcon.Pause:
                yield return Parse("M6 4h4v16H6zM14 4h4v16h-4z");
                break;
            case GlassIcon.PlayPause:
                yield return Parse("M3 5l9 7-9 7z");
                yield return Parse("M16 5v14M21 5v14");
                break;
            case GlassIcon.Stop:
                yield return InterfaceStyle.Rounded(new RectangleF(5, 5, 14, 14), 3);
                break;
            case GlassIcon.Previous:
                yield return Parse("M5 5v14");
                yield return Parse("M19 5l-10 7 10 7z");
                break;
            case GlassIcon.Next:
                yield return Parse("M19 5v14");
                yield return Parse("M5 5l10 7-10 7z");
                break;
            case GlassIcon.Record:
                yield return Circle(12, 12, 9);
                break;
            case GlassIcon.Music:
                yield return Parse("M9 18V5l11-2v13");
                yield return Circle(6.5f, 18, 2.5f);
                yield return Circle(17.5f, 16, 2.5f);
                break;
            case GlassIcon.VolumeUp:
                yield return Parse(SpeakerBody);
                yield return Parse("M18 9v6M15 12h6");
                break;
            case GlassIcon.VolumeDown:
                yield return Parse(SpeakerBody);
                yield return Parse("M15 12h6");
                break;
            case GlassIcon.VolumeMute:
                yield return Parse(SpeakerBody);
                yield return Parse("M15 9l6 6M21 9l-6 6");
                break;
            case GlassIcon.Speaker:
                yield return Parse(SpeakerBody);
                yield return Arc(12, 12, 5, -50, 100);
                yield return Arc(12, 12, 9, -50, 100);
                break;
            case GlassIcon.Mic:
            case GlassIcon.MicOff:
                yield return InterfaceStyle.Rounded(new RectangleF(9, 3, 6, 11), 3);
                yield return Arc(12, 11, 7, 0, 180);
                yield return Parse("M12 18v3M8.5 21h7");
                if (icon == GlassIcon.MicOff) yield return Parse(Slash);
                break;
            case GlassIcon.Headphones:
                yield return Arc(12, 11, 8, 180, 180);
                yield return Parse("M4 11v2M20 11v2");
                yield return InterfaceStyle.Rounded(new RectangleF(3, 13, 4, 7), 2);
                yield return InterfaceStyle.Rounded(new RectangleF(17, 13, 4, 7), 2);
                break;
            case GlassIcon.Camera:
                yield return InterfaceStyle.Rounded(new RectangleF(2, 7, 20, 13), 3);
                yield return Parse("M8 7l1.5-3h5L16 7");
                yield return Circle(12, 13.5f, 3.5f);
                break;
            case GlassIcon.Video:
                yield return InterfaceStyle.Rounded(new RectangleF(2, 6, 14, 12), 3);
                yield return Parse("M16 10l6-3v10l-6-3");
                break;
            case GlassIcon.Monitor:
                yield return InterfaceStyle.Rounded(new RectangleF(2, 4, 20, 13), 2.5f);
                yield return Parse("M12 17v3M8 20h8");
                break;
            case GlassIcon.Globe:
                yield return Circle(12, 12, 9);
                var meridian = new GraphicsPath();
                meridian.AddEllipse(8, 3, 8, 18);
                yield return meridian;
                yield return Parse("M3 12h18");
                break;
            case GlassIcon.Folder:
                yield return Parse("M3 5h6.5l2 3H21v11H3z");
                break;
            case GlassIcon.Chat:
                var bubble = new GraphicsPath();
                bubble.AddArc(3, 3, 8, 8, 180, 90);
                bubble.AddArc(13, 3, 8, 8, 270, 90);
                bubble.AddArc(13, 10, 8, 8, 0, 90);
                bubble.AddLine(12, 18, 8, 21.5f);
                bubble.AddLine(8, 21.5f, 8, 18);
                bubble.AddArc(3, 10, 8, 8, 90, 90);
                bubble.CloseFigure();
                yield return bubble;
                break;
            case GlassIcon.Home:
                yield return Parse("M3 11l9-8 9 8");
                yield return Parse("M5 9.5V21h5v-6h4v6h5V9.5");
                break;
            case GlassIcon.Search:
                yield return Circle(10, 10, 7);
                yield return Parse("M15 15l6 6");
                break;
            case GlassIcon.Power:
                yield return Arc(12, 12, 8, -60, 300);
                yield return Parse("M12 2.5v9");
                break;
            case GlassIcon.Eye:
            case GlassIcon.EyeOff:
                var eye = new GraphicsPath();
                eye.AddBezier(2, 12, 7, 3, 17, 3, 22, 12);
                eye.AddBezier(22, 12, 17, 21, 7, 21, 2, 12);
                yield return eye;
                yield return Circle(12, 12, 3);
                if (icon == GlassIcon.EyeOff) yield return Parse(Slash);
                break;
            case GlassIcon.Heart:
                var heart = new GraphicsPath();
                heart.AddBezier(12, 20.5f, 6, 16, 2.5f, 12.5f, 2.5f, 8.5f);
                heart.AddBezier(2.5f, 8.5f, 2.5f, 5.5f, 4.8f, 3.5f, 7.5f, 3.5f);
                heart.AddBezier(7.5f, 3.5f, 9.5f, 3.5f, 11.2f, 4.6f, 12, 6.5f);
                heart.AddBezier(12, 6.5f, 12.8f, 4.6f, 14.5f, 3.5f, 16.5f, 3.5f);
                heart.AddBezier(16.5f, 3.5f, 19.2f, 3.5f, 21.5f, 5.5f, 21.5f, 8.5f);
                heart.AddBezier(21.5f, 8.5f, 21.5f, 12.5f, 18, 16, 12, 20.5f);
                heart.CloseFigure();
                yield return heart;
                break;
            case GlassIcon.Bell:
            case GlassIcon.BellOff:
                var bell = new GraphicsPath();
                bell.AddBezier(5, 18, 6.5f, 16.5f, 7, 14, 7, 10);
                bell.AddBezier(7, 10, 7, 6.5f, 9, 4.5f, 12, 4.5f);
                bell.AddBezier(12, 4.5f, 15, 4.5f, 17, 6.5f, 17, 10);
                bell.AddBezier(17, 10, 17, 14, 17.5f, 16.5f, 19, 18);
                bell.CloseFigure();
                yield return bell;
                yield return Parse("M12 3v1.5M10 21h4");
                if (icon == GlassIcon.BellOff) yield return Parse(Slash);
                break;
            case GlassIcon.Sun:
                yield return Circle(12, 12, 4);
                var rays = new GraphicsPath();
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4;
                    float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
                    rays.StartFigure();
                    rays.AddLine(12 + 7 * cos, 12 + 7 * sin, 12 + 10 * cos, 12 + 10 * sin);
                }
                yield return rays;
                break;
            case GlassIcon.Moon:
                var moon = new GraphicsPath();
                moon.AddArc(3, 3, 18, 18, 5, 260);
                moon.AddArc(9.84f, 0.16f, 14, 14, 216.5f, -163);
                moon.CloseFigure();
                yield return moon;
                break;
            case GlassIcon.Flag:
                yield return Parse("M5 21V3");
                yield return Parse("M5 4h13l-3 4.5 3 4.5H5");
                break;
            case GlassIcon.Pin:
                var pin = new GraphicsPath();
                pin.AddArc(5.5f, 2.5f, 13, 13, 147.2f, 245.6f);
                pin.AddLine(18.2f, 12, 12, 21);
                pin.CloseFigure();
                yield return pin;
                yield return Circle(12, 9, 2.3f);
                break;
            case GlassIcon.Minus:
                yield return Parse("M5 12h14");
                break;
            case GlassIcon.Close:
                yield return Parse("M6 6l12 12M18 6L6 18");
                break;
            case GlassIcon.Undo:
            case GlassIcon.Redo:
                var turn = new GraphicsPath();
                turn.AddLine(4, 9, 14, 9);
                turn.AddArc(8.5f, 9, 11, 11, -90, 180);
                turn.AddLine(14, 20, 9, 20);
                var head = Parse("M9 14L4 9l5-5");
                if (icon == GlassIcon.Redo) { Mirror(turn); Mirror(head); }
                yield return turn;
                yield return head;
                break;
            case GlassIcon.Save:
                yield return Parse("M4 3h12l4 4v14H4z");
                yield return Parse("M8 3v5h7V3");
                yield return Parse("M7 21v-7h10v7");
                break;
            case GlassIcon.Copy:
                yield return Parse("M9 15H3V3h12v6");
                yield return InterfaceStyle.Rounded(new RectangleF(9, 9, 12, 12), 2.5f);
                break;
            case GlassIcon.ArrowLeft:
                yield return Parse("M19 12H5M10 7l-5 5 5 5");
                break;
            case GlassIcon.ArrowUp:
                yield return Parse("M12 19V5M7 10l5-5 5 5");
                break;
            case GlassIcon.ArrowDown:
                yield return Parse("M12 5v14M7 14l5 5 5-5");
                break;
        }
    }

    /// <summary>An open arc of a circle; angles in degrees, clockwise from the right.</summary>
    private static GraphicsPath Arc(float x, float y, float radius, float start, float sweep)
    {
        var path = new GraphicsPath();
        path.AddArc(x - radius, y - radius, radius * 2, radius * 2, start, sweep);
        return path;
    }

    /// <summary>Flips a path left to right inside the 24-unit box.</summary>
    private static void Mirror(GraphicsPath path)
    {
        using var flip = new Matrix(-1, 0, 0, 1, 24, 0);
        path.Transform(flip);
    }
}
