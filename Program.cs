using System.Diagnostics;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Gaming.Input;
using Windows.Storage.Streams;
using Monterey.Batteries;

static class Program
{
    record Endpoint(string Id,string Name,string Address,bool LE,bool? Connected,Guid? ContainerId,string[]? Categories=null);
    record Advertisement(string Address,Reading Reading,DateTimeOffset At);
    record GattResult(Reading? Reading,bool Absent=false);
    record PhysicalGroup(string Key,string[] Addresses,bool? Connected);
    record ScanPlan(string[] Targets,string[] KnownAddresses,string? BoundAddress,string? BoundModel,bool FullDiscovery=false);
    // Cold/periodic discovery must retain the full window even if early packets match.
    static bool CanFinishScan(ScanPlan plan,Advertisement[] ads)=>!plan.FullDiscovery&&ScanSatisfied(plan,ads);
    static bool HasConnectedBinding(IEnumerable<Endpoint> endpoints,string? address)=>address!=null&&endpoints.Any(e=>e.Connected==true&&e.Address==address);
    static bool ScanSatisfied(ScanPlan plan,Advertisement[] ads){
        var known=plan.KnownAddresses.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var target in plan.Targets){
            if(ads.Any(a=>a.Address==target))continue;
            if(target==plan.BoundAddress && plan.BoundModel!=null && ads.Count(a=>a.Reading.Source=="apple-ble" && a.Reading.Model==plan.BoundModel && !known.Contains(a.Address))==1)continue;
            return false;
        }
        return true;
    }
    static void AdaptiveSelfTest(){
        var plan=new ScanPlan(new[]{"ABCDEF123456"},new[]{"ABCDEF123456"},"ABCDEF123456","202D");
        var r=new Reading("apple-ble",new[]{new Cell("main",20,null,10)},"advertisement","202D");
        Advertisement A(string addr)=>new(addr,r,DateTimeOffset.UtcNow);
        if(ScanSatisfied(plan,Array.Empty<Advertisement>()) || !ScanSatisfied(plan,new[]{A("112233445566")}) || ScanSatisfied(plan,new[]{A("112233445566"),A("112233445577")}) || !ScanSatisfied(plan,new[]{A("ABCDEF123456")}))throw new Exception("Adaptive scan fixture failed");
        if(!CanFinishScan(plan,new[]{A("112233445566")}) || CanFinishScan(plan with {FullDiscovery=true},new[]{A("112233445566")}))throw new Exception("Hybrid full discovery fixture failed");
        var ep=new Endpoint("id","Headphones","ABCDEF123456",false,true,null);
        if(!HasConnectedBinding(new[]{ep},plan.BoundAddress)||HasConnectedBinding(new[]{ep with {Connected=false}},plan.BoundAddress)||HasConnectedBinding(new[]{ep with {Connected=null}},plan.BoundAddress)||HasConnectedBinding(new[]{ep},"112233445566")||HasConnectedBinding(new[]{ep},null))throw new Exception("Hybrid early scan fixture failed");
    }
    static string BindingPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MontereyBatteryEngine","apple-binding.json");
    static bool ValidBinding(AppleBinding? b) => b!=null && b.Model!=null && Regex.IsMatch(b.Model,"^[0-9A-F]{4}$") && b.Address!=null && Address(b.Address)==b.Address;
    static AppleBinding? LoadBinding(){
        if(!File.Exists(BindingPath))return null;
        try{var b=JsonSerializer.Deserialize(File.ReadAllText(BindingPath),EngineJson.Default.AppleBinding);if(!ValidBinding(b))throw new FormatException("Invalid model or address");return b;}
        catch(Exception e){errors.Enqueue($"Apple binding ignored: {e.Message}");return null;}
    }
    static void SaveBinding(AppleBinding b){
        Directory.CreateDirectory(Path.GetDirectoryName(BindingPath)!);
        var temp=BindingPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(b,EngineJson.Default.AppleBinding));File.Move(temp,BindingPath,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void BindingSelfTest(){
        var b=new AppleBinding("202D","020000000001");
        if(!ValidBinding(b)||JsonSerializer.Deserialize(JsonSerializer.Serialize(b,EngineJson.Default.AppleBinding),EngineJson.Default.AppleBinding)!=b||ValidBinding(new AppleBinding("XYZ","020000000001"))||ValidBinding(new AppleBinding("202D","invalid")))throw new Exception("Binding fixture failed");
    }
    static readonly ConcurrentQueue<string> errors=new();
    static string? Address(string? x){if(x==null)return null;var a=x.Replace(":","").Replace("-","").ToUpperInvariant();return Regex.IsMatch(a,"^[0-9A-F]{12}$")?a:null;}
    static byte[] Bytes(IBuffer b){using var r=DataReader.FromBuffer(b);var a=new byte[r.UnconsumedBufferLength];r.ReadBytes(a);return a;}
    static async Task<List<Endpoint>> Endpoints(bool le)
    {
        try{
            string selector=le?BluetoothLEDevice.GetDeviceSelectorFromPairingState(true):BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            string[] props={"System.Devices.Aep.DeviceAddress","System.Devices.Aep.IsConnected","System.Devices.Aep.ContainerId","System.Devices.Aep.Category"};
            var all=await DeviceInformation.FindAllAsync(selector,props,DeviceInformationKind.AssociationEndpoint);
            var list=new List<Endpoint>();
            foreach(var d in all){d.Properties.TryGetValue(props[0],out var a);d.Properties.TryGetValue(props[1],out var c);d.Properties.TryGetValue(props[2],out var cid);d.Properties.TryGetValue(props[3],out var cat);var addr=Address(a as string);if(addr!=null)list.Add(new(d.Id,d.Name,addr,le,c is bool b?b:null,Identity.Parse(cid),cat as string[]));}
            return list;
        }catch(Exception e){errors.Enqueue($"inventory {(le?"LE":"classic")}: {e.Message}");return new();}
    }
    static async Task<GattResult> Gatt(Endpoint ep,bool verifyAbsence)
    {
        try{
            using var dev=await BluetoothLEDevice.FromIdAsync(ep.Id);
            if(dev==null || dev.ConnectionStatus!=BluetoothConnectionStatus.Connected)return new(null);
            var services=await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery,BluetoothCacheMode.Cached);
            if(services.Status!=GattCommunicationStatus.Success)return new(null);
            // Only a successful uncached discovery with no BAS is negative evidence.
            if(services.Services.Count==0 && verifyAbsence){
                services=await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery,BluetoothCacheMode.Uncached);
                if(services.Status!=GattCommunicationStatus.Success)return new(null);
                if(services.Services.Count==0)return new(null,true);
            }
            var cells=new List<Cell>();int count=0;
            try{
                foreach(var svc in services.Services){
                    var chars=await svc.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel,BluetoothCacheMode.Cached);
                    if(chars.Status!=GattCommunicationStatus.Success)continue;
                    foreach(var ch in chars.Characteristics){
                        var r=await ch.ReadValueAsync(BluetoothCacheMode.Uncached);
                        if(r.Status!=GattCommunicationStatus.Success)continue;
                        var b=Bytes(r.Value);if(b.Length==1 && b[0]<=100)cells.Add(new($"battery-{++count}",b[0],null,1));
                    }
                }
            }finally{foreach(var svc in services.Services)svc.Dispose();}
            if(cells.Count==1)cells[0]=cells[0] with {Part="main"};
            return new(cells.Count>0?new Reading("gatt-bas",cells.ToArray(),"paired-address"):null);
        }catch(Exception e){errors.Enqueue($"GATT {ep.Name}: {e.Message}");return new(null);}
    }
    static async Task<Advertisement[]> Scan(int seconds,bool passive,Perf? perf,Task<ScanPlan>? planTask)
    {
        var found=new ConcurrentDictionary<string,Advertisement>();
        var watcher=new BluetoothLEAdvertisementWatcher{ScanningMode=passive?BluetoothLEScanningMode.Passive:BluetoothLEScanningMode.Active};
        void Save(ulong addr,Reading? reading){if(reading==null)return;if(perf!=null)Interlocked.Increment(ref perf.Decoded);string address=$"{addr:X12}";found[$"{address}:{reading.Source}:{reading.Model}"]=new(address,reading,DateTimeOffset.UtcNow);}
        void Receive(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementReceivedEventArgs e){try{
            if(perf!=null)Interlocked.Increment(ref perf.Packets);
            foreach(var m in e.Advertisement.ManufacturerData)if(m.CompanyId==0x004C)Save(e.BluetoothAddress,Protocol.Apple(Bytes(m.Data)));
            foreach(var s in e.Advertisement.DataSections)if(s.DataType==0x16)Save(e.BluetoothAddress,Protocol.FastPair(Bytes(s.Data)));
        }catch(Exception ex){errors.Enqueue($"BLE packet: {ex.Message}");}}
        void Stopped(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementWatcherStoppedEventArgs e){if(e.Error!=BluetoothError.Success)errors.Enqueue($"BLE stopped: {e.Error}");}
        watcher.Received+=Receive;watcher.Stopped+=Stopped;
        try{
            watcher.Start();
            var clock=Stopwatch.StartNew();
            if(planTask==null)await Task.Delay(TimeSpan.FromSeconds(seconds));
            else{
                await Task.Delay(TimeSpan.FromSeconds(1));
                while(clock.Elapsed.TotalSeconds<seconds){
                    if(planTask.IsCompletedSuccessfully && CanFinishScan(planTask.Result,found.Values.ToArray()))break;
                    var left=TimeSpan.FromSeconds(seconds)-clock.Elapsed;
                    if(left<=TimeSpan.Zero)break;
                    await Task.Delay(left<TimeSpan.FromMilliseconds(200)?left:TimeSpan.FromMilliseconds(200));
                }
            }
            if(watcher.Status!=BluetoothLEAdvertisementWatcherStatus.Started)errors.Enqueue($"BLE scan ended in state {watcher.Status}");
        }
        catch(Exception e){errors.Enqueue($"BLE scan: {e.Message}");}
        finally{watcher.Stop();watcher.Received-=Receive;watcher.Stopped-=Stopped;}
        return found.Values.ToArray();
    }
    static Device[] Controllers(bool resolveContainer=false)
    {
        var list=new List<Device>();
        try{foreach(var c in RawGameController.RawGameControllers){try{
            var r=c.TryGetBatteryReport();int? remaining=r.RemainingCapacityInMilliwattHours,full=r.FullChargeCapacityInMilliwattHours;
            Reading? reading=null;
            if(remaining is >=0 && full is >0 && remaining<=full){int pct=(int)Math.Round(100.0*remaining.Value/full.Value);bool? charging=r.Status.ToString() switch{"Charging"=>true,"Discharging" or "Idle"=>false,_=>null};reading=new("windows-gaming-input",new[]{new Cell("main",pct,charging,0)},"controller-api");}
            Guid? cid=resolveContainer?Native.ContainerForInterface(c.NonRoamableId):null;
            list.Add(new("controller:"+c.NonRoamableId,c.DisplayName,"controller",true,reading==null?"unavailable":"reported",reading,Array.Empty<Reading>(),ContainerId:cid));
        }catch(Exception e){errors.Enqueue($"controller: {e.Message}");}}}catch(Exception e){errors.Enqueue($"controllers: {e.Message}");}
        return list.ToArray();
    }
    sealed class ReadingComparer : IEqualityComparer<Reading>
    {
        public static readonly ReadingComparer Instance=new();
        public bool Equals(Reading? x,Reading? y) => ReferenceEquals(x,y) || (x!=null && y!=null && x.Source==y.Source && x.Identity==y.Identity && x.Model==y.Model && x.Cells.SequenceEqual(y.Cells));
        public int GetHashCode(Reading r){var hash=new HashCode();hash.Add(r.Source);hash.Add(r.Identity);hash.Add(r.Model);foreach(var cell in r.Cells)hash.Add(cell);return hash.ToHashCode();}
    }
    static Reading[] OrderReads(IEnumerable<Reading> reads) => reads
        .Distinct(ReadingComparer.Instance)
        .OrderBy(r=>r.Identity.Contains("unverified"))
        .ThenByDescending(r=>r.Source=="apple-aap")
        .ThenByDescending(r=>r.Cells.Any(c=>c.Part is "left" or "right" or "case"))
        .ThenBy(r=>r.Source switch{"samsung-rfcomm" or "sony-mdr"=>-1,"gatt-bas"=>0,"fast-pair"=>1,"windows-pnp"=>2,_=>3})
        .ToArray();
    static Device[] MergeBluetooth(IEnumerable<Device> endpoints) => endpoints.GroupBy(d=>d.Id).Select(g=>{
        bool? connected=g.Any(e=>e.Connected==true)?true:g.All(e=>e.Connected==false)?false:null;
        var readings=g.Where(e=>e.Connected!=false).SelectMany(e=>e.Reading is Reading r?new[]{r}.Concat(e.Alternatives):e.Alternatives);
        var ordered=connected==false?Array.Empty<Reading>():OrderReads(readings);
        var main=ordered.FirstOrDefault();
        var first=g.OrderByDescending(e=>e.Connected==true).ThenBy(e=>e.Name,StringComparer.Ordinal).First();
        var classified=g.Where(e=>e.DeviceClass!="unknown").OrderBy(e=>e.DeviceClassSource switch {"apple-model" or "vendor-model"=>0,"windows-category"=>1,"bluetooth-cod"=>2,_=>3}).FirstOrDefault();
        return first with {DeviceClass=classified?.DeviceClass??"unknown",DeviceClassSource=classified?.DeviceClassSource??"unknown",Connected=connected,Status=connected==false?"disconnected":main==null?"unavailable":main.Identity.Contains("unverified")?"estimated-identity":"reported",Reading=main,Alternatives=ordered.Skip(1).ToArray(),Addresses=g.SelectMany(e=>e.Addresses??Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a=>a,StringComparer.Ordinal).ToArray()};
    }).ToArray();
    static List<Device> MergeControllers(List<Device> devices){
        var result=new List<Device>();var consumed=new HashSet<string>();
        foreach(var d in devices){
            if(!consumed.Add(d.Id))continue;
            if(d.ContainerId is not Guid cid||!Identity.Valid(cid)){result.Add(d);continue;}
            var group=devices.Where(e=>e.ContainerId==cid).ToArray();
            if(group.Length<2||!group.Any(e=>e.Kind=="controller")||group.Any(e=>e.Kind!="controller"&&e.DeviceClass!="gamepad")){result.Add(d);continue;}
            foreach(var e in group)consumed.Add(e.Id);
            var first=group.FirstOrDefault(e=>e.Kind=="bluetooth")??group.FirstOrDefault(e=>e.Id.StartsWith("controller-container:"))??d;
            var reads=group.Where(e=>e.Connected!=false).SelectMany(e=>e.Reading==null?e.Alternatives:new[]{e.Reading!}.Concat(e.Alternatives)).Distinct(ReadingComparer.Instance).OrderBy(r=>r.Identity.Contains("unverified")).ThenBy(r=>r.Source switch{"sony-hid"=>0,"windows-gaming-input"=>1,"gatt-bas"=>2,_=>3}).ToArray();
            var main=reads.FirstOrDefault();var connected=group.Any(e=>e.Connected==true)?true:group.All(e=>e.Connected==false)?false:(bool?)null;
            result.Add(first with {Connected=connected,Reading=main,Alternatives=reads.Skip(1).ToArray(),Status=connected==false?"disconnected":main==null?"unavailable":"reported",DeviceClass="gamepad",DeviceClassSource=group.Any(e=>e.DeviceClassSource=="hid-model")?"hid-model":"controller-api"});
        }
        return result;
    }
    static void ControllerMergeSelfTest(){
        Guid cid=Guid.Parse("C1FCAB83-A19C-411B-9B9A-0081B9992322");
        Device bt=new("bt","Wireless Controller","bluetooth",true,"unavailable",null,Array.Empty<Reading>(),ContainerId:cid,DeviceClass:"gamepad");
        Reading r=new("sony-hid",new[]{new Cell("main",55,false,10)},"device-container");
        Device hid=new("hid","DualSense","controller",true,"reported",r,Array.Empty<Reading>(),ContainerId:cid,DeviceClass:"gamepad",DeviceClassSource:"hid-model");
        var merged=MergeControllers(new(){bt,hid});
        if(merged.Count!=1||merged[0].Id!="bt"||merged[0].Reading!=r||MergeControllers(new(){bt,hid with {ContainerId=null}}).Count!=2||MergeControllers(new(){bt with {DeviceClass="phone"},hid}).Count!=2)throw new Exception("Controller merge fixture");
    }
    static void MergeSelfTest(){
        Guid cid=Guid.Parse("11111111-1111-4111-8111-111111111111");
        Reading p60=new("windows-pnp",new[]{new Cell("main",60,null,0)},"paired-address");
        Reading p58=new("windows-pnp",new[]{new Cell("main",58,null,0)},"paired-address");
        Reading g58=new("gatt-bas",new[]{new Cell("main",58,null,1)},"paired-address");
        Device A(string addr,bool connected,Reading? r,params Reading[] alternatives)=>new(Identity.Key(addr,cid),"Phone","bluetooth",connected,"reported",r,alternatives,new[]{addr},cid);
        var merged=MergeBluetooth(new[]{A("020000000002",true,p60),A("020000000003",true,g58,p58)});
        if(merged.Length!=1||merged[0].Addresses?.Length!=2||merged[0].Reading?.Source!="gatt-bas"||merged[0].Reading?.Cells[0].Percent!=58||merged[0].Alternatives.Length!=2)throw new Exception("Merge fixture: phone");
        var duplicate=p60 with {Cells=new[]{new Cell("main",60,null,0)}};
        if(OrderReads(new[]{p60,duplicate,p58}).Length!=2 || OrderReads(new[]{p60,p60 with {Cells=new[]{new Cell("main",60,true,0)}}}).Length!=2)throw new Exception("Reading equality fixture failed");
        var aap=new Reading("apple-aap",new[]{new Cell("main",57,false,1)},"device-container");
        var ble=new Reading("apple-ble",new[]{new Cell("left",50,null,10),new Cell("right",50,null,10)},"paired-address");
        if(OrderReads(new[]{ble,g58,aap})[0]!=aap)throw new Exception("AAP priority fixture failed");
        var disconnected=MergeBluetooth(new[]{A("020000000002",false,p60),A("020000000003",false,g58)});
        if(disconnected[0].Reading!=null||disconnected[0].Connected!=false)throw new Exception("Merge fixture: disconnected");
    }
    static async Task<T> Timed<T>(string name,Func<Task<T>> work,Perf? perf)
    {
        if(perf==null)return await work();
        var sw=Stopwatch.StartNew();
        try{return await work();}finally{perf.Mark(name,sw.Elapsed.TotalMilliseconds);}
    }
    sealed class Perf
    {
        readonly Stopwatch wall=Stopwatch.StartNew();
        readonly ConcurrentDictionary<string,double> phases=new();
        public long Packets,Decoded;
        public int GattRequested,GattIncomplete;
        public ProviderPolicyReport? Policy;
        public void Mark(string name,double ms)=>phases[name]=Math.Round(ms,2);
        public PerformanceReport Report(string scanMode,int scanSeconds,int uniqueAds)
        {
            using var p=Process.GetCurrentProcess();p.Refresh();
            double wallMs=wall.Elapsed.TotalMilliseconds;
            double cpuMs=p.TotalProcessorTime.TotalMilliseconds;
            // Total CPU includes process startup; wall starts at the engine body.
            return new PerformanceReport(Math.Round(wallMs,2),Math.Round(cpuMs,2),
                Math.Round(p.PeakWorkingSet64/1048576.0,2),Math.Round(p.WorkingSet64/1048576.0,2),
                Math.Round(p.PrivateMemorySize64/1048576.0,2),scanMode,scanSeconds,
                Interlocked.Read(ref Packets),Interlocked.Read(ref Decoded),uniqueAds,
                GattRequested,GattIncomplete,phases.ToDictionary(kv=>kv.Key,kv=>kv.Value),Policy);
        }
    }
    static async Task<int> Main(string[] args)
    {
        if(args.Contains("--aap-trace")) args=args.Concat(new[]{"--apple-aap"}).ToArray();
        if(args.Contains("--vendor-headsets")) args=args.Concat(new[]{"--samsung-buds","--sony-headsets"}).ToArray();
        if(args.Contains("--sony-enhanced")||args.Contains("--sony-trace")) args=args.Concat(new[]{"--gamepads"}).ToArray();
        if(args.Contains("--hybrid")) args=args.Concat(new[]{"--smart"}).ToArray();
        if(args.Contains("--smart")) args=args.Concat(new[]{"--balanced"}).ToArray();
        if(args.Contains("--balanced")) args=args.Concat(new[]{"--adaptive","--passive-ble"}).ToArray();
        if(args.Contains("--self-test")){Protocol.SelfTest();Identity.SelfTest();MergeSelfTest();BindingSelfTest();AdaptiveSelfTest();SnapshotCache.SelfTest();EngineJson.SelfTest();ProviderHistory.SelfTest();Logitech.SelfTest();DeviceClassification.SelfTest();UsbHeadsets.SelfTest();GamepadBattery.SelfTest();ControllerMergeSelfTest();VendorHeadsets.SelfTest();AppleAap.SelfTest();SnapshotPublisher.SelfTest();Console.WriteLine("Parser, identity, binding, adaptive, cache, JSON, provider policy, Logitech, device class, USB headset, gamepad, vendor RFCOMM, Apple AAP and snapshot publication fixtures passed");return 0;}
        if(args.Contains("--help")){Console.WriteLine("BatteryEngine [--publish-snapshot] [--apple-aap] [--aap-trace] [--vendor-headsets] [--samsung-buds] [--sony-headsets] [--vendor-trace] [--logitech] [--usb-headsets] [--gamepads] [--sony-enhanced] [--sony-trace] [--xinput] [--hybrid] [--smart] [--history-file PATH] [--refresh] [--balanced] [--scan-seconds 5] [--no-ble] [--no-gatt] [--passive-ble] [--profile] [--adaptive] [--cache-seconds 0..300] [--apple-model 202D --apple-device 020000000001] [--connected-only] [--save-binding | --clear-binding | --no-saved-binding] [--self-test]");return 0;}
        string? Opt(string k){int i=Array.IndexOf(args,k);return i>=0&&i+1<args.Length?args[i+1]:null;}
        var model=Opt("--apple-model")?.ToUpperInvariant();var appleDevice=Address(Opt("--apple-device"));
        bool explicitBinding=args.Contains("--apple-model")||args.Contains("--apple-device");
        bool save=args.Contains("--save-binding"),clear=args.Contains("--clear-binding"),ignore=args.Contains("--no-saved-binding");
        if(explicitBinding && (model==null||appleDevice==null||!ValidBinding(new(model,appleDevice)))){Console.Error.WriteLine("Supply both --apple-model HEX4 and --apple-device HEX12");return 2;}
        if((save && (!explicitBinding||clear||ignore)) || (clear && (explicitBinding||ignore))){Console.Error.WriteLine("--save-binding requires an explicit model and address; --clear-binding is separate");return 2;}
        if(clear||save){
            try{
                if(clear){File.Delete(BindingPath);Console.WriteLine("Saved Apple binding cleared");}
                else{SaveBinding(new(model!,appleDevice!));Console.WriteLine("Saved Apple binding: "+BindingPath);}
                return 0;
            }catch(Exception e){Console.Error.WriteLine("Binding update failed: "+e.Message);return 1;}
        }
        if(!explicitBinding&&!ignore&&LoadBinding() is AppleBinding saved){model=saved.Model;appleDevice=saved.Address;}
        int seconds=5;if(Opt("--scan-seconds") is string scanSecondsArg && (!int.TryParse(scanSecondsArg,out seconds)||seconds<1||seconds>30)){Console.Error.WriteLine("--scan-seconds must be 1..30");return 2;}
        bool adaptive=args.Contains("--adaptive");
        bool profile=args.Contains("--profile");
        int cacheSeconds=0;
        if(args.Contains("--cache-seconds") && (!int.TryParse(Opt("--cache-seconds"),out cacheSeconds)||cacheSeconds<0||cacheSeconds>300)){Console.Error.WriteLine("--cache-seconds must be 0..300");return 2;}
        if(cacheSeconds>0&&(args.Contains("--sony-enhanced")||args.Contains("--sony-trace")||args.Contains("--vendor-trace")||args.Contains("--aap-trace"))){Console.Error.WriteLine("Diagnostic/activation modes require live scans; omit --cache-seconds");return 2;}
        if(profile && cacheSeconds>0){Console.Error.WriteLine("Cache is disabled during profiling; benchmark the live engine separately");return 2;}
        bool smart=args.Contains("--smart"), hybrid=args.Contains("--hybrid"), refresh=args.Contains("--refresh");
        if(args.Contains("--history-file") && (!smart||string.IsNullOrWhiteSpace(Opt("--history-file")))){Console.Error.WriteLine("--history-file requires --smart and a path");return 2;}
        var historyPath=Opt("--history-file")??ProviderHistory.DefaultPath;
        if(args.Contains("--history-file") && cacheSeconds>0){Console.Error.WriteLine("Custom history paths cannot be combined with snapshot cache");return 2;}
        bool publishSnapshot=args.Contains("--publish-snapshot");
        if(publishSnapshot && cacheSeconds>0){Console.Error.WriteLine("--publish-snapshot requires live scans; omit --cache-seconds");return 2;}
        FileStream? publicationLock=null;
        if(publishSnapshot){
            try{publicationLock=await EngineLock.Acquire(SnapshotPublisher.DefaultPath+".lock",TimeSpan.FromSeconds(30));}
            catch(Exception e){Console.Error.WriteLine("Cannot acquire publication lock: "+e.Message);return 1;}
            if(publicationLock==null){Console.Error.WriteLine("Snapshot writer busy; previous snapshot preserved");return 3;}
        }
        using var publicationLease=publicationLock;
        FileStream? scanLock;
        try{scanLock=await EngineLock.Acquire(Path.Combine(Path.GetDirectoryName(ProviderHistory.DefaultPath)!,"scan.lock"),TimeSpan.FromSeconds(30));}
        catch(Exception e){Console.Error.WriteLine("Cannot acquire scan lock: "+e.Message);return 1;}
        if(scanLock==null){Console.Error.WriteLine("Battery Engine is busy; retry later");return 3;}
        using var lease=scanLock;
        var cacheKey=cacheSeconds>0?JsonSerializer.Serialize(new CacheKey("0.2.8",seconds,adaptive,model,appleDevice,args.Contains("--no-ble"),args.Contains("--no-gatt"),args.Contains("--passive-ble"),args.Contains("--connected-only"),smart,hybrid,args.Contains("--logitech"),args.Contains("--usb-headsets"),args.Contains("--gamepads"),args.Contains("--xinput"),args.Contains("--samsung-buds"),args.Contains("--sony-headsets"),args.Contains("--apple-aap")),EngineJson.Default.CacheKey):"";
        if(!refresh && cacheSeconds>0 && SnapshotCache.TryRead(cacheKey,cacheSeconds,DateTimeOffset.UtcNow,out var cached)){Console.WriteLine(cached);return 0;}
        var perf=profile?new Perf():null;
        var history=smart?ProviderHistory.Load(historyPath,errors.Enqueue):null;
        var now=DateTimeOffset.UtcNow;
        var scanPlan=adaptive?new TaskCompletionSource<ScanPlan>(TaskCreationOptions.RunContinuationsAsynchronously):null;
        var devices=new List<Device>();var local=Native.Laptop();if(local!=null)devices.Add(new("system:battery","Computer","computer",true,"reported",local,Array.Empty<Reading>()));
        var scan=(smart||args.Contains("--no-ble"))?Task.FromResult(Array.Empty<Advertisement>()):Timed("ble",()=>Scan(seconds,args.Contains("--passive-ble"),perf,scanPlan?.Task),perf);
        var classicInventory=Timed("inventoryClassic",()=>Endpoints(false),perf);
        var leInventory=Timed("inventoryLE",()=>Endpoints(true),perf);
        bool earlyBle=false;
        // A connected, explicitly bound Apple endpoint is sufficient to start scanning.
        // Do not wait for the other inventory, PnP or GATT. Never speculate from old connectivity.
        if(hybrid&&!args.Contains("--no-ble")&&appleDevice!=null){
            var first=await Task.WhenAny(classicInventory,leInventory);
            var other=ReferenceEquals(first,classicInventory)?leInventory:classicInventory;
            if(HasConnectedBinding(await first,appleDevice)||HasConnectedBinding(await other,appleDevice)){
                earlyBle=true;
                scan=Timed("ble",()=>Scan(seconds,false,perf,scanPlan?.Task),perf);
            }
        }
        var inventory=await Task.WhenAll(classicInventory,leInventory);
        var phase=Stopwatch.StartNew();
        var pnp=Native.BluetoothProperties(out var nativeContainers,out var nativeClasses);
        perf?.Mark("pnp",phase.Elapsed.TotalMilliseconds);
        var groups=inventory.SelectMany(x=>x).GroupBy(x=>x.Address).ToArray();
        var containerByAddress=groups.ToDictionary(g=>g.Key,g=>Identity.Resolve(g.Key,nativeContainers.TryGetValue(g.Key,out var ids)?ids.AsEnumerable():Array.Empty<Guid>(),g.Where(e=>e.ContainerId.HasValue).Select(e=>e.ContainerId!.Value),errors.Enqueue));
        var physical=groups.GroupBy(g=>Identity.Key(g.Key,containerByAddress[g.Key])).Select(p=>{
            var endpoints=p.SelectMany(g=>g).ToArray();
            return new PhysicalGroup(p.Key,p.Select(g=>g.Key).OrderBy(a=>a,StringComparer.Ordinal).ToArray(),endpoints.Any(e=>e.Connected==true)?true:endpoints.All(e=>e.Connected==false)?false:null);
        }).ToArray();
        var physicalByAddress=physical.SelectMany(p=>p.Addresses.Select(a=>(Address:a,Group:p))).ToDictionary(x=>x.Address,x=>x.Group);
        string GattKey(Endpoint ep)=>physicalByAddress[ep.Address].Key+"|"+ep.Id;
        var candidates=groups.Select(g=>g.FirstOrDefault(e=>e.LE&&e.Connected==true)).Where(e=>e!=null).Select(e=>e!).ToArray();
        if(history!=null){
            foreach(var p in physical.Where(p=>p.Connected==false))history.ForgetBle(p.Key);
            foreach(var ep in inventory.SelectMany(x=>x).Where(e=>e.LE&&e.Connected==false))history.ForgetGatt(GattKey(ep));
        }
        bool IsBound(PhysicalGroup p)=>appleDevice!=null&&p.Addresses.Contains(appleDevice);
        string AddressSet(PhysicalGroup p)=>string.Join(",",p.Addresses);
        var eligible=physical.Where(p=>p.Connected!=false).ToArray();
        bool needFull=smart&&(refresh||!errors.IsEmpty||eligible.Any(p=>history!.NeedsBleDiscovery(p.Key,AddressSet(p),now)));
        bool scanStarted=earlyBle||(smart&&!args.Contains("--no-ble")&&(needFull||eligible.Any(p=>history!.NeedsBle(p.Key,AddressSet(p),now,true,IsBound(p),p.Connected==null))));
        bool fullScanStarted=scanStarted&&needFull;
        bool scanPassive=!fullScanStarted&&!earlyBle&&args.Contains("--passive-ble");
        if(scanStarted&&!earlyBle)scan=Timed("ble",()=>Scan(seconds,scanPassive,perf,needFull?null:scanPlan?.Task),perf);
        var requested=candidates.Where(e=>!args.Contains("--no-gatt") && (refresh||history==null||!history.SkipGatt(GattKey(e),now))).ToDictionary(e=>e.Address);
        phase.Restart();
        var pending=groups.ToDictionary(g=>g.Key,g=>requested.TryGetValue(g.Key,out var ep)?Gatt(ep,smart):Task.FromResult(new GattResult(null)));
        try{await Task.WhenAll(pending.Values).WaitAsync(TimeSpan.FromSeconds(8));}catch(TimeoutException){errors.Enqueue("GATT deadline reached; incomplete reads ignored");}
        perf?.Mark("gattWait",phase.Elapsed.TotalMilliseconds);
        if(perf!=null){perf.GattRequested=requested.Count;perf.GattIncomplete=pending.Values.Count(t=>!t.IsCompleted);}
        Reading? LiveGatt(string address)=>pending[address].IsCompletedSuccessfully?pending[address].Result.Reading:null;
        if(history!=null)foreach(var ep in requested.Values)if(pending[ep.Address].IsCompletedSuccessfully)history.ObserveGatt(GattKey(ep),pending[ep.Address].Result.Absent,pending[ep.Address].Result.Reading!=null,DateTimeOffset.UtcNow);
        bool HasLive(PhysicalGroup p)=>p.Addresses.Any(a=>groups.First(g=>g.Key==a).Any(e=>e.Connected!=false)&&(LiveGatt(a)!=null||pnp.ContainsKey(a)));
        if(smart&&!scanStarted&&!errors.IsEmpty)needFull=true;
        bool skipBle=args.Contains("--no-ble")||(smart&&!scanStarted&&!needFull&&eligible.All(p=>!history!.NeedsBle(p.Key,AddressSet(p),now,HasLive(p),IsBound(p),p.Connected==null)));
        // A connected bound Apple device always needs BLE; other unresolved devices also trigger a same-run fallback.
        if(scanPlan!=null){
            var targets=smart?eligible.Where(p=>history!.NeedsBle(p.Key,AddressSet(p),now,HasLive(p),IsBound(p),p.Connected==null)).SelectMany(p=>IsBound(p)?new[]{appleDevice!}:p.Addresses.Where(a=>groups.First(g=>g.Key==a).Any(e=>e.Connected!=false))).ToArray():
                groups.Where(g=>g.Any(e=>e.Connected!=false) && ((!pnp.ContainsKey(g.Key)&&LiveGatt(g.Key)==null)||(g.Key==appleDevice&&g.Any(e=>e.Connected==true)))).Select(g=>g.Key).ToArray();
            scanPlan.TrySetResult(new(targets,groups.Select(g=>g.Key).ToArray(),appleDevice,model,smart&&needFull));
        }
        if(smart&&!skipBle&&!scanStarted){
            fullScanStarted=needFull;
            scanPassive=!needFull&&args.Contains("--passive-ble");
            scan=Timed("ble",()=>Scan(seconds,scanPassive,perf,needFull?null:scanPlan?.Task),perf);
        }
        if(smart&&perf!=null)perf.Policy=new(args.Contains("--no-gatt")?0:candidates.Length-requested.Count,skipBle,fullScanStarted,args.Contains("--no-ble")?"disabled":skipBle?"live-readings-and-recent-discovery":fullScanStarted?"periodic-or-new-device-discovery":earlyBle?"early-connected-apple-binding":"known-ble-or-live-fallback",earlyBle);
        var ads=await scan;
        if(history!=null&&!skipBle){
            // Negative BLE history is valid only for a complete, error-free discovery window.
            bool full=fullScanStarted&&seconds>=5&&errors.IsEmpty;
            foreach(var p in eligible){
                bool seen=ads.Any(a=>p.Addresses.Contains(a.Address));
                history.ObserveBle(p.Key,AddressSet(p),seen,full,DateTimeOffset.UtcNow);
            }
        }
        if(history!=null)history.Save(errors.Enqueue);
        phase.Restart();
        var bluetooth=new List<Device>();
        foreach(var g in groups){
            var cid=containerByAddress[g.Key];
            bool? connected=g.Any(e=>e.Connected==true)?true:g.All(e=>e.Connected==false)?false:null;
            var reads=new List<Reading>();
            if(connected!=false){
                if(LiveGatt(g.Key) is Reading gr)reads.Add(gr);
                if(pnp.TryGetValue(g.Key,out var pr))reads.Add(pr);
                reads.AddRange(ads.Where(a=>a.Address==g.Key).Select(a=>a.Reading with {Identity="paired-address"}));
                if(connected==true && g.Key==appleDevice && !reads.Any(r=>r.Source=="apple-ble")){
                    var matching=ads.Where(a=>a.Reading.Source=="apple-ble"&&a.Reading.Model==model&&!groups.Any(x=>x.Key==a.Address)).ToArray();
                    if(matching.Length==1)reads.Add(matching[0].Reading with {Identity="user-model-binding-unverified"});
                    else if(matching.Length>1)errors.Enqueue("Apple model binding ambiguous; ignored");
                }
            }
            // Prefer specific component reports; otherwise GATT, Windows PnP, then BLE.
            var ordered=OrderReads(reads);
            var main=ordered.FirstOrDefault();var name=g.Select(e=>e.Name).FirstOrDefault(n=>!string.IsNullOrWhiteSpace(n))??"Bluetooth device";
            bluetooth.Add(DeviceClassification.Apply(new(Identity.Key(g.Key,cid),name,"bluetooth",connected,connected==false?"disconnected":main==null?"unavailable":main.Identity.Contains("unverified")?"estimated-identity":"reported",main,ordered.Skip(1).ToArray(),new[]{g.Key},cid),g.SelectMany(e=>e.Categories??Array.Empty<string>()),nativeClasses.TryGetValue(g.Key,out var codes)?codes:null));
        }
        if(args.Contains("--samsung-buds")||args.Contains("--sony-headsets")){
            var vendorTimer=Stopwatch.StartNew();
            // Merge directly by paired endpoint address, never by name alone.
            var targets=inventory[0].Where(e=>e.Connected==true).Select(e=>VendorHeadsets.Select(e.Name,e.Address,args.Contains("--samsung-buds"),args.Contains("--sony-headsets"))).Where(t=>t!=null).Select(t=>t!).GroupBy(t=>t.Address).Select(g=>g.First()).ToArray();
            // Sequential RFCOMM sessions, bounded per device; at most 4 per invocation.
            foreach(var t in targets.Take(4)){
                var r=await VendorHeadsets.Query(t,errors.Enqueue,args.Contains("--vendor-trace"));
                if(r==null)continue;
                int i=bluetooth.FindIndex(d=>d.Addresses?.Contains(t.Address)==true&&d.Connected==true);
                if(i<0)continue;var d=bluetooth[i];
                var all=OrderReads((d.Reading==null?d.Alternatives:new[]{d.Reading!}.Concat(d.Alternatives)).Append(r));
                bluetooth[i]=d with {Reading=all[0],Alternatives=all.Skip(1).ToArray(),Status="reported",DeviceClass="headphones",DeviceClassSource="vendor-model"};
            }
            if(targets.Length>4)errors.Enqueue("Vendor headset session limit reached");
            perf?.Mark("vendorHeadsets",vendorTimer.Elapsed.TotalMilliseconds);
        }
        if(args.Contains("--apple-aap")){
            var aapTimer=Stopwatch.StartNew();
            // Merge first, so an AAP interface must map to exactly one physical connected Apple device.
            bluetooth=MergeBluetooth(bluetooth).ToList();
            try{
                var paths=AppleAap.PresentInterfaces();
                if(paths.Length==0)errors.Enqueue("Apple AAP: no present MagicAAP interface; BLE fallback (driver absent, unloaded or no matching connected profile)");
                else{
                    var targets=bluetooth.Where(d=>AppleAap.IsCandidate(d,appleDevice)).ToArray();
                    var candidatesAap=paths.Select(path=>(Path:path,Container:Native.ContainerForInterface(path))).ToArray();
                    int attempted=0;
                    foreach(var target in targets){
                        var matches=candidatesAap.Where(x=>target.ContainerId.HasValue&&x.Container==target.ContainerId).ToArray();
                        if(matches.Length!=1||targets.Count(d=>d.ContainerId==target.ContainerId)!=1){errors.Enqueue("Apple AAP: no unique interface/container match; BLE fallback");continue;}
                        if(attempted++>=1){errors.Enqueue("Apple AAP: one session per invocation limit; BLE fallback");break;}
                        // Never promote a model learned through unverified BLE to verified identity.
                        var knownModel=(target.Reading==null?target.Alternatives:new[]{target.Reading!}.Concat(target.Alternatives))
                            .FirstOrDefault(r=>r.Source=="apple-ble"&&!r.Identity.Contains("unverified"))?.Model;
                        var r=await AppleAap.Query(matches[0].Path,knownModel,errors.Enqueue,args.Contains("--aap-trace"));
                        if(r==null)continue;
                        int index=bluetooth.FindIndex(d=>d.Id==target.Id);
                        var readings=OrderReads((target.Reading==null?target.Alternatives:new[]{target.Reading!}.Concat(target.Alternatives)).Append(r));
                        bluetooth[index]=target with {Reading=readings[0],Alternatives=readings.Skip(1).ToArray(),Status="reported",DeviceClass="headphones",DeviceClassSource="aap-container"};
                    }
                    if(targets.Length==0&&args.Contains("--aap-trace"))errors.Enqueue("Apple AAP: no connected Apple candidates");
                }
            }catch(Exception e){errors.Enqueue("Apple AAP enumeration: "+e.Message+"; BLE fallback");}
            perf?.Mark("appleAap",aapTimer.Elapsed.TotalMilliseconds);
        }
        devices.AddRange(MergeBluetooth(bluetooth));
        perf?.Mark("merge",phase.Elapsed.TotalMilliseconds);
        phase.Restart();
        devices.AddRange(Controllers(args.Contains("--gamepads")));
        perf?.Mark("controllers",phase.Elapsed.TotalMilliseconds);
        if(args.Contains("--logitech")){phase.Restart();devices.AddRange(Logitech.Scan(errors.Enqueue));perf?.Mark("logitech",phase.Elapsed.TotalMilliseconds);}
        if(args.Contains("--usb-headsets")){phase.Restart();devices.AddRange(UsbHeadsets.Scan(errors.Enqueue));perf?.Mark("usbHeadsets",phase.Elapsed.TotalMilliseconds);}
        if(args.Contains("--gamepads")){
            phase.Restart();devices.AddRange(GamepadBattery.ScanSony(errors.Enqueue,args.Contains("--sony-enhanced"),args.Contains("--sony-trace")));
            devices=MergeControllers(devices);
            // XInput slot IDs cannot be mapped reliably to WGI/HID identities. Only use it when there is no connected controller already discovered.
            if(!args.Contains("--xinput")&&!devices.Any(d=>d.Connected==true&&(d.Kind=="controller"||DeviceClassification.Apply(d).DeviceClass=="gamepad")))devices.AddRange(GamepadBattery.ScanXInput(errors.Enqueue));
            perf?.Mark("gamepads",phase.Elapsed.TotalMilliseconds);
        }
        if(args.Contains("--xinput")){phase.Restart();devices.AddRange(GamepadBattery.ScanXInput(errors.Enqueue));perf?.Mark("xinput",phase.Elapsed.TotalMilliseconds);}
        for(int i=0;i<devices.Count;i++)devices[i]=DeviceClassification.Apply(devices[i]);
        if(args.Contains("--connected-only"))devices.RemoveAll(d=>d.Connected!=true);
        var observedAt=DateTimeOffset.UtcNow;
        string output;
        if(perf==null){
            var diagnostics=errors.ToArray();
            output=JsonSerializer.Serialize(new EngineSnapshot(2,observedAt,devices,diagnostics),EngineJson.Default.EngineSnapshot);
            if(cacheSeconds>0){
                if(diagnostics.Length==0 && devices.All(d=>d.Connected!=true||d.Reading!=null))SnapshotCache.TryWrite(cacheKey,output);
                output=SnapshotCache.Mark(output,false,0);
            }
        }
        else output=JsonSerializer.Serialize(new EngineSnapshot(2,observedAt,devices,errors.ToArray(),perf.Report(skipBle?"off":(scanPassive?"passive":"active")+(adaptive&&!fullScanStarted?"-adaptive":""),skipBle?0:seconds,ads.Length)),EngineJson.Default.EngineSnapshot);
        if(publishSnapshot){
            try{SnapshotPublisher.Publish(SnapshotPublisher.DefaultPath,output);}
            catch(Exception e){Console.Error.WriteLine("Snapshot publication failed; previous snapshot preserved: "+e.Message);return 1;}
        }
        if(!publishSnapshot)Console.WriteLine(output);
        return 0;
    }
}
