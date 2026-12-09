# Troubleshooting and reporting a problem

🇫🇷 [Version française](../fr/depannage.md) · [← Contents](index.md)

Start with the **To check** list on Home: it reports known problems (locked controller, low battery, trainer that cannot be controlled, no app connected…) with a button to fix them.

## Common problems

### The controller is not found

- A controller accepts **only one connection at a time**: close Zwift, disconnect it from the phone and the trainer.
- Turn it off and on again, then press a button while scanning.
- Check that the computer's Bluetooth is on (a banner on Home says so otherwise).
- A **media or presentation remote** never shows up in the scan: see [Devices](devices.md#my-bluetooth-remote-doesnt-show-up-in-the-scan).

### The Zwift Play connects but no button responds

The log keeps repeating a reconnection after 6 s without any notification.

- Close Zwift and Zwift Companion.
- Check the controller firmware in Zwift Companion.
- Android: ShiftBridge tries to pair the controller; accept the request if the phone shows one. Otherwise pair it (or "forget" it if it is already listed) in the Bluetooth settings, then turn it off and on.

### The Click v2 / Ride v2 disconnects after a minute

It is **locked**. Click v2: choose a mode in **Devices → Advanced** (restart the left one, or right one only). Otherwise open Zwift, connect the controller to it for 10 to 30 s, close Zwift completely, then come back to ShiftBridge. See [Devices](devices.md#locked-click-v2-and-ride-v2).

### The app doesn't see ShiftBridge

- **Wi-Fi / local network**: same network for both devices, Windows firewall allowed (private network), or manual address.
- **Bluetooth**: look for your **PC's name** (or phone's), not "ShiftBridge". If the option says "Unavailable", your adapter cannot be a peripheral: switch to Wi-Fi.
- See [Connecting your app](apps.md).

### Gears don't change, or change twice

- Open **Buttons** in **test mode**: does the button trigger the expected action?
- With ShiftBridge's virtual shifting, the app must use **"ShiftBridge Trainer"** as the trainer, and its own virtual shifting must be **off**.
- **Double shift**: the controller may also be paired in the app, or a game controller is read by both ShiftBridge and the app. Pair your controllers in one place only.
- **Resistance doubles**: turn off *Also send the gear to the app* (Trainer page → Advanced).
- **Gears too hard**: enter your real gearing (big chainring), or measure it. See [Trainer](trainer.md#your-gearing).

### The trainer is not found or "cannot be controlled"

- Close the manufacturer's app and don't pair the trainer in the system settings.
- Over Wi-Fi, the trainer must be on the same network; otherwise, enter its IP address in **Advanced**.
- "Cannot be controlled": the trainer accepts neither FTMS nor FE-C. Connect the app directly to the trainer.

### Another ShiftBridge is not a controller

Two devices running ShiftBridge nearby (PC and phone) ignore each other: if one still connects to the other, it refuses it and says so on the device line.

### A keyboard key no longer does anything in other programs

It is assigned in ShiftBridge and therefore **swallowed**. Remove it from the Buttons page, or untick *Swallow assigned keys* (Devices).

## Diagnostic log

**Settings → Tools → Open the diagnostic log.**

![Diagnostics page](../images/en/diagnostic.png)

- **Save the log…**: saves the log to a file.
- **Detailed log (all frames)**: records raw Bluetooth frames, useful for a badly recognised device.
- **Add a note**: inserts a marker in the log ("I'm pressing the left side button") so it's easy to follow.

### Diagnostic report

**Copy the diagnostic report** copies the full state (version, system, outputs, controllers with firmware and battery, trainer and compatibility, settings, input devices seen by Windows) followed by the end of the log. No pairing key is included. This is what to attach to a bug report.

Unexpected errors are written to `%APPDATA%\ShiftBridge\crash.log` (Windows).

## Bluetooth inspector

For a remote or controller that is **not recognised** or misbehaves:

1. **Search**, then pick the device;
2. **Capture**, then press each button, one at a time;
3. **Copy** the log and attach it to an issue.

Nothing is written to the device.

## Reporting a problem

1. Reproduce the problem, if possible with the *detailed log* on and **notes** at key moments.
2. **Copy the diagnostic report**.
3. Open an [issue on GitHub](https://github.com/renoua/ShiftBridge/issues/new): describe what you did, what you expected and what happened, mention your controller, trainer and app, then paste the report.

The report contains no pairing key and no personal data other than your device names: read it over before posting if needed.
