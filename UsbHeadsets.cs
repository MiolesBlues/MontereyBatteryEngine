using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using HidSharp;
using HidSharp.Reports;
namespace Monterey.Batteries;

// Explicit VID/PID + vendor collection + report IDs; only battery/status queries.
internal static class UsbHeadsets
{
    enum Family { Corsair, Arctis7, Nova7Coarse, Nova7Percent, HyperXAlpha }
    record Spec(int Vid,int Pid,string Name,Family Family,uint UsagePage,uint? Usage,byte OutId,byte InId);
    static readonly Spec[] Supported=MakeSpecs();
    static Spec[] MakeSpecs(){
        var s=new List<Spec>{
            new(0x1B1C,0x1B2A,"Corsair VOID PRO Wireless",Family.Corsair,0xFFC5,1,0xC9,0x64),
            new(0x1038,0x1260,"SteelSeries Arctis 7",Family.Arctis7,0xFF43,0x0202,6,6),
            new(0x1038,0x12AD,"SteelSeries Arctis 7 (2019)",Family.Arctis7,0xFF43,0x0202,6,6),
            new(0x03F0,0x098D,"HyperX Cloud Alpha Wireless",Family.HyperXAlpha,0xFF43,null,0x21,0x21)
        };
        foreach(int pid in new[]{0x2202,0x2206,0x220A,0x223A,0x227A,0x22A4})s.Add(new(0x1038,pid,"SteelSeries Arctis Nova 7 family",Family.Nova7Coarse,0xFFC0,1,0,0));
        foreach(int pid in new[]{0x22A1,0x227E,0x2258,0x229E,0x22AD,0x22A9,0x22A5,0x22A7})s.Add(new(0x1038,pid,"SteelSeries Arctis Nova 7 family (percentage)",Family.Nova7Percent,0xFFC0,1,0,0));
        return s.ToArray();
    }
    record Result(bool? Connected,Cell? Cell);
    static bool Prefix(byte[] b,params byte[] prefix)=>b.Length>=prefix.Length&&b.AsSpan(0,prefix.Length).SequenceEqual(prefix);
    static Result? Corsair(byte[] b){
        if(b.Length<5||!Prefix(b,0x64,0)||b[3]!=0xB1)return null;
        if(b[4]==0)return new(false,null);
        int percent=b[2]&0x7F;
        if(percent>100||b[4] is not (1 or 2 or 4 or 5))return null;
        bool? charging=b[4] switch{5=>true,4=>null,_=>false}; // 4 is ambiguous (full/charging in public implementations).
        return new(true,new("main",percent,charging,1));
    }
    static Result? Arctis7(byte[] b)=>b.Length>=3&&Prefix(b,6,0x18)&&b[2]<=100?new(true,new("main",b[2],null,1)):null;
    static Result? Nova7(byte[] b,bool coarse){
        // HidSharp includes a leading zero for unnumbered reports.
        int offset=Prefix(b,0,0xB0)?1:0;
        if(b.Length<offset+4||b[offset]!=0xB0)return null;
        int connection=b[offset+1],level=b[offset+2],charge=b[offset+3];
        if(connection!=3)return connection==0?new(false,null):null;
        if(level>(coarse?4:100))return null;
        bool? charging=charge switch{1=>true,0 or 3=>false,_=>null};
        return new(true,new("main",coarse?level*25:level,charging,coarse?25:1));
    }
    static byte? AlphaValue(byte[] b,byte command)=>b.Length>=4&&Prefix(b,0x21,0xBB,command)?b[3]:null;
    sealed class Channel
    {
        readonly HidStream stream;readonly int input,output;readonly Stopwatch total;
        public Channel(HidStream stream,int input,int output,Stopwatch total){this.stream=stream;this.input=input;this.output=output;this.total=total;}
        public byte[]? Query(byte[] request,Func<byte[],bool> match){
            int budget=(int)Math.Min(1000,6000-total.ElapsedMilliseconds);if(budget<=0||request.Length>output)return null;
            var timer=Stopwatch.StartNew();var frame=new byte[output];request.CopyTo(frame,0);
            stream.WriteTimeout=budget;stream.Write(frame,0,frame.Length);
            while(timer.ElapsedMilliseconds<budget&&total.ElapsedMilliseconds<6000){
                stream.ReadTimeout=Math.Max(1,Math.Min(budget-(int)timer.ElapsedMilliseconds,6000-(int)total.ElapsedMilliseconds));
                var buffer=new byte[input];int count=stream.Read(buffer,0,buffer.Length);if(count<=0)return null;
                var reply=buffer[..count];if(match(reply))return reply;
            }
            return null;
        }
        public Result? Read(Family family){
            if(family==Family.HyperXAlpha){
                byte? Ask(byte cmd){var r=Query(new byte[]{0x21,0xBB,cmd},b=>AlphaValue(b,cmd).HasValue);return r==null?null:AlphaValue(r,cmd);}
                byte? connected=Ask(3);if(connected==1)return new(false,null);if(connected!=2)return null;
                byte? charging=Ask(0x0C),percent=Ask(0x0B);
                if(!percent.HasValue||percent.Value>100)return new(true,null);
                return new(true,new("main",percent.Value,charging switch{0=>false,1=>true,_=>null},1));
            }
            Func<byte[],Result?> parse=family switch{Family.Corsair=>Corsair,Family.Arctis7=>Arctis7,_=>b=>Nova7(b,family==Family.Nova7Coarse)};
            byte[] request=family switch{Family.Corsair=>new byte[]{0xC9,0x64},Family.Arctis7=>new byte[]{6,0x18},_=>new byte[]{0,0xB0}};
            var data=Query(request,b=>parse(b)!=null);return data==null?null:parse(data);
        }
    }
    public static List<Device> Scan(Action<string> diagnostic){
        var results=new List<Device>();var timer=Stopwatch.StartNew();
        try{
            foreach(var d in DeviceList.Local.GetHidDevices()){
                if(timer.ElapsedMilliseconds>=6000){diagnostic("USB headset scan budget reached");break;}
                var spec=Supported.FirstOrDefault(s=>s.Vid==d.VendorID&&s.Pid==d.ProductID);if(spec==null)continue;
                try{
                    var desc=d.GetReportDescriptor();
                    bool CorrectCollection(DeviceItem i)=>i.Usages.GetAllValues().Any(u=>(u>>16)==spec.UsagePage&&(!spec.Usage.HasValue||(u&0xFFFF)==spec.Usage.Value));
                    if(!desc.TryGetReport(ReportType.Output,spec.OutId,out var outputReport)||!CorrectCollection(outputReport.DeviceItem))continue;
                    if(!desc.TryGetReport(ReportType.Input,spec.InId,out var inputReport)){
                        if(spec.Family is not (Family.Nova7Coarse or Family.Nova7Percent)||!desc.TryGetReport(ReportType.Input,0xB0,out inputReport))continue;
                    }
                    if(!ReferenceEquals(inputReport.DeviceItem,outputReport.DeviceItem))continue;
                    int input=d.GetMaxInputReportLength(),output=d.GetMaxOutputReportLength();if(input<4||output<2||input>512||output>512)continue;
                    if(spec.Family==Family.HyperXAlpha&&(input<31||output<31))continue;
                    string id=$"usb-headset:{d.VendorID:X4}:{d.ProductID:X4}:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(d.DevicePath.ToUpperInvariant())))[..24].ToLowerInvariant();
                    Result? state=null;
                    if(d.TryOpen(out var stream)){
                        using(stream){try{state=new Channel(stream,input,output,timer).Read(spec.Family);}catch(TimeoutException){}catch(IOException ex){diagnostic($"USB headset {spec.Name}: {ex.Message}");}}
                    }else diagnostic($"USB headset {spec.Name}: interface busy or inaccessible");
                    string source=spec.Family switch{Family.Corsair=>"usb-corsair-void",Family.Arctis7=>"usb-steelseries-arctis7",Family.HyperXAlpha=>"usb-hyperx-alpha",_=>"usb-steelseries-nova7"};
                    Reading? reading=state?.Cell is Cell cell?new(source,new[]{cell},"usb-hid-interface",$"{spec.Vid:X4}:{spec.Pid:X4}"):null;
                    results.Add(new(id,spec.Name,"usb-hid",state?.Connected,state?.Connected==false?"disconnected":reading==null?"unavailable":"reported",reading,Array.Empty<Reading>(),DeviceClass:"headphones",DeviceClassSource:"usb-model"));
                }catch(Exception e){diagnostic($"USB headset {spec.Name}: {e.Message}");}
            }
        }catch(Exception e){diagnostic("USB headset inventory: "+e.Message);}
        return results;
    }
    public static void SelfTest(){
        if(Corsair(new byte[]{0x64,0,0x80|72,0xB1,1})?.Cell!=new Cell("main",72,false,1)||Corsair(new byte[]{0x64,0,0,0xB1,0})?.Connected!=false||Corsair(new byte[]{0x64,0,101,0xB1,1})!=null||Corsair(new byte[]{0x64,0,50,0xB1,4})?.Cell?.Charging!=null)throw new Exception("Corsair fixture");
        if(Arctis7(new byte[]{6,0x18,75})?.Cell?.Percent!=75||Arctis7(new byte[]{6,0x24,75})!=null)throw new Exception("Arctis fixture");
        if(Nova7(new byte[]{0,0xB0,3,3,1},true)?.Cell!=new Cell("main",75,true,25)||Nova7(new byte[]{0xB0,3,83,0},false)?.Cell?.Percent!=83||Nova7(new byte[]{0xB0,3,80,0},true)!=null||Nova7(new byte[]{0xB0,0,0,0},true)?.Connected!=false)throw new Exception("Nova fixture");
        if(AlphaValue(new byte[]{0x21,0xBB,0x0B,87},0x0B)!=87||AlphaValue(new byte[]{0x21,0xBB,0x24,2},3)!=null||Supported.Select(s=>(s.Vid,s.Pid)).Distinct().Count()!=Supported.Length)throw new Exception("USB headset fixture");
    }
}
