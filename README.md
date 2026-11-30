<div align="center">

<img src="assets/G7InputBridge-256.png" alt="G7 InputBridge" width="128">

# G7 InputBridge

[![Release](https://img.shields.io/github/v/release/Rayekkk/G7InputBridge?style=for-the-badge&label=release&color=C2410C&labelColor=141417)](https://github.com/Rayekkk/G7InputBridge/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Rayekkk/G7InputBridge/total?style=for-the-badge&label=downloads&color=15803D&labelColor=141417)](https://github.com/Rayekkk/G7InputBridge/releases)
[![Controller](https://img.shields.io/badge/controller-GameSir_G7_Pro-6E40C9?style=for-the-badge&labelColor=141417)](#requirements)
[![Platform](https://img.shields.io/badge/platform-Windows_11_24H2+-0969DA?style=for-the-badge&labelColor=141417)](#requirements)
[![License](https://img.shields.io/badge/license-MIT-424A53?style=for-the-badge&labelColor=141417)](#license)

**Your GameSir G7 Pro as a virtual Steam Controller, with real gyro and all four extra buttons in Steam Input.**<br>
Over the 2.4 GHz receiver or the USB cable. No GameSir Nexus running, no firmware changes, no Developer Mode.

[What's different](#whats-different-from-the-original) · [Features](#features) · [Requirements](#requirements) · [Installation](#installation) · [Gyro](#gyro-calibration-and-steam-settings) · [Troubleshooting](#troubleshooting) · [How it works](#how-it-works)

</div>

> [!IMPORTANT]
> **This is a fork.** G7 InputBridge is based on [G7 Bridge by link007113](https://github.com/link007113/G7Bridge) (MIT) and is maintained separately by Rayekkk. It has its own name, installer, Windows service and virtual controller, and it replaces G7 Bridge rather than running next to it: setup removes an earlier G7 Bridge first. Please report problems with this version [here](https://github.com/Rayekkk/G7InputBridge/issues), not in the original repository.

---

## What's different from the original

G7 Bridge proved the idea: a G7 Pro on its receiver can become a virtual Steam Controller, so Steam Input sees the back buttons and the gyro. G7 InputBridge keeps that core and builds on it, mostly to make the gyro usable for aiming and the controller configurable without Nexus.

### Gyro you can aim with
- **Correct axes and scale**: a flat turn of the controller is now yaw in Steam (it used to arrive as roll), at 14.29 counts per °/s (the sensor's ±2000 °/s range, confirmed with measured 360° turns) instead of an assumed 16, so a 360° turn is a 360° turn in Steam.
- **Aligned with the accelerometer**: the gyro is rotated by the measured 8.1° tilt, so turning and gravity agree in Player Space and World Space.
- **Smooth at 62.5 Hz**: the controller sends motion 62.5 times a second. Instead of holding each sample (a staircase you feel as jumps), the bridge moves to every new sample over one sample period and keeps the total rotation within 0.1 %.
- **Gyro smoothing setting**: 0 to 12 ms, default 4 ms.
- **Calibration wizard**: drift at rest and scale from three 360° turns, kept by the service, with the measured values as the default preset.

### More of the controller
- **USB cable support**: the controller on its cable (`3537:1003`) works like the receiver. With both plugged in, the bridge uses the one the controller is on.
- **Newer receivers**: the GIP identity `3537:1004` of the White Trimode dock.
- **Controller settings stored in the pad**: polling rate, motor strength, sleep timer, dock light, wake on lift and firmware version, read and written the way Nexus does, each change read back to confirm it.
- **Faster input**: sticks are read every 2 ms (about 500 reports a second to Steam instead of 125), and standard buttons that your profile does not remap come from the Windows reading, 5 to 12 ms earlier.

### Easier daily use
- **Pause**: give the physical controller back to games without closing the app, from the window, the tray or by **holding View + Menu for 2 s**.
- **Vibration strength**: off, 25, 50, 75 or 100 %.
- **New interface**: WPF with the Windows 11 Fluent look, following light/dark mode and the accent colour; settings live in the main window; native tray icon with a status dot.
- **Polish UI** next to English and Dutch, with a language picker.
- **Built-in updater**: checks this repository's releases (about once a day, can be turned off) and verifies the installer's SHA-256 before running it.
- **Steam check**: the window tells you when Steam is not running.

### Reliability
- The physical controller is released after repeated virtual-output failures, input is neutralised after 500 ms of silence, and a timestamp overflow after about 10 days of uptime is fixed.
- The Windows pad keeps working when the vendor channel is denied; creating and closing the virtual controller is time-limited; rumble writes are retried instead of disabled; hiding records and settings are written atomically.
- Updated components: .NET 10.0.15, HIDMaestro 2.4.1, GameInput 4.1.315. The unused UsbDk/libusb transports are gone, and dropping WinForms and the WinRT projection makes the package about 60 MB smaller.

### Removed or changed
- The separate Dutch manual is gone; this README is the only manual. The Dutch interface stays.
- The tray icon is the app icon with a status dot instead of a battery drawing; the battery level is in the tray menu and the window.
- Steam sees G7 InputBridge as a **new controller**, so Steam Input layouts made with G7 Bridge have to be set up again.

---

## Features

| Feature | What you get |
| --- | --- |
| **Sticks, D-pad, buttons, triggers** | Forwarded to a virtual Steam Controller; triggers use the physical 256-step position |
| **L4, R4, L5, R5 and Share** | Independent inputs you can bind to anything in Steam Input |
| **Gyro and accelerometer** | Real degrees per second, aligned to the controller, smoothed without losing rotation |
| **Gyro calibration** | Drift at rest and scale from three flat 360° turns; reset to the preset at any time |
| **Controller settings** | Polling rate (250 / 500 Hz), motor strength, sleep after 5 / 10 / 20 min, dock light, wake on lift, firmware version |
| **Rumble** | Both grip motors, with adjustable strength and a 0.4 s test |
| **Battery** | In the window and the tray, with alerts at 20 % and 10 % |
| **Pause** | View + Menu for 2 s, or from the window or the tray; the controller then works in games directly |
| **Nexus aware** | While GameSir Nexus runs, the bridge steps aside and asks you to close it |
| **Updater** | Optional daily check of GitHub releases, SHA-256 verified |
| **Languages** | English, Polish and Dutch, following Windows or picked in Settings |

Not implemented: trigger vibration and trackpad haptics (the G7 Pro has no trackpads).

---

## Requirements

| | |
| --- | --- |
| **Controller** | GameSir G7 Pro over its 2.4 GHz receiver or its USB cable. Bluetooth is not supported |
| **OS** | Windows 11 24H2 or newer, x64 |
| **Steam** | A Steam version with the Steam Controller (2026), and Steam Input enabled for the game |
| **Runtime** | Nothing to install; .NET is bundled |
| **Rights** | Administrator only during setup |
| **Tested on** | G7 Pro White Trimode, firmware 2.5.1, on its `1004` dock and on the cable, Windows 11 |

Supported USB identities: `3537:100A` (XInput mode) and the GIP identities `3537:106B`, `3537:1004` (receivers) and `3537:1003` (the controller on its cable). Other GameSir models are not supported.

---

## Installation

1. Download **`G7InputBridge-<version>-Setup-x64.exe`** from [Releases](https://github.com/Rayekkk/G7InputBridge/releases/latest).
2. Exit G7 Bridge from the tray if you use it, then run the installer and accept the administrator prompt and the Microsoft GameInput terms. Restart Windows if setup asks.
3. Close GameSir Nexus, plug in the receiver or the USB cable and turn on the controller.
4. Open **G7 InputBridge** and wait for **Ready to play**.
5. In **Steam → Settings → Controller** you now see a **Steam Controller**. Enable Steam Input for your game and bind the gyro, L4/R4/L5/R5 and Share in its layout.

> [!NOTE]
> The installer is not code-signed, so Windows SmartScreen may warn about it. Choose **More info → Run anyway**.

### Updating
The app checks for a new release when it starts (about once a day) and offers **Download and install**. You can also run a newer installer over the old one. Your settings and calibration are kept.

### Uninstalling
**Windows Settings → Apps → Installed apps → G7 InputBridge.** Exit the app first (**Exit G7 InputBridge** in the tray menu). Uninstall stops the service and removes the bridge's own hiding rules before deleting any file, and removes your Start with Windows entry. HidHide and the USB backend stay installed, because other programs may use them. Your settings and calibration in `%PROGRAMDATA%\G7InputBridge` and your app preferences in `%LOCALAPPDATA%\G7InputBridge` are kept.

---

## Gyro calibration and Steam settings

The G7 Pro measures motion **62.5 times a second**, on the receiver and on the cable alike. The bridge moves to every new sample over one sample period (16 ms) and then smooths by the **Gyro smoothing** setting. A 360° turn of the controller stays a 360° turn in Steam, within 0.1 %.

| Gyro smoothing | Feels like |
| --- | --- |
| **0 ms** | Fastest, a little rougher |
| **4 ms** (default) | Smooth and direct |
| **8 to 12 ms** | Steadiest, for relaxed single-player aiming |

At 62.5 Hz the gyro is good for single-player and casual aiming. By estimate (half a sample period of waiting, the ramp and the smoothing), it follows your hand roughly 15 to 20 ms later than a high-rate gyro would, so it is not meant for competitive multiplayer.

The preset values were measured on a G7 Pro: **14.29 counts per °/s** and an **8.1° gyro tilt**. Most people never need to change them. **Settings → Gyro calibration** offers:

- **Calibrate at rest**: lay the controller flat on a table and leave it for 2 seconds. It measures drift. Moving it restarts the measurement; nothing changes if it fails.
- **Measure scale (3 turns)**: lay the controller flat against a straight edge and turn it exactly 360° on the table, three times, holding it still for a second after each turn. **Apply** appears once the three turns agree within 1.5 %.
- **Reset to defaults**: back to the preset.

After any calibration, run Steam's own gyro calibration with the controller flat (**Steam → Settings → Controller → Calibration**), because Steam keeps its own drift values.

Recommended Steam Input gyro settings:
- **Pixels per 360°** for the same real-world sensitivity in every game;
- **Acceleration off**;
- **Player Space** (or World Space);
- small precision speed and dead zone, and little extra smoothing in Steam.

---

## Daily use

- **Minimize** keeps the bridge running; **closing the window** or **Exit G7 InputBridge** in the tray stops it and gives the controller back.
- **Start with Windows** starts the app in the tray when you sign in; turn it off in Settings if you only want the bridge now and then.
- **Pause** for games outside Steam, or add them to Steam as non-Steam games.
- While GameSir Nexus is open, the bridge releases the controller and waits until you close it.

## What setup installs

| Item | Details |
| --- | --- |
| **App** | `C:\Program Files\G7 InputBridge` |
| **Service** | `G7InputBridge`, runs as LocalSystem; local users may only query, start, stop, pause it and set vibration |
| **Settings and logs** | `%PROGRAMDATA%\G7InputBridge` (`service.json` with the calibration, `service.log`, `status.json`); app preferences in `%LOCALAPPDATA%\G7InputBridge` |
| **HidHide** | Hides only the controller's legacy XInput/HID devices while the bridge is active, so games do not see two controllers; the bridge removes its own rule when it stops |
| **HIDMaestro + usbip-win2** | Creates the virtual Steam Controller |
| **Microsoft GameInput** | Installed only when the PC does not have it |

The bridge never flashes firmware and never changes button mappings. It writes only the controller settings listed above, and only when you change them. The only network access is the optional update check.

---

## Troubleshooting

| What you see | What to do |
| --- | --- |
| **Waiting for the G7 Pro** | Turn the controller on, keep the receiver or cable plugged in, close Nexus |
| **Close GameSir Nexus…** | Exit Nexus completely, including its tray icon |
| **More than one GameSir receiver or cabled controller…** | Unplug the one you do not use |
| **Ready, start Steam** | Start Steam; the virtual controller is ready |
| **The bridge could not connect three times…** | Turn the controller off and on to retry; the physical controller works normally meanwhile |
| **The controller drivers are not ready…** | Restart Windows; if it persists, use **Settings → Save diagnostics** |
| **The physical controller is still hidden…** | Turn the bridge on once and off again |
| Gyro or extra buttons do nothing in a game | Enable Steam Input for that game and bind them in its layout |
| Gyro drifts at rest | Run **Calibrate at rest**, then Steam's calibration |
| A game outside Steam sees no controller | Pause the bridge (View + Menu for 2 s) or add the game to Steam |
| Setup fails | Read `%PROGRAMDATA%\G7InputBridge\setup-error.txt` and the Inno Setup log in `%TEMP%` |

**Reporting a problem:** use **Settings → Save diagnostics** and attach the file to an [issue](https://github.com/Rayekkk/G7InputBridge/issues). It contains device IDs, so look through it before posting it publicly.

---

## How it works

<details>
<summary><b>From the controller to Steam</b></summary>

The G7 Pro connects to Windows as an Xbox (GIP) device, on the receiver and on the cable. The bridge's service opens the controller through Microsoft GameInput and the GameSir vendor channel, keeps the vendor session alive and reads the controller's own telemetry report: sticks, raw buttons, triggers, battery and the 6-axis IMU. It builds one input state from that and from the Windows reading, and sends it to a virtual Steam Controller (2026 model) created by HIDMaestro. Steam Input then treats the G7 Pro like a Steam Controller, extra buttons and gyro included.

While the bridge is active, HidHide hides the controller's legacy XInput/HID devices from games, so they do not see the same controller twice. Pause, Exit, Nexus or a failed connection removes that rule again.
</details>

<details>
<summary><b>Gyro reconstruction</b></summary>

The IMU delivers a new sample every 16 ms. Sending it as it comes would turn every sample into a small jump. The bridge instead ramps from the previous sample to the new one over one sample period and follows it with a short first-order lag (the **Gyro smoothing** value). The ramp has an exact closed form, so the area under the rate curve, which is the rotation Steam integrates, matches the controller's own to within 0.1 %. The raw readings are corrected for drift, scaled to degrees per second and rotated by the measured tilt before they reach Steam.
</details>

<details>
<summary><b>Controller settings</b></summary>

Polling rate, motor strength, sleep timer, dock light and wake on lift live in the controller, not in the bridge. The bridge reads them over the vendor channel, writes one value at a time and reads it back to confirm. Only the documented values are allowed. 1000 Hz polling is left to Nexus, because it changes how the receiver appears in Windows and the gyro stays at 62.5 Hz anyway.
</details>

---

## Building from source

You need Windows x64, PowerShell, the .NET 10 SDK, the MSVC x64 build tools, Windows SDK 10.0.26100 or newer with C++/WinRT, and Inno Setup 6.7.3.

```powershell
./Restore-Vendor.ps1
./Build.ps1 -RunUnitTests
./Build-Installer.ps1 -RunUnitTests
```

`Restore-Vendor.ps1` downloads HIDMaestro and checks its hashes, `Build.ps1` builds the app and runs the offline tests (output in `artifacts/package`), and `Build-Installer.ps1` compiles the installer into `artifacts/installer` without running it. Details are in [BUILD.md](docs/BUILD.md), and the hardware checks are in [VALIDATION.md](docs/VALIDATION.md).

---

## Credits

- **[link007113](https://github.com/link007113)** and [G7 Bridge](https://github.com/link007113/G7Bridge) - the project this fork is based on: the GIP vendor channel, the virtual Steam Controller path and the service design.
- **[HIDMaestro](https://github.com/hifihedgehog/HIDMaestro)** by hifihedgehog - the virtual Steam Controller.
- **[Nefarius](https://github.com/nefarius)** and HidHide - hiding the physical controller from games.
- **[g7ctl](https://github.com/questionablesyntax/g7ctl)** - the documented G7 Pro vendor protocol, telemetry layout and controller settings.
- **[gamesir-linux-tools](https://github.com/broroeror/gamesir-linux-tools)** - G7 Pro button fields and the dock sleep timer.
- **Valve** and [SDL](https://github.com/libsdl-org/SDL) - the Steam Controller report layout and sensor scaling.

Component licences are listed in [DEPENDENCIES.md](DEPENDENCIES.md), and the GameInput redistribution terms are in [NOTICE.md](NOTICE.md).

## License

MIT - see [LICENSE](LICENSE), which keeps the copyright of both G7 InputBridge (Rayekkk) and G7 Bridge (link007113). Bundled components keep their own licences.

GameSir, Steam, Steam Controller, Xbox and Windows are trademarks of their respective owners. Not affiliated with or endorsed by GameSir, Valve, Microsoft or Nefarius.
