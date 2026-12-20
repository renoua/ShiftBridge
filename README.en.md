# ShiftBridge

🇫🇷 [Lire en français](README.md)

Use your **Zwift Play, Click, Click v2 and Ride** controllers in other training apps (TrainingPeaks Virtual, Les jeux du cycle…) through the open [OpenBikeControl](https://openbikecontrol.org) protocol. Free, GPL-3.0 licensed, a single `.exe` for Windows with no installer, plus **Android** and **macOS** versions.

> Independent project, not affiliated with Zwift, Inc. The controller protocol comes from public reverse engineering and may change with their firmware updates.

## 📖 User guide

**All user documentation is in the [user guide](docs/guide/en/index.md)**: installation, quick start, devices, buttons, trainer, connecting apps, settings, Android, macOS and troubleshooting.

## How it works

```
Zwift controllers, remotes, keyboard ──▶ ShiftBridge ──▶ training app
                                             │  ▲
                       Smart trainer ◀───────┘  └── "ShiftBridge Trainer"
```

ShiftBridge translates each press into an action (gear up/down, navigation…) and sends it to the training app over OpenBikeControl. When connected to your trainer, it republishes it as "ShiftBridge Trainer" and applies the virtual gears itself; otherwise the app handles them.

**Zwift itself does not implement OpenBikeControl**: to play on Zwift, pair your controllers directly with Zwift, without ShiftBridge.

## Download

Latest version on the [Releases](https://github.com/renoua/ShiftBridge/releases) page: `ShiftBridge.exe` (Windows 10 or later, no installer), `ShiftBridge-X.Y.Z.apk` (Android 7.0 or later), `ShiftBridge-macos.dmg` (macOS 13 or later, Apple Silicon and Intel). See [Installation and updates](docs/guide/en/installation.md).

## In short

1. **Devices** page → *Scan for controllers* → *Connect* (close Zwift first: a controller accepts only one connection).
2. **Buttons** page: check or change what each button does.
3. **Trainer** page (optional): choose your trainer, then *Enable virtual shifting*.
4. **Application** page: leave *Wi-Fi / local network* on; in your app, choose "ShiftBridge" as the controller and "ShiftBridge Trainer" as the trainer.

A setup assistant does all this on first launch. If something goes wrong: [Troubleshooting](docs/guide/en/troubleshooting.md).

## Project status (v0.31.0)

> **Tested with limited hardware.** ShiftBridge has been tried by its author on a small number of controllers, devices and apps. Other models, trainers, firmwares or apps may behave differently: treat it as a **beta**. Feedback is welcome (**Settings** → diagnostic log, then a [GitHub issue](https://github.com/renoua/ShiftBridge/issues)). In the table, "to validate on real hardware" means "not yet confirmed on a wide range of hardware".

| Feature | Status |
|---|---|
| Play / Click / Ride frame parsing, mapping, virtual gear, repeat on hold, lifecycle (disconnection, shutdown, stuck clients, configuration) | Tested (866 automated tests, hand-built frames) |
| UI language: French if the system is in French (fr-FR, fr-BE, fr-CH, fr-CA…), English otherwise; Automatic / Français / English selector in the advanced options (applied on restart). Texts are in `src/ShiftBridge.Core/Localization/Strings.resx` (English) and `Strings.fr.resx` (French). The Diagnostic log stays in French | Tested (resource consistency, language choice, label rendering); **on-screen rendering not verified** (Windows and Android) |
| Keyboard, HID remotes, Xbox controllers and joysticks (Windows): open key identity, multi-device merging, XInput/HID mapping, chain up to OBC | Tested with a fake provider |
| Nintendo Switch Pro Controller over Bluetooth (full 0x30 report, decoding verified on real reports) | Tested on real hardware: buttons, d-pad, sticks, L/R, ZL/ZR |
| Keyboard (global hook, key swallowing), Xbox controllers (XInput), other HID joysticks | Compiles; **not yet exercised with real hardware** |
| UI overhaul (0.15: five pages Home / Devices / Keys / Trainer / App + Settings, heart rate in Devices, collapsible "Advanced" sections per page, one-click back) | Windows: **verified on screen** (capture of each page, minimum width included); Android: compiles (Debug), **rendering to be checked on a phone** |
| Other UI elements (richer overlay, Android permission banner, notification icon) | Compiles; **not yet exercised on screen**: to check visually |
| Network OBC (mDNS + TCP) and DirCon | Tested with simulated clients; **not yet with real apps** |
| BLE connection to controllers, vibration, Bluetooth OBC | Written, **to validate on real hardware** |
| BLE remotes and groupsets (VS200, BC2, T7H, Onelap Key, Di2, simple AXS, KICKR Bike, Elite Square, SB20, SB200 and OpenBikeControl devices, Wheeltop, L-TWOO) and Bluetooth inspector (0.19) | Decoders and lifecycle tested with published frames and a fake BLE; **never tried with the real hardware** |
| Heart rate: 0x2A37 decoding, scan, source with reconnection, 0x180D service republished by the proxy (local read, write refused), proxy restart on sensor change | Tested with fake sensors and a fake trainer; **not yet with a real strap, nor with TPV / Les jeux du cycle** (whether an app accepts heart rate from a DirCon trainer is to be validated) |
| Tacx trainers without FTMS (NEO Smart T2800, Neo 2T…): controlled over **FE-C on Bluetooth** and seen by the app as an **FTMS** trainer (synthetic service: commands and measurements are translated). Virtual shifting rewrites the grade of 0x33 pages, or uses Zwift native mode when the trainer offers it. The FE-C channel is still relayed. A trainer with neither FTMS nor FE-C is reported as "cannot be controlled" (gears then go back to the app). The compatibility report also lists the services not relayed | Codec validated on real NEO T2800 frames; proxy tested with a fake trainer; **to be validated with TPV on real hardware** |
| Play / Ride analog paddles (0.31): trigger threshold adjustable per model (Devices page → Advanced), live gauges, hysteresis against rapid-fire | Logic tested; **not yet tried with a real controller**; Ride default threshold to be validated |
| Click v2: `0x0A`/`0x0B` codes, Click v1 field meanings, paddle threshold | Assumptions to confirm with Diagnostic mode |
| Android: the APK builds (Debug and Release) and the manifest is verified; the Bluetooth abstraction is covered by tests with a fake platform | Tested on the logic side |
| Android: scan, GATT connection to controllers and trainer, peripheral Bluetooth OBC, foreground service, mDNS on Android | Written, **never run on a device**: to validate on real hardware (Bluetooth does not work in the emulator) |
| Notification area (Windows): tooltip with the gear, menu with gear + / − / centre, virtual shifting, overlay display and lock | Implemented; menu **not yet exercised on screen** |
| Setup assistant (0.26) and settings backup (export / import) | Windows: assistant checked on screen; export / import tested (round trip, SRAM keys left out, invalid files); Android and macOS: build (macOS: shared views), **rendering to check** |
| New in 0.27: copyable diagnostic report and savable log, button tester (nothing is sent to the app), imperial units, per-app trainer settings, a Home list of problems with what to do, dark-themed dialogs (Windows) | Logic tested (report, units, per-app settings, tester); Windows and Android: build, **on-screen rendering to check** |
| macOS in the background (0.27): menu bar icon showing the gear, gear overlay, open at login, closing hides the window; universal app for Apple Silicon and Intel | Built by CI only; **to check on a Mac** (Intel included) |
| New in 0.29: a lost trainer is shown everywhere ("Trainer unreachable" with advice and **Retry now**), no repeated log lines during an outage, "Trainer compatibility" card, "Session" line on Home, low battery alert, another ShiftBridge is no longer taken for a controller | Logic tested; Windows: outage and reconnection **checked on screen with a fake trainer**; **to validate with a real trainer**; Android: builds, rendering to check; macOS: CI only |
| Click v2 wizard, Play encryption | Not implemented |

## Publishing a release (maintainers)

To publish: create the GitHub release with the file **`ShiftBridge.exe`** (exact name) and a `vX.Y.Z` tag. Drafts are ignored. **Test versions**: publish the release as a *pre-release* (`gh release create … --prerelease`, tag still numeric `vX.Y.Z`); only users who ticked **Settings → Updates → Also receive test versions** are offered it, everyone else stays on the latest stable version. Once validated, mark it stable (`gh release edit vX.Y.Z --prerelease=false --latest`) to offer it to everyone. To test without publishing: `SHIFTBRIDGE_UPDATE_FEED=http://localhost:8000/latest.json` replaces the API address.

## Building

```
dotnet test ShiftBridge.sln
dotnet publish src/ShiftBridge.App/ShiftBridge.App.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

Requirements: .NET 10 SDK, Windows 10 (build 19041) or newer. Tests also run on Linux and macOS.

### Android

Additional requirements: the `maui-android` workload, a JDK 17 and the Android SDK (platform 36).

```
dotnet workload install maui-android
dotnet publish src/ShiftBridge.Android/ShiftBridge.Android.csproj -f net10.0-android -c Release -o apk
```

If the Android SDK is not detected, add `-p:AndroidSdkDirectory=<SDK path>` (and `-p:JavaSdkDirectory=<JDK 17 path>`). The APK `apk/com.antoinerenou.shiftbridge-Signed.apk` is signed with a debug key; for distribution, provide your own key (`-p:AndroidKeyStore=true -p:AndroidSigningKeyStore=… -p:AndroidSigningKeyAlias=…`). The Android projects are in `ShiftBridge.Android.sln`, separate from `ShiftBridge.sln`, so the Windows version builds without the workload.

## Structure

- `src/ShiftBridge.Core`: protocols and pure logic (testable without Bluetooth).
- `src/ShiftBridge.Platform`: the `BridgeService` orchestrator, TCP/mDNS/DirCon servers, and the platform-independent Bluetooth logic (`Ble/Abstractions`: scan, GATT binding, advertising).
- `src/ShiftBridge.Platform.Windows`: WinRT Bluetooth.
- `src/ShiftBridge.Platform.Android`: Android Bluetooth (`BluetoothGatt`, `BluetoothGattServer`).
- `src/ShiftBridge.Presentation`: `MainViewModel`, shared by both interfaces.
- `src/ShiftBridge.App`: WPF interface (Windows).
- `src/ShiftBridge.Android`: .NET MAUI interface and foreground service (Android).

Sources and credits: see [NOTICE.md](NOTICE.md).

## Privacy

ShiftBridge collects no data and sends nothing to its developer: see the [privacy policy](PRIVACY.md) ([web version](https://renoua.github.io/ShiftBridge/privacy.html)).

## License

Copyright (C) 2025-2026 Antoine Renou. ShiftBridge is free software distributed under the [GNU GPL v3](LICENSE): without any warranty.
