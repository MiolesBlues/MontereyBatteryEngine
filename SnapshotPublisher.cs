using System.Text;
using System.Text.Json;

// The caller holds the output lock before acquiring the scan lock, as the legacy PS writer does.
internal static class SnapshotPublisher
{
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MontereyBatteryEngine","batteries.json");
    public static void Publish(string path,string json){
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        if(root.GetProperty("schemaVersion").GetInt32()!=2 || root.GetProperty("devices").ValueKind!=JsonValueKind.Array || !DateTimeOffset.TryParse(root.GetProperty("observedAt").GetString(),out _))
            throw new FormatException("Unexpected snapshot schema");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var bytes=Encoding.UTF8.GetBytes(json);f.Write(bytes);f.Flush(true);
            }
            // Same-directory rename/replace. Readers should allow FileShare.Delete.
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{try{File.Delete(temp);}catch{}}
    }
    public static void SelfTest(){
        var dir=Path.Combine(Path.GetTempPath(),"MontereySnapshotTest-"+Guid.NewGuid().ToString("N"));
        var path=Path.Combine(dir,"batteries.json");
        const string first="{\"schemaVersion\":2,\"observedAt\":\"2026-01-01T00:00:00Z\",\"devices\":[]}";
        const string second="{\"schemaVersion\":2,\"observedAt\":\"2026-01-01T00:01:00Z\",\"devices\":[]}";
        try{
            Publish(path,first);if(File.ReadAllText(path)!=first)throw new Exception("Initial snapshot fixture failed");
            Publish(path,second);if(File.ReadAllText(path)!=second)throw new Exception("Replacement snapshot fixture failed");
            try{Publish(path,"{}");throw new Exception("Invalid snapshot accepted");}catch(KeyNotFoundException){}
            if(File.ReadAllText(path)!=second)throw new Exception("Previous snapshot not preserved");
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
}
