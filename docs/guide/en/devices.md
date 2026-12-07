# Devices

🇫🇷 [Version française](../fr/appareils.md) · [← Contents](index.md)

The **Devices** page gathers everything that connects to ShiftBridge: Zwift and other Bluetooth controllers, heart rate sensor, keyboard and game controllers.

![Devices page](../images/en/devices.png)

## Zwift controllers (Play, Click, Click v2, Ride)

1. Close Zwift and disconnect the controller from your phone and your trainer: **a controller only accepts one connection at a time**.
2. **Scan for controllers**, then press a button on the controller to wake it up.
3. **Connect**.

Each connected controller shows its battery, signal and firmware. The **⋯ (More actions)** button offers:

- **Rename…**: a name of your own (leave empty to restore the default name);
- **Vibrate**: to tell which controller is which;
- **Forget this controller**: it will no longer reconnect by itself.

Scanning stops on its own once all known controllers are connected. Run **Scan for controllers** again to add one.

### Locked Click v2 and Ride v2

Since firmware 1.3, these controllers **lock** about a minute after connecting if Zwift has not "unlocked" them in the last 24 hours. On the Click v2, only the **left** controller is affected. Choose how ShiftBridge deals with it in **Devices → Advanced → Click v2: left controller lock**:

- **Restart the left controller every minute** (default, experimental): ShiftBridge restarts it before the lock kicks in. It is unavailable for a few seconds each time; the right one stays usable.
- **Right controller only**: the left one is not connected. In the default profile, button **B** on the right one shifts down.
- **Unlock with the Zwift app**: ShiftBridge only reports the lock.

To unlock with Zwift (also for the Ride v2, which does not have the first two modes):

1. open the Zwift app and connect the controller to it for 10 to 30 seconds;
2. close Zwift **completely**;
3. come back to ShiftBridge.

### Vibration

The controller whose button you press vibrates on each gear change (twice when you hit the end of the range), and all of them vibrate when the app asks. To turn it off: **Advanced → Controller vibration**.

Also in **Advanced**: **Reconnect controllers automatically**.

## Heart rate

A Bluetooth heart rate strap or watch (in **broadcast mode**) can be republished to your app along with "ShiftBridge Trainer": power, cadence, speed and heart rate then come through a single device.

1. First disconnect the strap from your phone or watch (many accept only one or two connections).
2. **Heart rate** card → **Search via Bluetooth**, choose the sensor, **Connect**.

The last sensor reconnects at launch. Connecting or removing a sensor restarts the trainer proxy: your app reconnects on its own. Heart rate is only republished while [virtual shifting](trainer.md) is active.

## Bluetooth remotes and groupsets (beta)

These devices are found by **Scan for controllers**, then **Connect**, like a Zwift controller. Their buttons then appear on the **Buttons** page with default assignments (up = shift up, down = shift down). They don't vibrate.

| Device | Notes |
|---|---|
| Thinkrider VS200, CYCPLUS BC2 and T7H, Magene Onelap Key | Handlebar remotes |
| Elite Square, Wheeltop EDS | Trainer or controller buttons |
| Wahoo KICKR Bike, Stages SB20 | Still offered as trainers too; their buttons connect here in parallel |
| Stages SB200 and other OpenBikeControl devices (beta) | Detected by their OpenBikeControl service; each button keeps its function by default and can be reassigned. The SB200 also stays offered as a trainer |
| **Shimano Di2** (D-Fly) | First assign the shifters to D-Fly channels in Shimano's **E-Tube** app (EW-WU111 or wireless rear derailleur). The channels appear on Buttons (short, long, double press). The Di2 also shifts its real gears. |
| **SRAM AXS / eTap** | Simple mode, no pairing: "Lever (left or right): single press" and "…: double press". Left and right are not told apart, and the derailleur also shifts. |
| **L-TWOO eRX / eR9** | First enter the groupset's three-character **PIN** in **Advanced**. A wrong code is reported in the log. |

> These protocols come from public projects and **have not been tried on real hardware**. If a device is not recognised or misbehaves, use the [Bluetooth inspector](troubleshooting.md#bluetooth-inspector).

### SRAM AXS: advanced mode (experimental)

In **Advanced → SRAM AXS: advanced mode**, ShiftBridge pairs with the derailleur, reads its cog and works out the direction of each shift. The Buttons page then offers "Smaller cog" (usually right lever) and "Larger cog" (usually left lever).

1. Tick the mode and connect the derailleur.
2. Hold the derailleur's AXS button until it blinks.
3. Click **Pair**.

⚠️ **Pairing changes the derailleur key: the SRAM app will have to reconnect to it.** If the levers were swapped in the SRAM app, the labels are swapped too. Nothing is sent when the derailleur is already at the end of the cassette. The key is stored in `config.json`: don't share that file (the [settings export](settings.md#back-up-settings) leaves it out).

## Keyboard, remotes and game controllers (Windows)

**Keyboard and game controllers** card:

- **Use the keyboard and HID remotes**: keyboard, presentation or media remote, Bluetooth handlebar buttons that present themselves as a keyboard.
  - **Swallow assigned keys**: an assigned key no longer reaches the foreground app (Zwift, the browser…). Prefer keys you don't use elsewhere: F13 to F24, media keys.
  - Some media keys (volume, playback) still act on Windows.
- **Use game controllers (Xbox, joysticks)**: Xbox controllers (with vibration), Switch Pro Controller over Bluetooth and HID joysticks, read even when another window has the focus. A game controller cannot be hidden: if the training app reads it too, turn it off in the app's settings to avoid a double trigger.

Then go to **Buttons → Add a button**: see [Buttons](buttons.md#add-a-button-keyboard-remote-game-controller).

### My Bluetooth remote doesn't show up in the scan

That's expected: a media or presentation remote is a **Bluetooth keyboard (HID)**, which Windows keeps for itself. Pair it in the **Windows Bluetooth settings** (the *Open Bluetooth settings* link is in the *Controller not found?* box), tick **Use the keyboard and HID remotes**, then assign its buttons on **Buttons**.

Keyboard and game controllers are not available on Android and macOS yet.
