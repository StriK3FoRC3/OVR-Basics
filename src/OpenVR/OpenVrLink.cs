// OpenVrLink: keeps one OpenVr connection alive from a timer. SteamVR absent or not ready = no crash, a new try every few seconds; SteamVR quitting or a call failing = disconnect and retry.
namespace OvrBasics;

internal sealed class OpenVrLink : IDisposable
{
    /// <summary>Milliseconds between connect tries.</summary>
    public const int RetryMs = 3000;
    private long nextTry;
    private bool closed;

    /// <summary>The live connection, or null while waiting for SteamVR. Valid only until the next <see cref="Tick"/>.</summary>
    public OpenVr? Vr { get; private set; }
    /// <summary>Human text of the state ("Connected.", "Waiting for SteamVR." ...).</summary>
    public string Status { get; private set; } = "Waiting for SteamVR.";
    /// <summary>Set when SteamVR asked the app to quit: the caller closes the app.</summary>
    public bool QuitRequested { get; private set; }
    /// <summary>Raised after a connect and after a disconnect (create or drop the overlays here).</summary>
    public event Action<OpenVr?>? Changed;

    /// <summary>Self tests: never connects, even when SteamVR runs on the machine (a test must not register or create anything in a live SteamVR).</summary>
    internal bool NeverConnect { get; set; }

    /// <summary>Call every tick (UI thread). Polls events while connected, tries to connect while not.</summary>
    public void Tick()
    {
        if (closed || NeverConnect) return;
        if (Vr is { } vr)
        {
            try
            {
                if (vr.QuitRequested()) { QuitRequested = true; Drop("SteamVR is closing."); }
            }
            catch (Exception exception) when (exception is InvalidOperationException or AccessViolationException or DllNotFoundException)
            {
                Drop("Lost SteamVR: " + exception.Message);
            }
            return;
        }
        if (AppClock.Ms < nextTry) return;
        nextTry = AppClock.Ms + RetryMs;
        if (!OpenVr.SessionRunning()) { Status = "Waiting for SteamVR."; return; }
        if (OpenVr.TryConnect(out var connected, out string status))
        {
            Vr = connected;
            Status = status;
            Changed?.Invoke(connected);
        }
        else Status = status;
    }

    /// <summary>The exception of the last <see cref="ReportFailure"/> (--vr-check reads it; the app only shows the status text).</summary>
    internal Exception? LastFailure { get; private set; }

    /// <summary>Call when an OpenVR call threw: drops the connection; the next ticks reconnect.</summary>
    public void ReportFailure(Exception exception)
    {
        LastFailure = exception;
        Drop(exception.Message);
    }

    /// <summary>--vr-check: uses a connection made by the caller (raises <see cref="Changed"/> like a connect). The link should be <see cref="NeverConnect"/> so it makes no connection of its own.</summary>
    internal void Adopt(OpenVr connection)
    {
        Vr = connection;
        Status = "Connected.";
        Changed?.Invoke(connection);
    }

    private void Drop(string status)
    {
        var old = Vr;
        Vr = null;
        Status = status;
        nextTry = AppClock.Ms + RetryMs;
        Changed?.Invoke(null); // the owner forgets its overlay handles first
        try { old?.Dispose(); } catch (Exception) { }
    }

    public void Dispose()
    {
        closed = true;
        Vr?.Dispose();
        Vr = null;
    }
}
