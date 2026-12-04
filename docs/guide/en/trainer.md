# Trainer and virtual gears

🇫🇷 [Version française](../fr/trainer.md) · [← Contents](index.md)

**Virtual shifting** simulates a derailleur: your bike stays on a single cog, and the trainer resistance changes as if you were shifting gears.

ShiftBridge can apply it itself, even if your training app doesn't offer it. To do so, it connects to your trainer and **republishes it as "ShiftBridge Trainer"**: your app connects to that trainer, and ShiftBridge adjusts the resistance along the way.

![Trainer page](../images/en/trainer.png)

## Getting started

1. **Free the trainer**: close the manufacturer's app on your phone, and don't pair the trainer in your training app or in the system Bluetooth settings. A trainer generally accepts only one controller.
2. **Trainer → Trainer connection**, choose:
   - **Wi-Fi** for a networked trainer (DirCon: Wahoo KICKR, etc.) → **Find trainer**. The trainer must be on and on the same network. If it isn't found, enter its address in **Advanced → Manual address (IP and port)**.
   - **Bluetooth** → **Search via Bluetooth** (pedal a little to wake the trainer up).
3. Select your trainer in the list, then **Enable virtual shifting**.
4. In your training app, choose **"ShiftBridge Trainer"** as the trainer (power, cadence and controllable trainer), and **turn off its own virtual shifting**.

**Enable automatically when ShiftBridge starts** restores virtual shifting with the last trainer, at the last gear used.

If the trainer disconnects, ShiftBridge reconnects it; your app stays connected to "ShiftBridge Trainer" in the meantime.

## Trainer unreachable

After 30 seconds without an answer, Home, the Trainer page and the gear overlay report **Trainer unreachable**, with the duration, the number of attempts and what to check:

| Advice shown | What to do |
|---|---|
| *Not found on the network* | The trainer is off, asleep or on another network. |
| *Visible on the network but refusing the connection* | Another app is connected to it: close the manufacturer app or Zwift connected over Bluetooth. |
| *Several possible trainers* | Pick yours on the Trainer page. |

ShiftBridge keeps trying (every minute after 2 minutes); **Retry now** tries immediately. The gear chosen during the outage is applied on reconnection.

## Trainer compatibility

Once virtual shifting is on, the collapsible **Trainer compatibility** section tells how the trainer is controlled (FTMS or FE-C), who applies the gears, whether slope simulation, ERG mode and cadence are announced, and which services are not relayed to the app.

## Your gearing

Enter the **chainring** and **cog** the chain is on (Zwift Cog: 14 teeth, 18 on Elite). Zwift recommends the small chainring; with a big chainring, enter it, otherwise the virtual gears would feel too hard.

Not sure? **Advanced → Measure my gearing**: with virtual shifting on, pedal steadily between 60 and 110 rpm without shifting (15 s at most), then **Use the measurement**.

**Number of gears**: fewer gears means bigger steps between them. The range stays the same, from the lightest to the hardest gear.

## Who applies the gears?

Home shows the current mode, below the gear:

| Shown | Meaning |
|---|---|
| **Applied by the trainer** | *Zwift native mode*: the trainer applies the gear itself (trainers compatible with Zwift's virtual shifting). |
| **Grade adjusted by ShiftBridge** | ShiftBridge changes the grade sent to the trainer (FTMS, or FE-C for Tacx). Works with most controllable trainers. |
| **Gears handled by the app** | *Let the app handle gears* option: the trainer is relayed unchanged. |
| **Virtual shifting stopped** | The gear is not applied. |

A trainer that accepts **neither FTMS nor FE-C** is reported as "cannot be controlled": connect the app directly to the trainer instead; gear presses go to the app.

Tacx trainers without FTMS (NEO Smart…) are controlled through **FE-C over Bluetooth** (experimental).

## Advanced options

| Option | Effect |
|---|---|
| **Let the app handle gears** | Unchecked (recommended): ShiftBridge applies the gears, the app never sees them. Checked: ShiftBridge forwards + and − to the app, which handles its own virtual gears. |
| **Zwift native mode** | The trainer applies the gear through Zwift's protocol (unofficial). If the trainer doesn't offer it, ShiftBridge falls back to FTMS on its own. |
| **Rider / bike weight** | Sent to the trainer in native mode. |
| **Also send the gear to the app** | Experimental. If resistance doubles, turn it off. |
| **Slope only** | Turn on if your trainer ignores rolling resistance and drag in the simulation. |

> **One controller, one place.** If your controllers are also paired in the app (TrainingPeaks Virtual, MyWhoosh…), they shift gears there too and the changes add up.

## Nothing happens in the app?

When virtual shifting is on but no app uses "ShiftBridge Trainer", the page shows a checklist:

1. in the app, choose **"ShiftBridge Trainer"** as the trainer, not your trainer under its own name;
2. turn off the app's virtual shifting;
3. close the trainer manufacturer's app and don't pair the trainer in the system settings.

The trainer diagnosis (detected services, compatibility) is in the [diagnostic log](troubleshooting.md#diagnostic-log).
