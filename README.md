# Monterey Battery Engine

[![Windows build and fixtures](https://github.com/MiolesBlues/MontereyBatteryEngine/actions/workflows/windows-build.yml/badge.svg?branch=main)](https://github.com/MiolesBlues/MontereyBatteryEngine/actions/workflows/windows-build.yml)

A Windows battery telemetry engine for Monterey Core and other desktop consumers. It combines Windows battery APIs, Bluetooth Low Energy, vendor-specific Bluetooth protocols and HID reports into a single JSON snapshot.

**Current development version: v0.2.9 (.NET 10 LTS; release automation).** The CLI is usable independently; the optional C++ event bridge is a static library that must be integrated into a desktop host. It is not a standalone executable or an already integrated Monterey Core release.

## Quick start (Windows x64)

Open PowerShell in this repository's root. The setup helper installs .NET 10 SDK if needed (see [tested versions and dependencies](docs/DEPENDENCIES.md)). For a fresh Git checkout, clone the repository first; for the local Git archive, simply extract it.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-Dependencies.ps1 -Build
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only
```

For both the managed engine and native C++ bridge, add `-Native` to the installer command. Existing tools are detected first. See [automated setup](docs/INSTALLATION.md#automated-setup) for options and limitations.

The installer invokes the existing build script, which restores NuGet packages, publishes a framework-dependent ReadyToRun application and runs all built-in fixtures. The scan prints JSON to stdout. Add optional hardware providers only as needed:

```powershell
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --logitech --usb-headsets --gamepads --vendor-headsets --profile
```

To update the shared snapshot instead of printing JSON:

```powershell
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --publish-snapshot
Get-Content "$env:LOCALAPPDATA\MontereyBatteryEngine\batteries.json"
```

A successful publication is normally silent. It does not imply that every battery was readable.

## Optional self-contained package

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1 -SelfContained
```

Output: `publish-self-contained-win-x64`. The full folder includes the .NET runtime; it does not require a separate .NET installation. Self-contained publishing and its fixtures were confirmed on Windows with SDK 10.0.405 in v0.2.8; live self-contained hardware testing remains outstanding.

## Continuous integration

The Windows workflow builds both CLI variants and the native static library, packages three ZIPs, runs fixtures from both extracted CLI ZIPs, and generates SHA-256 checksums. On branches and pull requests it uploads an Actions artifact only. A matching version tag triggers creation of a draft GitHub Release with generated notes and all assets after successful checks. Public publishing is manual by default; maintainers can opt in after reviewing licensing. See [release automation](docs/RELEASING.md) and [GitHub Releases](https://github.com/MiolesBlues/MontereyBatteryEngine/releases). No physical hardware tests run in CI.

## Documentation

| Guide | Purpose |
| --- | --- |
| [Installation](docs/INSTALLATION.md) | Set up tools, build, install a release, verify, troubleshoot and remove |
| [Dependencies](docs/DEPENDENCIES.md) | Required vs optional packages, build vs runtime, exact tested versions |
| [CLI reference](docs/CLI.md) | Provider flags, diagnostics, Apple binding, snapshots and exit codes |
| [Architecture and Docker decision](docs/ARCHITECTURE.md) | Native host integration, data flow, deployment and testing strategy |
| [Device compatibility](COMPATIBILITY.md) | Confirmed hardware and experimental protocol targets |
| [Native integration](native/INTEGRATION.md) | C++ API, host lifecycle and acceptance tests |
| [Development history](HISTORY.md) | Reconstructed release commits and source provenance |
| [Release automation](docs/RELEASING.md) | Build, verify, tag and publish distributable ZIPs |
| [Historical release notes](docs/RELEASE-NOTES.md) | Detailed implementation changes; historical instructions may be superseded |

## Native event bridge (optional)

With Visual Studio C++ Build Tools, CMake 3.20+ and a Windows SDK containing C++/WinRT headers:

```powershell
cmake -S native -B native-build -G "Visual Studio 17 2022" -A x64
cmake --build native-build --config Release
```

Output: `native-build\Release\MontereyBatteryEventBridge.lib`. Link it into the existing host using the integration guide. The bridge launches the C# engine without a console, uses device notifications plus a periodic fallback and needs no PowerShell or Task Scheduler during the intended runtime. Building the library alone does not start it.

## Platform and validation status

- Windows desktop is required; Bluetooth and HID access depend on device drivers and permissions. Docker is not part of the build or runtime requirements.
- The original v0.2.7 was built on Windows x64 with .NET SDK 9.0.321, CMake 3.31.6, MSVC 19.44 and SDK 10.0.26100.0. CLI fixtures, native static-library compilation and direct snapshot publication were confirmed.
- On 16 December 2026 the Git checkout built successfully with .NET SDK 10.0.405, including normal and ReadyToRun publishes, all fixtures, live system/GATT/PnP/Apple BLE readings and direct JSON publication. The v0.2.8 self-contained publish and fixtures also succeeded on Windows. The v0.2.9 packaging script and CI/release workflow are pending execution. ARM64, host linking, live event delivery and silent end-to-end operation remain unvalidated.
- AirPods BLE values are approximate and may require a user-confirmed binding. Apple AAP is experimental and needs an existing compatible transport; no driver is installed or bundled.
- Physical coverage is limited. Parser fixtures are not a substitute for hardware testing.

## Publishing and licensing

This repository's history was reconstructed from release archives, not from original developer commits. See [HISTORY.md](HISTORY.md). The repository does not yet include a project license. Before public redistribution, choose a license and verify third-party obligations, including the protocol references in the release notes. Do not commit raw device snapshots, bindings, diagnostic logs or personal Bluetooth identifiers.
