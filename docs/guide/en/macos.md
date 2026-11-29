# ShiftBridge on macOS

🇫🇷 [Version française](../fr/macos.md) · [← Contents](index.md)

ShiftBridge runs on **Apple Silicon and Intel** Macs with **macOS 13** or later (one universal app). This version was contributed by Donald Munro.

Installation: see [Installation](installation.md#macos).

## Permissions

- **Bluetooth**: allow it when macOS asks. Otherwise: **System Settings → Privacy & Security → Bluetooth**, tick ShiftBridge, then reopen the app.
- **Local Network**: allow it too, so training apps can find ShiftBridge. The **Local Network settings** link on the Application page leads there.

Reopen ShiftBridge after changing a denied permission.

## Connecting to apps

On a Mac, training apps connect over **Wi-Fi / local network** (OpenBikeControl) or **DirCon**. ShiftBridge advertises itself on the network (Bonjour) and shows its IP addresses and ports on the **Application** page, for apps that ask for a manual address.

Controllers, trainers and heart rate sensors connect over Bluetooth, as on Windows.

## In the background

ShiftBridge can keep running with its window closed. Its **menu bar** icon shows the gear; its menu shifts (up, down, center), starts or stops virtual shifting, shows or locks the overlay, reopens the window and quits.

In **Settings**:

- **Display**: the gear overlay, above the game. Drag it to move it, scroll to resize it; once locked, clicks pass through.
- **Startup**: *Open ShiftBridge at login*, *Closing the window hides it*, *Start without showing the window*.

## Not available on Mac yet

- **Bluetooth** output to the app (use the network).
- Keyboard, HID remotes and game controllers.

Building and distribution (developers): see [docs/macos.md](../../macos.md).
