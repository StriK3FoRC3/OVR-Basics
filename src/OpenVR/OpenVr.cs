// OpenVR interop core: library load, init as a Background app (never starts SteamVR), interface tables, events, dispose, P/Invoke helpers.
// Other parts: OpenVr.Overlays.cs (overlay calls and texture upload), OpenVr.Devices.cs (poses, batteries), OpenVr.Input.cs (trigger/grip actions), OpenVrLink.cs (reconnect).
// Every call goes through the C function tables of the "FnTable:" interfaces; the slot numbers are from openvr_capi.h for the interface versions below.
// All members must be used from one thread (the UI thread).
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OvrBasics;

/// <summary>What a connection sets up: <see cref="Normal"/> registers the app manifest and loads the actions; <see cref="NoManifest"/> (--vr-check) does not add the manifest; <see cref="Bare"/> (--unregister-manifest) does neither.</summary>
internal enum OpenVrSetup { Normal, NoManifest, Bare }

internal sealed unsafe partial class OpenVr : IDisposable
{
    /// <summary>ETrackingUniverseOrigin: TrackingUniverseStanding (the room, y up). Raw is 2 (seated-independent, no play-space offset).</summary>
    public const int Standing = 1, Raw = 2;
    /// <summary>The key SteamVR knows this app by (also the prefix of every overlay key).</summary>
    internal const string AppKey = "strik3.ovr_basics";
    private static readonly string Assets = Path.Combine(AppContext.BaseDirectory, "SteamVR");
    private readonly nint system, overlay, input, applications;
    private bool initialized;
    private bool quitSeen;

    static OpenVr()
    {
        // openvr_api.dll is not shipped: it is loaded from the folder of the running vrserver (or the default Steam folder).
        NativeLibrary.SetDllImportResolver(typeof(OpenVr).Assembly, (name, _, _) =>
        {
            if (name != "openvr_api") return 0;
            using var server = FindServer();
            string? serverPath = null;
            // MainModule can be denied or vanish while vrserver starts or exits; fall back to the default Steam folder.
            try { serverPath = server?.MainModule?.FileName; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            var directory = serverPath is null
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Steam", "steamapps", "common", "SteamVR", "bin", "win64")
                : Path.GetDirectoryName(serverPath)!;
            return NativeLibrary.Load(Path.Combine(directory, "openvr_api.dll"));
        });
    }

    /// <summary>EVRApplicationType for VR_Init. Only Background (3) is allowed: it never starts SteamVR. Overlay (2) and Utility (4) launch SteamVR on their own.</summary>
    internal const int ApplicationType = 3;
    /// <summary>VRInitError_Init_NoServerForBackgroundApp: a Background app found no SteamVR to join.</summary>
    private const int NoServerForBackgroundApp = 121;

    /// <summary>The first process of that name in this Windows session, or null. The caller disposes it.</summary>
    private static Process? FindInSession(string name)
    {
        int session;
        using (var current = Process.GetCurrentProcess()) session = current.SessionId;
        Process? found = null;
        foreach (var process in Process.GetProcessesByName(name))
        {
            if (found is null && InSession(process, session)) found = process;
            else process.Dispose();
        }
        return found;
    }

    private static bool InSession(Process process, int session)
    {
        try
        {
            if (process.SessionId != session) return false;
        }
        catch (InvalidOperationException) { return false; } // gone already
        // HasExited needs a handle; no access = it is in the process list, so count it.
        try { return !process.HasExited; }
        catch (System.ComponentModel.Win32Exception) { return true; }
        catch (InvalidOperationException) { return false; }
    }

    private static Process? FindServer() => FindInSession("vrserver");

    /// <summary>The rule for "SteamVR runs": vrserver and vrmonitor together. A bare vrserver without vrmonitor is a short-lived helper other tools start through OpenVR; it is not a session and must never be attached to.</summary>
    internal static bool IsSession(bool server, bool monitor) => server && monitor;

    /// <summary>True while a SteamVR session (vrserver + vrmonitor) runs in this Windows session (cheap check before trying to connect).</summary>
    public static bool SessionRunning()
    {
        using var server = FindServer();
        if (server is null) return false;
        using var monitor = FindInSession("vrmonitor");
        return IsSession(true, monitor is not null);
    }

    /// <summary>Connects as a Background app, so the connect itself can never start SteamVR. Throws <see cref="InvalidOperationException"/> (message = status text) when SteamVR is absent or not ready: use <see cref="TryConnect"/> or <see cref="OpenVrLink"/> to stay soft.</summary>
    public OpenVr(OpenVrSetup setup = OpenVrSetup.Normal)
    {
        if (!SessionRunning()) throw new InvalidOperationException("Waiting for SteamVR.");
        if (!WaitNamedPipe(@"\\.\pipe\SteamVR_Namespace", 2000))
        {
            int errorCode = Marshal.GetLastPInvokeError();
            throw new InvalidOperationException($"Waiting for SteamVR to respond (Windows error {errorCode}).");
        }

        VR_InitInternal(out var error, ApplicationType);
        if (error == NoServerForBackgroundApp) throw new InvalidOperationException("Waiting for SteamVR.");
        if (error != 0)
            throw new InvalidOperationException($"SteamVR connection failed ({error}). {Marshal.PtrToStringAnsi(VR_GetVRInitErrorAsEnglishDescription(error))}");
        initialized = true;
        try
        {
            system = Interface("IVRSystem_026");
            overlay = Interface("IVROverlay_028");
            input = Interface("IVRInput_011");
            applications = Interface("IVRApplications_008");
            int adapter = -1;
            ((delegate* unmanaged<int*, void>)Slot(system, 8))(&adapter); // GetDXGIOutputInfo: the GPU SteamVR renders on, for the shared textures
            dxgiAdapter = adapter;
            if (setup != OpenVrSetup.Bare) RegisterInput(addManifest: setup == OpenVrSetup.Normal);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Soft connect: false (and a status text) instead of an exception.</summary>
    public static bool TryConnect(out OpenVr? vr, out string status, OpenVrSetup setup = OpenVrSetup.Normal)
    {
        vr = null;
        try
        {
            vr = new OpenVr(setup);
            status = "Connected.";
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            status = string.IsNullOrWhiteSpace(exception.Message) ? "Waiting for SteamVR." : exception.Message;
            return false;
        }
    }

    public bool GetAutoLaunch()
    {
        bool enabled = false;
        UseString(AppKey, key => enabled = ((delegate* unmanaged<byte*, byte>)Slot(applications, 18))(key) != 0);
        return enabled;
    }

    public void SetAutoLaunch(bool enabled) => UseString(AppKey, key =>
        Check(((delegate* unmanaged<byte*, byte, int>)Slot(applications, 17))(key, enabled ? (byte)1 : (byte)0),
            "Set SteamVR auto-launch"));

    /// <summary>
    /// Polls the system events. True once SteamVR asks the app to quit (VREvent_Quit, 700): the caller closes the app.
    /// Call every tick; it also keeps the event queue from filling up.
    /// </summary>
    public bool QuitRequested()
    {
        // The Windows VREvent_t has a 16-byte header and a 48-byte data union.
        uint* data = stackalloc uint[16];
        while (((delegate* unmanaged<uint*, uint, byte>)Slot(system, 30))(data, 64) != 0)
            if (data[0] == 700) quitSeen = true;
        return quitSeen;
    }

    public void Dispose()
    {
        if (!initialized) return;
        DisposeOverlays();
        VR_ShutdownInternal();
        initialized = false;
    }

    private static nint Interface(string name)
    {
        var pointer = VR_GetGenericInterface("FnTable:" + name, out var error);
        if (pointer == 0 || error != 0)
            throw new InvalidOperationException($"SteamVR interface {name} unavailable ({error}).");
        return pointer;
    }

    // Slots are from Valve's openvr_capi.h for the exact interface versions above.
    private static nint Slot(nint table, int slot) => ((nint*)table)[slot];

    private static void Check(int error, string operation)
    {
        if (error != 0) throw new InvalidOperationException($"{operation} failed (SteamVR error {error}).");
    }

    private unsafe delegate void StringCall(byte* text);

    private static void UseString(string text, StringCall call)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text + '\0');
        fixed (byte* pointer = bytes) call(pointer);
    }

    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint VR_InitInternal(out int error, int applicationType);
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern void VR_ShutdownInternal();
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint VR_GetGenericInterface(string version, out int error);
    [DllImport("openvr_api", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint VR_GetVRInitErrorAsEnglishDescription(int error);
    [DllImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WaitNamedPipe(string pipe, uint timeoutMilliseconds);
}
