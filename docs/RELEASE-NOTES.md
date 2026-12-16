# v0.2.9 — release automation (pending release validation)

- Package framework-dependent and self-contained Windows x64 CLI builds and the native MSVC x64 bridge into separate ZIPs.
- Validate required files, project/tag agreement and managed assembly version; re-extract each ZIP and execute both CLI fixture suites.
- Generate SHA256SUMS.txt and upload the release assets as one workflow artifact.
- Create a draft release on matching version-tag pushes only after the build and package job succeeds. Optional automatic public publication is explicitly enabled by a repository variable. Existing releases are never overwritten by the workflow.
- Add CI badge, installation instructions and the maintainer release guide. No provider or JSON schema changes. The cache version is advanced with the project version.

The packaging script and GitHub Actions workflow have not yet been executed on Windows/GitHub. No new hardware validation or release tag is claimed.

---

# v0.2.8 — .NET 10 LTS migration (pending release validation)

On 16 December 2026, the v0.2.7 Git checkout passed standard publish, ReadyToRun publish, all deterministic fixtures and direct snapshot publication using SDK 10.0.405 and target `net10.0-windows10.0.19041.0`. Live system power, iPhone GATT/PnP and Apple BLE readings were returned. DualSense sent no input reports, so its live battery reading was unavailable; AAP transport was not present and BLE fallback worked. Other vendor devices were not available for hardware validation. No raw device identifiers are included.

This migration sets the default TFM and SDK policy to stable .NET 10, adds optional self-contained ReadyToRun publishing and a Windows CI workflow. It does not change protocol parsers, schema v2 or the native event bridge. The v0.2.8 self-contained publish and fixtures were subsequently confirmed on Windows with SDK 10.0.405. CI execution and the self-contained live hardware test were not provided.

---

# Monterey Battery Engine v0.2.7 — native event bridge integration kit

> **Repository status (15 December 2026):** The original v0.2.7 C# engine, its self-test fixtures, native MSVC static-library build, and direct JSON publication were verified on Windows. The C++ bridge is not yet linked into Monterey Core; live event delivery and silent end-to-end operation remain unverified. The current repository imports all saved release snapshots with privacy-sanitized test data. These sanitized sources have not been rebuilt here. See [history](../HISTORY.md), [compatibility](../COMPATIBILITY.md), and [native integration](../native/INTEGRATION.md).

The PowerShell scheduled refresh from v0.2.6 can briefly display a console even with `-WindowStyle Hidden`. This release adds an optional native C++ integration module and a direct snapshot publication command to the existing C# engine. No provider algorithms or JSON schema changed. No service, task, resident executable, or driver is installed by building this package.

## Build and validate the engine

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --logitech --usb-headsets --gamepads --vendor-headsets --publish-snapshot
Get-Content "$env:LOCALAPPDATA\MontereyBatteryEngine\batteries.json"
```

`--publish-snapshot` performs a live scan and writes the result directly to `%LOCALAPPDATA%\MontereyBatteryEngine\batteries.json`. It does not emit a duplicate JSON to stdout. Exit code 0 means successful publication, not that every device returned a reading. The previous snapshot is retained if serialization or replacement fails; unavailable readings in a successful scan remain unavailable. A publication lock is taken before the engine scan lock, matching the ordering of the v0.2.6 PowerShell writer. `--cache-seconds` must be omitted (or zero) with publication. Read with sharing including FILE_SHARE_DELETE, and close reader handles promptly. Snapshot publication fixtures test first write, overwrite, and rejection of an invalid document.

## Native bridge

`native/BatteryEventBridge.hpp` and `native/BatteryEventBridge.cpp` build as an optional C++17 static library with MSVC, Windows 10/11 SDK C++/WinRT headers, cfgmgr32.lib and windowsapp.lib. No independent background executable is included. See `native/INTEGRATION.md` for the host lifecycle and build instructions. The bridge subscribes to paired Classic and LE association endpoints, tracks `System.Devices.Aep.IsConnected`, uses CM_Register_Notification for HID/USB interface arrival/removal, and accepts resume and unlock messages from the existing host. A 60-second default fallback handles missed events and changing battery levels. Requests are debounced and serialized; events arriving during a running scan schedule a follow-up. It launches the existing engine with `CreateProcessW` and `CREATE_NO_WINDOW`, without PowerShell or cmd. The Core UI thread is not blocked by scans. On Core shutdown the worker stops; an already running finite engine process may finish its atomic publication. Experimental providers are opt-in, and Sony Enhanced is never activated automatically. If a WinRT watcher stops, periodic fallback remains; the status exposes watcher availability. It does not automatically restart a stopped watcher in this version.

The actual Monterey Core source was not available in the authoring workspace. This is an integration-ready source kit, NOT an integrated Core release. Windows compilation and physical event delivery are untested. Keep the existing task only until the replacement is ready; to stop its flashing now remove it explicitly with the command below (automatic refresh will pause until Core integration). Do not run both automatic refresh mechanisms concurrently.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Remove
```

---

# Monterey Battery Engine v0.2.6 — scheduled refresh and event hints

Based on v0.2.5, which compiled and passed all fixtures on the user's Windows PC. AAP transport was not present; BLE fallback was observed. No provider algorithms changed in this version. All vendor flags remain optional. No service, resident custom process, driver or WMI permanent consumer is installed.

## Build and one-shot refresh

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Refresh-Batteries.ps1 -Live -Logitech -UsbHeadsets -Gamepads -VendorHeadsets
```

`-Live` bypasses the 15-second snapshot cache without forcing full BLE discovery; the Hybrid provider policy still handles new devices and periodic discovery. `-DeviceChanged` explicitly requests full refresh via `--refresh` and bypasses cache. The output path defaults to `%LOCALAPPDATA%\MontereyBatteryEngine\batteries.json`. A writer lock serializes acquisition and atomic file publication for the same path, including manual and scheduled runs. The lock file can remain on disk; the open handle, not the file's existence, is the lock. A failed scan/invalid JSON leaves the previous snapshot unchanged. Consumers should check `observedAt`, `status` and `reading`; an old file is not proof of a current connection. A successful snapshot may legitimately contain unavailable readings. No per-device stale value is invented. Do not delete the lock file during an update. Old refresh scripts do not honor this output lock; retire older writers before integration.

## Optional Task Scheduler registration (Windows PowerShell 5.1)

Move the built folder to a stable location before installation. Use a normal user shell; policies may restrict task registration. No administrator privileges are requested by the script. `-Action Preview` prints the planned task XML and makes no changes. `-Action Install` explicitly creates/updates a per-user task named `MontereyBatteryRefresh-<SID>`; it runs the script in this exact folder as the current logged-in user, least privilege, without a stored password. `-Action Status` is the default and is read-only. The install flags replace the task configuration, so pass the desired flags each time.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Preview -Logitech -UsbHeadsets -Gamepads -VendorHeadsets
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Install -IntervalMinutes 1 -Logitech -UsbHeadsets -Gamepads -VendorHeadsets
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Run
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Status
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Remove
```

Triggers: indefinite periodic time trigger (1–60 minutes; default 1), user logon, session unlock, existing enabled Kernel-PnP/Configuration events 410/420 and System Power-Troubleshooter event 1. PnP and resume hints can be disabled with `-NoPnpEvents` / `-NoResumeEvents`. Channels are not enabled or modified. Event hints are delayed three seconds to allow device state to settle; logon delay five seconds. PnP events may include unrelated devices. **These logs are not an authoritative Bluetooth connection/disconnection feed** and do not necessarily record USB or Bluetooth events for every device. Some wake modes do not log event 1. Periodic refresh is the fallback; timing is best effort, not a hard latency guarantee. IgnoreNew avoids parallel task instances and queue buildup; events during a scan may be dropped and are covered by later refresh. Does not wake the machine, can run on battery power, stops at a two-minute task execution limit. Does not run when the user has logged out. PowerShell window hidden requested, but a brief console flash is possible. Task removal stops the task and preserves JSON, history and bindings. No change to system-wide execution policy; process-only Bypass is used for these local scripts. Only install scripts you trust.

Optional flags: `-Logitech -UsbHeadsets -Gamepads -VendorHeadsets -AppleAap`. AAP requires an already functioning driver. Sony Enhanced activation is deliberately not exposed by the scheduled task because it may affect games; passive gamepad scans can show unavailable. Experimental RFCOMM/AAP providers remain opt-in and may conflict with other vendor clients. For ordinary use omit flags for hardware you do not own.

## Integration contract

Monterey should read the atomic JSON snapshot rather than launch one engine per widget. Existing host notifications can request a scheduled run via `BatteryRefreshTask.ps1 -Action Run` (does not wait for completion), or invoke `Refresh-Batteries.ps1 -DeviceChanged` directly with the same provider flags. For truly immediate Bluetooth connection changes, a future host can maintain a WinRT DeviceWatcher in its existing process and debounce notification calls; this release does not install such a watcher. Read `observedAt` before and after the test to confirm publication, not just process exit.

Validation: source changes and ZIP integrity checked; C# changes limited to version/cache key. Windows Task Scheduler registration, actual event delivery, PowerShell execution and Windows compilation of v0.2.6 have NOT been tested in the authoring environment. Test Preview, Install, Run, Status, unplug/reconnect and Remove on Windows. If registration fails due to event channel policy, retry with both No*Events flags; periodic and session triggers remain. No claims of guaranteed immediate Bluetooth events.

References: https://learn.microsoft.com/en-us/windows/win32/taskschd/trigger-types ; https://learn.microsoft.com/en-us/windows/win32/taskschd/repetitionpattern-duration ; https://learn.microsoft.com/en-us/windows/win32/taskschd/security-contexts-for-running-tasks ; https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-multipleinstancespolicy-settingstype-element

---

# Monterey Battery Engine v0.2.5 — optional Apple AAP

Based on v0.2.4.1 (CS0136 fixed). The patched v0.2.4 compiled and passed fixtures on Windows, including RFCOMM fixtures, but no Samsung/Sony headset hardware was present. AAP is **experimental** and disabled by default. Windows public user-mode Bluetooth sockets expose RFCOMM, not the BR/EDR L2CAP PSM 0x1001 used by AAP. This release adds a decoder and an optional transport for an already installed, working MagicAAP profile driver. It does NOT ship, install, sign or enable any driver; do not disable Secure Boot, driver integrity enforcement or other security features for this engine. Without a compatible driver there is no live AAP access. Existing BLE/GATT/PnP remain available; no exact value is fabricated.

Build: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1`

Probe/live diagnostic: `.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --apple-aap --aap-trace --profile`

The provider enumerates present MagicAAP interfaces via their interface GUID. Only a unique valid Windows ContainerId match to a connected Apple candidate permits I/O. It opens at most one interface per invocation, with exclusive access; it does not try arbitrary device paths or the first available AirPods. It performs handshake and notification subscription only, with no feature/ANC/rename commands. AAP messages may differ by model and firmware; the implementation expects one complete notification per read. Nominal cancellation is 5 seconds and wall wait 6 seconds per session; third-party kernel driver behavior can affect I/O and cleanup. Another AAP client can prevent access. No resident process. Existing BLE scan is intentionally retained when enabled, and its reading is preserved as an alternative if AAP succeeds. `step: 1` is protocol resolution, not independently verified battery accuracy. A disconnected component is omitted. No model is inferred from an unverified advertisement. `--aap-trace` implies `--apple-aap` and requires live reads; it reports packet lengths/opcodes, not raw payloads. `Refresh-Batteries.ps1 -AppleAap` opts in for later integration; cache keys separate the option. Schema stays 2. Sony gamepad activation remains opt-in.

Validation: public AirPods Pro 2 battery packet fixture, synthetic single-cell and invalid/disconnected fixtures, and provider ordering test included in `--self-test`. No Windows compiler, installed driver or hardware is available in this environment; the transport and C# tests are not verified here. Max 2 AAP hardware behavior is unknown. AAP is not a replacement for BLE on a stock Windows installation.

References:
- https://learn.microsoft.com/en-us/windows/win32/bluetooth/bluetooth-and-socket
- https://github.com/librepods-org/librepods/blob/main/docs/AAP%20Definitions.md
- https://github.com/StarNumber12046/airpods-head-track/blob/main/src/bluetooth.rs
- https://magicpods.app/magicaap/

---

# Monterey Battery Engine v0.2.4.1 — vendor Bluetooth headsets

Hotfix v0.2.4.1: resolves CS0136 by renaming the scan-seconds pattern variable in Program.cs. No protocol behavior changes. Windows compilation and fixtures remain to be verified.


Based on hardware-tested v0.2.3.3. Adds Samsung status decoding and Sony MDR battery-only RFCOMM sessions. These are experimental and opt-in. See COMPATIBILITY.md for the complete explicit allowlists and conditional generic support.

Build: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1`

Run: `.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --logitech --usb-headsets --gamepads --vendor-headsets --profile`

Individual flags: `--samsung-buds`, `--sony-headsets`, `--vendor-headsets` (both), `--vendor-trace` (extra diagnostics with a provider flag, no snapshot cache). `Refresh-Batteries.ps1 -VendorHeadsets` opts in to these providers without automatically enabling Sony gamepad enhanced mode.

RFCOMM opens only on currently connected paired classic endpoints, exact known model name and matching SDP service. Samsung receives status only, verifies framing/CRC, omits unavailable cells and ambiguous zero case. No manager handshake or settings commands. Sony verifies protocol generation using the documented 4/8-byte hello response before issuing the selected generation battery GET; no cross-generation opcode probing. Acknowledges transport packets; never sets settings. Reads merge into existing paired endpoint by address, then existing ContainerId deduplication. No new dependencies. Limit 6 seconds per headset, at most four sessions; no resident process. A vendor channel may be busy if another companion app uses it. No assumption of fresh data from a silent device; existing standard providers remain fallback. JSON schema remains 2; cache keys include both new provider flags. New source labels samsung-rfcomm and sony-mdr. `step: 1` is protocol encoding resolution, not metrological accuracy.

Public Buds2 status capture and synthetic framing/checksum, split/coalesced packet, Sony hello version guard and battery fixtures added. Independent CRC computation checked against the public capture; Windows compilation and C# fixtures have not been executed in this environment. No hardware verification of these RFCOMM providers yet. Existing v0.2.3.3 behavior is preserved when the new flags are absent.

---

# Monterey Battery Engine v0.2.3.3 — Sony feature buffer fix

Based on Windows-tested v0.2.2. All prior providers and CLI defaults remain intact. No new dependency. Experimental opt-in `--gamepads` adds read-only Sony HID input report decoding for VID 054C and PIDs 0CE6 (DualSense), 0DF2 (DualSense Edge), 05C4 and 09CC (DualShock 4). Full USB/BT reports only, validated collection, length and BT CRC; no output/feature reports are sent, no mode switch is attempted. Some Bluetooth controllers expose only short reports until another application enables extended mode; in this case charge is unavailable from this provider. Reported percentages are interval midpoints (5,15,...,95,100), resolution 10, not exact. Error states are omitted. Sony HID uses exact Windows container when available, otherwise interface hash; ports/transports may change the ID. Existing WGI remains enabled. Cross-provider merges require matching valid container IDs and gamepad classes; unresolved duplicates can remain. No matching by product name or VID/PID alone.

Xbox/other XInput: existing WGI remains the primary path. `--gamepads` uses XInput only if no connected controller was discovered by another route. Explicit `--xinput` queries all four XInput slots even when other controller records exist (diagnostic mode, duplicates possible). XInput only reports four levels, so `batteryLevel` is empty/low/medium/full, `batteryLevelSource` is xinput, `status` is coarse-level and `reading` is null. Wired/unknown type does not imply 100% or 0%. No exact percentage or charging status is invented. Slot identity is not a permanent physical ID; virtual controllers may appear. No coarse-level snapshot caching with the existing complete-reading policy. Schema 2 stays additive; cache version and keys updated. Sony is a new provider and XInput is a separate fallback. Sony scan has nominal 4 s total / 800 ms per read window; enumeration/open may add time. No Windows compilation or hardware test here; synthetic fixtures run at build on Windows.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --logitech --usb-headsets --gamepads --profile
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --xinput --profile
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Refresh-Batteries.ps1 -Logitech -UsbHeadsets -Gamepads -DeviceChanged
```

References: https://codebrowser.dev/linux/linux/drivers/hid/hid-playstation.c.html ; https://github.com/ValveSoftware/steam-devices/blob/master/60-steam-input.rules ; https://learn.microsoft.com/en-us/windows/win32/api/xinput/ns-xinput-xinput_battery_information ; https://learn.microsoft.com/en-us/windows/win32/api/xinput/nf-xinput-xinputgetbatteryinformation ; https://learn.microsoft.com/en-us/windows/win32/api/cfgmgr32/nf-cfgmgr32-cm_get_device_interface_propertyw .

---

# Monterey Battery Engine v0.2.2 — Device classes and USB headsets

New opt-in `--logitech` provider: USB receivers `046D:C52B`, `046D:C532` (Unifying) and `046D:C548` (Bolt), HID++ 2.0 features 0x1004 (percentage capability required) and 0x1000 (legacy percentage, step unknown). Reads root feature indices, battery status and optional device name for responding slots 1–6. Unsupported devices and offline slots do not generate fake 0% readings. The receiver path hash + slot is a local route identity, not a permanent physical-device serial number. Re-pairing may reuse a slot. No cross-transport deduplication yet. The code only requests information; it does not pair devices, change settings, or install a driver. The scan is best effort, with 400 ms request timeout and nominal 6 s overall budget (HID enumeration/open may add time). No HID++ 1.0, voltage-only 0x1001, ADC 0x1F20, direct USB/Bluetooth HID++, Lightspeed/Nano or Centurion yet. Some devices or drivers may deny access. No hardware testing or Windows compilation performed here.

New pinned NuGet dependency: HidSharp 2.6.4 (https://www.nuget.org/packages/HidSharp/2.6.4). Restore needs network access or an existing package cache. Existing protocols and default scanning behavior remain unchanged; snapshot cache keys include the new option. JSON schema remains 2; new readings have kind `usb-hid`, identity `receiver-slot`. A full battery may report charging=false because charge is complete. Legacy steps are unknown, not guaranteed 1% resolution. No per-device identity claim beyond receiver slot. Synthetic fixtures check framing, correlation and battery decoding. To run on Windows PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --logitech --profile
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Refresh-Batteries.ps1 -Logitech -DeviceChanged
```

References: https://github.com/Logitech/cpg-docs/tree/master/hidpp20 ; https://github.com/pwr-Solaar/Solaar/blob/master/lib/logitech_receiver/base_usb.py ; https://openlogi.org/hidpp/features/x1004-unified-battery ; https://openlogi.org/hidpp/features/x1000-battery-status .

---

# Monterey Battery Engine v0.2.0 — Apple/Beats compatibility

Based on the Windows-tested v0.1.9. Its 60 benchmark runs returned the expected number of readings in all modes. Hybrid is the recommended explicit CLI profile and the new default for Refresh-Batteries.ps1 (use -Balanced to revert; -Hybrid remains compatible). CLI defaults, scan algorithms, schema 2, and existing bindings stay unchanged. No new drivers or services. Cache key bumped to 0.2.0.

## New experimental model IDs (little-endian decoded)

| ID | Model | Battery layout |
|---|---|---|
| 2016 | Beats Studio Buds + | left/right/case |
| 2017 | Beats Studio Pro | main |
| 2019 | AirPods 4 | left/right/case |
| 201B | AirPods 4 ANC | left/right/case |
| 2024 | AirPods Pro 2 USB-C | left/right/case |
| 2025 | Beats Solo 4 | main |
| 2026 | Beats Solo Buds | left/right only |

2027 (AirPods Pro 3) was already present; added a synthetic regression fixture. Total recognized IDs: 27, including legacy IDs. Hardware compatibility of newly added models is not verified: the IDs come from public product-ID lists and the existing Apple Proximity Pairing parser is reused when packets match. Solo Buds case does not independently charge the earbuds, so no case battery is emitted by the Apple decoder for that model. AirPods 5 and Powerbeats Pro 2 are not added without confirmed advertisement IDs/layout. Exact 1% readings and multiple simultaneous saved Apple model bindings remain out of scope. An address match or explicit saved binding is still needed for attribution; model-only binding is unverified. Unknown IDs and invalid battery nibbles are rejected/omitted as before.

References: https://theapplewiki.com/wiki/Bluetooth_PIDs ; https://github.com/chrisjunlee/airpods-battery-health (2019/201B/2024/2027) ; https://github.com/AlexAli29/auricle/blob/main/docs/PROTOCOL.md (2027) ; https://www.beatsbydre.com/earbuds/solo-buds/MUVY3/solobuds-stormgray/ (case). Product IDs do not by themselves prove the advertising layout.

## Smoke test (no new performance benchmark required)

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --profile
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Refresh-Batteries.ps1 -DeviceChanged
```

To test another model with changing advertisement address, temporarily pass both --apple-model HEX4 and --apple-device HEX12 (explicit arguments override saved binding for that run). Compare the battery levels with the original device app. Do not claim hardware validation based on synthetic fixtures. Authoring environment lacks Windows/.NET compiler; new fixtures are included but not run here.

## Historical notes from v0.1.9

# Monterey Battery Engine v0.1.9 — Hybrid experiment

Based on v0.1.8, whose Windows build and fixtures succeeded. In the 09-smart log a connected bound AirPods Max lacked a reading despite a full 5-second passive scan: 25 received advertisements, zero decoded. This does not establish whether the radio missed the AirPods advertisements or the decoder rejected them. No claim that a faster start or active scanning guarantees success.

## Hybrid mode (opt-in)

`--hybrid` extends `--smart`. Once either live paired inventory returns the connected explicitly bound Apple address, it starts an active BLE watcher immediately, overlapping the rest of inventory, PnP and GATT. The other inventory is still collected; the target plan still comes from merged device inventory and provider results. On warm scans it may finish after the usual 1-second minimum if targets are satisfied. On cold/periodic discovery it must use the full active window even if an early result arrives. If no connected binding is found, the existing Smart policy is retained, including skipping BLE when recent discovery and current standard readings allow it. `--no-ble` still overrides all modes. This is an experiment: active scanning adds scan requests and may draw more radio power; no energy claim is made. It does not force AirPods to transmit a battery advertisement.

The `performance.providerPolicy.earlyBle` field shows whether early active BLE was selected. `bleReason` can be `early-connected-apple-binding`, and `scanMode` records the actual mode. Schema 2 stays unchanged; cache key separates hybrid from smart. Missing readings remain null; Apple model-only identity remains explicitly unverified. No new service, event subscription, driver or stale-value fallback.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --profile
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Benchmark.ps1 -HybridComparison -Runs 10
```

Run the comparison once with AirPods connected, and once with them disconnected while iPhone remains connected. Each comparison interleaves balanced, smart, hybrid (30 live runs); smart and hybrid use independent fresh history files. Compare cold/periodic discovery rows separately from warmed rows. `Complete` and `MissingConnected` distinguish battery completeness from process success; also confirm the expected physical devices are present in every JSON (a missing device would not be counted by Complete). Check individual readings, CPU, median and worst-case latency and `EarlyBle`. Do not change connectivity during a run. Keep saved binding as before.

`Refresh-Batteries.ps1` includes the PowerShell 5.1 NullString replacement fix. Existing Smart behavior remains the default; `-Hybrid` opts in, and `-DeviceChanged` still forces refresh. No Windows compiler/runtime or Bluetooth hardware in the authoring environment; fixtures added but not executed here. The original modes remain available and no Rainmeter changes are made.

Microsoft API documentation: https://learn.microsoft.com/en-us/windows/uwp/devices-sensors/ble-beacon

## v0.1.8 documentation (historical)

# Monterey Battery Engine v0.1.8 — Smart Providers

Windows-only experimental release. Build with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1`. The executable is `publish-r2r\BatteryEngine.exe`. Includes the v0.1.7 DateTimeOffset namespace fix.

## Smart mode (opt-in)

```powershell
.\publish-r2r\BatteryEngine.exe --smart --connected-only --profile
.\publish-r2r\BatteryEngine.exe --smart --connected-only --cache-seconds 15
.\publish-r2r\BatteryEngine.exe --smart --connected-only --refresh --profile
```

- `--smart` enables balanced (adaptive passive) scanning plus history. First encounter, address-set changes, observed disconnection and expired discovery trigger a full active BLE scan (default 5 seconds). Bound Apple devices always request BLE; previously observed matching BLE sources also do. Discovery is periodic, not a proof of absence. A full scan under five seconds never records negative BLE discovery. Temporary errors and unknown connection state do not suppress scanning. A GATT read failure with no alternative reading starts BLE in the same run. PnP readings can themselves be cached by Windows.
- A GATT Battery Service absence is remembered for ten minutes only after a successful *uncached* query returns zero services; read errors do not suppress retries. Successful readings and retry outcomes are recorded as metadata, not percentages. History is local in `%LOCALAPPDATA%\MontereyBatteryEngine\provider-history-v1.json`. `--refresh` bypasses snapshot cache, negative GATT history, and forces discovery in smart mode. Explicit `--no-ble` and `--no-gatt` still win.
- An exclusive file handle (`scan.lock`, per Windows user) serializes engine scans in v0.1.8, including ordinary mode and cache reads. Waits up to 30 seconds; exit 3 if busy. Older executables do not participate. No resident process. Existing Apple binding is reused; model-based identity remains unverified.
- `--profile` includes `performance.providerPolicy` (`gattSkipped`, `bleSkipped`, `fullDiscovery`, `bleReason`), and actual scan mode. JSON schema remains 2. A snapshot with any connected device missing a reading is not newly cached. `--refresh` is an explicit event hook, not an event listener. No per-device battery-value TTL or automatic watcher is installed.

## Benchmark

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Benchmark.ps1 -SmartComparison -Runs 10
```

20 interleaved runs (same R2R binary, balanced vs smart). Each benchmark has an isolated history file, starts cold, then warms; check `FullDiscovery`, `BleSkipped`, `GattSkipped`, readings, and CPU. Run once with AirPods connected, then once with AirPods disconnected and iPhone connected (do not change connections during a benchmark). No snapshot cache in profiling. Compare cold separately from warm. History can reduce work, not guarantee faster packets.

## External refresh hook

`Refresh-Batteries.ps1` produces an atomic UTF-8 snapshot at `%LOCALAPPDATA%\MontereyBatteryEngine\batteries.json` (or `-OutputPath`). Use `-DeviceChanged` to bypass cache and force discovery when a future host detects a device event. Does not itself subscribe to events. No changes to Monterey/Rainmeter are made.

## Previous version documentation (historical)

# Monterey Battery Engine 0.1.3 (prototype)

Windows 10/11, .NET SDK 8+; one-shot JSON CLI, no administrator, no service, no registry changes. Build locally in PowerShell: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1` (execution policy only for this process). Then ` .\publish\BatteryEngine.exe --scan-seconds 5`. For an AirPods Max 2 (replace the example address with your own): ` .\publish\BatteryEngine.exe --scan-seconds 5 --apple-model 202D --apple-device 020000000001`. Use that binding only near your own headphones. An Apple model match is explicitly unverified, suppressed if several advertiser addresses are seen; rotating addresses can cause suppression. Exact address matching is not cryptographic authentication. Only paired Windows Bluetooth endpoints are included; disconnected ones have null readings. GATT is attempted only for endpoints Windows says are already connected, but Windows may still initiate GATT traffic. Use `--no-gatt` to disable. BLE uses active scanning, as in the verified prototype (no pairing); use `--no-ble` to disable. Run `--self-test` for packet fixtures. No cache yet; each invocation creates a new snapshot. PnP values can be cached by Windows; `observedAt` means scan time not measurement time. Step 0 means unknown resolution; Apple step 10 is approximate, not verified on every model. GATT timeout is best effort; Windows inventory operations have no explicit deadline. Controller entries may duplicate Bluetooth entries; no cross-transport identity merge yet. Do not count components as separate devices. `reading` is preferred, `alternatives` keeps other sources, `null` means no data; never treat it as 0%. Charging null means unknown. Apple over-ear charging deliberately unknown. Fast Pair parsing accepts only version-zero advertisements with filter and salt and matching paired address; no account-key verification, no pairing, no decryption. Many Fast Pair devices rotate addresses and will not be matched. Proprietary USB/HID, Logitech HID++, DualSense HID, Apple AAP, UPS and phone link not implemented. AirPods Max 2 20% fixture derived from a capture, with unused bytes zeroed; other providers and build not run in this Linux environment.

For Rainmeter run once every 60s, prevent overlapping runs, capture stdout as UTF-8 JSON, use stable `id` and `reading.cells`, hide stale values instead of displaying as current. Do not interpret `estimated-identity` as verified. No integration into existing Monterey source is included.

References: Microsoft Learn Bluetooth GATT Client, RawGameController.TryGetBatteryReport, Google Fast Pair Battery Notification and Provider Advertising, fischejo/airpods-notify proximity_protocol.md, Microsoft Q&A Bluetooth Device Battery Indicator Display in System Tray.

0.1.1: project-defined framework selection shared by restore and publish, explicit restore, and Apple earbud percentage scaling fix with a synthetic fixture. Windows compilation and runtime are still unverified in this environment. ZIP contains project files at its root. Extract into a fresh folder.

0.1.2: deduplicates Bluetooth endpoints using Windows PnP ContainerId, with AEP ContainerId as fallback. Conflicting IDs do not merge by name. Schema version 2: Bluetooth device IDs now use `bluetooth-container:<guid>` when available, otherwise `bluetooth:<address>`. `addresses` lists constituent endpoints and `containerId` exposes the Windows identity; other providers may return null for both. Existing `--apple-device` still accepts the original Bluetooth MAC, not the container ID. Source ordering prefers verified identity over unverified model binding, then component readings and GATT/Fast Pair/PnP/BLE as before. Identical readings are deduplicated; disagreeing reports remain in alternatives. Added synthetic identity and merge fixtures based on the observed two-address phone. The 0.1.1 Windows build and initial laptop/phone/AirPods run were confirmed by the user; 0.1.2 is not yet compiled or run on Windows. Automatic Apple pairing, cache and controller cross-transport deduplication remain unimplemented.

0.1.3: explicitly persist a single Apple model/address binding with ` .\publish\BatteryEngine.exe --save-binding --apple-model 202D --apple-device 020000000001` (replace the example address). This command writes only `%LOCALAPPDATA%\MontereyBatteryEngine\apple-binding.json` and exits; subsequent scans read it automatically. Override with explicit flags, temporarily ignore with `--no-saved-binding`, or delete with `--clear-binding`. Saving is opt-in. The binding is still an unverified model match, not authentication; use only near your own headphones. `--connected-only` omits both disconnected and unknown connection states, keeping connected devices even if battery is unavailable. Schema stays at 2; no battery cache yet. Added binding serialization/validation fixture. 0.1.2 Windows build and four-device deduplication confirmed by user; 0.1.3 has not been compiled on Windows.

0.1.4: performance profiling and an experimental passive BLE mode, with no change to default active scanning or schema version 2. Run `BatteryEngine.exe --profile --scan-seconds 5 --connected-only` to append a `performance` object. CPU milliseconds are cumulative process CPU time, including startup; engine wall time starts after argument/config processing and ends before output serialization. Peak working set is peak resident process memory up to reporting, private memory is a snapshot; neither measures Windows Bluetooth service or radio power. Phase durations overlap and must not be summed. GATT wait includes scheduling and its existing best-effort deadline; incomplete Windows operations may still be in flight. `--passive-ble` does not send scan requests, which may omit scan-response-only data. Keep active scanning as default until tested. `Benchmark.ps1 -Runs 3` compares 5/3/1-second active scans, 5-second passive scan, no BLE, and no GATT; it rotates mode order across runs, logs per-device readings and diagnostics, and writes raw JSON and benchmark.csv to a local timestamped folder. Save the Apple binding before running. Keep devices connected and conditions stable. Each invocation has an external timeout (default 60 seconds); a timeout is recorded rather than treated as success. The benchmark includes process launch/exit time. No measurements have yet been taken on Windows for 0.1.4; do not infer CPU, RAM or energy savings until tested. No background process, cache, or automatic fallback has been introduced in this profiling release.


## v0.1.5: adaptive scan and optional snapshot cache

The previous benchmark on one PC found active 1s yielded all three connected battery readings in 3/3 runs, versus 5s with similar RAM. This is not a reliability guarantee. Default fixed scan remains unchanged.

`BatteryEngine.exe --adaptive --scan-seconds 5 --connected-only` scans for at least 1s, then checks approximately every 200ms whether known paired endpoints lacking a PnP/GATT reading have advertisements. It extends up to 5s (or the explicitly set ceiling). Saved Apple binding must yield a direct advertisement or one unmatched same-model candidate; identity remains unverified, and a shorter window may miss competing candidates. Adaptive mode may miss richer component data from devices with PnP/GATT already present. Full fixed scanning is the discovery baseline.

`--cache-seconds 15` is optional (0 default, max 300). Only snapshots without diagnostics are written. A cache hit preserves `observedAt`, adds `cache.hit` and `cache.ageSeconds`, and skips all live providers. Cache is keyed by scan options and effective binding; a change in connectivity is not detected until a fresh scan. Use `--cache-seconds 0` for live data. Cache files are local under `%LOCALAPPDATA%\MontereyBatteryEngine\cache`; deleting the folder clears them. No stale fallback after TTL, no background process. Cache is not enabled with `--profile`. The OS and .NET process startup are still incurred on every invocation.

Benchmark.ps1 now adds adaptive-5, passive-1 and passive-adaptive to the original six scenarios. Use `-Runs 10` for more evidence. Cache can be tested separately by running the same command twice within its TTL. Compare completeness and accuracy, not exit code alone.

Windows compile/runtime of v0.1.5 not tested in the authoring environment. Added deterministic fixtures for adaptive matching and TTL.

## v0.1.6: Balanced profile and ReadyToRun experiment

The 45-run v0.1.5 benchmark found passive-adaptive to be the fastest mode with 5/5 complete readings: 1.899 s external wall time, 771.88 ms CPU and 68.29 MiB peak working set. Five repetitions do not establish production reliability. Fixed 1-second active and passive scans missed AirPods in 2/5 and 1/5 runs respectively.

`--balanced` is shorthand for `--adaptive --passive-ble`. It preserves the existing 5-second default BLE deadline, GATT, and explicit options. It does not enable caching or change old defaults. The default Apple binding remains an estimate, not authenticated identity.

Build both variants from the same directory:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Benchmark.ps1 -BuildComparison -Runs 10
```

ReadyToRun is framework-dependent, targets win-x64 by default (win-arm64 optional), and may download build packs. No trimming, Native AOT or changes to Bluetooth logic. It writes to `publish-r2r` separately, so normal `publish` remains available. The comparison interleaves four modes (normal/R2R, balanced/no BLE), profiles live scans without snapshot cache, and saves raw JSON and CSV. `OutsideEngineMs` includes overhead outside the internal timer, not pure JIT time. Compare reading completeness as well as time, CPU and peak RAM; no-BLE is a diagnostic control, not a full monitoring mode. R2R can increase binary size or RAM and is not guaranteed to win. Both builds require Windows testing. Previous fixtures unchanged.

See https://learn.microsoft.com/dotnet/core/deploying/ready-to-run


## v0.1.7: typed JSON experiment

The 40-run v0.1.6 benchmark on the user's PC found 10/10 complete balanced results in both builds. R2R averaged 1489 ms external, 603 ms CPU, 67.49 MiB peak versus 1773 ms, 636 ms, 68.44 MiB normal. Median external was 1454 vs 1489 ms; BLE timing varied, so the mean difference is not a pure JIT measurement. Cache miss/hit was 1549/227 ms in one pair.

Changes: typed source-generated JSON for main output, profiling, saved binding and cache key; structural reading equality rather than stringifying every reading for deduplication; no cache-key serialization when cache is disabled. Schema 2 stays unchanged, including optional performance and null fields. SnapshotCache still uses JsonNode; no Native AOT or trimming. New deterministic fixtures check equality and JSON shape. Cache key version changed; bindings unchanged.

Build the new ReadyToRun variant with BuildReadyToRun.ps1. Compare with the already built v0.1.6 ReadyToRun variant using `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Benchmark.ps1 -BaselineFolder ..\MontereyBatteryEngine-v0.1.6 -Runs 10`. Both versions run with matching options and rotated order; no cache. No changes to BLE, GATT or identity heuristics. Windows compilation and performance of v0.1.7 are unverified in the authoring environment.


## v0.2.2: device classification and USB headset provider

The existing schemaVersion 2 is retained as an additive change: each device now includes `deviceClass` and `deviceClassSource`. `kind` is unchanged. Classes: computer, phone, tablet, headphones, mouse, keyboard, gamepad, speaker, wearable, unknown. Sources: system, controller-api, apple-model, windows-category, bluetooth-cod, usb-model, name-heuristic, unknown. The Bluetooth class is selected using Windows AEP categories and PnP Class of Device where available, with model and name fallbacks. Classes are not identities. The merged Bluetooth entry preserves the stronger classification. Logitech device classes currently use name heuristics if no explicit class is available. Cache key changes to v0.2.2 and includes the USB headset flag.

Build using `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1`. Run ` .\publish-r2r\BatteryEngine.exe --hybrid --connected-only --logitech --usb-headsets --profile`. For troubleshooting omit `--connected-only` to see recognized HID collections with unknown/offline status. To enable the USB provider in the refresh helper, use ` .\Refresh-Batteries.ps1 -UsbHeadsets -Logitech`.

The USB headset provider is experimental and opt-in. It reuses HidSharp 2.6.4; no additional package or kernel driver. Exact USB VID/PID pairs, vendor HID collection usages and report IDs are checked before any battery/status query. The provider sends only status queries, never pairing, lighting, audio settings or firmware commands. It validates reply headers, lengths and percentage ranges, ignores unrelated reports, and bounds I/O waits. Unknown devices are not probed. Supported protocol targets (not hardware-certified):

- Corsair VOID PRO Wireless `1B1C:1B2A`: reported percentage, charging state 4 deliberately unknown because documentation disagrees about full versus charging.
- SteelSeries Arctis 7 `1038:1260`, `1038:12AD`: percentage, charging unknown. A matching battery response is treated as evidence of connectivity; unplugging/offline behavior needs hardware verification.
- SteelSeries Arctis Nova 7 family `1038:2202,2206,220A,223A,227A,22A4`: 25-point steps. `1038:22A1,227E,2258,229E,22AD,22A9,22A5,22A7`: direct percentage. Connection/charging flags interpreted conservatively. Windows HID report framing requires hardware confirmation.
- HyperX Cloud Alpha Wireless `03F0:098D`: connection, charging, percentage queries. Missing data remains null, never fabricated as zero.

18 VID/PID pairs total. USB device identity is a hash of the HID interface path plus VID/PID; changing USB ports may change identity. No cross-transport deduplication between USB and Bluetooth yet. Razer, other Corsair/HyperX/SteelSeries models, generic HID battery and controller HID are not added in this release. No changes to scan policy or existing battery decoders. No Windows compiler or physical headset test available in the authoring environment; deterministic fixtures added for class resolution, JSON fields and reply validation, run by the Windows build scripts.

Protocol references (independent C# implementation of packet formats):
- https://github.com/Sapd/HeadsetControl/blob/master/lib/devices/corsair_void_rich.hpp
- https://github.com/Sapd/HeadsetControl/blob/master/lib/devices/steelseries_arctis_7.hpp
- https://github.com/Sapd/HeadsetControl/blob/master/lib/devices/steelseries_arctis_nova_7.hpp
- https://lists.openwall.net/linux-kernel/2026/11/25/121
- https://learn.microsoft.com/en-us/windows/uwp/devices-sensors/device-information-properties


## v0.2.3.1: opt-in Sony Bluetooth enhanced reports

`--sony-trace` implies `--gamepads` and reports input report IDs, lengths, counts, rejected full reports and activation outcome in diagnostics (no raw button/axis values). `--sony-enhanced` also implies `--gamepads`; it first attempts passive reads, then only for a known DualSense/Edge Bluetooth gamepad collection with a matching 41-byte feature report 0x05 requests that calibration report via GetFeature. This can switch the controller from basic report 0x01 to full report 0x31. Existing CRC, length and battery validation remain in place. No output or SetFeature commands. DS4 activation is not added. The live diagnostic flags cannot be combined with snapshot caching. Normal --gamepads and Refresh-Batteries remain passive. A missing reading now produces a concise report summary even without tracing. Read windows are bounded; synchronous OS feature I/O may exceed the requested stream timeout.

**Warning:** Enhanced reports can break DirectInput in other apps; power off and turn on the controller to restore its basic mode. Close games before testing. Do not enable this automatically in a battery widget.

Test first `BatteryEngine.exe --hybrid --connected-only --sony-trace --profile`, then `BatteryEngine.exe --hybrid --connected-only --sony-enhanced --sony-trace --profile`. Compare `diagnostics` and the controller reading. Power-cycle controller after testing if needed. No Windows compilation or hardware test in authoring environment.

References: https://github.com/nondebug/dualsense/blob/main/dualsense-explorer.html ; https://github.com/Ohjurot/DualSense-Windows/blob/main/VS19_Solution/DualSenseWindows/src/DualSenseWindows/IO.cpp ; https://wiki.libsdl.org/SDL3/SDL_HINT_JOYSTICK_ENHANCED_REPORTS

## v0.2.3.2: Windows feature report compatibility

The previous exact 41-byte reconstructed descriptor check can block activation on Windows. The new opt-in policy validates the Sony VID/PID and full Bluetooth gamepad input collection, requires observed basic input and no extended input, and uses the collection's maximum feature report length (bounded to 512 bytes). It requests calibration 0x05 (minimum 41 bytes), then pairing/serial information 0x09 (minimum 20 bytes) only if basic input continues and no extended report has arrived. Windows can reject unavailable report IDs; failures are reported. No SetFeature or output reports are sent, and no feature payloads are logged. Trace includes maximum feature length and reconstructed per-ID lengths/collection information. Passive mode remains unchanged in activation behavior. CRC and input battery decoding remain unchanged.

Sources: https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getfeature ; https://github.com/nondebug/dualsense/blob/main/report-descriptor-bluetooth.txt ; https://skia.googlesource.com/third_party/sdl/+/6f452e2eb72e0fca976afdca95f1aba35adef6f8/src/joystick/hidapi/SDL_hidapi_ps5.c ; https://github.com/todbot/win-hid-dump

Run `BatteryEngine.exe --hybrid --connected-only --sony-enhanced --sony-trace --profile` with games closed. Then try passive `--sony-trace` before reconnecting. Switching modes can affect games until the controller is power-cycled. No Windows build or hardware validation performed for this version.

## v0.2.3.3: Feature buffer regression fix

A physical DualSense on Windows reported maxFeature=547 for both 0x05 and 0x09. The prior 512-byte cap rejected both requests before I/O. The cap is now 4096 bytes (matching the existing input buffer cap); the exact OS-reported size is allocated. Added positive regression fixtures for 547 bytes for both IDs and boundary tests at 4096/4097. Sony VID/PID, Bluetooth collection, observed basic input and explicit opt-in restrictions remain. The 512-byte restriction described in the historical v0.2.3.2 section is superseded. No feature payloads logged; no output or SetFeature commands. Windows build and actual activation still require validation.
