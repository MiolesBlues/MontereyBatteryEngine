# Architecture and deployment decision

## Data flow

```mermaid
flowchart TD
  A[Windows power / Bluetooth / HID / controller APIs] --> B[BatteryEngine.exe - C#]
  C[Desktop host - optional C++ Event Bridge] -->|CreateProcessW / CREATE_NO_WINDOW| B
  D[Classic + LE DeviceWatcher / USB + HID notifications] --> C
  E[Host resume / unlock / periodic timer] --> C
  B --> F[Provider selection / identity merge / schema v2]
  F --> G[Atomic batteries.json publication]
  G --> H[Shared host battery state]
  H --> I[Widget instances]
```

The CLI can also be run manually, with JSON on stdout. `--publish-snapshot` is a live acquisition with serialized atomic publication. In the native design, the existing host owns one bridge instance, not one instance per widget. Its worker coalesces events (1.5 s debounce, 5 s cap), requests periodic scans (60 s default, minimum configurable interval 15 s) and starts a console-free child process. Actual event delivery can be delayed or unavailable, and a stopped watcher is not automatically restarted in v0.2.7. The timer is the fallback. On host shutdown an in-flight child may finish; no subsequent child should be launched by that bridge. See [integration guide](../native/INTEGRATION.md) for lifecycle and acceptance tests.

The bridge is a static library and has no independent runtime until a host links it. The intended integrated workflow has no PowerShell, task or extra permanent executable. The C# engine remains a finite child process. The host should validate snapshots, distinguish stale/missing data and share one state across all widgets.

## ADR-001: Native Windows deployment, no Docker

**Status:** accepted for the current design (documentation decision; no code or packaging changes).

**Context:** The engine is not an HTTP service. Its job is to inspect the actual Windows user's batteries, paired Bluetooth inventory and connected HID devices. It also participates in the host desktop lifecycle and writes to that user's local application data directory.

**Decision:** Run the engine and event bridge natively on Windows. Do not require Docker Desktop, WSL, container images or device forwarding for installation, compilation or normal operation.

**Reasons:**

- Linux containers cannot directly run these Windows-specific WinRT/Win32 providers against the Windows host. Passing a USB device to a Linux container would not supply the Windows paired-device inventory, Windows power APIs or desktop session notifications.
- Microsoft's documented Windows container device sharing is limited to specific device interface classes in process-isolated containers. The documented list does not include general Bluetooth/HID battery access; unsupported classes can behave unpredictably. Hyper-V isolated Windows containers do not support this device sharing mechanism.
- Docker Desktop USB/IP can expose selected devices but adds forwarding configuration and does not guarantee every USB device works. It is not a substitute for the engine's full Windows host integration.
- Native deployment needs only the matching .NET runtime, existing OS drivers and the host where the bridge is used. Containers would add another runtime and operational complexity without solving a current dependency problem.

**Consequences:** Build and test on Windows. Use ordinary source-control and package tooling to reproduce the build. A future Linux container could run extracted, platform-neutral parser tests or a separate mock-data service, but that is not the current engine and would not certify physical hardware support.

References: [Microsoft: Devices in containers on Windows](https://learn.microsoft.com/en-us/virtualization/windowscontainers/deploy-containers/hardware-devices-in-containers); [Docker: USB/IP](https://docs.docker.com/desktop/features/usbip/).

## Recommended future release workflow

1. Choose and pin a serviced .NET SDK/target and a Windows MSVC build environment. The current repository does not pin an SDK with `global.json`.
2. Add a Windows GitHub Actions workflow for managed build, `--self-test` and native static-library compilation. Publish complete CLI output as a build artifact. This is a recommendation, not an installed CI workflow.
3. Decide whether to distribute framework-dependent ZIPs or a separately tested self-contained Windows x64 release. Record runtime requirements and checksums. No installer is included today.
4. Validate hardware and desktop behavior on a physical Windows machine. Hosted CI may exercise compilation and deterministic fixtures, but cannot demonstrate real paired Bluetooth/HID access, sleep/resume or widget behavior on a user's PC.
5. Review project licensing and third-party obligations before public redistribution; do not publish personal device data.
