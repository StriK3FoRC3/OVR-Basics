# OVR Basics
<div align="center">
    <img src="screenshot-watch.png" width="500px">
</div>

⚠️Disclaimer⚠️: This app was created with the help of Claude.
If you don't like vibe coded programs, don't use it. Please report any bugs you find, and feel free to suggest new features.

> **Prerelease:** this is an early version. Expect bugs.

OVR Basics is a SteamVR overlay for Windows: a neon wrist watch with the time, battery levels and your own hotkey buttons.

## Features

- **Wrist watch**: time, date and battery levels of headset, controllers and trackers.
- **Buttons**: send a key combo, start a program, or use a toggle that stays lit. Built-in icons or your own images.
- **Layout**: 1 to 10 columns and rows, wide buttons, drag and drop.
- **Look**: accent colours, size, transparency, and a bend that wraps the watch around your arm.
- **Settings in VR or on the desktop**: the same panel is in the SteamVR dashboard and in the app window.
- **Portable**: no installer and no driver. Settings sit next to the exe.

<div align="center">
    <img src="screenshot-app.png" width="600px">
</div>

## Install

1. Download `OVR-Basics-v0.1.0-Portable-win-x64.zip` from the Releases page.
2. Extract the whole folder. Keep the `SteamVR` folder next to the exe.
3. Start SteamVR, then `OVR Basics.exe`.

Windows x64 and SteamVR are needed. .NET is included.

To remove it: run `"OVR Basics.exe" --unregister` while SteamVR runs, then delete the folder.

## Build from source

Needs the .NET 10 SDK. C#, WinForms, GDI+ and hand-written OpenVR P/Invoke. No NuGet packages.

```
dotnet build "OVRBasics.csproj" -c Debug
```

The exe is `bin\Debug\net10.0-windows7.0\OVR Basics.exe`. The `SteamVR` folder (app manifest, action manifest, default bindings) is copied next to it.

Portable version for users (one exe with .NET inside, nothing to install):

```
dotnet publish "OVRBasics.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o "publish\OVR Basics"
```

Zip the folder `publish\OVR Basics`. The `SteamVR` folder must stay next to the exe.

## Command line

- (none): start the app (single instance; `--steamvr` marks an automatic start by SteamVR: it opens like a normal start, minimized if Start minimized is on, and stays silent when the app already runs).
- `--selftest`: run all self tests. Prints the result and writes `selftest-report.txt` next to the exe. Exit code 0 = all passed.
- `--previews <dir>`: render the preview PNGs (lit tile, icon sheet; later stages add the watch and panel) into `<dir>`.
- `--write-icon [path]`: write the 256 px app icon PNG (default `SteamVR\dashboard-icon.png` next to the exe) or, for a `.ico` path, the multi-size icon.
- After a change to the icon drawing, make `assets\app.ico` again with `--write-icon app.ico` and copy it to `assets`.
- `--no-vr`: start the normal app but never connect to SteamVR (it neither registers the app nor creates overlays). Use it for smoke tests on a PC where SteamVR runs.
- `--vr-check`: connect to a running SteamVR **without** registering the app, call every OpenVR function the app uses once (devices, batteries, poses, watch and dashboard overlays, picture upload), and write the report to `vr-check.txt` next to the exe (and stdout). Exit code 0 = no errors.
- `--adb-check`: one real read of the Quest controller batteries over ADB (the setting is ignored, no adb server is started), prints the status and the percents, exit code 0 = at least one value.
- `--unregister-manifest <path>`: connect, remove that app manifest from SteamVR (`RemoveApplicationManifest`), write the result code to stdout and `vr-check.txt`, exit. For stale entries of old build folders.
- `--unregister`: the same for this exe's own manifest (`SteamVR\app.vrmanifest` next to the exe). Run it before deleting the app.

On every connect the app registers its manifest. If SteamVR already has the app key `strik3.ovr_basics` registered for another exe (an old build folder), that old manifest is removed first.

## Settings

The app is portable: `settings.json` and the `icons` folder (your own button images) sit next to the exe. To move the app, copy its whole folder.
An unreadable file is moved to `settings.json.bad-<time>` and defaults are used. If the folder is read-only, the app still runs, but changes are not saved (the panel says so).
First start of this version: if there is no `settings.json` next to the exe yet, the old one from `%APPDATA%\OVR Basics` (and its icons) is copied over once. The old files stay as they are.
After a move, start the app once while SteamVR runs: it registers the new place with SteamVR and removes the entry of the old folder.

## Controller battery over ADB

With Virtual Desktop, SteamVR has no battery value for Meta Quest Pro controllers, but the headset knows it. Optional and off by default: Settings > Quest controllers > Battery over ADB.
- Needs: developer mode on the Quest, USB debugging allowed in the headset (the "Allow USB debugging" question), and an `adb` on the PC (Android SDK platform-tools, Unity, Meta Quest Developer Hub, VIVE Hub or SideQuest are found by themselves; or put the full path in `settings.json` as `AdbPath`).
- The app asks the adb server on this PC (`127.0.0.1:5037` only) for `dumpsys OVRRemoteService` on the headset once a minute. It is read-only: nothing is changed on the headset, nothing is sent anywhere else. If no adb server runs, the app starts one (`adb start-server`, at most once every 10 minutes).
- The values fill the L and R chips only when SteamVR gives none for that controller. SteamVR's own value always wins. A reading older than 5 minutes is dropped.
- The readout is internal to Meta and may change with a headset update. The status line under the switch says what is wrong (no adb, no headset, USB debugging not allowed, no controller values).

## License

OVR Basics is released under the [PolyForm Noncommercial License 1.0.0](LICENSE.txt).
