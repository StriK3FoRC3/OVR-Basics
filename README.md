# OVR Basics
<div align="center">
    <img src="screenshot-overlay.png" width="500px">
</div>
<br/>
<div align="center">
    <img src="screenshot-window.png" width="500px">
</div>

⚠️Disclaimer⚠️: This app was created with the help of Claude. 
If you don't like vibe coded programs, don't use it. Please report any bugs you find, and feel free to suggest new features.
<br/>
<br/>
<br/>
OVR Basics puts a watch on your wrist in VR. Look at your arm to see the time and your battery levels, and press its buttons to control your PC without taking the headset off.<br>
any issues? contact me on [Discord](https://discord.com/users/687223692664504350)<br>

> This is an early test version. Some things may not work right yet.

## What can it do?

- **Show the time and date.**
- **Show how full your batteries are**: headset, controllers and trackers.
- **Give you buttons on your wrist**: play or pause music, change the volume, mute, take a screenshot, open a program or a website.
- **Look the way you like**: change the colors, the size, the buttons and their icons.

## What do I need?

- A Windows PC (64-bit)
- SteamVR and a VR headset

## How do I install it?

1. Go to the [download page](https://github.com/StriK3FoRC3/OVR-Basics/releases) and download the file `OVR-Basics-v0.1.0-Portable-win-x64.zip`.
2. Right-click the file and choose **Extract All**.
3. Start SteamVR.
4. Open the new folder and double-click **OVR Basics**.

The watch is now on your left controller.

Windows may show a blue warning, because the app is new and not signed. If you trust it, click **More info**, then **Run anyway**.

## How do I use it?

- **Press a button:** point at the watch with your other hand and pull the trigger.
- **Move the watch:** open the SteamVR menu, point at the watch, hold the trigger and drag it.
- **Change the settings:** use the app window on your PC, or open **OVR Basics** in the SteamVR menu.

| Page | What you can change there |
| --- | --- |
| **Layout** | Where each button sits on the watch |
| **Hotkeys** | What each button does, its name and its icon |
| **Look** | Size, left or right hand, how see-through it is |
| **Settings** | Colors, start together with SteamVR, reset everything |

## Something is not working?

- **I can't see the watch.** Turn your wrist toward your face. The watch hides when you turn it away. Still nothing? Click **Reset watch position** on the **Look** page.
- **My controller shows no battery.** Some controllers do not tell SteamVR their battery level. This happens with Quest Pro controllers over Virtual Desktop. There is an [optional extra for that](TECHNICAL.md#controller-battery-over-adb), but it takes some setup.
- **It is something else.** Contact me on [Discord](https://discord.com/users/687223692664504350) or [report it here](https://github.com/StriK3FoRC3/OVR-Basics/issues).

## How do I remove it?

Turn off **Start with SteamVR** on the **Settings** page, close the app and delete its folder.

## More

- For developers: [technical notes](TECHNICAL.md)
- License: free for noncommercial use, see [LICENSE.txt](LICENSE.txt)
