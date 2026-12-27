// OpenVR devices: head and hand poses, controller indexes, battery readout.
using System.Runtime.InteropServices;

namespace OvrBasics;

/// <summary>Which hand.</summary>
internal enum Hand { Left, Right }

/// <summary>ETrackedDeviceClass (the ones this app cares about).</summary>
internal enum DeviceClass { Other = 0, Headset = 1, Controller = 2, Tracker = 3 }

/// <summary>ETrackedControllerRole of a controller (None for everything else).</summary>
internal enum ControllerRole { None = 0, Left = 1, Right = 2 }

/// <summary>
/// One connected tracked device with its battery. <see cref="Percent"/> is 0..100 and only meaningful when <see cref="ProvidesBattery"/>.
/// <see cref="Label"/> is a stable name: "model (serial)" (or whichever exists), the same for the same device across reads.
/// </summary>
internal readonly record struct DeviceBattery(
    uint Index, DeviceClass Class, ControllerRole Role, bool ProvidesBattery, int Percent, bool IsCharging, string Serial, string Model, string Label);

internal sealed unsafe partial class OpenVr
{
    /// <summary>Standing-space pose of any tracked device (default = not tracked). Index 0 is the headset.</summary>
    public TrackedPose DevicePose(uint index)
    {
        if (index >= 64) return default;
        TrackedPose* poses = stackalloc TrackedPose[64];
        ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(Standing, 0, poses, index + 1);
        return poses[index];
    }

    /// <summary>The poses of devices 0 .. <paramref name="count"/> - 1 in one native call (count up to 64; slots of devices that are not tracked stay default).</summary>
    public void DevicePoses(TrackedPose[] poses, int count)
    {
        count = Math.Clamp(count, 0, Math.Min(64, poses.Length));
        if (count == 0) return;
        fixed (TrackedPose* first = poses)
            ((delegate* unmanaged<int, float, TrackedPose*, uint, void>)Slot(system, 12))(Standing, 0, first, (uint)count);
    }

    public TrackedPose HeadPose() => DevicePose(0);

    /// <summary>Tracked device index of a hand's controller (uint.MaxValue when that hand has none). By controller role.</summary>
    public uint HandIndex(Hand hand)
    {
        uint index = ((delegate* unmanaged<int, uint>)Slot(system, 18))(hand == Hand.Left ? 1 : 2); // GetTrackedDeviceIndexForControllerRole
        return index is 0 or >= 64 ? uint.MaxValue : index;
    }

    /// <summary>Standing-space pose of a hand's controller (default when it has none).</summary>
    public TrackedPose HandPose(Hand hand) => HandIndex(hand) is var index && index != uint.MaxValue ? DevicePose(index) : default;

    public bool IsDeviceConnected(uint index) => index < 64 && ((delegate* unmanaged<uint, byte>)Slot(system, 21))(index) != 0;

    /// <summary>The headset, controllers and trackers that are connected now, with battery state. Other classes (base stations) are skipped. About 10 native calls per device: read it once a second, not every frame.</summary>
    public IReadOnlyList<DeviceBattery> ReadBatteries()
    {
        var result = new List<DeviceBattery>();
        var deviceClass = (delegate* unmanaged<uint, int>)Slot(system, 20);
        var connected = (delegate* unmanaged<uint, byte>)Slot(system, 21);
        var role = (delegate* unmanaged<uint, int>)Slot(system, 19); // GetControllerRoleForTrackedDeviceIndex
        for (uint index = 0; index < 64; index++)
        {
            if (connected(index) == 0) continue;
            int kind = deviceClass(index);
            if (kind is not (1 or 2 or 3)) continue;
            int error = 0;
            // Prop_DeviceProvidesBatteryStatus_Bool 1026, Prop_DeviceBatteryPercentage_Float 1012 (0..1), Prop_DeviceIsCharging_Bool 1011.
            bool provides = ((delegate* unmanaged<uint, int, int*, byte>)Slot(system, 22))(index, 1026, &error) != 0 && error == 0;
            int percent = 0;
            bool charging = false;
            if (provides)
            {
                float fraction = ((delegate* unmanaged<uint, int, int*, float>)Slot(system, 23))(index, 1012, &error);
                percent = error == 0 && float.IsFinite(fraction) ? Math.Clamp((int)MathF.Round(fraction * 100), 0, 100) : 0;
                charging = ((delegate* unmanaged<uint, int, int*, byte>)Slot(system, 22))(index, 1011, &error) != 0;
            }
            // Prop_SerialNumber_String 1002, Prop_ModelNumber_String 1001 (Prop_RenderModelName_String 1003 as fallback).
            string serial = DeviceString(index, 1002), model = DeviceString(index, 1001);
            if (model.Length == 0) model = DeviceString(index, 1003);
            string label = model.Length > 0 && serial.Length > 0 ? $"{model} ({serial})" : model.Length > 0 ? model : serial.Length > 0 ? serial : $"Device {index}";
            int controllerRole = kind == 2 ? role(index) : 0;
            result.Add(new DeviceBattery(index, (DeviceClass)kind, controllerRole is 1 or 2 ? (ControllerRole)controllerRole : ControllerRole.None,
                provides, percent, charging, serial, model, label));
        }
        return result;
    }

    private string DeviceString(uint index, int property)
    {
        byte* buffer = stackalloc byte[256];
        int error = 0;
        // IVRSystem_026 slot 28: GetStringTrackedDeviceProperty(index, prop, buffer, size, error*), returns the length with the terminator.
        uint length = ((delegate* unmanaged<uint, int, byte*, uint, int*, uint>)Slot(system, 28))(index, property, buffer, 256, &error);
        return error != 0 || length < 2 || length > 256 ? "" : System.Text.Encoding.UTF8.GetString(buffer, (int)length - 1).Trim();
    }
}
