// KeySender: sends a KeyCombo to Windows with SendInput, on one background worker so the UI thread never sleeps and combos never interleave.
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace OvrBasics;

internal interface IKeySender
{
    /// <summary>Queues the combo. False + error when it cannot be queued (invalid combo, queue full, disposed).</summary>
    bool Send(KeyCombo combo, out string? error);
}

/// <summary>
/// SendInput based sender. Sequence: modifiers down, key down, hold, key up, modifiers up in reverse; modifiers are always released (try/finally).
/// NOTE: Windows (UIPI) blocks injected input into elevated (admin) windows. The app must NOT run elevated to work around that.
/// </summary>
internal sealed class Win32KeySender : IKeySender, IDisposable
{
    public const int MaxPending = 16, HoldMilliseconds = 35;

    private const uint InputKeyboard = 1, KeyUp = 0x0002, ExtendedKey = 0x0001;
    private const ushort VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkLWin = 0x5B;

    [StructLayout(LayoutKind.Sequential)]
    internal struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nint dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

    /// <summary>40 bytes on x64 (checked by a self test).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    private readonly BlockingCollection<KeyCombo> queue = new(MaxPending);
    private readonly ManualResetEventSlim stop = new(false);
    private readonly List<ushort> down = [];
    private readonly Thread worker;
    private int disposed;

    /// <summary>Raised on the worker thread when a queued combo failed.</summary>
    public event Action<string>? Failed;

    public Win32KeySender()
    {
        worker = new Thread(Run) { IsBackground = true, Name = "OvrBasics key sender" };
        worker.Start();
        // Also release held keys when the app exits without Dispose (Application.Exit, Environment.Exit).
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    private void OnProcessExit(object? sender, EventArgs e) => Dispose();

    /// <summary>Raises <see cref="Failed"/>; a throwing handler must not kill the worker (or, on its thread, the process).</summary>
    internal void RaiseFailed(string error)
    {
        try { Failed?.Invoke(error); }
        catch (Exception) { /* handler bug: ignored on purpose */ }
    }

    public bool Send(KeyCombo combo, out string? error)
    {
        error = null;
        if (Volatile.Read(ref disposed) != 0) { error = "Key sender is closed"; return false; }
        if (combo.VirtualKey == 0 || !KeyCombo.IsKnownKey(combo.VirtualKey)) { error = "No shortcut set. Pick one on the Hotkeys tab."; return false; }
        try
        {
            if (queue.TryAdd(combo)) return true;
            error = "Too fast. Shortcut skipped.";
        }
        catch (InvalidOperationException) { error = "Key sender is closed"; }
        return false;
    }

    private void Run()
    {
        try
        {
            foreach (var combo in queue.GetConsumingEnumerable())
            {
                if (stop.IsSet) break;
                string? error = Play(combo);
                if (error is not null) RaiseFailed(error);
            }
        }
        catch (Exception exception) { RaiseFailed(exception.Message); }
        finally { try { ReleaseAll(); } catch (Exception) { /* nothing more to do on the way out */ } }
    }

    /// <summary>Plays one combo; returns an error text or null. Everything pressed is released again, whatever happens.</summary>
    private string? Play(KeyCombo combo)
    {
        string? error = null;
        try
        {
            var keys = new List<ushort>(5);
            if (combo.Ctrl) keys.Add(VkControl);
            if (combo.Shift) keys.Add(VkShift);
            if (combo.Alt) keys.Add(VkMenu);
            if (combo.Win) keys.Add(VkLWin);
            keys.Add(combo.VirtualKey);
            foreach (ushort vk in keys)
            {
                if (stop.IsSet) return "Key sender is closed"; // closing: press nothing more, the finally releases what is down
                error = Press(vk, false);
                if (error is not null) return error;
                if (vk == combo.VirtualKey) stop.Wait(HoldMilliseconds);
            }
        }
        catch (Exception exception) { error = exception.Message; }
        finally
        {
            string? releaseError = ReleaseAll();
            error ??= releaseError;
        }
        return error;
    }

    /// <summary>Sends one key event and tracks it in <see cref="down"/>. Returns an error text or null.</summary>
    private string? Press(ushort vk, bool up)
    {
        var input = new INPUT { type = InputKeyboard };
        uint flags = up ? KeyUp : 0;
        ushort scan = (ushort)MapVirtualKey(vk, 0);
        input.u.ki.wVk = vk;
        if (scan != 0) { input.u.ki.wScan = scan; }
        if (KeyCombo.IsExtendedKey(vk) || vk == VkLWin) flags |= ExtendedKey;
        input.u.ki.dwFlags = flags;
        if (!up) lock (down) down.Add(vk);
        uint sent = SendInput(1, [input], Marshal.SizeOf<INPUT>());
        if (sent != 1)
        {
            if (!up) lock (down) down.Remove(vk);
            return "Keys blocked. Is the game run as admin?";
        }
        if (up) lock (down) down.Remove(vk);
        return null;
    }

    /// <summary>Releases every key still down, newest first.</summary>
    private string? ReleaseAll()
    {
        string? first = null;
        while (true)
        {
            ushort vk;
            lock (down)
            {
                if (down.Count == 0) return first;
                vk = down[^1];
            }
            string? error = Press(vk, true);
            if (error is not null)
            {
                first ??= error;
                lock (down) down.Remove(vk); // could not release it; do not loop forever
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        stop.Set();
        queue.CompleteAdding();
        if (!worker.Join(500)) { /* worker is a background thread; it ends with the process */ }
        ReleaseAll();
    }
}
