# Quick start

🇫🇷 [Version française](../fr/demarrage-rapide.md) · [← Contents](index.md)

This path takes you from installation to your first ride. Allow five minutes.

## Before you start

- **A controller accepts only one connection at a time.** Close Zwift, disconnect the controller from your phone and your trainer, then turn it off and on again.
- **A Bluetooth trainer generally accepts only one controller.** Close the manufacturer's app (Wahoo, Tacx, Elite…) on your phone, and do not pair the trainer in the Windows Bluetooth settings.
- If you use the network connection, the PC (or phone) and the device running the training app must be on the **same Wi-Fi network**.

## The setup assistant

On first launch, an assistant walks you through three steps: **controllers**, **trainer**, **app**. Each step can be skipped and done later. Run it again at any time from **Settings → Tools → Run the setup assistant again**, or with the **Setup assistant** button on Home.

![Setup assistant: your controllers](../images/en/onboarding-2.png)

## The four steps

### 1. Connect the controllers

**Devices** page → **Scan for controllers**. Press a button on each controller to wake it up: it appears in the list, then **Connect**. ShiftBridge remembers it and reconnects it on its own next time.

Details and connection problems: [Devices](devices.md).

### 2. Check the buttons

**Buttons** page: Zwift controllers already have **default assignments** (shift up / down, navigation…). Press a button: its indicator lights up. Change a button's action with the drop-down list next to it.

Details: [Buttons](buttons.md).

### 3. Choose your trainer (optional but recommended)

**Trainer** page: choose **Wi-Fi / Ethernet** or **Bluetooth**, search, select your trainer, then **Enable virtual shifting**. ShiftBridge republishes it as **"ShiftBridge Trainer"** and applies the virtual gears itself.

Without a trainer, ShiftBridge only sends button presses to the app, which then handles its own gears.

Details: [Trainer and virtual gears](trainer.md).

### 4. Connect your training app

**Application** page: leave **Wi-Fi / local network** on (the simplest), or turn on **Bluetooth**. Then, in your training app:

- as the **trainer**, choose **"ShiftBridge Trainer"** (not your trainer under its own name);
- as the **controller**, choose **"ShiftBridge"** (over Bluetooth, the name shown is your PC's name, see [Connecting your app](apps.md));
- **turn off the app's own virtual shifting** if ShiftBridge handles it, to avoid doubling up.

The last step of the assistant shows two indicators that turn green as soon as the app uses the controller and the trainer:

![Setup assistant: your training app](../images/en/onboarding-4.png)

## During the ride

- Under the gear, the **Session** line sums up the duration, gear changes, trainer reconnections and average power (while pedalling). After 30 minutes of nothing, a new session starts.
- A controller under 15% battery is reported **once per session**: notification on Android, balloon on Windows, menu bar menu on macOS.
- **Home** shows the virtual gear (for example `12 / 24`), the ratio, and the state of the controllers, trainer, heart rate and app.
- A **"Step x of 3"** banner reminds you what is missing; **Hide** dismisses it. A **To check** list reports problems (locked controller, low battery, no app using the trainer…) with a button to fix them.
- On Windows, the **gear can be shown over the game**: see [Settings](settings.md#gear-overlay-windows).
