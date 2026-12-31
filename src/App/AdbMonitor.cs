// AdbMonitor: the background worker of "Battery over ADB". While the setting is on it reads right away, every 5 seconds until a value arrives (the headset may still be starting) and then every minute, on its own thread (never the VR loop or the UI thread),
// and publishes an immutable AdbSnapshot. While the setting is off there is no thread, no timer, no socket and no process. Plus AdbCheck, the --adb-check command line tool.
namespace OvrBasics;

internal sealed class AdbMonitor : IDisposable
{
    /// <summary>Milliseconds to the next read after one that gave values, and after one that did not.</summary>
    public const int IntervalMs = 60_000, RetryMs = 5_000;

    private readonly Func<AdbSnapshot> read;
    private readonly int intervalMs, retryMs;
    private readonly object gate = new();
    private Thread? worker;
    private bool enabled, disposed;
    private volatile AdbSnapshot snapshot = AdbSnapshot.Off;

    /// <param name="read">One read (AdbClient.Read); called only on the worker thread, only while on.</param>
    /// <param name="intervalMs">Self tests only.</param>
    /// <param name="retryMs">Self tests only.</param>
    public AdbMonitor(Func<AdbSnapshot> read, int intervalMs = IntervalMs, int retryMs = RetryMs) => (this.read, this.intervalMs, this.retryMs) = (read, intervalMs, retryMs);

    /// <summary>True once the worker thread exists: never before the setting was on (self tests).</summary>
    internal bool HasWorker { get { lock (gate) return worker is not null; } }

    /// <summary>The newest snapshot (<see cref="AdbSnapshot.Off"/> while off or before the first read). Old ones count as "no values": see <see cref="AdbSnapshot.IsFresh"/>.</summary>
    public AdbSnapshot Snapshot => snapshot;

    /// <summary>Turns the worker on or off (cheap; call it every tick). On: the thread starts and reads at once. Off: the snapshot goes back to Off at once; a read that is running is thrown away.</summary>
    public void SetEnabled(bool on)
    {
        lock (gate)
        {
            if (disposed || on == enabled) return;
            enabled = on;
            if (!on) snapshot = AdbSnapshot.Off;
            else if (worker is null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "OVR Basics ADB battery" };
                worker.Start();
            }
            Monitor.PulseAll(gate);
        }
    }

    private void Run()
    {
        while (true)
        {
            lock (gate)
            {
                while (!enabled && !disposed) Monitor.Wait(gate);
                if (disposed) return;
            }
            AdbSnapshot result;
            try { result = read(); }
            catch (Exception) { result = new AdbSnapshot(null, null, AdbStatus.NoHeadset, DateTime.UtcNow); }
            lock (gate)
            {
                if (disposed) return;
                if (!enabled) continue;
                snapshot = result;
                Monitor.Wait(gate, result.Status == AdbStatus.Ok ? intervalMs : retryMs); // a switch change wakes it: off waits at the top, off and on again reads again
            }
        }
    }

    /// <summary>Stops the worker (it never blocks the app: the thread is a background thread, a read that is running ends by itself).</summary>
    public void Dispose()
    {
        Thread? thread;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            enabled = false;
            snapshot = AdbSnapshot.Off;
            thread = worker;
            Monitor.PulseAll(gate);
        }
        thread?.Join(500);
    }
}

/// <summary>--adb-check: one real read, whatever the setting says. Never starts an adb server. Prints the status and the percents (no serials, no ids). Exit code 0 = at least one value was read.</summary>
internal static class AdbCheck
{
    public static int Run()
    {
        var snapshot = new AdbClient().Read(allowStartServer: false);
        Console.WriteLine("ADB status: " + snapshot.Status);
        Console.WriteLine("Left controller: " + (snapshot.Left is { } left ? left + "%" : "no value"));
        Console.WriteLine("Right controller: " + (snapshot.Right is { } right ? right + "%" : "no value"));
        return snapshot.Left is not null || snapshot.Right is not null ? 0 : 1;
    }
}
