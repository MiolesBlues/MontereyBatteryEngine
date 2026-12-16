# Installation and setup (Windows)

Choose one path: **run a prebuilt CLI**, **build the CLI**, or **build and integrate the native bridge**. CMake and Visual Studio are not required to simply run or build the managed CLI.

## 1. Run a prebuilt release

The release workflow prepares complete Windows x64 ZIPs. See [GitHub Releases](https://github.com/MiolesBlues/MontereyBatteryEngine/releases) for published assets when available; the source tree does not contain binaries. See [release automation](RELEASING.md) for asset names and SHA-256 verification.

1. Download the self-contained ZIP (recommended), or the framework-dependent ZIP if .NET 10 Runtime is already installed. Download `SHA256SUMS.txt` and verify the chosen ZIP before extraction.
2. Install the matching serviced .NET Runtime from [Microsoft](https://dotnet.microsoft.com/download/dotnet), unless the artifact is explicitly self-contained. Check its `BatteryEngine.runtimeconfig.json` for the target framework; match the architecture too.
3. Extract the entire directory to a stable location, for example `%LOCALAPPDATA%\Monterey\BatteryEngine`. Keep the executable, DLLs and JSON manifests together.
4. Open PowerShell in that directory and run:

```powershell
.\BatteryEngine.exe --self-test
.\BatteryEngine.exe --hybrid --connected-only
```

The first command verifies deterministic fixtures; the second reads live data. Neither creates a scheduled task. An ordinary CLI invocation can open a console when launched outside a terminal; the native host is responsible for silent background execution.

## 2. Build from source

### Automated setup

From the repository root in 64-bit Windows PowerShell on Windows x64:

```powershell
# Install/check managed build prerequisites only
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-Dependencies.ps1

# Install/check managed and native prerequisites, then build both
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-Dependencies.ps1 -Native -Build
```

The script uses WinGet only when missing tools need installation. It defaults to .NET 10 SDK, detects VS 2022 MSVC and a compatible Windows SDK when `-Native` is selected, and finds bundled CMake before considering a standalone install (3.21+ for the VS 2022 generator). It adds missing C++ components to an existing VS 2022 instance or installs Build Tools if none exists. Installer dialogs, administrator approval, internet access and a reboot may be required. Rerun after completing a requested restart. The script reuses an installed stable .NET 10 SDK; older SDKs may remain installed but are not used to build this version. No SDK is uninstalled. SDK selection follows `global.json`.

`-Build` runs the existing ReadyToRun publish and fixtures (including NuGet restore), and with `-Native` also configures and builds the C++ static library. The script locates CMake by full executable path, without permanently changing PATH. It does not install MagicAAP, create scheduled tasks, start a service, change security policies globally or integrate the bridge into a host. The helper is an unvalidated Windows installer as of this documentation update; the manual steps below remain available.

### Install tools

- Install Git for Windows if cloning a Git repository: [git-scm.com/download/win](https://git-scm.com/download/win).
- Install a serviced [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (SDK 10.0.405 validated on Windows). See [dependency details](DEPENDENCIES.md) for support and target selection.
- Use Windows PowerShell 5.1 or a compatible Windows shell. The commands below explicitly invoke Windows PowerShell for the provided scripts.

Check the installed tools from a fresh terminal:

```powershell
git --version       # only if using Git
dotnet --list-sdks
dotnet --list-runtimes
dotnet --version
```

If using the local repository archive, extract it, including its hidden `.git` directory, and `Set-Location` to the extracted root. For a remote checkout, replace the example URL with the actual repository URL:

```powershell
git clone https://github.com/YOUR-USERNAME/MontereyBatteryEngine.git
Set-Location .\MontereyBatteryEngine
```

Confirm that `BatteryEngine.csproj`, `BuildReadyToRun.ps1` and `native\CMakeLists.txt` are present. No `git init` is needed for either checkout method.

### Publish and verify

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1
```

The script selects .NET 10 via `global.json`, restores packages, publishes Release to `publish-r2r\` and runs `--self-test`. It stops on restore, publish or fixture failure. Internet access or a populated NuGet cache is needed for restore. ExecutionPolicy Bypass applies to this process only; use it for trusted scripts, not as a global security-policy change. Group Policy can still prevent script execution.

To build the non-ReadyToRun alternative:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```

Output: `publish\`. To build an optional self-contained package, run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BuildReadyToRun.ps1 -SelfContained
```

Output: `publish-self-contained-win-x64\`. This option bundles the runtime. v0.2.8 self-contained publication and built-in fixtures passed on Windows; physical self-contained operation still needs testing. The following examples use the framework-dependent ReadyToRun directory.

```powershell
.\publish-r2r\BatteryEngine.exe --help
.\publish-r2r\BatteryEngine.exe --self-test
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --profile
```

A fixture pass proves deterministic test cases pass, not that every vendor device works. Enable hardware-specific providers as needed; see [CLI flags](CLI.md).

### Verify shared JSON publication

```powershell
.\publish-r2r\BatteryEngine.exe --hybrid --connected-only --publish-snapshot
$LASTEXITCODE
$p = Join-Path $env:LOCALAPPDATA 'MontereyBatteryEngine\batteries.json'
Get-Item $p | Select-Object Name, LastWriteTime, Length
$s = Get-Content $p -Raw | ConvertFrom-Json
$s | Select-Object schemaVersion, observedAt
$s.devices | Select-Object name, connected, status, deviceClass
```

Expected: exit code 0, `schemaVersion` 2 and a fresh `observedAt` timestamp. Repeat after reconnecting a device to check live publication. An empty `reading` is not a zero-percent reading. Do not publish this JSON publicly; it can contain device names, hardware addresses and persistent IDs.

## 3. Optional native C++ integration

Only follow this section if you are building Monterey Core or another Windows desktop host.

In [Visual Studio Installer](https://visualstudio.microsoft.com/downloads/), install **Build Tools for Visual Studio** with **Desktop development with C++**. Include MSVC x64/x86 build tools, C++ CMake tools for Windows and a Windows SDK with C++/WinRT headers. The original build used VS 2022 and SDK 10.0.26100.0. Full Visual Studio IDE is not required. Standalone CMake 3.20+ is also suitable.

Check `cmake --version`. If CMake is installed in VS but missing from PATH, use the actual executable found by `vswhere`:

```powershell
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$cmakeExe = Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
if (-not (Test-Path -LiteralPath $cmakeExe -PathType Leaf)) {
    throw 'Bundled CMake not found. Install the C++ CMake tools or use standalone CMake.'
}
& $cmakeExe --version
$env:Path = "$(Split-Path -Parent $cmakeExe);$env:Path"
```

PATH must contain the **directory**, not the executable itself. This example changes only the current shell. If `vswhere` or the VC workload is missing, use Visual Studio Installer first. Standalone CMake users can use the existing `cmake` command instead.

From the repository root, for the validated VS 2022 generator:

```powershell
cmake -S native -B native-build -G "Visual Studio 17 2022" -A x64
cmake --build native-build --config Release
Get-Item .\native-build\Release\MontereyBatteryEventBridge.lib
```

For other MSVC versions select an installed Visual Studio generator using `cmake --help`; matching host architecture and C++ runtime configuration are necessary. If switching generator or architecture, use a fresh build directory.

The output is a static library, not an EXE. Follow [native/INTEGRATION.md](../native/INTEGRATION.md) to link it to a host. Place the full managed publish directory in a permanent installation location and pass its absolute `BatteryEngine.exe` path to the bridge. Do not run the legacy scheduled task and bridge concurrently. Until the host is linked and running, no automatic updates are provided by this library.

## 4. Upgrade, rollback and uninstall

- Stop the host before replacing its binaries. Preserve the user data directory during upgrades; copy the complete new publish directory, then run fixtures and a live scan. Use a separate directory for an older release if rolling back.
- If a legacy v0.2.6 scheduled refresh was installed, remove it before using the bridge (run from a trusted checkout):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\BatteryRefreshTask.ps1 -Action Remove
Get-ScheduledTask -TaskName 'MontereyBatteryRefresh-*' -ErrorAction SilentlyContinue
```

- To uninstall a standalone CLI, stop any host that launches it, remove any old task, then delete the installed application directory. For an integrated host, remove/disable the subsystem through the host's own uninstaller or configuration. There is no separate runtime installer or service.
- User data lives under `%LOCALAPPDATA%\MontereyBatteryEngine`. Leave it intact to preserve bindings and provider history; remove that directory only if you explicitly want to erase these settings and cached data and all writers have stopped. Never remove lock files while scans are active. No driver is removed by these steps.

## 5. Troubleshooting

| Symptom | Action |
| --- | --- |
| `dotnet` not recognized | Install SDK (build) or Runtime (run), reopen shell, check PATH and `dotnet --list-sdks` / `--list-runtimes`. |
| Application asks for a missing framework | Match the runtime listed in `BatteryEngine.runtimeconfig.json`; installing a newer major alone may not satisfy it. |
| `cmake` not recognized | Use standalone CMake or the VS-bundled executable above. CMake is not needed for CLI. |
| No Visual Studio generator / `cl.exe` | Add Desktop development with C++ workload and use a matching generator. |
| `winrt/Windows.*.h` missing | Install Windows SDK with C++/WinRT headers and reconfigure CMake. |
| Script is not digitally signed | Use the process-only invocation shown above for trusted local scripts; respect administrator policy. |
| No console output with `--publish-snapshot` | Expected on success. Check `$LASTEXITCODE`, file timestamp and JSON. |
| Exit code 3 | Another scan or publication writer owns a lock; retry after completion. Do not delete the lock file during use. |
| Stale snapshot | Verify publisher exit code, the current user/path, file sharing and host startup. A built `.lib` is not a running host. |
| No Bluetooth battery | Pair/connect and wake the device, enable its provider, inspect diagnostics, confirm compatibility. A detected device can legitimately lack battery data. |
| AAP interface absent | Keep using BLE. No additional driver is required for baseline operation. |
| DualSense battery unavailable | Wake controller; passive mode may not provide full reports. See [CLI diagnostics](CLI.md) before optionally using Enhanced Mode. |

For further debugging, capture `--profile` and relevant trace output locally, sanitize personal identifiers and attach only the minimum needed to a bug report.
