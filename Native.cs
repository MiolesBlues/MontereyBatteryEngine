using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
namespace Monterey.Batteries;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte AC, Flag, Percent, Saver; public uint Life, FullLife; }
    [DllImport("kernel32.dll")] [return:MarshalAs(UnmanagedType.Bool)] static extern bool GetSystemPowerStatus(out PowerStatus status);
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid fmtid; public uint pid; public Key(string id,uint p){fmtid=new(id);pid=p;} }
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_Device_ID_List_SizeW(out uint len,string? filter,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_Device_ID_ListW(string? filter,[Out] char[] buffer,uint len,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_DevNode_PropertyW(uint node,ref Key key,out uint type,[Out] byte[] buffer,ref uint size,uint flags);
    static byte[]? Prop(uint node,Key key,uint wanted)
    {
        byte[] b=new byte[2048];uint size=(uint)b.Length;
        return CM_Get_DevNode_PropertyW(node,ref key,out uint t,b,ref size,0)==0 && t==wanted && size<=b.Length?b[..(int)size]:null;
    }
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint CM_Get_Device_Interface_PropertyW(string path,ref Key key,out uint type,[Out] byte[] buffer,ref uint size,uint flags);
    public static Guid? ContainerForInterface(string path){
        if(string.IsNullOrWhiteSpace(path)||!path.StartsWith(@"\\?\",StringComparison.Ordinal))return null;
        var key=new Key("78C34FC8-104A-4ACA-9EA4-524D52996E57",256);
        byte[] bytes=new byte[4096];uint size=(uint)bytes.Length;
        if(CM_Get_Device_Interface_PropertyW(path,ref key,out uint type,bytes,ref size,0)!=0||type!=0x12||size<2||size>bytes.Length||size%2!=0)return null;
        string instance=Encoding.Unicode.GetString(bytes,0,(int)size).TrimEnd('\0');
        if(CM_Locate_DevNodeW(out uint node,instance,0)!=0)return null;
        var data=Prop(node,new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C",2),0x0D);
        return data is {Length:16}?Identity.Parse(new Guid(data)):null;
    }
    public static Reading? Laptop()
    {
        if(!GetSystemPowerStatus(out var p) || p.Flag==255 || (p.Flag&128)!=0 || p.Percent>100)return null;
        return new("system-power",new[]{new Cell("main",p.Percent,(p.Flag&8)!=0,1)},"local");
    }
    public static Dictionary<string,Reading> BluetoothProperties(out Dictionary<string,HashSet<Guid>> containers,out Dictionary<string,HashSet<uint>> classes)
    {
        var result=new Dictionary<string,Reading>(StringComparer.OrdinalIgnoreCase);
        containers=new(StringComparer.OrdinalIgnoreCase);
        classes=new(StringComparer.OrdinalIgnoreCase);
        const uint Present=0x100;
        if(CM_Get_Device_ID_List_SizeW(out uint len,null,Present)!=0 || len==0)return result;
        var chars=new char[len];
        if(CM_Get_Device_ID_ListW(null,chars,len,Present)!=0)return result;
        var candidates=new Dictionary<string,HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach(string id in new string(chars).Split('\0',StringSplitOptions.RemoveEmptyEntries))
        {
            if(!id.StartsWith("BTH",StringComparison.OrdinalIgnoreCase))continue;
            var matches=Regex.Matches(id,@"(?:DEV_|BLUETOOTHDEVICE_|&)([0-9A-F]{12})(?=[\\_&]|$)",RegexOptions.IgnoreCase);
            if(matches.Count==0 || CM_Locate_DevNodeW(out uint node,id,0)!=0)continue;
            string address=matches[^1].Groups[1].Value.ToUpperInvariant();
            // Collect identities even when Windows has no battery property.
            var cid=Prop(node,new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C",2),0x0D); // DEVPROP_TYPE_GUID
            if(cid is {Length:16}){
                var container=new Guid(cid);
                if(Identity.Valid(container)){
                    if(!containers.TryGetValue(address,out var ids))containers[address]=ids=new();
                    ids.Add(container);
                }
            }
            var cod=Prop(node,new("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A",10),7)??Prop(node,new("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A",4),7);
            if(cod is {Length:4}){uint value=BitConverter.ToUInt32(cod);if(value!=0){if(!classes.TryGetValue(address,out var codes))classes[address]=codes=new();codes.Add(value);}}
            var b=Prop(node,new("104EA319-6EE2-4701-BD47-8DDBF425BBE5",2),3); // DEVPROP_TYPE_BYTE
            if(b is not {Length:1} || b[0]>100)continue;
            if(!candidates.TryGetValue(address,out var vals))candidates[address]=vals=new();
            vals.Add(b[0]);
        }
        foreach(var p in candidates)if(p.Value.Count==1)result[p.Key]=new("windows-pnp",new[]{new Cell("main",p.Value.Single(),null,0)},"paired-address");
        return result;
    }
}
