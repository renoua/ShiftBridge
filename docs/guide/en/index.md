# ShiftBridge user guide

🇫🇷 [Version française](../fr/index.md) · [← Back to the project](https://github.com/renoua/ShiftBridge)

ShiftBridge lets you use your **Zwift Play, Click, Click v2 and Ride** controllers (and other Bluetooth remotes, a keyboard or a game controller) in training apps other than Zwift: TrainingPeaks Virtual, Les jeux du cycle and any app that supports [OpenBikeControl](https://openbikecontrol.org). It can also add **virtual gears** to your smart trainer.

ShiftBridge is free and open source (GPL-3.0). It runs on **Windows**, **Android** and **macOS**.

![ShiftBridge home page](../images/en/home.png)

## How it works

ShiftBridge sits between your controllers and your training app and, if you want, between your trainer and that app:

```
Zwift controllers, remotes, keyboard ──▶ ShiftBridge ──▶ Training app
                                             │  ▲
                       Smart trainer ◀───────┘  └── "ShiftBridge Trainer"
```

- **Without a trainer**: each button press is turned into an action (shift up / down, navigation…) and sent to the app. The app applies its own virtual gears.
- **With a trainer**: ShiftBridge connects to your trainer and republishes it as **"ShiftBridge Trainer"**. It applies the virtual gears itself, even if the app has none.

> **Not for Zwift.** Zwift does not implement OpenBikeControl: to ride in Zwift, pair your controllers directly in Zwift, without ShiftBridge.

## Contents

1. [Installation and updates](installation.md)
2. [Quick start](quick-start.md): from zero to your first ride
3. [Devices](devices.md): Zwift controllers, heart rate, Bluetooth remotes and groupsets, keyboard and game controllers
4. [Buttons](buttons.md): choose what each button does, per-app profiles, test mode
5. [Trainer and virtual gears](trainer.md)
6. [Connecting your app](apps.md): Bluetooth, Wi-Fi / local network, DirCon
7. [Settings](settings.md): overlay, startup, language, units, backup
8. [Android](android.md)
9. [macOS](macos.md)
10. [Troubleshooting and reporting a problem](troubleshooting.md)

## Good to know

- ShiftBridge is an **independent project**, not affiliated with Zwift, Inc. The controller protocol comes from public reverse engineering and may change with firmware updates.
- It is a **beta**: it has been tried with a limited number of controllers, trainers and apps. Feedback is welcome, see [Troubleshooting](troubleshooting.md#reporting-a-problem).
- ShiftBridge **collects no data**: see the [privacy policy](../../../PRIVACY.md).
