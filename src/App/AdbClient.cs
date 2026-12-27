// AdbClient: reads the controller batteries from the headset through the adb server that already runs on this PC (smart socket protocol over TCP, loopback port 5037).
// Safety: loopback only (the host is never configurable); only three fixed requests are sent (host:devices, host:transport:<serial>, shell:dumpsys OVRRemoteService), the serial being the only outside value and
// checked first; every read is bounded (connect 1 s, 5 s per read, 1 MB reply, 64 KB device list, 16 devices); nothing from the network or the headset reaches a process; no serial, id or raw output is stored or logged.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OvrBasics;

internal sealed record AdbDevice(string Serial, string State);

internal sealed class AdbClient
{
    public const int DefaultPort = 5037, MaxDevices = 16, MaxDeviceListBytes = 64 * 1024, MaxOutputBytes = 1024 * 1024, MaxSerialLength = 64;
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(1), ReadBudget = TimeSpan.FromSeconds(5), StartWait = TimeSpan.FromSeconds(5), StartRetry = TimeSpan.FromMinutes(10);
    internal const string ListRequest = "host:devices", ShellRequest = "shell:dumpsys OVRRemoteService", TransportPrefix = "host:transport:";

    private readonly Func<CancellationToken, Task<Stream?>> connect;
    private readonly Func<string?> findAdb;
    private readonly Func<string, bool> startServer;
    private readonly Func<DateTime> utcNow;
    private readonly TimeSpan readBudget, startWait;
    private DateTime? lastStart;
    private string? preferredSerial; // kept in memory only: the device that gave values last time is tried first

    /// <param name="port">Self tests only: the loopback port (the real one is 5037; never from the settings).</param>
    /// <param name="findAdb">Where adb.exe is (null = not found); only asked when no server answers.</param>
    /// <param name="startServer">Starts `adb start-server` for this adb.exe path; true = the process started.</param>
    /// <param name="connect">Self tests only: replaces the loopback connection (null result = nobody listens).</param>
    public AdbClient(int port = DefaultPort, Func<string?>? findAdb = null, Func<string, bool>? startServer = null, Func<DateTime>? utcNow = null,
        Func<CancellationToken, Task<Stream?>>? connect = null, TimeSpan? readBudget = null, TimeSpan? startWait = null)
    {
        this.connect = connect ?? (token => ConnectLoopbackAsync(port, token));
        this.findAdb = findAdb ?? (() => null);
        this.startServer = startServer ?? AdbProcess.StartServer;
        this.utcNow = utcNow ?? (() => DateTime.UtcNow);
        this.readBudget = readBudget ?? ReadBudget;
        this.startWait = startWait ?? StartWait;
    }

    /// <summary>
    /// One read. Never throws. <paramref name="allowStartServer"/>: when nobody listens, start the adb server (once every <see cref="StartRetry"/>, only with an adb.exe found by <c>findAdb</c>); false = never start anything.
    /// </summary>
    public AdbSnapshot Read(bool allowStartServer = true)
    {
        try { return Task.Run(() => ReadAsync(allowStartServer)).GetAwaiter().GetResult(); }
        catch (Exception) { return Result(AdbStatus.NoHeadset); }
    }

    private AdbSnapshot Result(AdbStatus status) => new(null, null, status, utcNow());

    private async Task<AdbSnapshot> ReadAsync(bool allowStartServer)
    {
        using (var budget = new CancellationTokenSource(readBudget))
            if (await PassAsync(budget.Token).ConfigureAwait(false) is { } first) return first;
        if (!allowStartServer || !await TryStartServerAsync().ConfigureAwait(false)) return Result(AdbStatus.NoAdb);
        using var again = new CancellationTokenSource(readBudget);
        return await PassAsync(again.Token).ConfigureAwait(false) ?? Result(AdbStatus.NoAdb);
    }

    /// <summary>The device list and the dumpsys of the usable devices. Null = nobody listens on the port.</summary>
    private async Task<AdbSnapshot?> PassAsync(CancellationToken token)
    {
        if (await ListDevicesAsync(token).ConfigureAwait(false) is not { } devices) return null;
        var usable = new List<string>();
        bool unauthorized = false;
        foreach (var device in devices)
        {
            if (!IsValidSerial(device.Serial)) continue;
            if (device.State == "device") usable.Add(device.Serial);
            else if (device.State == "unauthorized") unauthorized = true;
        }
        if (preferredSerial is not null && usable.Remove(preferredSerial)) usable.Insert(0, preferredSerial);
        foreach (string serial in usable)
        {
            if (token.IsCancellationRequested) break;
            var (left, right) = AdbParser.Parse(await DumpAsync(serial, token).ConfigureAwait(false));
            if (left is null && right is null) continue;
            preferredSerial = serial;
            return new AdbSnapshot(left, right, AdbStatus.Ok, utcNow());
        }
        return Result(unauthorized ? AdbStatus.Unauthorized : usable.Count > 0 ? AdbStatus.NoValues : AdbStatus.NoHeadset);
    }

    /// <summary>A serial the app sends to the server: 1..64 characters of letters, digits and . _ : -</summary>
    internal static bool IsValidSerial(string serial)
    {
        if (serial.Length is < 1 or > MaxSerialLength) return false;
        foreach (char c in serial)
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or ':' or '-')) return false;
        return true;
    }

    // ---- The protocol ----

    private static async Task<Stream?> ConnectLoopbackAsync(int port, CancellationToken token)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(ConnectTimeout);
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), timeout.Token).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch (Exception)
        {
            socket.Dispose();
            return null;
        }
    }

    /// <summary>`host:devices`. Null = nobody listens; an empty list = it answered with an error, too much, or too late.</summary>
    private async Task<List<AdbDevice>?> ListDevicesAsync(CancellationToken token)
    {
        var stream = await connect(token).ConfigureAwait(false);
        if (stream is null) return null;
        var devices = new List<AdbDevice>();
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await SendAsync(stream, ListRequest, token).ConfigureAwait(false);
                if (!await ReadOkayAsync(stream, token).ConfigureAwait(false)) return devices;
                if (await ReadExactAsync(stream, 4, token).ConfigureAwait(false) is not { } head || !TryHex(head, out int length) || length > MaxDeviceListBytes) return devices;
                if (await ReadExactAsync(stream, length, token).ConfigureAwait(false) is not { } body) return devices;
                foreach (string line in Encoding.ASCII.GetString(body).Split('\n'))
                {
                    if (devices.Count >= MaxDevices) break;
                    int tab = line.IndexOf('\t');
                    if (tab > 0) devices.Add(new AdbDevice(line[..tab].Trim(), line[(tab + 1)..].Trim()));
                }
            }
            catch (Exception)
            {
                devices.Clear();
            }
        }
        return devices;
    }

    /// <summary>`host:transport:&lt;serial&gt;` then `shell:dumpsys OVRRemoteService` on one connection; the reply up to the close. Null = failed or over the cap.</summary>
    private async Task<string?> DumpAsync(string serial, CancellationToken token)
    {
        var stream = await connect(token).ConfigureAwait(false);
        if (stream is null) return null;
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await SendAsync(stream, TransportPrefix + serial, token).ConfigureAwait(false);
                if (!await ReadOkayAsync(stream, token).ConfigureAwait(false)) return null;
                await SendAsync(stream, ShellRequest, token).ConfigureAwait(false);
                if (!await ReadOkayAsync(stream, token).ConfigureAwait(false)) return null;
                var bytes = await ReadToEndAsync(stream, MaxOutputBytes, token).ConfigureAwait(false);
                return bytes is null ? null : Encoding.UTF8.GetString(bytes);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    private static async Task SendAsync(Stream stream, string payload, CancellationToken token)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(payload.Length.ToString("X4", CultureInfo.InvariantCulture) + payload);
        await stream.WriteAsync(bytes, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>The 4 status bytes: true for OKAY, false for FAIL or anything else (the error text is never read).</summary>
    private static async Task<bool> ReadOkayAsync(Stream stream, CancellationToken token) =>
        await ReadExactAsync(stream, 4, token).ConfigureAwait(false) is { } status && status.AsSpan().SequenceEqual("OKAY"u8);

    private static bool TryHex(byte[] digits, out int value) =>
        int.TryParse(Encoding.ASCII.GetString(digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) && value >= 0;

    private static async Task<byte[]?> ReadExactAsync(Stream stream, int count, CancellationToken token)
    {
        var buffer = new byte[count];
        int got = 0;
        while (got < count)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(got, count - got), token).ConfigureAwait(false);
            if (read <= 0) return null;
            got += read;
        }
        return buffer;
    }

    private static async Task<byte[]?> ReadToEndAsync(Stream stream, int cap, CancellationToken token)
    {
        using var all = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            int read = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read <= 0) return all.ToArray();
            if (all.Length + read > cap) return null;
            all.Write(buffer, 0, read);
        }
    }

    // ---- Starting the server ----

    /// <summary>Nobody listens: starts the server with an adb.exe found by <c>findAdb</c>, at most once per <see cref="StartRetry"/>, then waits up to the start wait for the port. True = something listens now.</summary>
    private async Task<bool> TryStartServerAsync()
    {
        var now = utcNow();
        if (lastStart is { } last && (now - last).Duration() < StartRetry) return false;
        if (findAdb() is not { } path) return false;
        lastStart = now;
        if (!startServer(path)) return false;
        using var wait = new CancellationTokenSource(startWait);
        try
        {
            while (!wait.IsCancellationRequested)
            {
                if (await connect(wait.Token).ConfigureAwait(false) is { } probe)
                {
                    await probe.DisposeAsync().ConfigureAwait(false);
                    return true;
                }
                await Task.Delay(100, wait.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        return false;
    }
}

/// <summary>Where adb.exe is. No PATH search and no disk search: a fixed list of known places, the first file that exists wins.</summary>
internal static class AdbLocator
{
    /// <summary>An absolute path of an existing file named exactly adb.exe.</summary>
    internal static bool IsAdbExe(string? path) =>
        !string.IsNullOrEmpty(path) && path.Length <= 260 && Path.IsPathFullyQualified(path)
        // A local drive path only (C:\...): no network share (\\host\share) and no device path (\\?\, \\.\), checked before the file system is touched.
        && path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] is '\\' or '/')
        && string.Equals(Path.GetFileName(path), "adb.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    /// <summary>The first existing adb.exe: the setting <paramref name="configured"/> (AdbPath), then the usual install places. Null = none found. Never throws.
    /// A running process named adb is never used as a source: a lower-integrity (sandboxed) process could run its own adb.exe and get it started at this app's level.</summary>
    public static string? Find(string? configured)
    {
        foreach (var candidates in Sources(configured))
        {
            try
            {
                foreach (string? candidate in candidates())
                    if (IsAdbExe(candidate)) return Path.GetFullPath(candidate!);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException) { }
        }
        return null;
    }

    /// <summary>The setting first, then the fixed install places only (self tests check that every place sits under Program Files or the user's AppData).</summary>
    internal static IEnumerable<Func<IEnumerable<string?>>> Sources(string? configured)
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return () => [configured];
        yield return () => [Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Android\Sdk\platform-tools\adb.exe")];
        yield return () => UnityAdb(programFiles);
        yield return () => [Combine(programFiles, @"Meta Quest Developer Hub\resources\bin\adb.exe")];
        yield return () => [Combine(programFiles, @"VIVE Hub\VIVE Hub\CommonTools\ADB\adb.exe")];
        yield return () => [Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"SideQuest\platform-tools\adb.exe")];
    }

    private static string? Combine(string root, string relative) => root.Length == 0 ? null : Path.Combine(root, relative);

    /// <summary>The Unity Hub editors, newest folder first.</summary>
    private static IEnumerable<string?> UnityAdb(string programFiles)
    {
        string editors = Path.Combine(programFiles, @"Unity\Hub\Editor");
        if (programFiles.Length == 0 || !Directory.Exists(editors)) yield break;
        foreach (string editor in Directory.GetDirectories(editors).OrderByDescending(Directory.GetLastWriteTimeUtc))
            yield return Path.Combine(editor, @"Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe");
    }
}

/// <summary>Starts the adb server. The only process this feature ever starts, with the only argument "start-server".</summary>
internal static class AdbProcess
{
    public static bool StartServer(string adbPath)
    {
        if (!AdbLocator.IsAdbExe(adbPath)) return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(adbPath, "start-server") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            return process is not null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
