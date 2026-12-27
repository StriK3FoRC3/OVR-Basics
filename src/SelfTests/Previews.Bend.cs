// Bend previews: the bent watch software-rendered in perspective (pinhole camera, one WatchBend.Raycast per sample) so the wrap can be checked without a headset.
using System.Drawing.Imaging;
using System.Numerics;

namespace OvrBasics;

internal static partial class Previews
{
    private const int BendSize = 900;
    private const float BendCameraDistance = .30f, BendFill = .70f;

    private static IEnumerable<string> BendPreviews(string folder)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        try
        {
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb, InterfaceStyle.DefaultAccent2Rgb);
            var settings = AppSettings.Defaults();
            settings.Validate();
            var info = FakeInfo();
            var layout = WatchLayout.Create(settings, info);
            using var watch = new Bitmap(layout.UploadSize.Width, layout.UploadSize.Height, PixelFormat.Format32bppArgb);
            WatchRender.Render(watch, layout, settings, info, new WatchRenderState());
            var texture = ReadPixels(watch, out int texWidth, out int texHeight);

            // Same world size as WatchHost at 100 %.
            float width = WatchHost.WorldWidth(100, layout);
            float height = width * layout.TextureSize.Height / layout.TextureSize.Width;

            yield return BendPicture(folder, "bend-rows-0.png", texture, texWidth, texHeight, width, height, 0, WatchBendAxis.Rows, 0);
            yield return BendPicture(folder, "bend-rows-35-front.png", texture, texWidth, texHeight, width, height, 35, WatchBendAxis.Rows, 0);
            yield return BendPicture(folder, "bend-rows-35-side.png", texture, texWidth, texHeight, width, height, 35, WatchBendAxis.Rows, 55);
            yield return BendPicture(folder, "bend-rows-100-side.png", texture, texWidth, texHeight, width, height, 100, WatchBendAxis.Rows, 55);
            yield return BendPicture(folder, "bend-columns-35-side.png", texture, texWidth, texHeight, width, height, 35, WatchBendAxis.Columns, 55);
            yield return BendPicture(folder, "bend-columns-100-front.png", texture, texWidth, texHeight, width, height, 100, WatchBendAxis.Columns, 0);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    private static int[] ReadPixels(Bitmap bitmap, out int width, out int height)
    {
        width = bitmap.Width;
        height = bitmap.Height;
        var pixels = new int[width * height];
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * width, width);
        }
        finally { bitmap.UnlockBits(data); }
        return pixels;
    }

    /// <summary>
    /// The panel sits at the origin (+Z toward the viewer). The camera is 0.30 m away on +Z, swung <paramref name="swingDegrees"/> about the panel's X axis (rows)
    /// or Y axis (columns) and looking at the centre, so a swing shows the wrap from the side.
    /// </summary>
    private static string BendPicture(string folder, string name, int[] texture, int texWidth, int texHeight, float width, float height, int bendPercent, WatchBendAxis axis, float swingDegrees)
    {
        var strips = WatchBend.Build(width, height, bendPercent, axis);
        var panel = Matrix34.Identity;
        double swing = swingDegrees * Math.PI / 180;
        float sin = (float)Math.Sin(swing), cos = (float)Math.Cos(swing);
        Vector3 right, up, back; // camera axes in panel space; back = from the panel toward the camera
        if (axis == WatchBendAxis.Rows)
        {
            // Rotation about X moving the camera down (-Y) for a positive swing.
            right = Vector3.UnitX;
            up = new Vector3(0, cos, sin);
            back = new Vector3(0, -sin, cos);
        }
        else
        {
            right = new Vector3(cos, 0, -sin);
            up = Vector3.UnitY;
            back = new Vector3(sin, 0, cos);
        }
        var eye = back * BendCameraDistance;
        float focal = BendFill * BendSize * BendCameraDistance / Math.Max(width, height); // pixels per (metre / metre of depth)
        var normals = strips.Select(s => s.Local.Rotate(Vector3.UnitZ)).ToArray();

        var pixels = new int[BendSize * BendSize];
        int backdrop = WatchBackdrop.ToArgb();
        Parallel.For(0, BendSize, y =>
        {
            for (int x = 0; x < BendSize; x++)
            {
                float r = 0, g = 0, b = 0;
                foreach (var (ox, oy) in new[] { (.25f, .25f), (.75f, .25f), (.25f, .75f), (.75f, .75f) })
                {
                    var direction = -back + right * ((x + ox - BendSize / 2f) / focal) - up * ((y + oy - BendSize / 2f) / focal);
                    int argb = backdrop;
                    if (WatchBend.Raycast(strips, panel, eye, direction, 10, out var uv, out _, out int strip))
                    {
                        direction = Vector3.Normalize(direction);
                        float shade = .75f + .25f * Math.Max(0, Vector3.Dot(normals[strip], -direction));
                        argb = Sample(texture, texWidth, texHeight, uv, backdrop, shade);
                    }
                    r += (argb >> 16) & 255;
                    g += (argb >> 8) & 255;
                    b += argb & 255;
                }
                pixels[y * BendSize + x] = unchecked((int)0xFF000000) | (int)(r / 4 + .5f) << 16 | (int)(g / 4 + .5f) << 8 | (int)(b / 4 + .5f);
            }
        });

        using var bitmap = new Bitmap(BendSize, BendSize, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, BendSize, BendSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < BendSize; y++)
                System.Runtime.InteropServices.Marshal.Copy(pixels, y * BendSize, data.Scan0 + y * data.Stride, BendSize);
        }
        finally { bitmap.UnlockBits(data); }
        return Save(bitmap, folder, name);
    }

    /// <summary>Bilinear texture sample at <paramref name="uv"/> (0..1, top left origin), composited over the backdrop and multiplied by the shade.</summary>
    private static int Sample(int[] texture, int width, int height, PointF uv, int backdrop, float shade)
    {
        float fx = Math.Clamp(uv.X * width - .5f, 0, width - 1), fy = Math.Clamp(uv.Y * height - .5f, 0, height - 1);
        int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
        float tx = fx - x0, ty = fy - y0;
        float a = 0, r = 0, g = 0, b = 0;
        void Add(int px, int py, float weight)
        {
            int c = texture[py * width + px];
            float alpha = ((c >> 24) & 255) / 255f * weight; // premultiplied sum, so transparent texels do not bleed their colour
            a += alpha;
            r += ((c >> 16) & 255) * alpha;
            g += ((c >> 8) & 255) * alpha;
            b += (c & 255) * alpha;
        }
        Add(x0, y0, (1 - tx) * (1 - ty));
        Add(x1, y0, tx * (1 - ty));
        Add(x0, y1, (1 - tx) * ty);
        Add(x1, y1, tx * ty);
        if (a > 1e-6f) { r /= a; g /= a; b /= a; }
        float br = (backdrop >> 16) & 255, bg = (backdrop >> 8) & 255, bb = backdrop & 255;
        r = (r * a + br * (1 - a)) * shade;
        g = (g * a + bg * (1 - a)) * shade;
        b = (b * a + bb * (1 - a)) * shade;
        return (Math.Clamp((int)(r + .5f), 0, 255) << 16) | (Math.Clamp((int)(g + .5f), 0, 255) << 8) | Math.Clamp((int)(b + .5f), 0, 255);
    }
}
