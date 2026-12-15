using System.Text.Json;
using System.Diagnostics;

// Policy metadata only: never store or reuse a battery percentage here.
internal record GattHistory(string Key, DateTimeOffset ObservedAt,string Outcome);
internal record BleHistory(string Key, string AddressSet, DateTimeOffset ProbedAt, bool Seen);
internal record ProviderState(int Version, GattHistory[] Gatt, BleHistory[] Ble);
internal sealed class ProviderHistory
{
    static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);
    readonly Dictionary<string,GattHistory> gatt = new(StringComparer.Ordinal);
    readonly Dictionary<string,BleHistory> ble = new(StringComparer.Ordinal);
    readonly string path;
    ProviderHistory(string path) { this.path=path; }
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MontereyBatteryEngine","provider-history-v1.json");
    static bool Fresh(DateTimeOffset at,DateTimeOffset now)=>at<=now && now-at<Ttl;
    public static ProviderHistory Load(string path,Action<string> diagnostic){
        var h=new ProviderHistory(path);
        try{
            if(!File.Exists(path))return h;
            if(new FileInfo(path).Length>1024*1024)throw new FormatException("History exceeds size limit");
            var state=JsonSerializer.Deserialize(File.ReadAllText(path),EngineJson.Default.ProviderState);
            if(state==null||state.Version!=1||state.Gatt==null||state.Ble==null)throw new FormatException("Invalid history schema");
            foreach(var x in state.Gatt)if(x!=null&&!string.IsNullOrEmpty(x.Key))h.gatt[x.Key]=x;
            foreach(var x in state.Ble)if(x!=null&&!string.IsNullOrEmpty(x.Key)&&x.AddressSet!=null)h.ble[x.Key]=x;
        }catch(Exception e){h.gatt.Clear();h.ble.Clear();diagnostic("Provider history ignored: "+e.Message);}
        return h;
    }
    public bool SkipGatt(string key,DateTimeOffset now)=>gatt.TryGetValue(key,out var x)&&x.Outcome=="absent"&&Fresh(x.ObservedAt,now);
    public void ObserveGatt(string key,bool absent,bool success,DateTimeOffset now)=>gatt[key]=new(key,now,absent?"absent":success?"reported":"retry");
    public bool NeedsBleDiscovery(string key,string addressSet,DateTimeOffset now)=>!ble.TryGetValue(key,out var x)||x.AddressSet!=addressSet||!Fresh(x.ProbedAt,now);
    public bool NeedsBle(string key,string addressSet,DateTimeOffset now,bool trustedLiveReading,bool bound,bool unknownConnection)=>
        bound||unknownConnection||!trustedLiveReading||NeedsBleDiscovery(key,addressSet,now)||(ble.TryGetValue(key,out var x)&&x.Seen);
    // Positive observations remain sticky until an observed disconnect or address-set change.
    public void ObserveBle(string key,string addressSet,bool seen,bool full,DateTimeOffset now){
        if(full)ble[key]=new(key,addressSet,now,seen||(ble.TryGetValue(key,out var prior)&&prior.AddressSet==addressSet&&prior.Seen));
        else if(seen){
            var at=ble.TryGetValue(key,out var old)&&old.AddressSet==addressSet?old.ProbedAt:DateTimeOffset.MinValue;
            ble[key]=new(key,addressSet,at,true);
        }
    }
    public void ForgetGatt(string key)=>gatt.Remove(key);
    public void ForgetBle(string key)=>ble.Remove(key);
    public void Save(Action<string> diagnostic){
        string? temp=null;
        try{
            var now=DateTimeOffset.UtcNow;
            // Old negative observations cannot suppress probes. Preserve recent positive hints only.
            var state=new ProviderState(1,gatt.Values.Where(x=>Fresh(x.ObservedAt,now)).Take(2048).ToArray(),ble.Values.Where(x=>Fresh(x.ProbedAt,now)||x.Seen).Take(2048).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,JsonSerializer.Serialize(state,EngineJson.Default.ProviderState));File.Move(temp,path,true);
        }catch(Exception e){diagnostic("Provider history not saved: "+e.Message);}
        finally{if(temp!=null)try{File.Delete(temp);}catch{}}
    }
    public static void SelfTest(){
        var h=new ProviderHistory("unused");var now=DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        void Check(bool yes){if(!yes)throw new Exception("Provider policy fixture failed");}
        Check(!h.SkipGatt("a",now));h.ObserveGatt("a",true,false,now);Check(h.SkipGatt("a",now.AddMinutes(9)));Check(!h.SkipGatt("a",now.AddMinutes(10)));Check(!h.SkipGatt("a",now.AddSeconds(-1)));
        h.ObserveGatt("a",false,false,now);Check(!h.SkipGatt("a",now));h.ObserveGatt("a",false,true,now);Check(!h.SkipGatt("a",now));h.ForgetGatt("a");Check(!h.SkipGatt("a",now));
        Check(h.NeedsBle("p","a",now,true,false,false));h.ObserveBle("p","a",false,false,now);Check(h.NeedsBleDiscovery("p","a",now));
        h.ObserveBle("p","a",false,true,now);Check(!h.NeedsBle("p","a",now,true,false,false));Check(h.NeedsBle("p","a",now,false,false,false));Check(h.NeedsBle("p","a",now,true,true,false));Check(h.NeedsBle("p","a",now,true,false,true));Check(h.NeedsBle("p","b",now,true,false,false));Check(h.NeedsBle("p","a",now.AddMinutes(10),true,false,false));
        h.ObserveBle("p","a",true,false,now);Check(h.NeedsBle("p","a",now,true,false,false));h.ObserveBle("p","a",false,false,now);Check(h.NeedsBle("p","a",now,true,false,false));
        h.ObserveBle("p","a",false,true,now);Check(h.NeedsBle("p","a",now,true,false,false));
        h.ForgetBle("p");Check(h.NeedsBleDiscovery("p","a",now));
        var dir=Path.Combine(Path.GetTempPath(),"Monterey-policy-test-"+Guid.NewGuid().ToString("N"));
        try{
            var actual=DateTimeOffset.UtcNow;var file=Path.Combine(dir,"history.json");var stored=new ProviderHistory(file);
            stored.ObserveGatt("e",true,false,actual);stored.ObserveBle("p","a",false,true,actual);
            stored.Save(e=>throw new Exception(e));var loaded=Load(file,e=>throw new Exception(e));
            Check(loaded.SkipGatt("e",actual)&&!loaded.NeedsBle("p","a",actual,true,false,false));
            File.WriteAllText(file,"not json");var invalid=Load(file,_=>{});Check(!invalid.SkipGatt("e",actual)&&invalid.NeedsBleDiscovery("p","a",actual));
            var lockPath=Path.Combine(dir,"scan.lock");
            using(var first=EngineLock.Acquire(lockPath,TimeSpan.Zero).GetAwaiter().GetResult()){
                Check(first!=null);
                using var second=EngineLock.Acquire(lockPath,TimeSpan.Zero).GetAwaiter().GetResult();Check(second==null);
            }
            using(var next=EngineLock.Acquire(lockPath,TimeSpan.Zero).GetAwaiter().GetResult())Check(next!=null);
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
}

// File handle ownership is independent of the thread (unlike a named Mutex).
// Never delete the lock file: closing the handle releases exclusive access.
internal static class EngineLock
{
    public static async Task<FileStream?> Acquire(string path,TimeSpan timeout){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var sw=Stopwatch.StartNew();
        while(true){
            try{return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
            catch(IOException) when(sw.Elapsed<timeout){await Task.Delay(100);}
            catch(IOException){return null;}
        }
    }
}
