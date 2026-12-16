# Dependencies and supported environment

Applies to v0.2.7 source and its documentation-only Git updates. Requirements are taken from `BatteryEngine.csproj`, `Build.ps1`, `BuildReadyToRun.ps1`, `native/CMakeLists.txt` and the Windows APIs used in the source.

For automated developer setup, use [`Install-Dependencies.ps1`](../Install-Dependencies.ps1) as described in [Installation](INSTALLATION.md#automated-setup). WinGet is needed only for missing packages; it is not a runtime dependency. The helper targets Windows x64 and VS 2022 for the native build, which requires CMake 3.21+ for that generator.

## 1. Choose what you are installing

| Dependency | Run a prebuilt CLI | Build CLI from source | Build/integrate native bridge |
| --- | --- | --- | --- |
| Compatible Windows desktop (x64 tested) | Required | Required for supplied build/test workflow | Required |
| Matching .NET Runtime | Required | Included with matching SDK | Required for child CLI at runtime |
| .NET SDK | No | Required | Required only to build CLI |
| NuGet package restore / internet | No, if complete publish directory is supplied | Required on first restore unless packages already cached | No, for native library itself |
| Git | No | Optional (clone/version control) | Optional |
| Windows PowerShell | No | Used by provided build scripts | No at runtime; shell used for build commands |
| MSVC C++ compiler, linker and MSBuild | No | No | Required |
| CMake 3.20+ | No | No | Required for supplied CMake build; optional when adding source directly to host project |
| Windows SDK with C++/WinRT headers | OS APIs only | Managed Windows reference packs restored by .NET | Required for native build |
| Bluetooth adapter / drivers | For Bluetooth providers only | Not required for deterministic fixtures | For live Bluetooth tests |
| USB/HID devices / drivers | For corresponding providers only | Not required for deterministic fixtures | For live USB/HID tests |
| MagicAAP-compatible driver | Only for opt-in Apple AAP | No | Only for opt-in Apple AAP |
| Docker, WSL, Python, Node.js, database | No | No | No |

The managed target has a Windows platform version of `10.0.19041.0` (Windows 10 version 2004 API surface). This is a target/reference level, not a guarantee of OS support: use a currently serviced Windows release supported by the selected .NET Runtime. Windows 11 x64 is the recommended deployment platform. No macOS/Linux runtime port is included. Normal operation uses the current user's device access and does not request elevation; Windows or vendor drivers may deny particular queries. Installation of development tools may require elevation.

## 2. Managed toolchain

| Item | Declared / implemented | Windows validation |
| --- | --- | --- |
| .NET SDK | Build scripts accept major version >= 8; target follows the SDK selected by `dotnet --version` | 9.0.321 |
| Project default TFM | `net8.0-windows10.0.19041.0` | Original build scripts overrode it with `net9.0-windows10.0.19041.0` |
| Recommended new build SDK | .NET 10 LTS, current servicing patch | Not yet tested for this repository |
| Runtime | `Microsoft.NETCore.App`, matching target major and architecture | Framework-dependent .NET 9 x64 publish tested |
| NuGet package | `HidSharp` **2.6.4** | Declared in project; restored on original Windows build |
| Native OS APIs | WinRT Bluetooth/GATT/RFCOMM/Enumeration/Gaming.Input, Win32 PnP, System Power, XInput | Device dependent |

The single explicit package reference is [HidSharp 2.6.4](https://www.nuget.org/packages/HidSharp/2.6.4), used for supported HID interfaces. Managed WinRT reference assemblies and runtime-specific publish packs are resolved by the SDK/NuGet. The project does not declare a separate Windows App SDK, ASP.NET Core, WPF or WinForms requirement. The regular .NET Runtime is the intended runtime, not the SDK or ASP.NET runtime. Inspect `BatteryEngine.runtimeconfig.json` for the actual framework requirement of a distributed build.

`BuildReadyToRun.ps1` sets `SelfContained=false`, `PublishReadyToRun=true` and `PublishTrimmed=false`. ReadyToRun precompiles some managed code, but does **not** make an executable self-contained. Copy the entire publish directory, including DLLs, `.deps.json` and `.runtimeconfig.json`. A matching runtime must be available unless the release was explicitly built and validated as self-contained.

The scripts' major-version check is not a support policy. As of December 2026, .NET 8 and 9 are out of support; use a serviced .NET 10 LTS SDK for new distribution builds and validate it first. No `global.json` is present, so installing a newer SDK can change the target chosen by the scripts. A direct `dotnet build` without an override instead uses the project's default TFM. For reproducible releases, choose and record a supported SDK version and target; do not silently assume every future SDK is compatible. See [Microsoft support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) and [ReadyToRun documentation](https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run).

`win-x64` is the default ReadyToRun RID. The script also accepts `win-arm64`, but it executes its published test binary on the build host; that architecture must be runnable there. ARM64 operation, HID compatibility and Core linking are not validated.

## 3. Native toolchain (optional)

| Item | Requirement | Tested version |
| --- | --- | --- |
| Visual Studio / Build Tools | MSVC, Desktop development with C++ workload | Visual Studio 2022 Build Tools |
| MSVC | C++17 support | 19.44.35230.0 |
| CMake | >= 3.20 | 3.31.6-msvc6 |
| Windows SDK | Includes C++/WinRT headers and Win32 import libraries | 10.0.26100.0 |
| Target architecture | Must match the desktop host | x64 |
| Import libraries | `cfgmgr32.lib`, `windowsapp.lib` | CMake declares both |
| Optional host library | `wtsapi32.lib` if the host registers session notifications | Host integration pending |

The CMake target is `MontereyBatteryEventBridge`, a C++17 **static** library. Its host must link the matching dependencies (the CMake target exports the two required libraries) and use a compatible MSVC runtime configuration. The final host's runtime requirements depend on its own build options; if it uses the dynamic MSVC CRT, install the matching [Visual C++ Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist). Building the `.lib` does not install a runtime component or launch subscriptions. If C++/WinRT headers are missing, install the appropriate SDK or configure `Microsoft.Windows.CppWinRT` in the host project; it is not an explicit dependency of the supplied CMake build.

## 4. Optional hardware dependencies

| Provider family | Additional requirement |
| --- | --- |
| System power | A battery reported by Windows; no extra package |
| PnP / GATT BAS / Apple BLE / Fast Pair | Compatible Windows Bluetooth stack, accessible device data; pair devices where required |
| Windows Gaming Input / XInput | Supported game controller and OS driver |
| Logitech HID++ / USB headsets / Sony gamepad HID | Supported hardware and accessible matching HID collection; HidSharp already restored |
| Samsung RFCOMM / Sony MDR | Compatible headset firmware, service and accessible Bluetooth Classic connection |
| Apple AAP | Already installed, functioning compatible MagicAAP interface; optional and experimentally supported |

No vendor SDK is required by default, no custom kernel driver is shipped, and no unsigned driver is automatically installed. Do not weaken Secure Boot or driver-signature enforcement. AAP failure falls back to BLE when that provider can identify the device. Vendor clients can hold exclusive access to hardware; missing readings are legitimate results. See the [compatibility inventory](../COMPATIBILITY.md) for precise model/ID candidates.
