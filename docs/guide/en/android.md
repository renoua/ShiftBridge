# ShiftBridge on Android

🇫🇷 [Version française](../fr/android.md) · [← Contents](index.md)

The Android version works like the Windows one: same controllers, same buttons, same virtual shifting, same pages (Home, Devices, Buttons, Trainer, **App**, Settings). It needs Android 6.0 or later.

## First launch

- Allow **Nearby devices** (Bluetooth): without it, no controller can be found. If you refused it, a banner on Home says so and opens the app settings.
- Allow **notifications**: the notification keeps ShiftBridge running during your ride.
- Up to Android 11, **Location** must be on to find Bluetooth devices (an Android requirement).

## Where does your training app run?

| Training app | Connection to use |
|---|---|
| **On the same phone or tablet** | **App** tab → **Wi-Fi / local network**, then in the app choose OpenBikeControl at address `127.0.0.1` (address and port shown in the tab). Bluetooth is not used in that case. |
| **On another device** (PC, Apple TV…) | **Bluetooth** if your phone can advertise (otherwise the option says so), or **Wi-Fi / local network** / DirCon. |

Over Bluetooth, the app sees the **phone's Bluetooth name**, not "ShiftBridge".

## Keeping ShiftBridge running

- A **foreground service** keeps the bridge running with the screen off or while the training app is in front. Its notification shows the virtual gear and the controller state, and offers **Shift up**, **Shift down** and **Quit**.
- Some manufacturers (Samsung, Xiaomi…) kill background apps: the **Keep ShiftBridge running (battery settings)** button on Home opens the settings to exclude ShiftBridge from battery optimisation.
- If Android stopped ShiftBridge anyway, a notification offers to reopen it.

## Differences from Windows

- No overlay on top of the app: the **notification** replaces it.
- Keyboard, HID remotes and game controllers are not supported yet.
- To change the language: quit ShiftBridge from its notification, then open it again.
