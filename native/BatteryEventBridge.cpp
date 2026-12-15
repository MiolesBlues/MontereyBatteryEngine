#ifndef NOMINMAX
#define NOMINMAX
#endif
#include "BatteryEventBridge.hpp"
#include <cfgmgr32.h>
#include <wtsapi32.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Devices.Enumeration.h>
#include <winrt/Windows.Devices.Bluetooth.h>
#include <algorithm>
#include <condition_variable>
#include <map>
#include <mutex>
#include <optional>
#include <stdexcept>
#include <vector>

namespace monterey {
using namespace std::chrono_literals;
using Clock = std::chrono::steady_clock;
using namespace winrt;
using namespace Windows::Devices::Enumeration;
using namespace Windows::Devices::Bluetooth;
namespace {
constexpr wchar_t ConnectedProperty[] = L"System.Devices.Aep.IsConnected";
constexpr GUID UsbInterface{0xa5dcbf10,0x6530,0x11d2,{0x90,0x1f,0x00,0xc0,0x4f,0xb9,0x51,0xed}};
constexpr GUID HidInterface{0x4d1e55b2,0xf16f,0x11cf,{0x88,0xcb,0x00,0x11,0x11,0x00,0x00,0x30}};
struct Handle {
    HANDLE h{};
    ~Handle(){if(h && h!=INVALID_HANDLE_VALUE) CloseHandle(h);}
    Handle()=default; explicit Handle(HANDLE value):h(value){}
    Handle(const Handle&)=delete; Handle& operator=(const Handle&)=delete;
};
struct Registration {
    HCMNOTIFICATION h{};
    ~Registration(){if(h) CM_Unregister_Notification(h);}
};
std::optional<bool> Connection(Windows::Foundation::Collections::IMapView<hstring,Windows::Foundation::IInspectable> const& props){
    if(!props.HasKey(ConnectedProperty)) return {};
    auto property=props.Lookup(ConnectedProperty).try_as<Windows::Foundation::IPropertyValue>();
    if(!property || property.Type()!=Windows::Foundation::PropertyType::Boolean) return {};
    return property.GetBoolean();
}
}
struct BatteryEventBridge::State {
    explicit State(Options o):options(std::move(o)),stop(CreateEventW(nullptr,TRUE,FALSE,nullptr)){
        if(!stop.h) throw std::runtime_error("Cannot create battery stop event");
    }
    Options options;
    Handle stop;
    mutable std::mutex mutex;
    std::condition_variable cv;
    bool stopping{}, pending{true};
    Clock::time_point first{Clock::now()}, due{first};
    Status status;
    struct Inventory { bool ready{}; std::map<hstring,bool> connected; } inventory[2];
    void SignalLocked(){
        if(stopping) return;
        auto now=Clock::now();
        if(!pending){pending=true;first=now;}
        due=std::min(now+1500ms,first+5s);
        cv.notify_one();
    }
    void Signal(){std::lock_guard lock(mutex);SignalLocked();}
    void Update(int which,hstring const& id,std::optional<bool> connected,bool removed=false){
        std::lock_guard lock(mutex);
        if(stopping) return;
        auto& inv=inventory[which];
        auto it=inv.connected.find(id);
        if(removed){if(it!=inv.connected.end()){bool wasConnected=it->second;inv.connected.erase(it);if(inv.ready&&wasConnected)SignalLocked();}return;}
        if(!connected) return;
        bool changed=it==inv.connected.end()?*connected:it->second!=*connected;
        inv.connected[id]=*connected;
        if(inv.ready&&changed) SignalLocked();
    }
    static DWORD CALLBACK Notify(HCMNOTIFICATION, PVOID context, CM_NOTIFY_ACTION action, PCM_NOTIFY_EVENT_DATA, DWORD) noexcept {
        if(action==CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL||action==CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL){try{static_cast<State*>(context)->Signal();}catch(...) {}}
        return ERROR_SUCCESS;
    }
    bool Register(Registration& r,GUID const& guid){
        CM_NOTIFY_FILTER f{};f.cbSize=sizeof(f);f.FilterType=CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE;f.u.DeviceInterface.ClassGuid=guid;
        return CM_Register_Notification(&f,this,Notify,&r.h)==CR_SUCCESS;
    }
    DWORD Refresh(){
        auto exe=options.engine.wstring();
        std::wstring cmd=L"\""+exe+L"\" --hybrid --connected-only --publish-snapshot";
        if(options.logitech)cmd+=L" --logitech";
        if(options.usbHeadsets)cmd+=L" --usb-headsets";
        if(options.gamepads)cmd+=L" --gamepads";
        if(options.vendorHeadsets)cmd+=L" --vendor-headsets";
        if(options.appleAap)cmd+=L" --apple-aap";
        // Never activate Sony enhanced mode automatically. No shell is involved.
        STARTUPINFOW si{};si.cb=sizeof(si);PROCESS_INFORMATION pi{};
        auto dir=options.engine.parent_path().wstring();
        if(!CreateProcessW(exe.c_str(),cmd.data(),nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,dir.c_str(),&si,&pi)) return GetLastError();
        Handle process(pi.hProcess), thread(pi.hThread);
        HANDLE waits[]={process.h,stop.h};
        auto wait=WaitForMultipleObjects(2,waits,FALSE,120000);
        if(wait==WAIT_OBJECT_0){DWORD exitCode{};return GetExitCodeProcess(process.h,&exitCode)?exitCode:GetLastError();}
        if(wait==WAIT_OBJECT_0+1) return ERROR_CANCELLED; // in-flight child may finish, no new children on shutdown
        // The child is ours. Stop a hung refresh rather than starting overlapping children.
        if(wait==WAIT_TIMEOUT){TerminateProcess(process.h,ERROR_TIMEOUT);WaitForSingleObject(process.h,5000);return ERROR_TIMEOUT;}
        return GetLastError();
    }
};
BatteryEventBridge::BatteryEventBridge(Options options){
    if(!options.engine.is_absolute()||!std::filesystem::is_regular_file(options.engine)) throw std::invalid_argument("Absolute BatteryEngine.exe path required");
    if(options.interval<15s) throw std::invalid_argument("Refresh interval must be >=15 seconds");
    state_=std::make_shared<State>(std::move(options));worker_=std::thread(&BatteryEventBridge::Run,state_);
}
BatteryEventBridge::~BatteryEventBridge(){
    {std::lock_guard lock(state_->mutex);state_->stopping=true;}
    SetEvent(state_->stop.h);state_->cv.notify_all();if(worker_.joinable())worker_.join();
}
void BatteryEventBridge::RequestRefresh(){state_->Signal();}
void BatteryEventBridge::OnHostMessage(UINT msg, WPARAM wParam){
    if((msg==WM_POWERBROADCAST&&(wParam==PBT_APMRESUMEAUTOMATIC||wParam==PBT_APMRESUMESUSPEND))||(msg==WM_WTSSESSION_CHANGE&&wParam==WTS_SESSION_UNLOCK))RequestRefresh();
}
BatteryEventBridge::Status BatteryEventBridge::GetStatus() const {std::lock_guard lock(state_->mutex);return state_->status;}
void BatteryEventBridge::Run(std::shared_ptr<State> s) noexcept {
    bool apartment=false;
    try{init_apartment(apartment_type::multi_threaded);apartment=true;}catch(...){}
    {
        Registration usb,hid;
        DeviceWatcher watchers[2]{nullptr,nullptr};
        try{
            auto u=s->Register(usb,UsbInterface),h=s->Register(hid,HidInterface);
            {std::lock_guard lock(s->mutex);s->status.usb=u;s->status.hid=h;s->status.running=true;}
            if(apartment) for(int i=0;i<2;++i){
                try{
                    auto selector=i==0?BluetoothDevice::GetDeviceSelectorFromPairingState(true):BluetoothLEDevice::GetDeviceSelectorFromPairingState(true);
                    auto props=single_threaded_vector<hstring>({hstring(ConnectedProperty)});
                    auto w=DeviceInformation::CreateWatcher(selector,props,DeviceInformationKind::AssociationEndpoint);
                    std::weak_ptr<State> weak=s;
                    w.Added([weak,i](auto const&,DeviceInformation const& d){try{if(auto a=weak.lock())a->Update(i,d.Id(),Connection(d.Properties()));}catch(...) {}});
                    w.Updated([weak,i](auto const&,DeviceInformationUpdate const& d){try{if(auto a=weak.lock())a->Update(i,d.Id(),Connection(d.Properties()));}catch(...) {}});
                    w.Removed([weak,i](auto const&,DeviceInformationUpdate const& d){try{if(auto a=weak.lock())a->Update(i,d.Id(),{},true);}catch(...) {}});
                    w.EnumerationCompleted([weak,i](auto const&,auto const&){try{if(auto a=weak.lock()){std::lock_guard l(a->mutex);a->inventory[i].ready=true;a->SignalLocked();}}catch(...) {}});
                    w.Stopped([weak,i](auto const&,auto const&){try{if(auto a=weak.lock()){std::lock_guard l(a->mutex);(i==0?a->status.bluetoothClassic:a->status.bluetoothLE)=false;}}catch(...) {}});
                    watchers[i]=w;
                    {std::lock_guard l(s->mutex);(i==0?s->status.bluetoothClassic:s->status.bluetoothLE)=true;}
                    w.Start();
                }catch(...){std::lock_guard l(s->mutex);(i==0?s->status.bluetoothClassic:s->status.bluetoothLE)=false;}
            }
            auto next=Clock::now();
            std::unique_lock lock(s->mutex);
            while(!s->stopping){
                auto now=Clock::now();
                auto wake=s->pending?std::min(next,s->due):next;
                if(now<wake){s->cv.wait_until(lock,wake);continue;}
                s->pending=false;lock.unlock();
                DWORD result=ERROR_GEN_FAILURE;
                try{result=s->Refresh();}catch(...){}
                lock.lock();s->status.lastExitCode=result;next=Clock::now()+s->options.interval;
            }
        }catch(...){std::lock_guard l(s->mutex);s->status.lastExitCode=ERROR_GEN_FAILURE;}
        for(auto& w:watchers){try{if(w&&(w.Status()==DeviceWatcherStatus::Started||w.Status()==DeviceWatcherStatus::EnumerationCompleted))w.Stop();}catch(...) {}}
        {std::lock_guard l(s->mutex);s->status.running=false;s->status.bluetoothClassic=false;s->status.bluetoothLE=false;s->status.usb=false;s->status.hid=false;}
    }
    if(apartment)uninit_apartment();
}
}
