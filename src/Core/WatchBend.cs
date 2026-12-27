// WatchBend: the wrap-around-the-arm geometry of the watch. Pure maths, no OpenVR calls.
// SteamVR's own overlay curvature bends toward the eyes (concave), the wrong way for a wrist. So the one watch texture is cut into flat strips
// (one overlay each, same texture, different texture bounds) laid on a cylinder: the middle is nearest to the viewer, the edges bend back toward the arm.
//
// Conventions (same as OpenVR overlays and Matrix34): PANEL space has X right, Y up, +Z = front normal (toward the viewer), origin = panel centre.
// Matrix34 is a 3x4 ROW-major rigid transform (rotation columns are the images of the unit axes; translation in the 4th column), column-vector convention: p' = R * p + t.
// Right-handed coordinates, as in OpenVR (+Y up, -Z forward for a controller or the headset).
using System.Numerics;

namespace OvrBasics;

/// <summary>One flat strip: <see cref="Local"/> is its centre pose in panel space (its own +Z is the strip's front normal); the overlay width in metres is <see cref="WidthMeters"/>.</summary>
internal sealed record WatchStrip(Matrix34 Local, float WidthMeters, float HeightMeters, float UMin, float VMin, float UMax, float VMax);

internal static class WatchBend
{
    /// <summary>Full bend (100 %) wraps this many degrees.</summary>
    public const float MaxArcDegrees = 120;
    /// <summary>One strip per this many degrees of arc (at most <see cref="MaxStrips"/>).</summary>
    public const float StripDegrees = 6;
    public const int MaxStrips = 16;
    /// <summary>The pointer reaches this far (metres).</summary>
    public const float Reach = 1.5f;

    /// <summary>Strip count for a bend: 1 (flat) at 0 %, else ceil(arc / 6 degrees), 1..16.</summary>
    public static int StripCount(int bendPercent)
    {
        if (bendPercent <= 0) return 1;
        double arc = Math.Clamp(bendPercent, 0, 100) / 100.0 * MaxArcDegrees;
        return Math.Clamp((int)Math.Ceiling(arc / StripDegrees - 1e-6), 1, MaxStrips);
    }

    /// <summary>
    /// The strips of a panel <paramref name="widthMeters"/> x <paramref name="heightMeters"/>. <see cref="WatchBendAxis.Rows"/> bends about the X axis (horizontal bands, top first);
    /// <see cref="WatchBendAxis.Columns"/> bends about the Y axis (vertical bands, left first). v = 0 is the top of the texture.
    /// The strips are chords of a circle of radius R = s / (2 sin(delta/2)) with centre (0, 0, -R) (s = strip length, delta = arc / count): the polyline is symmetric
    /// about the panel centre, neighbours share their edge exactly and the middle of the arc touches z = 0.
    /// </summary>
    public static IReadOnlyList<WatchStrip> Build(float widthMeters, float heightMeters, int bendPercent, WatchBendAxis axis)
    {
        int count = StripCount(bendPercent);
        bool rows = axis == WatchBendAxis.Rows;
        if (count == 1) return [new WatchStrip(Matrix34.Identity, widthMeters, heightMeters, 0, 0, 1, 1)];

        double arc = Math.Clamp(bendPercent, 0, 100) / 100.0 * MaxArcDegrees * Math.PI / 180;
        double delta = arc / count;
        double length = rows ? heightMeters : widthMeters, step = length / count;
        double radius = step / (2 * Math.Sin(delta / 2));
        var strips = new List<WatchStrip>(count);
        for (int i = 0; i < count; i++)
        {
            // Vertex k of the polyline lies on the circle at angle a(k) from the +Z axis. Columns: left to right (angle grows toward +X). Rows: top to bottom (angle shrinks, the top is +Y).
            double a0 = rows ? (count / 2.0 - i) * delta : (i - count / 2.0) * delta;
            double a1 = rows ? (count / 2.0 - i - 1) * delta : (i + 1 - count / 2.0) * delta;
            double mid = (a0 + a1) / 2;
            var p0 = Vertex(radius, a0, rows);
            var p1 = Vertex(radius, a1, rows);
            var centre = (p0 + p1) / 2;
            float sin = (float)Math.Sin(mid), cos = (float)Math.Cos(mid);
            Matrix34 local;
            WatchStrip strip;
            if (rows)
            {
                // Normal tilts up for the top strip (+Y side); the strip's own up is the tangent.
                local = Matrix34.FromBasis(Vector3.UnitX, new Vector3(0, cos, -sin), new Vector3(0, sin, cos), centre);
                strip = new WatchStrip(local, widthMeters, (float)step, 0, i / (float)count, 1, (i + 1) / (float)count);
            }
            else
            {
                local = Matrix34.FromBasis(new Vector3(cos, 0, -sin), Vector3.UnitY, new Vector3(sin, 0, cos), centre);
                strip = new WatchStrip(local, (float)step, heightMeters, i / (float)count, 0, (i + 1) / (float)count, 1);
            }
            strips.Add(strip);
        }
        return strips;
    }

    /// <summary>
    /// How far the furthest strip edge lies behind the panel plane (z = 0), in metres: 0 for a flat watch, R * (1 - cos(arc / 2)) when bent (the outer edges of the arc).
    /// The grab pad sits this far (plus a margin) behind the panel, so it is never in front of a strip.
    /// </summary>
    public static float BackDepth(IReadOnlyList<WatchStrip> strips)
    {
        float depth = 0;
        foreach (var strip in strips)
            foreach (float sx in new[] { -.5f, .5f })
                foreach (float sy in new[] { -.5f, .5f })
                    depth = Math.Max(depth, -strip.Local.Transform(new Vector3(sx * strip.WidthMeters, sy * strip.HeightMeters, 0)).Z);
        return depth;
    }

    /// <summary>A polyline vertex on the circle (centre (0, 0, -R)) at angle <paramref name="angle"/> from +Z, bending about X (rows: Y changes) or Y (columns: X changes).</summary>
    private static Vector3 Vertex(double radius, double angle, bool rows)
    {
        float along = (float)(radius * Math.Sin(angle)), z = (float)(radius * (Math.Cos(angle) - 1));
        return rows ? new Vector3(0, along, z) : new Vector3(along, 0, z);
    }

    /// <summary>
    /// The nearest front-side hit of the ray over all strips. <paramref name="panelPose"/> is the panel-to-world pose, the ray is in world space (direction need not be unit length).
    /// <paramref name="uv"/> is in the whole texture, (0, 0) = top left. Back-side hits (the back shows a mirror image) and hits beyond <paramref name="maxDistance"/> do not count.
    /// </summary>
    public static bool Raycast(IReadOnlyList<WatchStrip> strips, Matrix34 panelPose, Vector3 origin, Vector3 direction, float maxDistance, out PointF uv, out float distance) =>
        Raycast(strips, panelPose, origin, direction, maxDistance, out uv, out distance, out _);

    /// <summary>As above; <paramref name="strip"/> is the index of the strip hit (-1 for none).</summary>
    public static bool Raycast(IReadOnlyList<WatchStrip> strips, Matrix34 panelPose, Vector3 origin, Vector3 direction, float maxDistance, out PointF uv, out float distance, out int strip)
    {
        uv = default;
        distance = 0;
        strip = -1;
        float length = direction.Length();
        if (!(length > 1e-6f) || !float.IsFinite(length)) return false;
        direction /= length;
        bool hit = false;
        float best = float.MaxValue;
        const float Tolerance = 1e-4f; // inclusive edges: a ray exactly on a shared edge must not fall between two strips
        for (int index = 0; index < strips.Count; index++)
        {
            var s = strips[index];
            var world = WatchPose.Multiply(panelPose, s.Local);
            var normal = world.Rotate(Vector3.UnitZ);
            float facing = Vector3.Dot(direction, normal);
            if (facing > -1e-4f) continue; // parallel, or seen from behind
            float t = Vector3.Dot(world.Position - origin, normal) / facing;
            if (t <= 0 || t > maxDistance || t >= best) continue;
            var local = world.Unrotate(origin + direction * t - world.Position);
            float fx = local.X / s.WidthMeters + .5f, fy = .5f - local.Y / s.HeightMeters;
            if (fx < -Tolerance || fx > 1 + Tolerance || fy < -Tolerance || fy > 1 + Tolerance) continue;
            fx = Math.Clamp(fx, 0, 1);
            fy = Math.Clamp(fy, 0, 1);
            best = t;
            strip = index;
            hit = true;
            uv = new PointF(s.UMin + fx * (s.UMax - s.UMin), s.VMin + fy * (s.VMax - s.VMin));
        }
        distance = hit ? best : 0;
        return hit;
    }
}
