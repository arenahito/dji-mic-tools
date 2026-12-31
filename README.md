# DJI Mic Tools

Monitor battery levels and audio input, adjust device settings and test your microphone with the DJI Mic Series Mobile Receiver and DJI Mic Mini 2 transmitters. Requires Windows 11 24H2 or later on x64 or ARM64.

## Install and update

Check **Settings → System → About → System type** and download the package for your processor. Both formats include the required runtimes.

| Processor | Installer | Portable ZIP |
| --- | --- | --- |
| x64 | `DJIMicTools-Setup-<version>-x64.exe` | `DJIMicTools-Portable-<version>-x64.zip` |
| ARM64 | `DJIMicTools-Setup-<version>-arm64.exe` | `DJIMicTools-Portable-<version>-arm64.zip` |

### Portable ZIP

Extract the entire ZIP to a new folder and run `DjiMicTools.exe`. Keep the files together. Tray and window preferences are saved in `%LOCALAPPDATA%\DjiMicTools` and shared with the installed app.

Before moving or deleting the folder, turn off **Launch at Windows sign-in** if enabled and choose **Exit** from the tray menu. To update, extract the new ZIP to a fresh folder and launch the new copy.

### Installer

Run the installer to install for the current user. It creates a Start menu shortcut and offers an optional desktop shortcut. **Launch DJI Mic Tools** is selected by default on the final page. Clear it before clicking **Finish** to skip launching the app. Silent installs skip the launch. Setup does not change drivers.

To update, choose **Exit** from the tray menu and run the newer installer. To uninstall, exit the app and use **Settings → Apps → Installed apps** in Windows. Uninstall removes the installed app's sign-in entry. Local preferences are kept unless you choose to remove them. The receiver's driver and device settings stay in place.

## Receiver control driver

Connect one supported receiver. If **Settings** offers **Set up WinUSB**, finish any recording, click the button and approve the Windows administrator prompt. Review the device confirmation before proceeding. Replacing another driver can affect other applications that use this control interface. Choose **No** to cancel.

The app installs the built-in Windows WinUSB driver only for the receiver's control interface. It leaves the HID and USB audio drivers unchanged. Reconnect the receiver if prompted. If Windows requires a restart, restart at a convenient time. Check **Devices → USB** for a live connection. If setup fails, check the receiver and Windows device installation policy before retrying.

## Open and close the app

Open **DJI Mic Tools** from the Start menu. Scroll through the window to see the receiver (RX) and transmitters (TX1 and TX2). Closing the window keeps monitoring in the notification area. Double-click the tray icon, launch the app again or right-click the icon and choose **Open window** to restore it. Choose **Exit** from the tray menu to release the receiver and quit. Windows may place the icon in the hidden icons area.

For tray-only startup, enable **Launch at Windows sign-in** (off by default) and turn off **Show window on startup** (on by default). Turn off **Launch at Windows sign-in** before moving the app. **Show window on startup** applies to both sign-in and manual launches.

## Link button

Choose **App Settings > Link button** (default **Off**) and optional left/right modifiers. Earlier unsided settings use left modifiers.
Click **Record keys** and press a shortcut. Press another shortcut to replace the preview. Select **Use shortcut** to save or **Cancel** to keep the previous binding. Only the focused button accepts input.
Use the dropdown for system-reserved shortcuts or keys not on your keyboard.
A short press and release on the supported mobile receiver's paired transmitter sends the
shortcut to the active window, including when DJI Mic Tools is in the tray. While a transmitter is connected and the mapping is on, a Windows keyboard hook filters
physical Volume Up events against DJI HID reports within 45 ms. Unmatched volume presses
are sent back after a short delay. Simultaneous presses can be misclassified; elevated
windows may reject forwarded input. No keyboard history is stored. Select Off to disable.
Release held modifiers before tapping. Elevated windows may reject input.

## Battery and input levels

Under **App Settings → Tray icon**, choose **TX1** (default), **TX2** or **Both TX**. A single microphone tracks the selected transmitter even if it disconnects. Dual bars always show TX1 on the left and TX2 on the right. Hover over the icon to see both battery codes.

Battery codes range from 1 (nearly full) to 7 (nearly empty). Codes 1–4 appear green, 5 amber and 6–7 red. A slash means disconnected. A question mark on a microphone or a short dash on a bar indicates an unknown reading. The app hides outdated readings and automatically retries the connection if the receiver becomes unavailable.

Input meters show relative levels from 0 to 100. Green covers the first 80 units, amber appears above 80 and red above 95. The meters do not measure dBFS or detect clipping. An outlined meter indicates unavailable data. A solid empty track indicates silence when connected.

## Device settings

**Settings** applies each change immediately. Changes to audio settings can affect live input.

- **Voice tone** affects the selected transmitter.
- **Low cut**, **auto power off**, **LED** and **clipping protection** affect all connected transmitters.
- **Channel**, **RX gain** and **monitoring gain** affect the receiver.
- **Noise reduction** reflects the receiver's physical switch. Use the switch to change it.

To change settings, the app needs up-to-date readings from the supported model running firmware `02.03.17.00`. Shared controls require the same current value on all connected transmitters.

Wait for **Verified on device** before making another change. If verification fails, check **Devices** before trying again. The app does not retry the change automatically. Switching between Stereo and Safety Track passes through Mono. If interrupted, the receiver may remain in Mono.

In **Devices**, both the receiver and transmitter may appear as DJI Mic Mini 2. Device names and settings may appear at different times. Redact serial numbers and address suffixes before sharing screenshots.

## Mic test

**Recording device** initially selects the DJI USB input if exactly one is available. Otherwise select a microphone manually. You can choose any active Windows recording device before recording. The app never falls back to another microphone if the selected device disconnects.

In **Test**, click **Start recording**, speak, then click **Stop recording** or wait for the 30-second limit. Choose a playback device and click **Play** to listen. **System default** uses the current Windows multimedia output each time you click **Play**. If the selected output is unavailable, playback cannot start. The app will not switch to another output automatically.

**Stop playback** keeps the clip for replay from the beginning. Starting a new recording, switching tabs, minimizing, hiding or exiting the app discards the clip. The app leaves Windows audio devices and volume settings unchanged.
