# Connecting your app

🇫🇷 [Version française](../fr/applications.md) · [← Contents](index.md)

The **Application** page chooses how your training app receives your controller presses. ShiftBridge speaks the open **OpenBikeControl** protocol: in the app's controller settings, choose **"ShiftBridge"**.

![Application page](../images/en/app.png)

## Which connection?

Turn on at least one option. They can work together.

| Option | When to use it | Name seen by the app |
|---|---|---|
| **Wi-Fi / local network** | The simplest choice, if the app supports OpenBikeControl over the network. The app can run on the same device or on another device on the same network. | "ShiftBridge" |
| **Bluetooth** | For an app that only offers Bluetooth. Needs a Bluetooth adapter that supports the "peripheral" role. | The device's **Bluetooth name** (the PC name, for example "DESKTOP-AB12", or the phone's name) |
| **Advanced → DirCon** | TrainingPeaks Virtual over the network | "ShiftBridge" followed by a code (e.g. "ShiftBridge 5D5F") |

Below the Wi-Fi option, ShiftBridge shows its **addresses and ports**: useful for an app that asks for a manual address. `127.0.0.1` is for an app running on the same device.

### Bluetooth: "ShiftBridge" doesn't show up

Over Bluetooth, the app does **not** see "ShiftBridge" but your **device's Bluetooth name**. That name is shown on Home and below the Bluetooth option.

If the option says "Unavailable: this Bluetooth adapter cannot act as a peripheral", your adapter cannot advertise: use **Wi-Fi / local network**.

### Wi-Fi: the app can't find ShiftBridge

- Both devices must be on the **same network** (not an isolated "guest" network).
- On Windows, ShiftBridge must be allowed through the **firewall** for private networks, and your network must be set as *private*.
- Try the manual address shown below the option, if the app offers one.

## Per-app recipes

**TrainingPeaks Virtual**
- Controller: in TPV's controller settings, choose **ShiftBridge** (Wi-Fi / local network or **Advanced → DirCon**), or your device's Bluetooth name.
- Trainer (if ShiftBridge applies the gears): **ShiftBridge Trainer**, and turn off TPV's virtual shifting. See [Trainer](trainer.md).

**Les jeux du cycle and other OpenBikeControl apps**
- Controller: **ShiftBridge** in the list of OpenBikeControl controllers.
- Trainer: **ShiftBridge Trainer** if you use ShiftBridge's virtual shifting.

**Zwift**
- Zwift doesn't use OpenBikeControl: pair your controllers **directly in Zwift**, without ShiftBridge.

**App on the same Android phone as ShiftBridge**
- Use **Wi-Fi / local network** and the address `127.0.0.1`; Bluetooth is not used in that case. See [Android](android.md).

## Test without a controller

**Advanced → Test without a controller** sends a "Shift up" or "Shift down" press as a controller button would: to the connected app, or to the trainer when virtual shifting is on. Available once an app is connected.
