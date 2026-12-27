// OpenVR: the SteamVR controller binding screen of this app (the "Controller bindings" button in the panel footer). Same call as OVR Space Control.
namespace OvrBasics;

internal sealed unsafe partial class OpenVr
{
    /// <summary>
    /// Opens SteamVR's binding screen for this app's action set. IVRInput_011 slot 32 = OpenBindingUI(pchAppKey, ulActionSetHandle, ulDeviceHandle, bShowOnDesktop):
    /// device handle 0 = any controller, bShowOnDesktop 1 = the screen opens in the desktop SteamVR window (it cannot be shown inside the headset).
    /// </summary>
    public void OpenBindings() => UseString(AppKey, text =>
        Check(((delegate* unmanaged<byte*, ulong, ulong, byte, int>)Slot(input, 32))(text, mainSet, 0, 1), "Open SteamVR bindings"));
}
