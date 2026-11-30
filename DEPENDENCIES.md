# Dependencies and provenance

G7 InputBridge source is MIT licensed. Third-party components retain the licenses listed below; the complete notices are in `vendor/licenses/` in the repository and `licenses/` in the installed package. The [redistribution notice](NOTICE.md) applies to bundled components in both repository/source archives and installer packages. Setup presents the unmodified Microsoft GameInput terms for acceptance.

| Component | Version | Origin / license |
| --- | --- | --- |
| HIDMaestro.Core | 2.4.1 | [Official release](https://github.com/hifihedgehog/HIDMaestro/releases/tag/v2.4.1), MIT |
| HidHide driver | 1.5.230.0 | [Official signed x64 installer](https://github.com/nefarius/HidHide/releases/tag/v1.5.230.0), MIT |
| Nefarius.Drivers.HidHide | 3.5.1 | NuGet, MIT |
| Nefarius.Utilities.DeviceManagement | 6.2.0 | NuGet, MIT |
| Nefarius.Vicius.Abstractions | 1.8.1 | NuGet, MIT; no online update service is used |
| Newtonsoft.Json | 13.0.3 | NuGet, MIT; used by the HidHide library |
| NJsonSchema.Annotations | 11.6.1 | NuGet, MIT; used by the HidHide library |
| usbip-win2 | 0.9.8.1 | Bundled, unmodified upstream transport inside HIDMaestro; BSD-2-Clause, see HIDMaestro third-party notices |
| Microsoft GameInput | 4.1.315 (API v3) | [Official NuGet package](https://www.nuget.org/packages/Microsoft.GameInput/4.1.315), supplied Microsoft license and notices; setup installs the redistributable service from the bundled signed MSI only when the PC has none (upgrading a running one can hang Microsoft's MSI until Windows restarts) |
| .NET / ServiceController | 10.0.15 (LTS) / 10.0.15 | Microsoft/.NET, MIT; self-contained runtime included in setup, its third-party notices in `licenses/dotnet-THIRD-PARTY-NOTICES.txt` |
| Microsoft.Extensions abstractions | 8.0.0 | Microsoft/.NET, MIT; used by the HidHide library |
| Inno Setup (build tool) | 6.7.3 | [Official release](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_3), Inno Setup license |

## Pinned binaries

`Restore-Vendor.ps1` downloads only HIDMaestro's official release archive when the library is absent. The large generated library is intentionally not stored in Git. Both archive and extracted DLL must match pinned SHA-256 hashes:

- HIDMaestro x64 release ZIP: `5a1050fc071f1a0129edad3ac4d5772bdecb65f74a194c1667f60bb9fd16b9e8`
- HIDMaestro.Core.dll: `2be992016fd4fad1b506fe4448ac14dfd410e586237e9345d75d772a6bcf4575`
- HidHide x64 installer: `f4bbbcb82e6258641b887c74bc81c4c5f66e4aa811808dfc304347687b7605f6`
- Inno Setup compiler installer: `9c73c3bae7ed48d44112a0f48e66742c00090bdb5bef71d9d3c056c66e97b732`

HidHide is the upstream signed installer. HIDMaestro carries the original USB/IP transport and verifies its hash before deployment. Since 2.4.1 it also deploys usbip-win2's signed root-hub filter (`usbip2_filter.sys`), which it runs only on its own virtual host controller's root hub, not on the PC's real USB hubs. G7 InputBridge calls only the USB/IP backend installation API; it does not request HIDMaestro's separate UMDF driver or self-signed certificate installation. The local GameInputRedist.dll comes unchanged from Microsoft's official x64 redistributable. No Nexus binaries are distributed.

The GameInput header, loader source, import library and release notes are kept under `vendor/gameinput/`. Runtime/redistributable licensing is governed by the supplied Microsoft terms; it should not be described as though all GameInput binaries were MIT licensed.

## Protocol references

- Microsoft's public [Windows.Gaming.Input.Custom APIs](https://learn.microsoft.com/en-us/uwp/api/windows.gaming.input.custom) and [MS-GIPUSB specification](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-gipusb/12feb7ea-3095-4dea-8288-ae66def54ecb). The native adapter implements its own C++/WinRT factory, aggregation and input sink. It retains the Windows Xbox driver.
- [g7ctl/pyg7](https://github.com/questionablesyntax/g7ctl), commit `0ea4b5223ba2191c88a3c4d1ff8d34f594bfeb1b`: documented GameSir session start and telemetry layout. The standalone protocol library is Apache-2.0; its GPL GUI is not included.
- [g7ctl PROTOCOL.md](https://github.com/questionablesyntax/g7ctl/blob/main/PROTOCOL.md), commit `1fec07e0902812432d6e427da1dca1bd53c5d2ec`: device-info queries, config read/write framing and the addresses of report rate, grip vibration and dock settings used by the controller settings card. Only these documented settings and Nexus's own values are allowed, by an allow-list in `VendorProtocol.h`.
- [gamesir-linux-tools](https://github.com/broroeror/gamesir-linux-tools): public G7 Pro digital-button fields and the dock sleep-timer address (`0x01F7`, minutes). Neither the Python implementation nor its GUI is bundled.
- Selected physical controller payloads from manually operated Nexus captures informed session framing and independent button decoding. The test fixtures contain controller input only, not raw USB captures, device serial numbers or authentication exchanges.
- Valve/SDL [Steam controller protocol definitions](https://github.com/libsdl-org/SDL/tree/main/src/joystick/hidapi/steam) and the stock Triton decoder: report layout, button semantics and sensor scaling. See the supplied SDL zlib notice. SDL itself is not a runtime dependency of the app.

The HIDMaestro `steam-controller-2` profile (unchanged from 2.0.2 through 2.4.1) is embedded as an unmodified upstream template. At runtime, G7 InputBridge sets the virtual compatibility timestamp using Steam's local target version. It uses `extendedReport.send: "submit"` because the bridge owns its IMU timestamps and sends both controller (`0x42`) and battery (`0x43`) reports; the SDK's default clock would retain only the latest raw report. The fixed 4 ms idle repeat stays enabled and repeats the submitted raw frame. The old zero-interval workaround is removed.

Only the two `instanceSerial` patches for the board and unit strings are removed. This preserves `MXA9960200001` / `FXA9960200001`, the command-channel identity used by existing Steam layouts, together with a keyed USB identity of its own (G7 InputBridge uses a new key, so Steam treats it as a new controller). Other upstream feature responses and patches are retained. Steam's files and the physical controller firmware are not modified. See [upstream G7 Bridge issue #5](https://github.com/link007113/G7Bridge/issues/5) and [upstream issue #72](https://github.com/hifihedgehog/HIDMaestro/issues/72).
