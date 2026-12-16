# Monterey Core: native battery bridge

This library must be owned once by the existing Monterey Core process. It is not a service, task, widget-specific worker, or standalone executable. Existing Core sources were not supplied; adapt the host glue to its actual lifecycle. No separate window is created.

## Build (Windows)

Install Visual Studio Build Tools with Desktop development with C++, CMake and a current Windows SDK containing C++/WinRT headers. From the package root:

```powershell
cmake -S native -B native-build -A x64
cmake --build native-build --config Release
```

Or add BatteryEventBridge.cpp and BatteryEventBridge.hpp to the existing MSVC project, set C++17, NOMINMAX, _WIN32_WINNT=0x0A00, and link cfgmgr32.lib and windowsapp.lib. If necessary use the Microsoft.Windows.CppWinRT package for the headers. Use matching architecture for Core. No need to install or change drivers.

## Host lifecycle example (adapt names and paths)

```cpp
#include "BatteryEventBridge.hpp"
#include <memory>

// One owner, managed on the Core host thread.
std::unique_ptr<monterey::BatteryEventBridge> batteries;

void StartBatterySubsystem(const std::filesystem::path& absoluteEnginePath) {
    if (batteries) return;
    monterey::BatteryEventBridge::Options options;
    options.engine = absoluteEnginePath;
    options.logitech = true;
    options.usbHeadsets = true;
    options.gamepads = true;
    options.vendorHeadsets = true;
    // Apple AAP remains off unless its transport is available and user enables it.
    batteries = std::make_unique<monterey::BatteryEventBridge>(options);
}

void BatteryHostMessage(UINT msg, WPARAM wParam) {
    if (batteries) batteries->OnHostMessage(msg, wParam);
}

void StopBatterySubsystem() { batteries.reset(); }
```

Call Start once when Core starts, not on resize, theme switch, or widget creation. Forward existing WM_POWERBROADCAST and WM_WTSSESSION_CHANGE messages; unlock requires the host to register its existing window with WTSRegisterSessionNotification(..., NOTIFY_FOR_THIS_SESSION) and unregister on teardown (link wtsapi32.lib if adding that host code). Resume requires delivery to the existing host window; if host does not receive these events, periodic fallback remains. Bluetooth and USB notification registration is internal and does not rely on that window. RequestRefresh() queues a debounced manual refresh. GetStatus() is a thread-safe copy; expose lastExitCode and subscription availability in Core diagnostics. A stopped watcher is reported and falls back to the timer, not silently reported as subscribed.

Read `%LOCALAPPDATA%\MontereyBatteryEngine\batteries.json` once per publication and distribute immutable data to all Batteries widgets. Use the existing Core file watcher if one exists, otherwise a directory watcher (`ReadDirectoryChangesW`, handle rename/replace) or a modest timer. Reader handles must allow deletion/sharing (`FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE`) so the atomic rename does not fail. Do not retain open file handles. Validate schemaVersion 2 and observedAt; ignore malformed data, mark stale snapshots as stale, represent unavailable readings as unknown, and do not invent exact percentages for coarse providers. Do not use the PowerShell scheduled task in parallel. Provider flags should be settings, not hardcoded across widgets.

## Acceptance on Windows

- Build C# and run fixtures; manually invoke `--publish-snapshot` twice and compare timestamps, then build this C++ library.
- Connect bridge to Core, remove old scheduled task; start Core and check fresh snapshot and `GetStatus().lastExitCode == 0`. Inspect Classic/LE/USB/HID availability flags.
- Plug/unplug USB and connect/disconnect a paired Bluetooth headset. Check snapshot changes promptly after debounce and scan (not a guarantee of instantaneous delivery). Unrelated advertisement/name updates should not trigger a scan.
- Trigger multiple events during a scan; never start simultaneous bridge scans. Verify timer fallback and ordinary battery level updates.
- Test sleep/resume, unlock, Core exit/restart, theme changes and multiple widgets. No visible console, no PowerShell or cmd in refresh execution. A child already running when Core stops may finish; no subsequent child is launched.
- Verify previous snapshot survives failed publication, read handles do not block replacement, and no new scheduled tasks or drivers are created.
- Sony Enhanced remains opt-in only. AAP is not mandatory. Report any missing readings honestly.

The original v0.2.7 C# and native static library were compiled successfully on a Windows x64 test machine. The managed Git checkout was subsequently rebuilt with .NET 10.0.405; the imported native library has not been rebuilt in that test. Linking into Core, live event delivery and silent runtime behavior have not been tested. Native integration requires the actual Core lifecycle glue and tests above. See [installation](../docs/INSTALLATION.md) and [dependencies](../docs/DEPENDENCIES.md).
