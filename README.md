# DJI Mic Tools

WinUI 3 monitor and settings controller for the DJI Mic Series Mobile Receiver and DJI Mic Mini 2 transmitters. Requires Windows 11 24H2 or later on x64.

## Install and update

Run `DJIMicTools-Setup-<version>.exe` to install for the current user. The installer includes the .NET and Windows App SDK runtimes, creates a Start menu shortcut and offers an optional desktop shortcut. **Launch DJI Mic Tools** is selected by default on the final page. Clear it before clicking **Finish** to skip launching the app. Silent installs skip the launch. Setup does not change drivers.

To update, choose **Exit** from the tray menu and run the newer installer. To uninstall, exit the app and use **Settings → Apps → Installed apps** in Windows. Uninstall removes the installed app's sign-in entry. Local preferences are kept unless you choose to remove them. The receiver's driver and device settings stay in place.

## Receiver control driver

Connect one supported receiver. If **Settings** offers **Set up WinUSB**, finish any recording, click the button and approve the Windows administrator prompt. Review the device confirmation before proceeding. Replacing another driver can affect other applications that use this control interface. Choose **No** to cancel.

The app selects Microsoft's built-in `winusb.inf` for the control interface `USB\VID_2CA3&PID_4011&MI_06` only. It leaves HID (MI_00) and USB audio (MI_01) alone. Reconnect the receiver if prompted. If Windows requires a restart, restart at a convenient time. Check **Devices → USB** for a live connection. If setup fails, check the receiver and Windows device installation policy before retrying.

## Build the installer

Use the .NET 11 SDK and the Inno Setup 6.7.3 command-line compiler on Windows x64. Run from the repository root:

```powershell
pwsh -File ".\Installer\Build.ps1" -IsccPath "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
```

The script publishes a self-contained Release build and creates the installer in `bin\installer`. Pass the actual compiler location or omit the parameter when ISCC.exe is on PATH. The build does not sign the binaries.

## Run

From PowerShell at the repository root with the .NET 11 SDK installed:

```powershell
dotnet build App
& ".\App\bin\Debug\net11.0-windows10.0.26100.0\win-x64\DjiMicTools.exe"
```

The single window scrolls through RX, TX1 and TX2. Closing the window keeps monitoring in the notification area. Double-click the microphone, launch the app again or right-click and choose **Open window** to restore it. Choose **Exit** from the tray menu to release the receiver and quit. Windows may place the icon in the hidden icons area.

Under **App Settings → Tray icon**, choose **TX1** (default), **TX2** or **Both TX**. A single microphone tracks the selected transmitter even if it disconnects. Dual bars always show TX1 on the left and TX2 on the right. Hover for both battery codes. The app saves this display choice in `%LOCALAPPDATA%\DjiMicTools\tray-mode.txt`.

For tray-only startup, enable **Launch at Windows sign-in** (off by default) and turn off **Show window on startup** (on by default). The first switch controls the current user's Windows Run entry for this executable. Turn it off before moving the app. The second applies to both sign-in and manual launches and uses a `start-hidden` marker in the same settings folder. Launching the app manually while it is already running opens the existing window.

Codes 1–4 use green, 5 amber and 6–7 red. A slash means disconnected. A question mark on a microphone or a short dash on a bar indicates an unknown reading. The app retries unavailable receivers every two seconds. A missing status for 3.5 seconds hides stale readings. Input levels expire after 1.5 seconds.

**Settings** applies each change immediately. Voice tone targets the specified transmitter. Low cut, auto power off, LED and clipping protection target all connected transmitters. Channel, RX gain and monitoring gain target the receiver. Noise reduction follows the receiver's physical switch and is read-only. Changes to audio settings can affect live input.

The app enables writes only with fresh telemetry from the supported model and firmware (02.03.17.00). Shared controls require a common value across connected transmitters. Wait for **Verified on device** before making another change. This requires both a matching acknowledgment and a subsequent status update confirming the requested value. If verification fails, check **Devices** before trying again. The app does not retry automatically. Switching between Stereo and Safety Track passes through Mono. If interrupted, the receiver may remain in Mono.

**Devices** shows received values, including serial numbers and address suffixes. Redact these before sharing screenshots.

The receiver and transmitter can both identify themselves as DJI Mic Mini 2. Settings use the public v2 mappings for this combination. Identity and settings may arrive separately. Battery codes are ordinal, with 1 toward full and 7 toward empty.

The input meters fill continuously from the left using the raw Windows reading clamped to 0–100. Green covers the first 80 units, amber the next 15 and red the final 5. Amber first appears above 80 and red above 95. An outlined meter indicates unavailable data. A solid empty track indicates silence when connected.

These boundaries come from static analysis of `DMRealtimeLevelProgressBar` in DJI Mimo for Android v2.14.0. DJI has not supplied a public specification here. Treat the scale as a relative level without dBFS calibration or clipping detection.

## Mic test

In **Test**, click **Start recording**, speak, then click **Stop recording** or wait for the 30-second limit. The clip stays at the beginning until you click **Play**. Choose a playback device before playing. **System default** uses the current Windows multimedia output each time you click **Play**. A missing explicit output blocks playback without rerouting it.

**Recording device** initially selects the DJI USB input (2CA3:4011, MI_01) if exactly one is available. Otherwise select a microphone manually. You can choose any active Windows recording device before recording. The app never falls back to another microphone if the selected device disconnects.

Audio uses WASAPI shared mode. **Stop playback** keeps the clip in memory for replay from the beginning. Starting a new recording, switching tabs, minimizing, hiding or exiting the app discards the clip. The app leaves Windows audio devices and volume settings unchanged.

## Diagnostics

`dotnet run --project Tests -- --check-driver` checks the receiver binding and the Windows driver candidate without installing a driver, opening an audio stream or sending device commands.

```powershell
dotnet run --project Tests
# Choose Exit from the tray menu before probing the physical receiver.
dotnet run --project Tests -- --probe
```

The first command runs synthetic tests without hardware. The second listens for 12 seconds and prints selected fields and counts without serials, address suffixes or packet dumps. The probe reads only WinUSB bulk IN 0x86. The app uses bulk OUT 0x06 only for user-requested device settings. Launching, restoring the window and changing the tray icon send no commands.

## Protocol references

Independent implementation based on the [v2 frame and record descriptions](https://github.com/lanaswbj/Dji-mic-mini-2-control/blob/main/PROTOCOL.md), [dji-mic-mo model rules](https://github.com/usokawa/dji-mic-mo/blob/main/dji-mic-mo.py), and [dji-mic-bar battery gauge](https://github.com/zamai/dji-mic-bar). Unknown message types are ignored.

