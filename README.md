# G7 InputBridge

**Use your GameSir G7 Pro over its 2.4 GHz receiver as a virtual Steam Controller, with gyro and the four extra back/shoulder buttons in Steam Input.** Open G7 InputBridge, turn on the controller, and configure each game in Steam Input.

[Polska instrukcja](docs/README.pl.md) · [Releases](https://github.com/Rayekkk/G7Bridge/releases) · [Report a problem](https://github.com/Rayekkk/G7Bridge/issues)

G7 InputBridge is maintained by **Rayekkk**. It started as a fork of [G7 Bridge by link007113](https://github.com/link007113/G7Bridge) (MIT) and has its own name, installer, service and identity, and its installer removes an earlier G7 Bridge or G7 GyroLink before installing.

## Requirements

- **Windows 11 24H2 or newer, x64.**
- **GameSir G7 Pro with its 2.4 GHz USB receiver.** Supported receiver identities: `3537:100A` (XInput mode) and the GIP session identities `3537:106B` and `3537:1004` (later receivers). Wired and Bluetooth connections are not supported.
- Steam with support for the Steam Controller 2026, and Steam Input enabled for the game.
- Administrator permission **during setup** only.

## Install and play

1. Run **`G7InputBridge-<version>-Setup-x64.exe`** and accept the elevation prompt and the bundled Microsoft GameInput terms. An earlier G7 Bridge is removed first (exit it from its tray menu). Restart Windows if setup asks.
2. Close GameSir Nexus, plug in the receiver and turn on the controller.
3. Open **G7 InputBridge**. Once ready, the window moves to the system tray.
4. In **Steam → Settings → Controller** you see a **Steam Controller**. Enable Steam Input for your game and bind gyro, L4/R4/L5/R5 and Share in that game's layout.

The interface is in **English**, **Polish** or **Dutch**, following the Windows display language, and in light or dark mode following Windows.

## Features

| Feature | Behaviour |
| --- | --- |
| Sticks, D-pad, buttons, analogue triggers | Forwarded to the virtual controller; triggers use the physical 256-step position |
| L4/R4, L5/R5, Share | Independent inputs, assignable in Steam Input |
| Gyroscope and accelerometer | Forwarded to Steam Input |
| Battery | Shown in the window and tray, with alerts at 20 % and 10 % |
| Rumble | Both main motors, with an adjustable **vibration strength** (off, 25–100 %) |
| **Pause** | Hands the physical controller back to games without closing the app — from the window, the tray menu, or by **holding View + Menu for 2 s** on the controller. Use it for games outside Steam; hold again to resume |
| **Controller settings** | Polling rate, motor strength (active profile), sleep timer, dock light, wake on lift from the dock and firmware version, stored in the controller as Nexus does; every change is read back to confirm it |
| Steam check | The window tells you when Steam is not running |
| **Settings window** | Start with Windows, vibration strength and rumble test, diagnostics, About |
| **Updater** | Checks this repository's GitHub releases (at start, at most once a day, can be turned off), downloads the installer, verifies its SHA-256 and runs it |
| Trigger vibration, trackpad haptics | Not implemented |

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
