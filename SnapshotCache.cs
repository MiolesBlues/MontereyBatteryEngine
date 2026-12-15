using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;

// Snapshot only: no background process, no per-device stale fallback.
static class SnapshotCache
{
    static string FilePath(string key)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MontereyBatteryEngine","cache",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))+".json");
    static readonly JsonSerializerOptions pretty=new(JsonSerializerOptions.Default){WriteIndented=true};
    public static string Mark(string raw,bool hit,double age)=>MarkNode(JsonNode.Parse(raw)!.AsObject(),hit,age);
    static string MarkNode(JsonObject doc,bool hit,double age){
        doc["cache"]=new JsonObject{["hit"]=JsonValue.Create(hit),["ageSeconds"]=JsonValue.Create(Math.Round(age,2))};
        return doc.ToJsonString(pretty);
    }
    static bool Check(string raw,int ttl,DateTimeOffset now,out string? result){
        result=null;
        var doc=JsonNode.Parse(raw)?.AsObject();
        if(doc==null || doc["schemaVersion"]?.GetValue<int>()!=2 || doc["devices"] is not JsonArray || doc["diagnostics"] is not JsonArray diagnostics || diagnostics.Count!=0 || !DateTimeOffset.TryParse(doc["observedAt"]?.GetValue<string>(),out var at))return false;
        double age=(now-at).TotalSeconds;
        if(age<0 || age>=ttl)return false;
        result=MarkNode(doc,true,age);return true;
    }
    public static bool TryRead(string key,int ttl,DateTimeOffset now,out string? result){
        result=null;try{var path=FilePath(key);return File.Exists(path)&&Check(File.ReadAllText(path),ttl,now,out result);}catch{return false;}
    }
    public static void TryWrite(string key,string raw){
        string? temp=null;
        try{var path=FilePath(key);Directory.CreateDirectory(Path.GetDirectoryName(path)!);temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(temp,raw);File.Move(temp,path,true);}
        catch{/* cache is optional; live result remains usable */}
        finally{if(temp!=null)try{File.Delete(temp);}catch{}}
    }
    public static void SelfTest(){
        var now=DateTimeOffset.Parse("2026-01-01T00:00:10Z");
        var raw="""{"schemaVersion":2,"observedAt":"2026-01-01T00:00:05Z","devices":[],"diagnostics":[]} """;
        if(!Check(raw,10,now,out var hit)||hit==null||JsonNode.Parse(hit)?["cache"]?["hit"]?.GetValue<bool>()!=true||Check(raw,5,now,out _)||Check(raw,10,now.AddSeconds(-10),out _))throw new Exception("Cache fixture failed");
    }
}
