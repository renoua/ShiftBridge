# ShiftBridge for macOS

ShiftBridge runs on Apple Silicon and Intel Macs with macOS 13 or later (one universal app). It connects to BLE controllers, trainers, and heart-rate sensors through Core Bluetooth. Training apps connect over OpenBikeControl TCP or DirCon. The app advertises both transports through Bonjour and displays its IP addresses and ports under **Application** for clients that accept a manual address.

## Build and run

Follow the [macOS build commands](macos-build-commands.md) to select the .NET 10 SDK and install the workload that matches your Xcode version. Run these commands from the repository root with that SDK selected.

```sh
dotnet build "$(pwd -P)/src/ShiftBridge.MacOS/ShiftBridge.MacOS.csproj"
open src/ShiftBridge.MacOS/bin/Debug/net10.0-macos/ShiftBridge.app
```

The project builds a universal app (`RuntimeIdentifiers` `osx-arm64;osx-x64`). For a quicker build on one machine, add `-r osx-arm64` (or `-r osx-x64`); the `.app` is then under that runtime folder.

Allow Bluetooth when macOS prompts. On macOS versions with Local Network privacy controls, also allow local network access for discovery and communication with other devices. The Bluetooth banner and **Application → Local Network settings** link back to System Settings. Reopen ShiftBridge after changing a denied permission.

## Verify on hardware

1. Wake a Zwift controller, scan from **Devices**, and connect. Confirm that the virtual gear changes on **Home** when shifting. Rename the controller, quit and relaunch, verify that the name and automatic connection are restored, then forget it and confirm it stops reconnecting.
2. In **Trainer**, choose Bluetooth, scan for an FTMS trainer, select it, and enable virtual shifting. Repeat with a DirCon trainer using **Find trainers** and its manual IP and port. Connect a BLE heart-rate sensor from **Devices** and check that it can run alongside the controller and trainer.
3. In a training app that supports OBC TCP or DirCon, discover ShiftBridge on the LAN and confirm a gear change. Repeat with manual address entry where offered. Run a full ride with the trainer proxy and verify telemetry, resistance changes, and heart rate.
4. Deny and re-enable Bluetooth and Local Network access. Repeat the connection checks after turning Bluetooth off and on, and after putting the Mac to sleep with devices connected.

## Package

Releases are packaged by GitHub Actions (`.github/workflows/macos.yml`): publishing a GitHub release builds the universal `ShiftBridge-macos.dmg` on a macOS runner and attaches it to that release, with a copy named `ShiftBridge-macos-arm64.dmg` for the update check of versions 0.26 and earlier. It can also be run by hand from the Actions tab. The image is ad-hoc signed, not notarized: on first launch, right-click the app and choose **Open**. On macOS 15 and later, if that is not offered, open **System Settings → Privacy & Security** and click **Open Anyway** next to the ShiftBridge message.

For a local test build, use the `dotnet build` commands above and package the `.app` by hand, or run the workflow from the Actions tab. For a notarized distribution, sign with a Developer ID Application identity and Hardened Runtime, submit the disk image with `notarytool`, then staple and validate the ticket; test the signed download on a Mac before uploading the disk image to the [renoua/ShiftBridge releases](https://github.com/renoua/ShiftBridge/releases) under the exact name `ShiftBridge-macos.dmg` (and a copy as `ShiftBridge-macos-arm64.dmg`): the app looks for those files to offer updates. Users install updates from the release download in **Settings**.

## Background use

ShiftBridge can keep running with its window closed. Its menu bar icon shows the current gear; its menu shifts up, down or to the middle gear, starts or stops virtual shifting, shows or locks the gear overlay, reopens the window and quits. In **Settings**:

- **Display**: the gear overlay, a borderless window that stays above the game. Drag it to move it and scroll on it to resize it. Once locked, clicks pass through it.
- **Startup**: open ShiftBridge at login, hide the window instead of quitting when it is closed, and start without showing the window.

While the bridge runs, ShiftBridge tells macOS that it is doing latency-sensitive work, so App Nap does not slow it down when it is hidden.

The macOS release uses network output. BLE peripheral output, global keyboard and HID capture, and key suppression are deferred.
