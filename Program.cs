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
    record Endpoint(string Id,string Name,string Address,bool LE,bool? Connected);
    record Device(string Id,string Name,string Kind,bool? Connected,string Status,Reading? Reading,Reading[] Alternatives);
    record Advertisement(string Address,Reading Reading,DateTimeOffset At);
    static readonly ConcurrentQueue<string> errors=new();
    static readonly JsonSerializerOptions json=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true};
    static string? Address(string? x){if(x==null)return null;var a=x.Replace(":","").Replace("-","").ToUpperInvariant();return Regex.IsMatch(a,"^[0-9A-F]{12}$")?a:null;}
    static byte[] Bytes(IBuffer b){using var r=DataReader.FromBuffer(b);var a=new byte[r.UnconsumedBufferLength];r.ReadBytes(a);return a;}
    static async Task<List<Endpoint>> Endpoints(bool le)
    {
        try{
            string selector=le?BluetoothLEDevice.GetDeviceSelectorFromPairingState(true):BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            string[] props={"System.Devices.Aep.DeviceAddress","System.Devices.Aep.IsConnected"};
            var all=await DeviceInformation.FindAllAsync(selector,props,DeviceInformationKind.AssociationEndpoint);
            var list=new List<Endpoint>();
            foreach(var d in all){d.Properties.TryGetValue(props[0],out var a);d.Properties.TryGetValue(props[1],out var c);var addr=Address(a as string);if(addr!=null)list.Add(new(d.Id,d.Name,addr,le,c is bool b?b:null));}
            return list;
        }catch(Exception e){errors.Enqueue($"inventory {(le?"LE":"classic")}: {e.Message}");return new();}
    }
    static async Task<Reading?> Gatt(Endpoint ep)
    {
        try{
            using var dev=await BluetoothLEDevice.FromIdAsync(ep.Id);
            if(dev==null || dev.ConnectionStatus!=BluetoothConnectionStatus.Connected)return null;
            var services=await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery,BluetoothCacheMode.Cached);
            if(services.Status!=GattCommunicationStatus.Success)return null;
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
            return cells.Count>0?new("gatt-bas",cells.ToArray(),"paired-address"):null;
        }catch(Exception e){errors.Enqueue($"GATT {ep.Name}: {e.Message}");return null;}
    }
    static async Task<Advertisement[]> Scan(int seconds)
    {
        var found=new ConcurrentDictionary<string,Advertisement>();
        var watcher=new BluetoothLEAdvertisementWatcher{ScanningMode=BluetoothLEScanningMode.Active};
        void Save(ulong addr,Reading? reading){if(reading==null)return;string address=$"{addr:X12}";found[$"{address}:{reading.Source}:{reading.Model}"]=new(address,reading,DateTimeOffset.UtcNow);}
        void Receive(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementReceivedEventArgs e){try{
            foreach(var m in e.Advertisement.ManufacturerData)if(m.CompanyId==0x004C)Save(e.BluetoothAddress,Protocol.Apple(Bytes(m.Data)));
            foreach(var s in e.Advertisement.DataSections)if(s.DataType==0x16)Save(e.BluetoothAddress,Protocol.FastPair(Bytes(s.Data)));
        }catch(Exception ex){errors.Enqueue($"BLE packet: {ex.Message}");}}
        void Stopped(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementWatcherStoppedEventArgs e){if(e.Error!=BluetoothError.Success)errors.Enqueue($"BLE stopped: {e.Error}");}
        watcher.Received+=Receive;watcher.Stopped+=Stopped;
        try{watcher.Start();await Task.Delay(TimeSpan.FromSeconds(seconds));}
        catch(Exception e){errors.Enqueue($"BLE scan: {e.Message}");}
        finally{watcher.Stop();watcher.Received-=Receive;watcher.Stopped-=Stopped;}
        return found.Values.ToArray();
    }
    static Device[] Controllers()
    {
        var list=new List<Device>();
        try{foreach(var c in RawGameController.RawGameControllers){try{
            var r=c.TryGetBatteryReport();int? remaining=r.RemainingCapacityInMilliwattHours,full=r.FullChargeCapacityInMilliwattHours;
            Reading? reading=null;
            if(remaining is >=0 && full is >0 && remaining<=full){int pct=(int)Math.Round(100.0*remaining.Value/full.Value);bool? charging=r.Status.ToString() switch{"Charging"=>true,"Discharging" or "Idle"=>false,_=>null};reading=new("windows-gaming-input",new[]{new Cell("main",pct,charging,0)},"controller-api");}
            list.Add(new("controller:"+c.NonRoamableId,c.DisplayName,"controller",true,reading==null?"unavailable":"reported",reading,Array.Empty<Reading>()));
        }catch(Exception e){errors.Enqueue($"controller: {e.Message}");}}}catch(Exception e){errors.Enqueue($"controllers: {e.Message}");}
        return list.ToArray();
    }
    static async Task<int> Main(string[] args)
    {
        if(args.Contains("--self-test")){Protocol.SelfTest();Console.WriteLine("Parser fixtures passed");return 0;}
        if(args.Contains("--help")){Console.WriteLine("BatteryEngine [--scan-seconds 5] [--no-ble] [--no-gatt] [--apple-model 202D --apple-device 020000000001] [--self-test]");return 0;}
        string? Opt(string k){int i=Array.IndexOf(args,k);return i>=0&&i+1<args.Length?args[i+1]:null;}
        var model=Opt("--apple-model")?.ToUpperInvariant();var appleDevice=Address(Opt("--apple-device"));
        if((model!=null||Opt("--apple-device")!=null)&&(appleDevice==null||model==null||!Regex.IsMatch(model,"^[0-9A-F]{4}$"))){Console.Error.WriteLine("Supply both --apple-model HEX4 and --apple-device HEX12");return 2;}
        int seconds=5;if(Opt("--scan-seconds") is string t && (!int.TryParse(t,out seconds)||seconds<1||seconds>30)){Console.Error.WriteLine("--scan-seconds must be 1..30");return 2;}
        var devices=new List<Device>();var local=Native.Laptop();if(local!=null)devices.Add(new("system:battery","Computer","computer",true,"reported",local,Array.Empty<Reading>()));
        var scan=args.Contains("--no-ble")?Task.FromResult(Array.Empty<Advertisement>()):Scan(seconds);
        var inventory=await Task.WhenAll(Endpoints(false),Endpoints(true));
        var pnp=Native.BluetoothProperties();
        var groups=inventory.SelectMany(x=>x).GroupBy(x=>x.Address).ToArray();
        var pending=groups.ToDictionary(g=>g.Key,g=>{
            var ep=g.FirstOrDefault(e=>e.LE&&e.Connected==true);
            return ep==null||args.Contains("--no-gatt")?Task.FromResult<Reading?>(null):Gatt(ep);
        });
        try{await Task.WhenAll(pending.Values).WaitAsync(TimeSpan.FromSeconds(8));}catch(TimeoutException){errors.Enqueue("GATT deadline reached; incomplete reads ignored");}
        var ads=await scan;
        foreach(var g in groups){
            bool? connected=g.Any(e=>e.Connected==true)?true:g.All(e=>e.Connected==false)?false:null;
            var reads=new List<Reading>();
            if(connected!=false){
                if(pending[g.Key].IsCompletedSuccessfully && pending[g.Key].Result is Reading gr)reads.Add(gr);
                if(pnp.TryGetValue(g.Key,out var pr))reads.Add(pr);
                reads.AddRange(ads.Where(a=>a.Address==g.Key).Select(a=>a.Reading with {Identity="paired-address"}));
                if(connected==true && g.Key==appleDevice && !reads.Any(r=>r.Source=="apple-ble")){
                    var matching=ads.Where(a=>a.Reading.Source=="apple-ble"&&a.Reading.Model==model&&!groups.Any(x=>x.Key==a.Address)).ToArray();
                    if(matching.Length==1)reads.Add(matching[0].Reading with {Identity="user-model-binding-unverified"});
                    else if(matching.Length>1)errors.Enqueue("Apple model binding ambiguous; ignored");
                }
            }
            // Prefer specific component reports; otherwise GATT, Windows PnP, then BLE.
            var ordered=reads.OrderByDescending(r=>r.Cells.Any(c=>c.Part is "left" or "right" or "case")).ThenBy(r=>r.Source switch{"gatt-bas"=>0,"fast-pair"=>1,"windows-pnp"=>2,_=>3}).ToArray();
            var main=ordered.FirstOrDefault();var name=g.Select(e=>e.Name).FirstOrDefault(n=>!string.IsNullOrWhiteSpace(n))??"Bluetooth device";
            devices.Add(new("bluetooth:"+g.Key,name,"bluetooth",connected,connected==false?"disconnected":main==null?"unavailable":main.Identity.Contains("unverified")?"estimated-identity":"reported",main,ordered.Skip(1).ToArray()));
        }
        devices.AddRange(Controllers());
        Console.WriteLine(JsonSerializer.Serialize(new{schemaVersion=1,observedAt=DateTimeOffset.UtcNow,devices,diagnostics=errors.ToArray()},json));
        return 0;
    }
}
