# G7 InputBridge

**Use your GameSir G7 Pro over its 2.4 GHz receiver or its USB cable as a virtual Steam Controller, with gyro and the four extra back/shoulder buttons in Steam Input.** Open G7 InputBridge, turn on the controller, and configure each game in Steam Input.

[Polska instrukcja](docs/README.pl.md) · [Releases](https://github.com/Rayekkk/G7Bridge/releases) · [Report a problem](https://github.com/Rayekkk/G7Bridge/issues)

G7 InputBridge is maintained by **Rayekkk**. It started as a fork of [G7 Bridge by link007113](https://github.com/link007113/G7Bridge) (MIT) and has its own name, installer, service and identity, and its installer removes an earlier G7 Bridge or G7 GyroLink before installing.

## Requirements

- **Windows 11 24H2 or newer, x64.**
- **GameSir G7 Pro over its 2.4 GHz receiver or a USB cable.** Supported identities: `3537:100A` (XInput mode) and the GIP identities `3537:106B` and `3537:1004` (receivers) and `3537:1003` (the controller on its USB cable). If the dock and the cable are both plugged in, the bridge uses the one the controller is connected through. Bluetooth is not supported.
- Steam with support for the Steam Controller 2026, and Steam Input enabled for the game.
- Administrator permission **during setup** only.

## Install and play

1. Run **`G7InputBridge-<version>-Setup-x64.exe`** and accept the elevation prompt and the bundled Microsoft GameInput terms. An earlier G7 Bridge is removed first (exit it from its tray menu). Restart Windows if setup asks.
2. Close GameSir Nexus, plug in the receiver (or connect the controller with its USB cable) and turn on the controller.
3. Open **G7 InputBridge**. Once ready, the window moves to the system tray.
4. In **Steam → Settings → Controller** you see a **Steam Controller**. Enable Steam Input for your game and bind gyro, L4/R4/L5/R5 and Share in that game's layout.

The interface is in **English**, **Polish** or **Dutch**, following the Windows display language, and in light or dark mode following Windows.

## Features

| Feature | Behaviour |
| --- | --- |
| Sticks, D-pad, buttons, analogue triggers | Forwarded to the virtual controller; triggers use the physical 256-step position |
| L4/R4, L5/R5, Share | Independent inputs, assignable in Steam Input |
| Gyroscope and accelerometer | Forwarded to Steam Input in real degrees per second, aligned to the controller's axes, with adjustable smoothing and a per-user calibration (see below) |
| Battery | Shown in the window and tray, with alerts at 20 % and 10 % |
| Rumble | Both main motors, with an adjustable **vibration strength** (off, 25–100 %) |
| **Pause** | Hands the physical controller back to games without closing the app — from the window, the tray menu, or by **holding View + Menu for 2 s** on the controller. Use it for games outside Steam; hold again to resume |
| **Controller settings** | Polling rate, motor strength (active profile), sleep timer, dock light, wake on lift from the dock and firmware version, stored in the controller as Nexus does; every change is read back to confirm it |
| Steam check | The window tells you when Steam is not running |
| **Settings window** | Start with Windows, vibration strength and rumble test, diagnostics, About |
| **Updater** | Checks this repository's GitHub releases (at start, at most once a day, can be turned off), downloads the installer, verifies its SHA-256 and runs it |
| Trigger vibration, trackpad haptics | Not implemented |

## Gyro calibration and Steam settings

Over the 2.4 GHz receiver the G7 Pro reports motion 62.5 times a second. The bridge turns each sample into steady motion: it moves to every new sample over one sample period (16 ms over the receiver; it follows the faster stream on a USB cable if the controller sends one) and then smooths by the **Gyro smoothing** setting (default 4 ms; 0 is fastest, 12 smoothest). The total rotation is kept, so a 360-degree turn of the controller stays a 360-degree turn in Steam. Compared with GameSir Nexus's own gyro-to-stick output, this is about 6 ms later (Nexus gets the controller's output through a faster path) and at least as smooth per game frame.

At 62.5 Hz the G7 Pro's gyro suits casual and single-player aiming, not competitive multiplayer. For relaxed single-player aiming, 8–12 ms of smoothing feels steadiest; the few milliseconds it adds are hard to notice there.

The defaults were measured on a G7 Pro: 14.29 counts per degree per second (the sensor's ±2000 °/s range) and an 8.1° tilt of the gyro against the accelerometer. Most users never need to change them. **Settings → Gyro calibration** offers:

- **Calibrate at rest:** lay the controller flat on a table and do not touch it for 2 seconds. It measures any drift. Movement or a tilted controller restarts the measurement; nothing is changed if it fails.
- **Measure scale (3 turns):** lay the controller flat against a straight edge and turn it exactly 360 degrees on the table, three times, holding it still for a second after each turn. The three results must agree within 1.5 % before **Apply** appears.
- **Reset to defaults** removes both.

After any calibration, run Steam's own gyro calibration with the controller flat on the table (**Steam → Settings → Controller → Calibration**), because Steam keeps its own drift values for the virtual controller.

Recommended Steam Input gyro settings: use **Pixels per 360°** for real-world sensitivity in each game, keep **acceleration off**, use **Player Space** (or World Space), and leave Steam's precision speed and dead zone small. Steam already filters low-level noise, so extra smoothing there should stay low.

## Daily use

- **Minimize** keeps playing; **closing the window** or **Exit** stops the bridge and gives the controller back.
- **Start with Windows** (on by default) starts the app in the tray at sign-in. Turn it off in the window if you only want the bridge sometimes.
- When GameSir Nexus runs, the bridge pauses itself and releases the controller.

## What setup installs

The app goes into `C:\Program Files\G7 InputBridge`; settings and diagnostics are in `%PROGRAMDATA%\G7InputBridge`. The `G7InputBridge` service runs as **LocalSystem**; local users may only query, start, stop, pause and set vibration. Setup includes **HidHide**, the **Microsoft GameInput** runtime (installed only when the PC has none) and the **usbip-win2** virtual USB backend (via HIDMaestro). While active, only the receiver's legacy XInput/HID children are hidden from games; the bridge removes its own rule when it stops. It never flashes firmware or changes button mappings; it writes only the controller settings listed above, and only when you change them. The only network access is the update check against GitHub.

**Uninstall:** Windows Settings → Apps → Installed apps → G7 InputBridge. Shared HidHide/USB drivers stay installed because other applications may use them.

## Troubleshooting

| Symptom | Next step |
| --- | --- |
| Waiting for the G7 Pro | Turn it on, keep the receiver plugged in, close Nexus. |
| Controller still hidden after a crash | Turn the bridge on once and off again; the app warns about this. |
| A game outside Steam sees no controller | Pause the bridge (View + Menu for 2 s) or add the game to Steam. |
| Gyro or back buttons do nothing | Enable Steam Input for the game and bind those inputs. |
| Setup fails | Read `%PROGRAMDATA%\G7InputBridge\setup-error.txt` and the Inno Setup log in `%TEMP%`. |

Use **Save diagnostics** when reporting a problem; review the file before posting it publicly.

## Build from source

See **[BUILD.md](docs/BUILD.md)**. Dependencies and licenses: **[DEPENDENCIES.md](DEPENDENCIES.md)**, redistribution notice: **[NOTICE.md](NOTICE.md)**. Source code is MIT licensed (see [LICENSE](LICENSE)); bundled components keep their own licenses.

This is an independent community project, not affiliated with or endorsed by GameSir, Valve, Microsoft or Nefarius.
