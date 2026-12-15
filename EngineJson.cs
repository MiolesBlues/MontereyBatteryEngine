using System.Text.Json;
using System.Text.Json.Serialization;
using Monterey.Batteries;

internal record Device(string Id,string Name,string Kind,bool? Connected,string Status,Reading? Reading,Reading[] Alternatives,string[]? Addresses=null,Guid? ContainerId=null,string DeviceClass="unknown",string DeviceClassSource="unknown",[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? BatteryLevel=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? BatteryLevelSource=null);
internal record AppleBinding(string Model,string Address);
internal record CacheKey(string Version,int Seconds,bool Adaptive,string? Model,string? AppleDevice,bool NoBle,bool NoGatt,bool Passive,bool ConnectedOnly,bool Smart,bool Hybrid,bool Logitech=false,bool UsbHeadsets=false,bool Gamepads=false,bool XInput=false,bool SamsungBuds=false,bool SonyHeadsets=false,bool AppleAap=false);
internal record ProviderPolicyReport(int GattSkipped,bool BleSkipped,bool FullDiscovery,string BleReason,bool EarlyBle=false);
internal record PerformanceReport(double WallMs,double CpuMs,double PeakWorkingSetMiB,double WorkingSetMiB,double PrivateMiB,string ScanMode,int ScanSeconds,long Packets,long DecodedPackets,int UniqueAds,int GattRequested,int GattIncomplete,Dictionary<string,double> PhasesMs,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ProviderPolicyReport? ProviderPolicy=null);
internal record EngineSnapshot(int SchemaVersion,DateTimeOffset ObservedAt,List<Device> Devices,string[] Diagnostics,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PerformanceReport? Performance=null);

[JsonSourceGenerationOptions(PropertyNamingPolicy=JsonKnownNamingPolicy.CamelCase,WriteIndented=true)]
[JsonSerializable(typeof(EngineSnapshot))]
[JsonSerializable(typeof(AppleBinding))]
[JsonSerializable(typeof(CacheKey))]
[JsonSerializable(typeof(ProviderState))]
internal partial class EngineJson : JsonSerializerContext
{
    public static void SelfTest(){
        var reading=new Reading("apple-ble",new[]{new Cell("main",10,null,10)},"user-model-binding-unverified","202D");
        var snapshot=new EngineSnapshot(2,global::System.DateTimeOffset.UnixEpoch,new(){new("test","AirPods Max","bluetooth",true,"estimated-identity",reading,Array.Empty<Reading>(),DeviceClass:"headphones",DeviceClassSource:"apple-model")},Array.Empty<string>());
        var raw=JsonSerializer.Serialize(snapshot,Default.EngineSnapshot);
        using var doc=JsonDocument.Parse(raw);
        var root=doc.RootElement;
        var device=root.GetProperty("devices")[0];
        if(root.GetProperty("schemaVersion").GetInt32()!=2||device.GetProperty("deviceClass").GetString()!="headphones"||device.GetProperty("deviceClassSource").GetString()!="apple-model"||root.TryGetProperty("performance",out _)||device.GetProperty("addresses").ValueKind!=JsonValueKind.Null||device.GetProperty("reading").GetProperty("cells")[0].GetProperty("step").GetInt32()!=10||device.GetProperty("reading").GetProperty("cells")[0].GetProperty("charging").ValueKind!=JsonValueKind.Null)throw new Exception("JSON schema fixture failed");
        var perf=new PerformanceReport(100,50,60,55,18,"passive-adaptive",5,10,1,1,1,0,new(){{"ble",100}});
        using var profiled=JsonDocument.Parse(JsonSerializer.Serialize(snapshot with {Performance=perf},Default.EngineSnapshot));
        if(profiled.RootElement.GetProperty("performance").GetProperty("phasesMs").GetProperty("ble").GetDouble()!=100)throw new Exception("JSON profiling fixture failed");
    }
}
