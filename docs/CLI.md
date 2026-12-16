# CLI reference (v0.2.8; unchanged schema and flags)

Run `BatteryEngine.exe --help` for the exact command list. Examples below assume a PowerShell session in the publish directory.

## Typical use

```powershell
.\BatteryEngine.exe --hybrid --connected-only
.\BatteryEngine.exe --hybrid --connected-only --logitech --usb-headsets --gamepads --vendor-headsets --profile
.\BatteryEngine.exe --hybrid --connected-only --publish-snapshot
```

## Scan options

| Option | Meaning |
| --- | --- |
| `--hybrid` | Smart mode with early BLE scan where provider policy indicates it is needed; recommended general mode |
| `--smart` | Provider history and selective scanning; implies balanced mode |
| `--balanced` | Adaptive passive BLE scan |
| `--adaptive` | Adaptive scan window |
| `--scan-seconds N` | BLE scan window, 1–30 seconds, default 5 |
| `--passive-ble` | Request passive BLE scan (Hybrid can choose active scanning) |
| `--no-ble`, `--no-gatt` | Disable respective acquisition path for diagnostics |
| `--connected-only` | Filter output to connected devices |
| `--refresh` | Bypass snapshot cache and request full discovery in smart/hybrid mode; respect disabled providers |
| `--cache-seconds N` | Optional snapshot cache, 0–300 seconds; default 0 |
| `--history-file PATH` | Custom history location; requires smart/hybrid and cannot be combined with snapshot caching |
| `--profile` | Include performance metrics for a live scan |

Do not combine a positive cache duration with profiling, publication or diagnostic/activation modes; these require live scans. Scan seconds are not a strict total process deadline.

## Optional hardware providers

The default acquisition includes system power, Windows PnP, GATT BAS, BLE decoding (Apple and Fast Pair) and Windows Gaming Input. Extra providers are enabled explicitly.

| Flag | Provider |
| --- | --- |
| `--logitech` | Logitech HID++ |
| `--usb-headsets` | Supported vendor USB HID headsets |
| `--gamepads` | Sony HID and conditional XInput fallback |
| `--xinput` | Explicit XInput coarse-level query |
| `--samsung-buds` | Samsung RFCOMM (experimental) |
| `--sony-headsets` | Sony MDR (experimental) |
| `--vendor-headsets` | Enables both Samsung and Sony headset providers |
| `--vendor-trace` | Additional vendor diagnostics; enable the corresponding provider too |
| `--apple-aap` | Optional existing MagicAAP interface (experimental) |
| `--aap-trace` | AAP diagnostics; implies `--apple-aap` |
| `--sony-trace` | Sony gamepad diagnostics; implies `--gamepads` |
| `--sony-enhanced` | Explicit Sony gamepad feature-read activation; implies `--gamepads` |

Do not enable `--sony-enhanced` in automatic refresh: it can change controller report mode and interfere with games. Close games before testing; power-cycle the controller to restore its usual mode if needed. Example:

```powershell
.\BatteryEngine.exe --hybrid --connected-only --sony-trace --profile
.\BatteryEngine.exe --hybrid --connected-only --sony-enhanced --sony-trace --profile
```

AAP is disabled by default; no driver is included. Absence of the interface is an expected fallback condition. Vendor providers may require supported firmware and exclusive access; fixtures alone do not establish device compatibility.

## Apple BLE binding

Apple advertisements may use random addresses; an optional model-to-paired-address binding can associate a reading with a user-selected device. It is not cryptographic or verified identity. Use the actual model ID from the [allowlist](../COMPATIBILITY.md) and actual 12-digit paired Classic Bluetooth address. The address below is a synthetic placeholder, not a real user's device:

```powershell
.\BatteryEngine.exe --apple-model 202D --apple-device 020000000001 --save-binding
.\BatteryEngine.exe --hybrid --connected-only
.\BatteryEngine.exe --clear-binding
```

The save command writes settings and exits; replace the placeholder before using it. To ignore the saved binding for one scan use `--no-saved-binding`. Do not associate a nearby advertisement with your device solely because the model matches; ambiguity remains possible.

## JSON output and local state

Without publication mode, JSON is written to stdout. With `--publish-snapshot`, the live result is written atomically to the default path without duplicate stdout JSON. Output schema is version 2. `observedAt` is the snapshot timestamp, not necessarily the device measurement time; `id` is the device identity; `deviceClass` is the category; `connected` and `status` describe availability. `reading` can be null; `cells` contains per-part `percent`, nullable `charging` and `step` (resolution, not accuracy; 0 means unknown resolution). Preserve `identity` confidence and `alternatives`. A value of 0 with step 10 is a coarse reading, not necessarily a fully depleted device. XInput can expose a coarse battery level without fabricating a percentage.

Local data under `%LOCALAPPDATA%\MontereyBatteryEngine`:

| File | Purpose |
| --- | --- |
| `batteries.json` | Latest successfully published snapshot |
| `batteries.json.lock`, `scan.lock` | Cross-process coordination; file presence alone does not mean locked |
| `apple-binding.json` | User-selected Apple model/address binding |
| `provider-history-v1.json` | Provider policy and history |
| `cache\` | Optional cached snapshots |

The current user must be able to write to this directory. The old snapshot remains on publication failure, but a successful scan can legitimately contain unavailable readings. Readers should reopen files and allow sharing including deletion/rename to avoid blocking atomic replacement. Never include these files in public commits.

## Exit codes and validation

| Code | Meaning in explicit CLI paths |
| --- | --- |
| 0 | Completed successfully (not a guarantee all devices returned a battery) |
| 1 | Binding update, lock acquisition or publication error |
| 2 | Invalid argument combination/value |
| 3 | Scan or publication lock busy |

Unexpected process/runtime failures may return other codes. `--self-test` runs deterministic fixtures without requiring a physical peripheral. Native host integration and vendor hardware must be tested separately.
