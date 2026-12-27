// OpenVR native struct shared outside OpenVr: TrackedPose (TrackedDevicePose_t).
using System.Runtime.InteropServices;

namespace OvrBasics;

[StructLayout(LayoutKind.Explicit, Size = 80)]
internal struct TrackedPose
{
    [FieldOffset(0)] public Matrix34 Matrix;
    /// <summary>vVelocity (HmdVector3_t, m/s) in standing space.</summary>
    [FieldOffset(48)] public float VelocityX;
    [FieldOffset(52)] public float VelocityY;
    [FieldOffset(56)] public float VelocityZ;
    [FieldOffset(72)] public int TrackingResult;
    [FieldOffset(76)] public byte Valid;
    [FieldOffset(77)] public byte Connected;
    /// <summary>The pose is valid, the device is connected and tracking is running (ETrackingResult 200).</summary>
    public readonly bool Tracked => Valid != 0 && Connected != 0 && TrackingResult == 200;
}
