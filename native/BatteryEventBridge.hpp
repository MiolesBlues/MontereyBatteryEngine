#pragma once
#include <filesystem>
#include <memory>
#include <thread>
#include <chrono>
#include <windows.h>

namespace monterey {
// Own exactly one instance in Core, not in each widget. All public lifecycle
// operations must be called on the same host thread. No visible window is created.
class BatteryEventBridge final {
public:
    struct Options {
        std::filesystem::path engine; // absolute path to BatteryEngine.exe
        std::chrono::seconds interval{60};
        bool logitech{false}, usbHeadsets{false}, gamepads{false}, vendorHeadsets{false};
        bool appleAap{false};
    };
    struct Status {
        bool running{}, bluetoothClassic{}, bluetoothLE{}, usb{}, hid{};
        DWORD lastExitCode{ERROR_NOT_READY};
    };
    explicit BatteryEventBridge(Options options);
    ~BatteryEventBridge();
    BatteryEventBridge(const BatteryEventBridge&) = delete;
    BatteryEventBridge& operator=(const BatteryEventBridge&) = delete;
    void RequestRefresh();
    // Forward from the existing Core window procedure; do not create a new window.
    void OnHostMessage(UINT msg, WPARAM wParam);
    Status GetStatus() const;
private:
    struct State;
    std::shared_ptr<State> state_;
    std::thread worker_;
    static void Run(std::shared_ptr<State> state) noexcept;
};
}
