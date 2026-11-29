# Buttons

🇫🇷 [Version française](../fr/touches.md) · [← Contents](index.md)

The **Buttons** page decides what each button does. The indicator to the left of a button lights up when you press it: handy to tell which is which.

![Buttons page](../images/en/buttons.png)

## Change a button's action

Buttons are grouped by device (Zwift Click, Right controller, Left controller, Keyboard & controllers…). For each one, choose the action in the drop-down list. Actions are sorted by category:

| Category | Examples |
|---|---|
| **Gears** | Shift up, Shift down, Center gear, Go to gear…, Shift up / down by X gears… |
| **Navigation** | Up, Down, Left, Right, Confirm, Back, Menu, Home, Steer left / right |
| **Social** | Emote, Push-to-talk, Screenshot |
| **Training** | Increase / Decrease difficulty, Skip interval, Previous interval, Pause, Resume, Lap, U-turn, Change mode |
| **View** | Change camera, Show/hide HUD, Show/hide map |
| **Power-ups** | Power-up 1, 2, 3 |

Gear actions are handled by ShiftBridge (and applied to the trainer while virtual shifting is on); the others are sent to the training app, which decides which ones it supports.

- **Go to gear…** jumps straight to a gear (1 to 24).
- **Shift up / down by X gears…** shifts several gears in one press (1 to 23).

**Reset** (top right) restores the default assignments of the profile shown.

## Repeat while held

For "shift up" and "shift down", the **Repeat** switch keeps shifting while the button is held down. Set the pace in **Repeat speed** (top of the page): Slow, Normal, Fast (default) or Very fast.

## Test mode

**Test mode (nothing is sent to the app)**: press a button, the action it triggers appears next to it. Nothing reaches the app and the gear does not change. Test mode turns off when you leave the page.

## Add a button (keyboard, remote, game controller)

On Windows, after turning on the keyboard or game controllers in [Devices](devices.md#keyboard-remotes-and-game-controllers-windows):

1. **Add a button**;
2. press the key or button you want (the keyboard is suspended during capture);
3. choose its action.

An added button can be removed with the **✕ (Remove this button)** button. If a remote doesn't react, the [diagnostic report](troubleshooting.md#diagnostic-report) lists what Windows sees of your devices.

## Per-app profiles

You can have different assignments for each training app:

1. connect the app to ShiftBridge: the top card shows "App detected: …";
2. click **Create a profile for …**;
3. change the assignments: they apply to that profile only.

A profile is used **automatically** while its app is connected; other apps use the **Default** profile. The **Profile being edited** list chooses which profile you edit; **Delete this profile** removes it.

Some apps never announce their name: in that case only the default profile is available.

### Trainer settings for one app

In an app profile, **Trainer settings specific to this app** lets you use a different gear count, gearing or "Let the app handle gears" choice. While that app is connected, they replace those of the [Trainer](trainer.md) page; they come back when it disconnects.
