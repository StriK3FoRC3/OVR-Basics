// WatchPose: pure pose maths of the wrist watch (ported from OVR Space Control WristMenu.cs): matrix multiply and inverse, validation of a saved pose, default poses, view angle.
// Matrix34 = OpenVR 3x4 row-major rigid transform, column-vector convention (p' = R * p + t). A controller points along its -Z axis, +Y is up.
using System.Numerics;

namespace OvrBasics;

internal static class WatchPose
{
    /// <summary>A saved pose farther than this from its controller (metres) is rejected.</summary>
    public const float MaxDistance = 1f;

    // Design 7.2: the poses of the watch relative to the left and the right controller (12 values, row-major: three rows of rotation + translation).
    public static readonly float[] DefaultLeft =
    [
        0.88250923f, -0.29107943f, -0.36939162f, -0.035188854f,
        0.2608454f, -0.35060993f, 0.8994623f, 0.030813336f,
        -0.39132732f, -0.8901379f, -0.23348978f, 0.06905872f
    ];

    public static readonly float[] DefaultRight =
    [
        0.9058363f, -0.012356594f, 0.42344773f, 0.03610009f,
        -0.4058119f, -0.31214374f, 0.85900116f, 0.015479431f,
        0.121562235f, -0.94995457f, -0.28776556f, 0.06183994f
    ];

    public static Matrix34 DefaultPose(WatchHand hand)
    {
        float[] v = hand == WatchHand.Right ? DefaultRight : DefaultLeft;
        return new Matrix34(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11]);
    }

    /// <summary>a * b: first b, then a (b is relative to a). Both rigid.</summary>
    public static Matrix34 Multiply(Matrix34 a, Matrix34 b) => Matrix34.FromBasis(
        a.Rotate(b.Rotate(Vector3.UnitX)), a.Rotate(b.Rotate(Vector3.UnitY)), a.Rotate(b.Rotate(Vector3.UnitZ)),
        a.Rotate(b.Position) + a.Position);

    /// <summary>Inverse of a rigid transform (rotation + translation).</summary>
    public static Matrix34 Inverse(Matrix34 m) => Matrix34.FromBasis(
        m.Unrotate(Vector3.UnitX), m.Unrotate(Vector3.UnitY), m.Unrotate(Vector3.UnitZ), -m.Unrotate(m.Position));

    public static float[] ToArray(Matrix34 m) => [m.XX, m.XY, m.XZ, m.TX, m.YX, m.YY, m.YZ, m.TY, m.ZX, m.ZY, m.ZZ, m.TZ];

    /// <summary>
    /// Validates a pose read from settings or just grabbed: re-orthonormalises it (a drifted or hand-edited file can not skew the overlay) and returns null when it is
    /// not 12 finite values, has a collapsed axis or is farther than <see cref="MaxDistance"/> from the controller.
    /// </summary>
    public static Matrix34? Sanitize(float[]? values)
    {
        if (values is not { Length: 12 } || values.Any(v => !float.IsFinite(v))) return null;
        var m = new Matrix34(values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7], values[8], values[9], values[10], values[11]);
        var z = m.Rotate(Vector3.UnitZ);
        var y = m.Rotate(Vector3.UnitY);
        if (z.LengthSquared() < 1e-6f || y.LengthSquared() < 1e-6f || !(m.Position.Length() <= MaxDistance)) return null;
        z = Vector3.Normalize(z);
        var x = Vector3.Cross(y, z);
        if (x.LengthSquared() < 1e-6f) return null;
        x = Vector3.Normalize(x);
        return Matrix34.FromBasis(x, Vector3.Cross(z, x), z, m.Position);
    }

    /// <summary>Angle in degrees between the panel's front normal and the direction to the eyes (0 = facing them).</summary>
    public static float ViewAngle(Matrix34 panel, Vector3 eye)
    {
        var toEye = eye - panel.Position;
        if (toEye.LengthSquared() < 1e-8f) return 0;
        float cos = Vector3.Dot(Vector3.Normalize(toEye), panel.Rotate(Vector3.UnitZ));
        return MathF.Acos(Math.Clamp(cos, -1, 1)) * 180 / MathF.PI;
    }
}
