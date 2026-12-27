// OpenVR keyboard: the SteamVR keyboard for text fields of the dashboard overlay. Ported from OVR Space Control (OpenVr.Dashboard.cs, ShowNameKeyboard / TryReadDashboardPointer).
// Show -> the keyboard opens over the dashboard; its events (closed / done) come through PollOverlayEvents of the same overlay (see TryReadKeyboardEvent), the text is read when it is done.
using System.Text;

namespace OvrBasics;

internal sealed unsafe partial class OpenVr
{
    // IVROverlay_028 slots (as in OVR Space Control): ShowKeyboardForOverlay 75, GetKeyboardText 76, HideKeyboard 77.
    private const int SlotShowKeyboard = 75, SlotGetKeyboardText = 76, SlotHideKeyboard = 77;
    // VREvent_KeyboardClosed 1200 (closed without text), VREvent_KeyboardDone 1202 (text ready); VREvent_KeyboardCharInput 1201 is not used.
    private const uint EventKeyboardClosed = 1200, EventKeyboardDone = 1202;
    private const int MaxKeyboardChars = 255;

    private ulong keyboardToken;
    /// <summary>True from <see cref="ShowKeyboard"/> until its done / closed event was read or <see cref="HideKeyboard"/> ran.</summary>
    public bool KeyboardOpen { get; private set; }

    /// <summary>
    /// Opens the SteamVR keyboard for <paramref name="overlayHandle"/> (the dashboard overlay) with <paramref name="text"/> in it. Returns the SteamVR error (0 = open); 0 too when it is already open.
    /// ShowKeyboardForOverlay(overlay, inputMode 0 = Normal, lineInputMode 0 = SingleLine, flags Modal = 1 &lt;&lt; 1, description, charMax, existingText, userValue = a token that tells our keyboard events from others).
    /// </summary>
    public int ShowKeyboard(ulong overlayHandle, string text, string description, int maxLength)
    {
        if (KeyboardOpen) return 0;
        int error = 0;
        ulong token = ++keyboardToken;
        UseString(description, desc => UseString(text, existing =>
        {
            const uint modal = 1 << 1;
            error = ((delegate* unmanaged<ulong, int, int, uint, byte*, uint, byte*, ulong, int>)Slot(overlay, SlotShowKeyboard))
                (overlayHandle, 0, 0, modal, desc, (uint)Math.Clamp(maxLength, 1, MaxKeyboardChars), existing, token);
        }));
        KeyboardOpen = error == 0;
        return error;
    }

    /// <summary>Closes the keyboard (no event follows).</summary>
    public void HideKeyboard()
    {
        if (!KeyboardOpen) return;
        KeyboardOpen = false;
        ((delegate* unmanaged<void>)Slot(overlay, SlotHideKeyboard))();
    }

    /// <summary>
    /// Called by PollOverlayEvents for the keyboard event types. VREvent_Keyboard_t starts at byte 16 on Windows, its user value (our token) at byte 24 = data[6].
    /// An event of another keyboard (token differs) or while none is open gives false. Done reads the text (GetKeyboardText); closed has no text.
    /// </summary>
    private bool TryReadKeyboardEvent(uint* data, out OverlayEvent result)
    {
        result = default;
        if (data[0] is not (EventKeyboardClosed or EventKeyboardDone)) return false;
        if (!KeyboardOpen || *(ulong*)(data + 6) != keyboardToken) return false;
        KeyboardOpen = false;
        if (data[0] == EventKeyboardClosed)
        {
            result = new OverlayEvent(OverlayEventKind.KeyboardClosed, null, 0);
            return true;
        }
        Span<byte> buffer = stackalloc byte[MaxKeyboardChars * 4 + 1];
        buffer.Clear();
        fixed (byte* pointer = buffer)
            ((delegate* unmanaged<byte*, uint, uint>)Slot(overlay, SlotGetKeyboardText))(pointer, (uint)buffer.Length);
        int length = buffer.IndexOf((byte)0);
        result = new OverlayEvent(OverlayEventKind.KeyboardDone, null, 0, Encoding.UTF8.GetString(buffer[..(length < 0 ? buffer.Length : length)]));
        return true;
    }
}
