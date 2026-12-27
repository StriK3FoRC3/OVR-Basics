// OpenVR app registration: add / remove this app's manifest, and the hygiene that removes a registration of the same app key made by another exe (an old build folder).
// IVRApplications_008 slots (openvr_capi.h order, checked against VR_IVRApplications_FnTable; 0, 11, 17 and 18 are also used by OVR Space Control):
//   0 AddApplicationManifest, 1 RemoveApplicationManifest, 2 IsApplicationInstalled, 11 IdentifyApplication, 13 GetApplicationsErrorNameFromEnum,
//   14 GetApplicationPropertyString, 17 SetApplicationAutoLaunch, 18 GetApplicationAutoLaunch.
namespace OvrBasics;

internal sealed unsafe partial class OpenVr
{
    /// <summary>VRApplicationProperty_BinaryPath_String.</summary>
    private const int BinaryPathProperty = 13;

    /// <summary>The manifest of this exe: SteamVR\app.vrmanifest next to it.</summary>
    internal static string OwnManifestPath => Path.Combine(Assets, "app.vrmanifest");

    /// <summary>The manifest that belongs to an exe: SteamVR\app.vrmanifest in the exe's folder.</summary>
    internal static string ManifestPathForBinary(string binaryPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(binaryPath))!, "SteamVR", "app.vrmanifest");

    /// <summary>
    /// The manifest to remove when SteamVR has this app key registered for <paramref name="installedBinary"/> and this exe is <paramref name="ownBinary"/>.
    /// Null = nothing to remove: no binary known, not a full path (cannot tell where it lives), or the same exe.
    /// </summary>
    internal static string? StaleManifestPath(string? installedBinary, string? ownBinary)
    {
        if (string.IsNullOrWhiteSpace(installedBinary) || string.IsNullOrWhiteSpace(ownBinary) || !Path.IsPathFullyQualified(installedBinary)) return null;
        string installed = Path.GetFullPath(installedBinary);
        return string.Equals(installed, Path.GetFullPath(ownBinary), StringComparison.OrdinalIgnoreCase) ? null : ManifestPathForBinary(installed);
    }

    /// <summary>Registers this exe's manifest. A registration of the same app key from another exe is removed first (best effort: a failing removal does not stop the add).</summary>
    private void AddOwnManifest()
    {
        try
        {
            if (IsAppInstalled() && StaleManifestPath(ApplicationBinaryPath(AppKey), Environment.ProcessPath) is { } stale) RemoveManifest(stale);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException) { }
        Check(AddManifest(OwnManifestPath), "Register SteamVR app");
    }

    /// <summary>AddApplicationManifest(path, temporary = false); the EVRApplicationError (0 = ok).</summary>
    public int AddManifest(string path)
    {
        int error = -1;
        UseString(path, text => error = ((delegate* unmanaged<byte*, byte, int>)Slot(applications, 0))(text, 0));
        return error;
    }

    /// <summary>RemoveApplicationManifest(path); the EVRApplicationError (0 = ok).</summary>
    public int RemoveManifest(string path)
    {
        int error = -1;
        UseString(path, text => error = ((delegate* unmanaged<byte*, int>)Slot(applications, 1))(text));
        return error;
    }

    /// <summary>IsApplicationInstalled(AppKey).</summary>
    public bool IsAppInstalled()
    {
        bool installed = false;
        UseString(AppKey, key => installed = ((delegate* unmanaged<byte*, byte>)Slot(applications, 2))(key) != 0);
        return installed;
    }

    /// <summary>GetApplicationPropertyString(appKey, BinaryPath): the exe SteamVR starts for the app key; null when unknown. <paramref name="error"/> is the EVRApplicationError.</summary>
    public string? ApplicationBinaryPath(string appKey, out int error)
    {
        int code = 0;
        string? result = null;
        UseString(appKey, key =>
        {
            byte* buffer = stackalloc byte[1024];
            int native = 0;
            uint length = ((delegate* unmanaged<byte*, int, byte*, uint, int*, uint>)Slot(applications, 14))(key, BinaryPathProperty, buffer, 1024, &native);
            code = native;
            if (native == 0 && length >= 2 && length <= 1024) result = System.Text.Encoding.UTF8.GetString(buffer, (int)length - 1);
        });
        error = code;
        return result;
    }

    private string? ApplicationBinaryPath(string appKey) => ApplicationBinaryPath(appKey, out _);

    /// <summary>--vr-check: app keys SteamVR knows (slot 3 GetApplicationCount, slot 4 GetApplicationKeyByIndex), up to <paramref name="max"/>, each with its BinaryPath property.</summary>
    public IReadOnlyList<(string Key, string? Binary)> InstalledApplications(int max)
    {
        var result = new List<(string, string?)>();
        uint count = ((delegate* unmanaged<uint>)Slot(applications, 3))();
        byte* buffer = stackalloc byte[256]; // one buffer for all keys (not per loop pass)
        for (uint i = 0; i < Math.Min(count, (uint)max); i++)
        {
            new Span<byte>(buffer, 256).Clear();
            if (((delegate* unmanaged<uint, byte*, uint, int>)Slot(applications, 4))(i, buffer, 256) != 0) continue;
            string key = System.Text.Encoding.UTF8.GetString(buffer, new ReadOnlySpan<byte>(buffer, 256).IndexOf((byte)0) is var end and >= 0 ? end : 0);
            result.Add((key, ApplicationBinaryPath(key)));
        }
        return result;
    }

    /// <summary>GetApplicationsErrorNameFromEnum: the SteamVR name of an application error code ("None", "UnknownApplication"...).</summary>
    public string ApplicationErrorName(int error)
    {
        nint name = ((delegate* unmanaged<int, nint>)Slot(applications, 13))(error);
        return name == 0 ? "?" : System.Runtime.InteropServices.Marshal.PtrToStringAnsi(name) ?? "?";
    }
}
