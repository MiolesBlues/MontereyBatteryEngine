using System.Buffers.Binary;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
namespace Monterey.Batteries;

// Experimental battery-only RFCOMM sessions on already connected paired devices.
// No generic port probing, settings writes, or pairing. Samsung is receive-only.
internal static class VendorHeadsets
{
    static readonly Guid SamsungLegacy=new("00001102-0000-1000-8000-00805f9b34fd");
    static readonly Guid SamsungStandard=new("00001101-0000-1000-8000-00805f9b34fb");
    static readonly Guid SamsungNew=new("2e73a4ad-332d-41fc-90e2-16bef06523f2");
    static readonly Guid SonyV1=new("96cc203e-5068-46ad-b32d-e316f5e069ba");
    static readonly Guid SonyV2=new("956c7b26-d49a-4ba8-b03f-b17d393cb6e2");
    static readonly string[] SamsungModels={"Galaxy Buds2 Pro","Galaxy Buds2","Galaxy Buds FE","Galaxy Buds3 Pro","Galaxy Buds3","Galaxy Buds3 FE","Galaxy Buds Core"};
    static readonly string[] SonyOld={"WH-1000XM2","WH-1000XM3","WH-1000XM4","WH-XB900N"};
    static readonly string[] SonyNew={"WH-1000XM5","WH-1000XM6","WH-XB910N","WF-1000XM5"};
    internal record Target(string Name,string Address,Guid Service,bool Samsung,bool V2,bool Earbuds);
    internal static Target? Select(string name,string address,bool samsung,bool sony){
        // Require an exact known model name (optionally Sony/Samsung prefix); service UUID checked separately.
        var n=name.Trim();if(n.StartsWith("Samsung ",StringComparison.OrdinalIgnoreCase))n=n[8..];if(n.StartsWith("Sony ",StringComparison.OrdinalIgnoreCase))n=n[5..];
        bool Is(string[] a)=>a.Contains(n,StringComparer.OrdinalIgnoreCase);
        if(samsung&&n.Equals("Galaxy Buds",StringComparison.OrdinalIgnoreCase))return new(n,address,SamsungLegacy,true,false,true);
        if(samsung&&Is(new[]{"Galaxy Buds+","Galaxy Buds Plus","Galaxy Buds Live","Galaxy Buds Pro"}))return new(n,address,SamsungStandard,true,false,true);
        if(samsung&&Is(SamsungModels))return new(n,address,SamsungNew,true,false,true);
        if(sony&&Is(SonyOld))return new(n,address,SonyV1,false,false,false);
        if(sony&&Is(SonyNew))return new(n,address,SonyV2,false,true,n.StartsWith("WF-",StringComparison.OrdinalIgnoreCase));
        return null;
    }
    static ushort Crc(ReadOnlySpan<byte> b){int crc=0;foreach(byte x in b){crc^=x<<8;for(int i=0;i<8;i++)crc=((crc<<1)^((crc&0x8000)!=0?0x1021:0))&65535;}return (ushort)crc;}
    internal static Cell[] SamsungFrame(byte[] frame,bool legacy=false){
        if(frame.Length<7||frame[0]!=(legacy?0xFE:0xFD)||frame[^1]!=(legacy?0xEE:0xDD))return Array.Empty<Cell>();
        int header=BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(1));int len=legacy?frame[2]:header&0x3FF;
        if((legacy?frame[1]>1:(header&0xEC00)!=0)||len<3||frame.Length!=len+4||Crc(frame.AsSpan(3,len-2))!=BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(frame.Length-3)))return Array.Empty<Cell>();
        // Extended status layout is shared by the documented original and newer Buds; original has no case field.
        if(frame[3]!=0x61||len<(legacy?10:11))return Array.Empty<Cell>();
        var cells=new List<Cell>();
        void Add(string part,int v){if(v<=100)cells.Add(new(part,v,null,1));}
        Add("left",frame[6]);Add("right",frame[7]);
        if(!legacy&&frame[11]>0)Add("case",frame[11]); // conservatively omit ambiguous zero case (often not available)
        return cells.ToArray();
    }
    sealed class SamsungFramer(bool legacy=false) {
        readonly List<byte> buffer=new();
        public IEnumerable<byte[]> Feed(byte[] chunk){
            buffer.AddRange(chunk);if(buffer.Count>8192)buffer.Clear();
            while(buffer.Count>0){int start=buffer.IndexOf(legacy?(byte)0xFE:(byte)0xFD);if(start<0){buffer.Clear();yield break;}if(start>0)buffer.RemoveRange(0,start);if(buffer.Count<3)yield break;
                int len=legacy?buffer[2]:(buffer[1]|buffer[2]<<8)&0x3FF;if(len<3){buffer.RemoveAt(0);continue;}int total=len+4;if(buffer.Count<total)yield break;
                if(buffer[total-1]!=(legacy?0xEE:0xDD)){buffer.RemoveAt(0);continue;}var frame=buffer.GetRange(0,total).ToArray();buffer.RemoveRange(0,total);yield return frame;
            }
        }
    }
    internal record SonyPacket(byte Type,byte Seq,byte[] Data);
    internal static byte[] SonyFrame(byte type,byte seq,byte[] payload){
        var body=new byte[7+payload.Length];body[0]=type;body[1]=seq;BinaryPrimitives.WriteInt32BigEndian(body.AsSpan(2),payload.Length);payload.CopyTo(body,6);body[^1]=(byte)(body.Take(body.Length-1).Sum(x=>(int)x)&255);
        var frame=new List<byte>{0x3E};foreach(byte b in body){if(b is 0x3C or 0x3D or 0x3E){frame.Add(0x3D);frame.Add((byte)(b&0xEF));}else frame.Add(b);}frame.Add(0x3C);return frame.ToArray();
    }
    sealed class SonyFramer {
        readonly List<byte> body=new();bool inside,escape;
        public IEnumerable<SonyPacket> Feed(byte[] chunk){foreach(byte b in chunk){
            if(b==0x3E){body.Clear();inside=true;escape=false;continue;}if(!inside)continue;
            if(escape){if(b is not (0x2C or 0x2D or 0x2E)){inside=false;continue;}body.Add((byte)(b|0x10));escape=false;}
            else if(b==0x3D){escape=true;continue;}
            else if(b==0x3C){inside=false;var raw=body.ToArray();if(raw.Length<7||raw[1]>1)continue;int n=BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(2));if(n<0||n!=raw.Length-7||raw[^1]!=(byte)(raw.Take(raw.Length-1).Sum(x=>(int)x)&255))continue;yield return new(raw[0],raw[1],raw[6..^1]);}
            else body.Add(b);if(body.Count>4096){inside=false;body.Clear();}
        }}
    }
    internal static Cell[] SonyBattery(byte[] b,bool v2,bool earbuds,byte inquiry){
        if(b.Length<4||b[0]!=(v2?0x23:0x11)||b[1]!=inquiry)return Array.Empty<Cell>();
        var list=new List<Cell>();void Add(string part,int at){if(b.Length>at+1&&b[at]<=100&&b[at+1]<=1)list.Add(new(part,b[at],b[at+1]==1,1));}
        if(!earbuds&&inquiry==0&&b.Length==4)Add("main",2);
        if(earbuds&&v2&&inquiry==1&&b.Length==6){Add("left",2);Add("right",4);}
        if(earbuds&&v2&&inquiry==2&&b.Length==4)Add("case",2);
        return list.ToArray();
    }
    static async Task<byte[]> Read(DataReader reader,CancellationToken ct){uint n=await reader.LoadAsync(512).AsTask(ct);if(n==0)throw new IOException("RFCOMM closed");var bytes=new byte[n];reader.ReadBytes(bytes);return bytes;}
    static async Task Send(DataWriter writer,byte[] b,CancellationToken ct){writer.WriteBytes(b);await writer.StoreAsync().AsTask(ct);}
    static async Task<Reading?> ReadSamsung(Target t,DataReader reader,CancellationToken ct){bool legacy=t.Service==SamsungLegacy;var framer=new SamsungFramer(legacy);while(true){foreach(var frame in framer.Feed(await Read(reader,ct))){var cells=SamsungFrame(frame,legacy);if(cells.Length>0)return new("samsung-rfcomm",cells,"paired-address");}}}
    internal static bool MatchesSonyGeneration(byte[] b,bool v2)=>b.Length==(v2?8:4)&&b[0]==1&&b[1]==0;
    static async Task<Reading?> ReadSony(Target t,DataReader reader,DataWriter writer,CancellationToken ct){
        var parser=new SonyFramer();byte seq=0;var queue=new Queue<SonyPacket>();
        async Task<SonyPacket> Next(){while(queue.Count==0){foreach(var packet in parser.Feed(await Read(reader,ct)))queue.Enqueue(packet);}var p=queue.Dequeue();if(p.Type==1&&p.Data.Length==0)seq=p.Seq;else if(p.Type is 0x00 or 0x0C or 0x0E)await Send(writer,SonyFrame(1,(byte)(p.Seq^1),Array.Empty<byte>()),ct);return p;}
        // Protocol-info is a GET in both generations. Never send v2 battery opcode to a v1 device.
        await Task.Delay(400,ct);
        await Send(writer,SonyFrame(0x0C,seq,new byte[]{0,0}),ct);
        while(true){var p=await Next();if(p.Data.Length>=4&&p.Data[0]==1&&p.Data[1]==0){if(!MatchesSonyGeneration(p.Data,t.V2))return null;break;}}
        var cells=new List<Cell>();
        try{foreach(byte sub in t.Earbuds?new byte[]{1,2}:new byte[]{0}){
            await Send(writer,SonyFrame(0x0C,seq,new byte[]{t.V2?(byte)0x22:(byte)0x10,sub}),ct);
            while(true){var p=await Next();if(p.Type!=0x0C||p.Data.Length<2||p.Data[0]!=(t.V2?0x23:0x11)||p.Data[1]!=sub)continue;cells.AddRange(SonyBattery(p.Data,t.V2,t.Earbuds,sub));break;}
        }
        }catch(OperationCanceledException) when(cells.Count>0){}
        return cells.Count>0?new("sony-mdr",cells.ToArray(),"paired-address"):null;
    }
    internal static async Task<Reading?> Query(Target t,Action<string> diagnostic,bool trace){
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(6));var ct=cts.Token;
        try{
            using var dev=await BluetoothDevice.FromBluetoothAddressAsync(Convert.ToUInt64(t.Address,16)).AsTask(ct);
            if(dev==null||dev.ConnectionStatus!=BluetoothConnectionStatus.Connected)return null;
            var found=await dev.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(t.Service),BluetoothCacheMode.Cached).AsTask(ct);
            try{
                if(found.Error!=BluetoothError.Success||found.Services.Count!=1){diagnostic($"Vendor headset {t.Name}: service unavailable or ambiguous ({found.Error})");return null;}
                var svc=found.Services[0];using var socket=new StreamSocket();
                await socket.ConnectAsync(svc.ConnectionHostName,svc.ConnectionServiceName,SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(ct);
                using var reader=new DataReader(socket.InputStream){InputStreamOptions=InputStreamOptions.Partial};
                using var writer=new DataWriter(socket.OutputStream);
                var result=t.Samsung?await ReadSamsung(t,reader,ct):await ReadSony(t,reader,writer,ct);
                if(trace||result==null)diagnostic($"Vendor headset {t.Name}: {(result==null?"no valid battery":"battery reported")}");return result;
            }finally{foreach(var svc in found.Services)svc.Dispose();}
        }catch(OperationCanceledException){diagnostic($"Vendor headset {t.Name}: timeout; standard providers retained");return null;}
        catch(Exception e){diagnostic($"Vendor headset {t.Name}: {e.Message}");return null;}
    }
    public static void SelfTest(){
        // Public Buds2 capture (omarchy-headphones PROTOCOL.md), not a local hardware test.
        var raw=Convert.FromHexString("fd2a00610b031212010111000000bf22010040014001030003660002001000000000110200010000400000993ddd");
        var cells=SamsungFrame(raw);if(cells.Length!=2||cells[0].Percent!=18||cells[1].Percent!=18)throw new Exception("Samsung capture fixture");
        var original=Convert.FromHexString("FE010A6101003445010000AB7BEE");
        var legacyCrc=Crc(original.AsSpan(3,8));BinaryPrimitives.WriteUInt16LittleEndian(original.AsSpan(original.Length-3),legacyCrc);
        if(SamsungFrame(original,true).Length!=2||SamsungFrame(original,true)[0].Percent!=52||SamsungFrame(original,true)[1].Percent!=69||SamsungFrame(original).Length!=0)throw new Exception("Samsung legacy fixture");
        var sf=new SamsungFramer();if(sf.Feed(raw[..8]).Any()||sf.Feed(raw[8..].Concat(raw).ToArray()).Count()!=2)throw new Exception("Samsung stream fixture");
        raw[6]^=1;if(SamsungFrame(raw).Length!=0)throw new Exception("Samsung checksum fixture");
        var p=SonyFrame(0x0C,1,new byte[]{0x23,0,0x3C,0});var parser=new SonyFramer();if(parser.Feed(p[..4]).Any()||!parser.Feed(p[4..]).Single().Data.SequenceEqual(new byte[]{0x23,0,0x3C,0}))throw new Exception("Sony stream fixture");
        p[^2]^=1;if(new SonyFramer().Feed(p).Any())throw new Exception("Sony checksum fixture");
        if(SonyBattery(new byte[]{0x23,0,87,0},true,false,0).Single()!=new Cell("main",87,false,1)||SonyBattery(new byte[]{0x23,0,87,0},false,false,0).Length!=0||SonyBattery(new byte[]{0x23,1,77,0,82,1},true,true,1).Length!=2)throw new Exception("Sony battery fixture");
        if(!MatchesSonyGeneration(Convert.FromHexString("01007000"),false)||!MatchesSonyGeneration(Convert.FromHexString("0100030020160000"),true)||MatchesSonyGeneration(Convert.FromHexString("01007000"),true))throw new Exception("Sony generation guard fixture");
        if(Select("WH-1000XM4","0",false,true)?.V2!=false||Select("WH-1000XM5","0",false,true)?.V2!=true||Select("Unknown","0",true,true)!=null||Select("Galaxy Buds2","0",true,false)?.Service!=SamsungNew)throw new Exception("Vendor allowlist fixture");
    }
}
