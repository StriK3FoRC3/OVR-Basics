// Self tests: the optional Quest controller battery over ADB: the parser, the protocol against a fake adb server on a random loopback port, the server start rule, the off switch, the watch chips,
// the settings and the panel card. Nothing here touches the real adb server (port 5037) or starts a process.
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private const string AdbSample =
        "ControllerGlue Status\n" +
        "Paired device: 0123456789abcdef, Type:  Right, Model: STARLET, HardwareRev: 0x31, Firmware: 1.47.65535, ImuModel: ICM42686, Battery:  91%, isAttached: 0, Serial Number: XXXXXXXXXXXXXX, Status: Active, ExternalStatus: CONNECTED_ACTIVE, TrackingStatus: POSITION, BrightnessLevel: GOOD\n" +
        "17:53:38.713 (85323.788s ago) - from=Blocked exitingStream=1 battery=91 activeFor=0.000s\n" +
        "Paired device: fedcba9876543210, Type:   Left, Model: STARLET, HardwareRev: 0x30, Firmware: 1.47.65535, ImuModel: ICM42686, Battery:  85%, isAttached: 0, Serial Number: YYYYYYYYYYYYYY, Status: Active, ExternalStatus: CONNECTED_ACTIVE, TrackingStatus: POSITION, BrightnessLevel: GOOD\n";

    private static readonly DateTime AdbNow = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static string AdbLine(string type, string battery) => $"Paired device: id1, Type: {type}, Model: STARLET, Battery: {battery}, isAttached: 0\n";

    private static void TestAdbParser()
    {
        CheckEqual(AdbParser.Parse(AdbSample), ((int?)85, (int?)91), "The sample gives left 85 and right 91");
        CheckEqual(AdbParser.Parse(AdbSample.Replace("\n", "\r\n")), ((int?)85, (int?)91), "Windows line ends do not matter");
        CheckEqual(AdbParser.Parse(AdbLine("Left", "   7%")), ((int?)7, (int?)null), "Only the left side");
        CheckEqual(AdbParser.Parse(AdbLine("Right", "0%")), ((int?)null, (int?)0), "Only the right side, 0 percent");
        CheckEqual(AdbParser.Parse("17:53:38.713 (85323.788s ago) - from=Blocked battery=91 activeFor=0.000s\nbattery=40\n"), ((int?)null, (int?)null), "History lines are ignored");
        CheckEqual(AdbParser.Parse(AdbLine("Left", "101%")), ((int?)null, (int?)null), "101 percent is ignored");
        CheckEqual(AdbParser.Parse(AdbLine("Left", "abc%") + AdbLine("Right", "50") + AdbLine("Right", "-5%") + AdbLine("Right", "%")), ((int?)null, (int?)null), "Text, no percent sign, a minus and an empty value are ignored");
        CheckEqual(AdbParser.Parse(AdbLine("Other", "50%")), ((int?)null, (int?)null), "An unknown type is ignored");
        CheckEqual(AdbParser.Parse(""), ((int?)null, (int?)null), "Empty text");
        CheckEqual(AdbParser.Parse(null), ((int?)null, (int?)null), "No text");
        string longLine = "Paired device: id1, Type: Left, Model: " + new string('x', 3000) + ", Battery: 50%\n";
        CheckEqual(AdbParser.Parse(longLine), ((int?)null, (int?)null), "A 3000 character line is skipped");
        CheckEqual(AdbParser.Parse(longLine + AdbLine("Left", "60%")), ((int?)60, (int?)null), "The line after a long one still counts");
        CheckEqual(AdbParser.Parse(AdbLine("Left", "10%") + AdbLine("Right", "20%") + AdbLine("Left", "30%") + AdbLine("Right", "40%") + AdbLine("Left", "50%")), ((int?)10, (int?)20), "The first Left and the first Right win");
        CheckEqual(AdbParser.Parse(AdbLine("Left", "200%") + AdbLine("Left", "30%")), ((int?)30, (int?)null), "A bad line does not block a later good one");
        CheckEqual(AdbParser.Parse("  Paired device: id1, Type: Left, Battery: 12%"), ((int?)12, (int?)null), "Leading spaces and no final line end");
        CheckEqual(AdbParser.Parse("not a Paired device: id1, Type: Left, Battery: 12%"), ((int?)null, (int?)null), "The line must start with the marker");
    }

    /// <summary>A stand-in for the adb server: speaks the smart socket protocol on a random loopback port and records every request.</summary>
    private sealed class FakeAdbServer : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        public readonly List<string> Requests = [];
        public string DeviceList = "";
        public Dictionary<string, string> Dumps = [];
        public HashSet<string> FailTransports = [];
        public bool FailList, SilentList, SilentShell, OversizedDump;
        public int Port { get; }

        public FakeAdbServer()
        {
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptLoop);
        }

        public string[] Transports { get { lock (Requests) return [.. Requests.Where(r => r.StartsWith("host:transport:", StringComparison.Ordinal))]; } }

        private async Task AcceptLoop()
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(stop.Token);
                    _ = Task.Run(() => Handle(client));
                }
            }
            catch (Exception) { }
        }

        private async Task Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    string serial = "";
                    while (true)
                    {
                        var head = new byte[4];
                        if (!await Fill(stream, head)) return;
                        var payload = new byte[Convert.ToInt32(Encoding.ASCII.GetString(head), 16)];
                        if (!await Fill(stream, payload)) return;
                        string request = Encoding.ASCII.GetString(payload);
                        lock (Requests) Requests.Add(request);
                        if (request == "host:devices")
                        {
                            if (SilentList) await Task.Delay(Timeout.Infinite, stop.Token);
                            await Send(stream, FailList ? "FAIL0005error" : "OKAY" + DeviceList.Length.ToString("X4") + DeviceList);
                            return;
                        }
                        if (request.StartsWith("host:transport:", StringComparison.Ordinal))
                        {
                            serial = request["host:transport:".Length..];
                            if (FailTransports.Contains(serial)) { await Send(stream, "FAIL0005error"); return; }
                            await Send(stream, "OKAY");
                            continue;
                        }
                        if (request == "shell:dumpsys OVRRemoteService")
                        {
                            if (SilentShell) await Task.Delay(Timeout.Infinite, stop.Token);
                            await Send(stream, "OKAY");
                            if (OversizedDump) { for (int i = 0; i < 160; i++) await Send(stream, new string('x', 8192)); }
                            else await Send(stream, Dumps.GetValueOrDefault(serial, ""));
                            return;
                        }
                        await Send(stream, "FAIL0004what");
                        return;
                    }
                }
                catch (Exception) { }
            }
        }

        private static async Task<bool> Fill(NetworkStream stream, byte[] buffer)
        {
            int got = 0;
            while (got < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(got));
                if (read <= 0) return false;
                got += read;
            }
            return true;
        }

        private static Task Send(NetworkStream stream, string text) => stream.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask();

        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
        }
    }

    private static AdbClient FakeAdbClient(FakeAdbServer server, double budgetSeconds = 2) =>
        new(port: server.Port, utcNow: () => AdbNow, readBudget: TimeSpan.FromSeconds(budgetSeconds));

    private static void TestAdbProtocol()
    {
        CheckEqual(AdbClient.ReadBudget, TimeSpan.FromSeconds(5), "A read may take 5 seconds");
        CheckEqual(AdbClient.ConnectTimeout, TimeSpan.FromSeconds(1), "The connect timeout is 1 second");

        // Device list with every state: only the "device" one is asked; the answer is the sample.
        using (var server = new FakeAdbServer())
        {
            server.DeviceList = "OFF1\toffline\nUNAUTH1\tunauthorized\nQUEST1\tdevice\n";
            server.Dumps["QUEST1"] = AdbSample;
            var snapshot = FakeAdbClient(server).Read(allowStartServer: false);
            CheckEqual((snapshot.Status, snapshot.Left, snapshot.Right, snapshot.ReadUtc), (AdbStatus.Ok, (int?)85, (int?)91, AdbNow), "A device gives both values");
            CheckEqual(string.Join(",", server.Transports), "host:transport:QUEST1", "Only the device in state device is asked");
            Check(server.Requests.All(r => r is "host:devices" or "shell:dumpsys OVRRemoteService" || r.StartsWith("host:transport:", StringComparison.Ordinal)), "Only the three fixed request kinds are sent");
            CheckEqual(server.Requests.Count, 3, "One list, one transport, one shell");
        }

        // The other states alone.
        foreach (var (list, expected) in new[] { ("UNAUTH1\tunauthorized\n", AdbStatus.Unauthorized), ("OFF1\toffline\n", AdbStatus.NoHeadset), ("", AdbStatus.NoHeadset), ("Q1\tdevice\n", AdbStatus.NoValues) })
        {
            using var server = new FakeAdbServer { DeviceList = list };
            server.Dumps["Q1"] = "ControllerGlue Status\n";
            CheckEqual(FakeAdbClient(server).Read(allowStartServer: false).Status, expected, $"Device list \"{list.Replace("\n", "|").Replace("\t", " ")}\" gives {expected}");
        }

        // FAIL replies.
        using (var server = new FakeAdbServer { FailList = true })
            CheckEqual(FakeAdbClient(server).Read(allowStartServer: false).Status, AdbStatus.NoHeadset, "A FAIL on the device list is no headset");
        using (var server = new FakeAdbServer { DeviceList = "Q1\tdevice\n" })
        {
            server.FailTransports.Add("Q1");
            server.Dumps["Q1"] = AdbSample;
            CheckEqual(FakeAdbClient(server).Read(allowStartServer: false).Status, AdbStatus.NoValues, "A FAIL on the transport gives no values");
        }

        // A reply over the 1 MB cap is thrown away, even when the values are in it.
        using (var server = new FakeAdbServer { DeviceList = "Q1\tdevice\n", OversizedDump = true })
        {
            var snapshot = FakeAdbClient(server).Read(allowStartServer: false);
            CheckEqual((snapshot.Status, snapshot.Left, snapshot.Right), (AdbStatus.NoValues, (int?)null, (int?)null), "An oversized reply is dropped");
        }

        // A bad serial is skipped and never sent.
        using (var server = new FakeAdbServer { DeviceList = "bad;serial\tdevice\n" + new string('A', 65) + "\tdevice\n\tdevice\nGOOD-1.2_3:4\tdevice\n" })
        {
            server.Dumps["GOOD-1.2_3:4"] = AdbSample;
            var snapshot = FakeAdbClient(server).Read(allowStartServer: false);
            CheckEqual(snapshot.Status, AdbStatus.Ok, "The good serial is still read");
            CheckEqual(string.Join(",", server.Transports), "host:transport:GOOD-1.2_3:4", "Bad serials are never sent");
        }
        Check(AdbClient.IsValidSerial("0123456789abcdef") && AdbClient.IsValidSerial("192.168.0.5:5555") && !AdbClient.IsValidSerial("") && !AdbClient.IsValidSerial("a b") && !AdbClient.IsValidSerial("a\nb") && !AdbClient.IsValidSerial("a/b"), "Serial rule");

        // At most 16 devices are looked at; the first with values wins and is asked first next time.
        using (var server = new FakeAdbServer())
        {
            server.DeviceList = string.Concat(Enumerable.Range(0, 20).Select(i => $"D{i:00}\tdevice\n"));
            server.Dumps["D17"] = AdbSample;
            CheckEqual(FakeAdbClient(server).Read(allowStartServer: false).Status, AdbStatus.NoValues, "The 17th device is not asked");
            server.Requests.Clear();
            server.DeviceList = "A1\tdevice\nB2\tdevice\n";
            server.Dumps["B2"] = AdbLine("Left", "44%");
            var client = FakeAdbClient(server);
            var first = client.Read(allowStartServer: false);
            CheckEqual((first.Status, first.Left), (AdbStatus.Ok, (int?)44), "The second device gives the value");
            CheckEqual(string.Join(",", server.Transports), "host:transport:A1,host:transport:B2", "The first device is asked first the first time");
            server.Requests.Clear();
            client.Read(allowStartServer: false);
            CheckEqual(string.Join(",", server.Transports), "host:transport:B2", "The device that gave values is asked first next time");
        }

        // A server that never answers: the read ends at its time budget (1 s here).
        using (var server = new FakeAdbServer { SilentList = true })
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var snapshot = FakeAdbClient(server, 1).Read(allowStartServer: false);
            CheckEqual(snapshot.Status, AdbStatus.NoHeadset, "A silent server gives no headset");
            Check(timer.Elapsed < TimeSpan.FromSeconds(3), $"A silent server ends the read in time ({timer.Elapsed.TotalSeconds:0.0} s)");
        }
        using (var server = new FakeAdbServer { DeviceList = "Q1\tdevice\n", SilentShell = true })
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var snapshot = FakeAdbClient(server, 1).Read(allowStartServer: false);
            CheckEqual(snapshot.Status, AdbStatus.NoValues, "A silent shell gives no values");
            Check(timer.Elapsed < TimeSpan.FromSeconds(3), $"A silent shell ends the read in time ({timer.Elapsed.TotalSeconds:0.0} s)");
        }
    }

    private static void TestAdbServerStart()
    {
        int connects = 0, starts = 0;
        var now = AdbNow;
        var client = new AdbClient(findAdb: () => "fake-adb.exe", startServer: path => { starts++; return true; }, utcNow: () => now,
            connect: _ => { connects++; return Task.FromResult<Stream?>(null); }, readBudget: TimeSpan.FromSeconds(1), startWait: TimeSpan.FromMilliseconds(250));
        CheckEqual(client.Read().Status, AdbStatus.NoAdb, "No server and none came up: no adb");
        CheckEqual(starts, 1, "The first read starts the server once");
        now = now.AddSeconds(5);
        client.Read();
        now = now.AddSeconds(50);
        client.Read();
        CheckEqual(starts, 1, "No second start within a minute");
        now = now.AddSeconds(10);
        client.Read();
        CheckEqual(starts, 2, "A new start after a minute");

        int checkStarts = 0;
        var noStart = new AdbClient(findAdb: () => "fake-adb.exe", startServer: _ => { checkStarts++; return true; }, connect: _ => Task.FromResult<Stream?>(null));
        CheckEqual(noStart.Read(allowStartServer: false).Status, AdbStatus.NoAdb, "allowStartServer false: no adb");
        CheckEqual(checkStarts, 0, "allowStartServer false never starts a server");

        int missing = 0;
        var noExe = new AdbClient(findAdb: () => null, startServer: _ => { missing++; return true; }, connect: _ => Task.FromResult<Stream?>(null));
        CheckEqual((noExe.Read().Status, missing), (AdbStatus.NoAdb, 0), "No adb.exe found: nothing is started");

        // The launcher and the locator refuse anything but an absolute adb.exe that exists.
        Check(!AdbProcess.StartServer("adb.exe") && !AdbProcess.StartServer(@"C:\Windows\System32\cmd.exe") && !AdbProcess.StartServer(@"C:\does\not\exist\adb.exe") && !AdbProcess.StartServer(""), "The launcher refuses relative, other and missing files");
        Check(!AdbLocator.IsAdbExe(@"C:\Windows\System32\cmd.exe") && !AdbLocator.IsAdbExe("adb.exe") && !AdbLocator.IsAdbExe(null) && !AdbLocator.IsAdbExe(@"\adb.exe"), "The locator accepts only an absolute adb.exe");
        Check(!AdbLocator.IsAdbExe(@"\\server\share\adb.exe") && !AdbLocator.IsAdbExe(@"\\?\C:\tools\adb.exe") && !AdbLocator.IsAdbExe(@"\\.\C:\tools\adb.exe"), "The locator refuses network shares and device paths");
        // Only the setting and the five fixed install places (no running process, no PATH): each place sits under Program Files or the user's own AppData.
        var sources = AdbLocator.Sources(null).ToList();
        CheckEqual(sources.Count, 6, "The locator has the setting and five fixed places, no other source");
        string[] roots = [.. new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData }
            .Select(Environment.GetFolderPath).Where(root => root.Length > 0).Select(root => root.TrimEnd('\\') + "\\")];
        var places = sources.Skip(1).SelectMany(source => source()).OfType<string>().ToList();
        Check(places.All(place => roots.Any(root => place.StartsWith(root, StringComparison.OrdinalIgnoreCase))), "Every fixed adb.exe place is under Program Files or the user's AppData");

        string folder = Folder("adbexe");
        try
        {
            string exe = Path.Combine(folder, "adb.exe"), other = Path.Combine(folder, "tool.exe");
            File.WriteAllText(exe, "");
            File.WriteAllText(other, "");
            Check(AdbLocator.IsAdbExe(exe) && !AdbLocator.IsAdbExe(other), "An existing adb.exe counts, another name does not");
            CheckEqual(AdbLocator.Find(exe), exe, "The AdbPath setting wins when the file exists");
            Check(AdbLocator.Find(other) != exe, "A setting that is not an adb.exe is passed over");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    private static void TestAdbMonitor()
    {
        // Off: no connection, no launcher call, no thread work.
        int connects = 0, starts = 0, reads = 0;
        var client = new AdbClient(findAdb: () => "fake-adb.exe", startServer: _ => { starts++; return true; }, connect: _ => { connects++; return Task.FromResult<Stream?>(null); });
        using (var off = new AdbMonitor(() => client.Read(), 20))
        {
            off.SetEnabled(false);
            Thread.Sleep(150);
            CheckEqual((connects, starts, off.Snapshot.Status, off.HasWorker), (0, 0, AdbStatus.Off, false), "Feature off: no connection attempt, no launcher call, no thread");
        }
        string folder = Folder("adbtick");
        try
        {
            var services = new AppServices(new SettingsFile(Path.Combine(folder, "settings.json")), offline: true);
            for (int i = 0; i < 3; i++) services.Tick(.01);
            Thread.Sleep(100);
            CheckEqual((services.Adb.Snapshot.Status, services.Adb.HasWorker), (AdbStatus.Off, false), "The app services start with the feature off and no ADB thread");
            Check(services.Panel.AdbSnapshotGet is not null && services.Watch.AdbSnapshotGet is not null, "The panel and the watch get the ADB snapshot");
            services.Dispose();
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }

        // On: reads at once, then again after the interval; off at once clears it and stops the reads.
        using (var monitor = new AdbMonitor(() => { Interlocked.Increment(ref reads); return new AdbSnapshot(50, null, AdbStatus.Ok, DateTime.UtcNow); }, 80))
        {
            monitor.SetEnabled(true);
            for (int i = 0; i < 100 && monitor.Snapshot.Status != AdbStatus.Ok; i++) Thread.Sleep(20);
            CheckEqual((monitor.Snapshot.Status, monitor.Snapshot.Left), (AdbStatus.Ok, (int?)50), "Switched on: a read is published");
            Thread.Sleep(400);
            Check(Volatile.Read(ref reads) >= 3, $"It reads again every interval ({reads} reads)");
            monitor.SetEnabled(false);
            CheckEqual(monitor.Snapshot.Status, AdbStatus.Off, "Switched off: the snapshot is gone at once");
            Thread.Sleep(100);
            int stopped = Volatile.Read(ref reads);
            Thread.Sleep(300);
            CheckEqual(Volatile.Read(ref reads), stopped, "Switched off: no more reads");
            monitor.SetEnabled(true);
            for (int i = 0; i < 100 && monitor.Snapshot.Status != AdbStatus.Ok; i++) Thread.Sleep(20);
            CheckEqual(monitor.Snapshot.Status, AdbStatus.Ok, "Switched on again: it reads right away");
        }
        // No value yet (the headset still starts): it retries fast until one arrives, then waits the long interval. Off stops the retries too.
        CheckEqual((AdbMonitor.RetryMs, AdbMonitor.IntervalMs), (5_000, 60_000), "Retry every 5 s without values, every minute with them");
        int tries = 0;
        using (var late = new AdbMonitor(() => Interlocked.Increment(ref tries) < 4 ? new AdbSnapshot(null, null, AdbStatus.NoHeadset, DateTime.UtcNow) : new AdbSnapshot(50, 60, AdbStatus.Ok, DateTime.UtcNow), 60_000, 20))
        {
            late.SetEnabled(true);
            for (int i = 0; i < 100 && late.Snapshot.Status != AdbStatus.Ok; i++) Thread.Sleep(20);
            CheckEqual(late.Snapshot.Status, AdbStatus.Ok, "A headset that comes late is found by the fast retry");
            Thread.Sleep(200);
            CheckEqual(Volatile.Read(ref tries), 4, "With a value the fast retry ends");
        }
        int misses = 0;
        using (var missing = new AdbMonitor(() => { Interlocked.Increment(ref misses); return new AdbSnapshot(null, null, AdbStatus.NoAdb, DateTime.UtcNow); }, 60_000, 20))
        {
            missing.SetEnabled(true);
            for (int i = 0; i < 100 && Volatile.Read(ref misses) < 2; i++) Thread.Sleep(20);
            missing.SetEnabled(false);
            Thread.Sleep(100);
            int stopped = Volatile.Read(ref misses);
            Thread.Sleep(200);
            Check(stopped >= 2 && Volatile.Read(ref misses) == stopped && missing.Snapshot.Status == AdbStatus.Off, "Switched off: the fast retry stops");
        }
        // A read that throws never escapes the worker.
        using (var failing = new AdbMonitor(() => throw new InvalidOperationException("boom"), 50))
        {
            failing.SetEnabled(true);
            for (int i = 0; i < 100 && failing.Snapshot.Status == AdbStatus.Off; i++) Thread.Sleep(20);
            CheckEqual(failing.Snapshot.Status, AdbStatus.NoHeadset, "A failing read becomes a status");
        }

        // The snapshot age.
        var fresh = new AdbSnapshot(10, 20, AdbStatus.Ok, AdbNow);
        Check(fresh.IsFresh(AdbNow.AddMinutes(4)) && !fresh.IsFresh(AdbNow.AddMinutes(6)), "A snapshot older than 5 minutes counts as no values");
        CheckEqual((fresh.For(ControllerRole.Left, AdbNow), fresh.For(ControllerRole.Right, AdbNow), fresh.For(ControllerRole.None, AdbNow), fresh.For(ControllerRole.Left, AdbNow.AddMinutes(9))), ((int?)10, (int?)20, (int?)null, (int?)null), "For picks the side, none for no role or a stale one");
        Check(!new AdbSnapshot(10, 20, AdbStatus.NoValues, AdbNow).IsFresh(AdbNow), "Only status Ok has values");
    }

    private static void TestAdbChips()
    {
        var adb = new AdbSnapshot(85, 91, AdbStatus.Ok, AdbNow);
        var devices = new List<DeviceBattery>
        {
            Device(0, DeviceClass.Headset, ControllerRole.None, "H1", 55),
            Device(2, DeviceClass.Controller, ControllerRole.Left, "L1", 0, provides: false),
            Device(3, DeviceClass.Controller, ControllerRole.Right, "R1", 0, provides: false, charging: true),
            Device(4, DeviceClass.Controller, ControllerRole.None, "X1", 0, provides: false),
            Device(5, DeviceClass.Tracker, ControllerRole.None, "T1", 0, provides: false),
        };
        string Show(IEnumerable<BatteryChip> chips) => string.Join(",", chips.Select(c => c.ShortLabel + c.Percent + (c.Charging ? "+" : "")));
        CheckEqual(Show(WatchHost.BuildChips(devices, adb, AdbNow)), "HMD55,L85,R91", "Left and right controllers without a battery get the ADB values, not charging; no role and trackers do not");
        CheckEqual(Show(WatchHost.BuildChips(devices)), "HMD55", "Without a snapshot nothing changes");
        CheckEqual(Show(WatchHost.BuildChips(devices, adb, AdbNow.AddMinutes(6))), "HMD55", "A stale snapshot is ignored");
        CheckEqual(Show(WatchHost.BuildChips(devices, new AdbSnapshot(null, null, AdbStatus.NoValues, AdbNow), AdbNow)), "HMD55", "A snapshot without values is ignored");
        CheckEqual(Show(WatchHost.BuildChips(devices, AdbSnapshot.Off, AdbNow)), "HMD55", "The Off snapshot is ignored");
        CheckEqual(Show(WatchHost.BuildChips(devices, new AdbSnapshot(null, 70, AdbStatus.Ok, AdbNow), AdbNow)), "HMD55,R70", "A missing side stays without a chip");

        // SteamVR's own value always wins.
        devices[1] = Device(2, DeviceClass.Controller, ControllerRole.Left, "L1", 40, charging: true);
        CheckEqual(Show(WatchHost.BuildChips(devices, adb, AdbNow)), "HMD55,L40+,R91", "SteamVR's value wins over ADB, its charging mark stays");
        // A controller that is not in the list (not connected) gets nothing.
        CheckEqual(Show(WatchHost.BuildChips([devices[0]], adb, AdbNow)), "HMD55", "No connected controller: no ADB chips");
    }

    private static void TestAdbSettings()
    {
        var fresh = AppSettings.Defaults();
        Check(!fresh.AdbControllerBattery && fresh.AdbPath == "", "Battery over ADB is off by default, AdbPath empty");
        var settings = AppSettings.Defaults();
        settings.AdbPath = null!;
        settings.Validate();
        CheckEqual(settings.AdbPath, "", "A null AdbPath becomes empty");
        settings.AdbPath = "  C:\\tools\\adb.exe \t";
        settings.Validate();
        CheckEqual(settings.AdbPath, "C:\\tools\\adb.exe", "AdbPath is trimmed");
        settings.AdbPath = new string('a', 400);
        settings.Validate();
        CheckEqual(settings.AdbPath.Length, 260, "AdbPath is cut at 260 characters");

        string folder = Folder("adbsettings");
        try
        {
            var file = new SettingsFile(Path.Combine(folder, "settings.json"));
            File.WriteAllText(file.FilePath, "{\"WatchSizePercent\": 80}");
            var old = file.Load();
            Check(old.WatchSizePercent == 80 && !old.AdbControllerBattery && old.AdbPath == "", "A settings.json without the new keys loads with the defaults");
            var saved = AppSettings.Defaults();
            saved.AdbControllerBattery = true;
            saved.AdbPath = @"C:\tools\adb.exe";
            file.Save(saved);
            var loaded = file.Load();
            Check(loaded.AdbControllerBattery && loaded.AdbPath == @"C:\tools\adb.exe", "The two settings survive the file");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    private static void TestAdbPanel()
    {
        using var panel = Panel();
        var s = panel.SettingsForTest;
        panel.ShowPage(PanelPage.Settings);
        var card = ConfigPanel.SettingsAdbCard;
        CheckEqual((card.X, card.Y, card.Width, card.Height), (ConfigPanel.SettingsRightCard.X, ConfigPanel.SettingsRightCard.Bottom + 12, ConfigPanel.SettingsRightCard.Width, ConfigPanel.CardHeightFor(2)), "The Quest controllers card sits 12 px under the right card");
        Check(panel.CardRects.Contains(card) && card.Bottom < ConfigPanel.FooterTop, "The card is drawn and ends above the footer");
        var toggle = Find(panel, "switch:Battery over ADB");
        Check(toggle is not null && card.Contains(toggle.Bounds), "The Battery over ADB switch is inside the card");
        Check(!s.AdbControllerBattery, "It is off at first");
        Click(panel, "switch:Battery over ADB");
        Check(s.AdbControllerBattery, "A click turns Battery over ADB on");
        Click(panel, "switch:Battery over ADB");
        Check(!s.AdbControllerBattery, "A second click turns it off");

        // Reset all restores it.
        s.AdbControllerBattery = true;
        panel.Invalidate();
        Click(panel, "button:Reset all settings");
        Click(panel, "button:Click again to reset everything");
        Check(!s.AdbControllerBattery, "Reset all turns Battery over ADB off");

        // Every status text, on one line, not clipped.
        var ok = new AdbSnapshot(85, 91, AdbStatus.Ok, DateTime.UtcNow);
        var cases = new (bool On, AdbSnapshot? Snapshot, string Text)[]
        {
            (false, null, "Needs USB debugging on the Quest."),
            (false, ok, "Needs USB debugging on the Quest."),
            (true, ok with { Left = 91, Right = 85 }, "Left 91%, right 85%."),
            (true, ok with { Left = null }, "Right 91%."),
            (true, ok with { Right = null }, "Left 85%."),
            (true, ok with { ReadUtc = DateTime.UtcNow.AddMinutes(-9) }, "Checking..."),
            (true, new AdbSnapshot(null, null, AdbStatus.NoAdb, DateTime.UtcNow), "ADB not found on this PC."),
            (true, new AdbSnapshot(null, null, AdbStatus.NoHeadset, DateTime.UtcNow), "No headset found over ADB."),
            (true, new AdbSnapshot(null, null, AdbStatus.Unauthorized, DateTime.UtcNow), "Allow USB debugging in the headset."),
            (true, new AdbSnapshot(null, null, AdbStatus.NoValues, DateTime.UtcNow), "Headset found, no controller values."),
            (true, AdbSnapshot.Off, "Checking..."),
            (true, null, "Checking..."),
        };
        using var measure = Graphics.FromImage(new Bitmap(1, 1));
        int overflowsBefore = ConfigPanel.TextOverflows.Count;
        var line = ConfigPanel.Row(card, 1);
        foreach (var (on, snapshot, text) in cases)
        {
            CheckEqual(ConfigPanel.AdbStatusText(on, snapshot, DateTime.UtcNow), text, $"Status text for {(on ? snapshot?.Status.ToString() ?? "no snapshot" : "off")}");
            Check(!text.Contains('\n') && ConfigPanel.TextWidth(measure, text, 18) <= line.Width - 8, $"\"{text}\" fits on one line");
            using var each = Panel(t => t.AdbControllerBattery = on);
            each.AdbSnapshotGet = () => snapshot!;
            each.ShowPage(PanelPage.Settings);
            each.Render();
        }
        CheckEqual(ConfigPanel.TextOverflows.Count, overflowsBefore, "No status line is cut off");

        // A new snapshot while the page is open redraws it.
        var current = AdbSnapshot.Off;
        using var live = Panel(t => t.AdbControllerBattery = true);
        live.AdbSnapshotGet = () => current;
        live.ShowPage(PanelPage.Settings);
        live.Render();
        live.Tick(.01);
        live.Render();
        live.Tick(.01);
        Check(!live.NeedsRedraw, "An unchanged snapshot needs no redraw");
        current = ok;
        live.Tick(.01);
        Check(live.NeedsRedraw, "A new snapshot redraws the open Settings page");
    }
}
