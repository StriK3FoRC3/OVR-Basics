// Matrix34: OpenVR HmdMatrix34_t (3x4 row-major rigid transform) with small vector helpers.
using System.Numerics;
using System.Runtime.InteropServices;

namespace OvrBasics;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct Matrix34(
    float XX, float XY, float XZ, float TX,
    float YX, float YY, float YZ, float TY,
    float ZX, float ZY, float ZZ, float TZ)
{
    public static Matrix34 Identity => new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0);
    public Vector3 Position => new(TX, TY, TZ);
    public Vector3 Forward => new(-XZ, -YZ, -ZZ);
    public Vector3 Rotate(Vector3 value) => new(
        XX * value.X + XY * value.Y + XZ * value.Z,
        YX * value.X + YY * value.Y + YZ * value.Z,
        ZX * value.X + ZY * value.Y + ZZ * value.Z);

    public Vector3 Unrotate(Vector3 value) => new(
        XX * value.X + YX * value.Y + ZX * value.Z,
        XY * value.X + YY * value.Y + ZY * value.Z,
        XZ * value.X + YZ * value.Y + ZZ * value.Z);

    public Vector3 Transform(Vector3 point) => Rotate(point) + Position;

    public static Matrix34 FromBasis(Vector3 x, Vector3 y, Vector3 z, Vector3 position) =>
        new(x.X, y.X, z.X, position.X, x.Y, y.Y, z.Y, position.Y, x.Z, y.Z, z.Z, position.Z);

    public Matrix34 Translate(Vector3 delta) => this with
    {
        TX = TX + delta.X, TY = TY + delta.Y, TZ = TZ + delta.Z
    };

    public bool Matches(Matrix34 other) =>
        Vector3.DistanceSquared(Position, other.Position) < .000004f &&
        Vector3.DistanceSquared(Rotate(Vector3.UnitX), other.Rotate(Vector3.UnitX)) < .000004f &&
        Vector3.DistanceSquared(Rotate(Vector3.UnitY), other.Rotate(Vector3.UnitY)) < .000004f &&
        Vector3.DistanceSquared(Rotate(Vector3.UnitZ), other.Rotate(Vector3.UnitZ)) < .000004f;
}
