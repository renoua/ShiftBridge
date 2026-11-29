# Installation and updates

🇫🇷 [Version française](../fr/installation.md) · [← Contents](index.md)

Every file is downloaded from the project's [**Releases**](https://github.com/renoua/ShiftBridge/releases) page, under *Assets* of the latest version.

| System | File | Requirements |
|---|---|---|
| Windows | `ShiftBridge.exe` | Windows 10 (version 2004) or later, Bluetooth Low Energy |
| Android | `ShiftBridge-X.Y.Z.apk` | Android 6.0 or later |
| macOS | `ShiftBridge-macos.dmg` | macOS 13 or later, Apple Silicon or Intel Mac |

## Windows

1. Download `ShiftBridge.exe` and put it in a folder of your own (for example `Documents\ShiftBridge`). **There is nothing to install**: it is a single file.
2. Double-click it. If Windows shows "Windows protected your PC" (SmartScreen), click **More info**, then **Run anyway**: the executable is not signed by a paid publisher certificate.
3. On first launch, Windows may ask to allow ShiftBridge on **private networks** (firewall): accept, otherwise your training app won't find it over Wi-Fi.
4. The [setup assistant](quick-start.md) opens.

Only one copy of ShiftBridge can run at a time: if you start it again, a message says it is already running (look in the taskbar or the notification area).

Your settings are stored in `%APPDATA%\ShiftBridge\config.json`. To uninstall, delete the exe and that folder.

## Android

- Download the APK from Releases, open it, and allow installs from that source if Android asks.
- On first launch, allow **Nearby devices** (Bluetooth) and **Notifications**. See the [Android](android.md) page for the rest.

## macOS

1. Open `ShiftBridge-macos.dmg` and drag ShiftBridge to **Applications**.
2. The app is not notarized by Apple: on first launch, **right-click → Open**. On macOS 15 and later, if that is not offered, open **System Settings → Privacy & Security** and click **Open Anyway** next to the ShiftBridge message.
3. Allow **Bluetooth** and **Local Network** access when macOS asks. See the [macOS](macos.md) page.

## Updates

**Windows.** At launch and then every 24 hours, ShiftBridge checks for a newer version. If there is one, a banner appears on Home:

- **Update** downloads the new exe, checks its SHA-256 fingerprint, replaces it and restarts ShiftBridge. If virtual shifting is on, you are asked to confirm (controllers disconnect for a few seconds).
- **Release notes** opens the release page on GitHub.
- If the exe folder is not writable (for example `C:\Program Files`), the button opens the download page so you can replace the file by hand.

In **Settings → Updates**:

- *Check for updates automatically*: untick to stop checking. The check is an anonymous request to github.com (your IP address and the app version, nothing else).
- *Also receive test versions*: also offers pre-releases, published for testing before everyone else. They bring new features sooner but may contain bugs.
- *Check now* checks immediately.

**Android.** Install the new APK over the old one (your settings are kept), or let the Play Store do it if you installed from there.

**macOS.** ShiftBridge tells you about new versions; download the new `.dmg` from the link in **Settings** and replace the app.
