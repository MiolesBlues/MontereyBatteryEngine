using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using HidSharp;
using HidSharp.Reports;
namespace Monterey.Batteries;

// Experimental read-only HID++ 2.0 provider for known USB receivers.
// Never writes configuration registers, pairs devices, or opens keyboard/mouse reports.
internal static class Logitech
{
    static readonly HashSet<int> ReceiverPids = new(){0xC52B,0xC532,0xC548};
    const int TimeoutMs=400;
    static byte[] Frame(byte slot,byte feature,byte function,byte softwareId,byte[] parameters,int length=20){
        if(length<20||parameters.Length>16||function>15||softwareId is 0 or >15)throw new ArgumentException("Invalid HID++ request");
        var b=new byte[length];b[0]=0x11;b[1]=slot;b[2]=feature;b[3]=(byte)((function<<4)|softwareId);parameters.CopyTo(b,4);return b;
    }
    static byte[]? Payload(byte[] b,int n,byte slot,byte feature,byte command){
        if(n<7||n>b.Length||b[1]!=slot||b[2]!=feature||b[3]!=command)return null;
        int len=b[0] switch{0x10=>7,0x11=>20,_=>0};
        return len>=7&&n>=len?b[4..len]:null;
    }
    static Cell? Decode(bool unified,byte[]? caps,byte[]? data){
        if(data==null||data.Length<3||data[0]>100||data[2]>4)return null;
        if(unified&&(caps==null||caps.Length<2||(caps[1]&2)==0))return null;
        if(!unified&&data[0]==0&&data[2]!=0&&data[2]!=3)return null;
        int percent=!unified&&data[2]==3&&data[0]==0?100:data[0];
        bool charging=data[2] is 1 or 2 or 4;
        return new("main",percent,charging,unified?1:0);
    }
    sealed class Channel
    {
        readonly HidStream stream;readonly int input,output;readonly Stopwatch total;byte sw=10;
        public Channel(HidStream stream,int input,int output,Stopwatch total){this.stream=stream;this.input=input;this.output=output;this.total=total;}
        public byte[]? Read(byte slot,byte feature,byte function,params byte[] parameters){
            if(total.ElapsedMilliseconds>=6000)return null;
            sw=(byte)(sw%15+1);byte command=(byte)((function<<4)|sw);
            var request=Frame(slot,feature,function,sw,parameters,output);
            var clock=Stopwatch.StartNew();
            try{
                stream.WriteTimeout=TimeoutMs;stream.Write(request,0,request.Length);
                var b=new byte[input];
                while(clock.ElapsedMilliseconds<TimeoutMs&&total.ElapsedMilliseconds<6000){
                    stream.ReadTimeout=Math.Max(1,Math.Min(TimeoutMs-(int)clock.ElapsedMilliseconds,6000-(int)total.ElapsedMilliseconds));
                    int n=stream.Read(b,0,b.Length);if(n==0)return null;
                    if(n>=7&&b[1]==slot&&b[2]==0xFF&&b[3]==feature&&b[4]==command)return null;
                    if(n>=7&&b[1]==slot&&b[2]==0x8F&&b[3]==feature&&b[4]==command)return null;
                    var data=Payload(b,n,slot,feature,command);if(data!=null)return data;
                }
            }catch(TimeoutException){}catch(IOException){}
            return null;
        }
        public byte Feature(byte slot,int id){var b=Read(slot,0,0,(byte)(id>>8),(byte)id,0);return b is {Length:>=1} && b[0]!=0xFF?b[0]:(byte)0;}
        public Cell? Battery(byte slot,out string source){
            source="logitech-hidpp-1004";
            byte idx=Feature(slot,0x1004);
            if(idx!=0){var caps=Read(slot,idx,0);if(caps is {Length:>=2}&&(caps[1]&2)!=0){var cell=Decode(true,caps,Read(slot,idx,1));if(cell!=null)return cell;}}
            source="logitech-hidpp-1000";idx=Feature(slot,0x1000);
            return idx!=0?Decode(false,null,Read(slot,idx,0)):null;
        }
        public string? Name(byte slot){
            byte idx=Feature(slot,0x0005);if(idx==0)return null;
            var count=Read(slot,idx,0);if(count==null||count.Length==0||count[0]==0||count[0]>64)return null;
            var bytes=new List<byte>();
            while(bytes.Count<count[0]){var chunk=Read(slot,idx,1,(byte)bytes.Count);if(chunk==null||chunk.Length==0)return null;bytes.AddRange(chunk.Take(count[0]-bytes.Count));}
            string name=Encoding.UTF8.GetString(bytes.ToArray()).Trim('\0',' ');
            return string.IsNullOrWhiteSpace(name)||name.Any(char.IsControl)?null:name;
        }
    }
    public static List<Device> Scan(Action<string> diagnostic){
        var results=new List<Device>();var total=Stopwatch.StartNew();
        try{
            foreach(var d in DeviceList.Local.GetHidDevices(0x046D).Where(d=>ReceiverPids.Contains(d.ProductID))){
                if(total.ElapsedMilliseconds>=6000){diagnostic("Logitech scan budget reached");break;}
                try{
                    int input=d.GetMaxInputReportLength(),output=d.GetMaxOutputReportLength();
                    if(input<20||output<20||input>64||output>64)continue;
                    var desc=d.GetReportDescriptor();
                    if(!desc.TryGetReport(ReportType.Input,0x11,out _)||!desc.TryGetReport(ReportType.Output,0x11,out _))continue;
                    if(!d.TryOpen(out var stream)){diagnostic($"Logitech HID++ {d.ProductID:X4}: interface busy or inaccessible");continue;}
                    using(stream){
                        var ch=new Channel(stream,input,output,total);
                        string receiver=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(d.DevicePath.ToUpperInvariant())))[..24].ToLowerInvariant();
                        for(byte slot=1;slot<=6&&total.ElapsedMilliseconds<6000;slot++){
                            var cell=ch.Battery(slot,out var source);if(cell==null)continue;
                            string name=ch.Name(slot)??$"Logitech device (slot {slot})";
                            if(!name.StartsWith("Logitech",StringComparison.OrdinalIgnoreCase)&&!name.StartsWith("Logi ",StringComparison.OrdinalIgnoreCase))name="Logitech "+name;
                            results.Add(new($"logitech-receiver:{receiver}:{slot}",name,"usb-hid",true,"reported",new Reading(source,new[]{cell},"receiver-slot"),Array.Empty<Reading>()));
                        }
                    }
                }catch(Exception e){diagnostic($"Logitech HID++ {d.ProductID:X4}: {e.Message}");}
            }
        }catch(Exception e){diagnostic("Logitech inventory: "+e.Message);}
        if(total.ElapsedMilliseconds>=6000)diagnostic("Logitech scan budget reached; some slots may not have been checked");
        return results;
    }
    public static void SelfTest(){
        var frame=Frame(2,0,0,11,new byte[]{0x10,0x04,0});
        if(frame.Length!=20||frame[0]!=0x11||frame[1]!=2||frame[3]!=11||frame[4]!=0x10||frame[5]!=4)throw new Exception("HID++ frame fixture");
        var reply=new byte[20];reply[0]=0x11;reply[1]=2;reply[2]=7;reply[3]=0x1B;reply[4]=73;reply[5]=4;reply[6]=1;
        var p=Payload(reply,20,2,7,0x1B);
        if(p==null||Decode(true,new byte[]{15,3},p)!=new Cell("main",73,true,1)||Decode(true,new byte[]{15,1},p)!=null||Payload(reply,20,3,7,0x1B)!=null||Payload(reply,6,2,7,0x1B)!=null||Payload(reply,20,2,7,0x1C)!=null)throw new Exception("HID++ response fixture");
        if(Decode(false,null,new byte[]{60,20,0})!=new Cell("main",60,false,0)||Decode(false,null,new byte[]{0,0,1})!=null||Decode(false,null,new byte[]{0,0,3})?.Percent!=100)throw new Exception("HID++ legacy fixture");
    }
}
