using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using HidSharp;
using HidSharp.Reports;
namespace Monterey.Batteries;

// Passive by default. Explicit opt-in can request known Sony feature reports 0x05/0x09 on Bluetooth DualSense.
// No output reports, SetFeature, pairing, LED or haptic commands.
internal static class GamepadBattery
{
    static string? Name(int pid)=>pid switch {0x0CE6=>"DualSense",0x0DF2=>"DualSense Edge",0x05C4=>"DualShock 4",0x09CC=>"DualShock 4 v2",_=>null};
    static bool IsSense(int pid)=>pid is 0x0CE6 or 0x0DF2;
    static uint InputCrc(ReadOnlySpan<byte> b){
        uint crc=0xFFFFFFFF;
        void Add(byte x){crc^=x;for(int k=0;k<8;k++)crc=(crc>>1)^((crc&1)!=0?0xEDB88320u:0u);}
        Add(0xA1);foreach(byte x in b)Add(x);return ~crc;
    }
    internal static Cell? Decode(int pid,ReadOnlySpan<byte> b){
        if(Name(pid)==null||b.Length==0)return null;
        bool sense=IsSense(pid),bt;
        int offset;
        if(b[0]==1&&b.Length==64){bt=false;offset=sense?53:30;}
        else if(b[0]==(sense?0x31:0x11)&&b.Length==78){bt=true;offset=sense?54:32;}
        else return null; // Reject short Bluetooth reports: they have no battery field.
        if(bt&&BinaryPrimitives.ReadUInt32LittleEndian(b[^4..])!=InputCrc(b[..^4]))return null;
        int raw=b[offset],level=raw&15;
        if(sense){
            int state=raw>>4;
            if(state==2)return new("main",100,false,10);
            if(state is not (0 or 1)||level>10)return null;
            return new("main",Math.Min(100,level*10+5),state==1,10);
        }
        bool cable=(raw&16)!=0;
        if(cable&&level==11)return new("main",100,false,10);
        if(level>10)return null;
        return new("main",Math.Min(100,level*10+5),cable,10);
    }
    static int NormalizeLength(byte id,int count,bool fullUsb,bool fullBt,byte extended){
        if(id==1&&fullUsb&&!fullBt&&count>=64)return 64;
        if(id==extended&&fullBt&&count>=78)return 78;
        return 0;
    }
    // Windows reconstructs HID descriptors and may pad per-ID lengths. Use the actual
    // collection feature buffer size, not an exact reconstructed per-report length.
    // Only the two documented GET_REPORT IDs on a validated Sony BT gamepad are allowed.
    static bool CanReadFeature(int pid,bool fullBt,int maxFeature,byte reportId)=>
        IsSense(pid)&&fullBt&&maxFeature<=4096&&(reportId switch {
            0x05=>maxFeature>=41,0x09=>maxFeature>=20,_=>false
        });
    public static List<Device> ScanSony(Action<string> diagnostic,bool enhanced=false,bool trace=false){
        var result=new List<Device>();var timer=Stopwatch.StartNew();
        try{foreach(var d in DeviceList.Local.GetHidDevices()){
            if(timer.ElapsedMilliseconds>=4000){diagnostic("Sony HID scan budget reached");break;}
            string? name=Name(d.ProductID);if(d.VendorID!=0x054C||name==null)continue;
            try{
                var desc=d.GetReportDescriptor();
                bool GamepadCollection(DeviceItem i)=>i.Usages.GetAllValues().Any(u=>u==0x00010005||u==0x00010004);
                byte extended=IsSense(d.ProductID)?(byte)0x31:(byte)0x11;
                bool Has(byte id,int length)=>desc.TryGetReport(ReportType.Input,id,out var r)&&r.Length==length&&GamepadCollection(r.DeviceItem);
                bool fullBt=Has(extended,78),fullUsb=Has(1,64);
                if(!fullUsb&&!fullBt)continue;
                int size=d.GetMaxInputReportLength();if(size<64||size>4096)continue;
                Guid? cid=Native.ContainerForInterface(d.DevicePath);
                string id=cid is Guid g?$"controller-container:{g:D}":"sony-hid:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(d.DevicePath.ToUpperInvariant())))[..24].ToLowerInvariant();
                if(result.Any(x=>x.Id==id&&x.Reading!=null))continue;
                Cell? cell=null;
                var seen=new Dictionary<(byte Id,int Length),int>();int rejected=0;
                string activation="not-requested";
                int maxFeature=d.GetMaxFeatureReportLength();
                string FeatureInfo(byte rid)=>desc.TryGetReport(ReportType.Feature,rid,out var f)?
                    $"{f.Length}B/gamepad={GamepadCollection(f.DeviceItem)}":"missing";
                string featureInfo=$"maxFeature={maxFeature}, feature05={FeatureInfo(0x05)}, feature09={FeatureInfo(0x09)}";
                if(d.TryOpen(out var stream)){
                    using(stream){
                        var buffer=new byte[size];
                        void ReadWindow(int milliseconds){
                            var local=Stopwatch.StartNew();
                            try{while(cell==null&&local.ElapsedMilliseconds<milliseconds&&timer.ElapsedMilliseconds<4000){
                                stream.ReadTimeout=Math.Max(1,Math.Min(milliseconds-(int)local.ElapsedMilliseconds,4000-(int)timer.ElapsedMilliseconds));
                                int count=stream.Read(buffer,0,buffer.Length);if(count<=0)break;
                                var key=(buffer[0],count);seen[key]=seen.GetValueOrDefault(key)+1;
                                int length=NormalizeLength(buffer[0],count,fullUsb,fullBt,extended);
                                if(length==0)continue;
                                cell=Decode(d.ProductID,buffer.AsSpan(0,length));if(cell==null)rejected++;
                            }}catch(TimeoutException){}catch(IOException ex){diagnostic($"Sony HID {name}: {ex.Message}");}
                        }
                        // The collection is already validated as a known Sony Bluetooth gamepad
                        // by its 78-byte extended input report. Do not rely on exact feature
                        // lengths reconstructed by Windows/HidSharp. Only explicit opt-in can
                        // issue these known read-only feature requests (which can switch modes).
                        bool canActivate=enhanced&&fullBt&&IsSense(d.ProductID);
                        ReadWindow(canActivate?180:800);
                        if(cell==null&&canActivate&&timer.ElapsedMilliseconds<4000){
                            var attempts=new List<string>();
                            foreach(byte rid in new byte[]{0x05,0x09}){
                                if(cell!=null||timer.ElapsedMilliseconds>=4000)break;
                                // Do not change modes if no basic input was actually observed,
                                // or if extended packets are already arriving but fail validation.
                                if(!seen.Keys.Any(k=>k.Id==1)||seen.Keys.Any(k=>k.Id==extended)){
                                    attempts.Add("skipped-input-state");break;
                                }
                                if(!CanReadFeature(d.ProductID,fullBt,maxFeature,rid)){
                                    attempts.Add($"feature-{rid:X2}-unsupported-buffer");continue;
                                }
                                var featureBuffer=new byte[maxFeature];featureBuffer[0]=rid;
                                try{
                                    stream.ReadTimeout=800;stream.WriteTimeout=800;
                                    stream.GetFeature(featureBuffer);
                                    attempts.Add($"feature-{rid:X2}-read");
                                }catch(Exception e){
                                    attempts.Add($"feature-{rid:X2}-failed");
                                    diagnostic($"Sony HID {name}: feature 0x{rid:X2} read failed: {e.Message}");
                                }
                                ReadWindow(1000);
                            }
                            activation=attempts.Count==0?"not-attempted":string.Join("+",attempts);
                        }else if(cell!=null&&canActivate)activation="already-readable";
                    }
                }else{activation="open-failed";diagnostic($"Sony HID {name}: interface busy or inaccessible");}
                if(trace||cell==null){
                    string summary=seen.Count==0?"none":string.Join(", ",seen.OrderBy(k=>k.Key.Id).ThenBy(k=>k.Key.Length).Select(k=>$"0x{k.Key.Id:X2}/{k.Key.Length}B x{k.Value}"));
                    diagnostic($"Sony HID {name}: USB={fullUsb}, BT={fullBt}, maxInput={size}, {featureInfo}, reports={summary}, rejectedFull={rejected}, activation={activation}, battery={(cell==null?"unavailable":"reported")}");
                }
                Reading? reading=cell==null?null:new("sony-hid",new[]{cell},cid.HasValue?"device-container":"hid-interface",$"054C:{d.ProductID:X4}");
                var item=new Device(id,name,"controller",true,reading==null?"unavailable":"reported",reading,Array.Empty<Reading>(),ContainerId:cid,DeviceClass:"gamepad",DeviceClassSource:"hid-model");
                int idx=result.FindIndex(x=>x.Id==id);if(idx<0)result.Add(item);else if(reading!=null)result[idx]=item;
            }catch(Exception e){diagnostic($"Sony HID {name}: {e.Message}");}
        }}catch(Exception e){diagnostic("Sony HID inventory: "+e.Message);}
        return result;
    }
    [StructLayout(LayoutKind.Sequential)] struct BatteryInfo {public byte Type,Level;}
    [DllImport("xinput1_4.dll",ExactSpelling=true)] static extern uint XInputGetBatteryInformation(uint userIndex,byte devType,out BatteryInfo battery);
    static string? Level(byte type,byte level)=>type is 2 or 3?level switch{0=>"empty",1=>"low",2=>"medium",3=>"full",_=>null}:null;
    public static List<Device> ScanXInput(Action<string> diagnostic){
        var result=new List<Device>();
        try{for(uint slot=0;slot<4;slot++){
            if(XInputGetBatteryInformation(slot,0,out var b)!=0||b.Type==0)continue;
            var level=Level(b.Type,b.Level);
            // Win32 XInput provides categories, not percentages; preserve that distinction.
            result.Add(new($"xinput-slot:{slot}",$"XInput controller {slot+1}","controller",true,level!=null?"coarse-level":b.Type==1?"wired-or-no-battery":"unavailable",null,Array.Empty<Reading>(),DeviceClass:"gamepad",DeviceClassSource:"xinput",BatteryLevel:level,BatteryLevelSource:level==null?null:"xinput"));
        }}catch(Exception e){diagnostic("XInput: "+e.Message);}
        return result;
    }
    public static void SelfTest(){
        if(!CanReadFeature(0x0CE6,true,547,0x05)||!CanReadFeature(0x0CE6,true,547,0x09)||!CanReadFeature(0x0CE6,true,4096,0x05)||!CanReadFeature(0x0CE6,true,64,0x05)||!CanReadFeature(0x0DF2,true,64,0x09)||!CanReadFeature(0x0CE6,true,41,0x05)||CanReadFeature(0x0CE6,true,40,0x05)||CanReadFeature(0x0CE6,true,19,0x09)||CanReadFeature(0x0CE6,false,64,0x05)||CanReadFeature(0x05C4,true,64,0x05)||CanReadFeature(0x0CE6,true,4097,0x05)||CanReadFeature(0x0CE6,true,64,0xF0))throw new Exception("Sony feature request policy fixture");
        if(NormalizeLength(1,78,false,true,0x31)!=0||NormalizeLength(0x31,78,false,true,0x31)!=78||NormalizeLength(0x31,77,false,true,0x31)!=0||NormalizeLength(1,64,true,false,0x31)!=64)throw new Exception("Sony report framing fixture");
        byte[] u=new byte[64];u[0]=1;u[53]=0x16;
        if(Decode(0x0CE6,u)!=new Cell("main",65,true,10)||Decode(0x0DF2,u)?.Percent!=65)throw new Exception("DualSense USB fixture");
        u[53]=0xA0;if(Decode(0x0CE6,u)!=null)throw new Exception("DualSense error fixture");
        u[30]=0x1B;if(Decode(0x05C4,u)!=new Cell("main",100,false,10))throw new Exception("DS4 USB fixture");
        byte[] b=new byte[78];b[0]=0x31;b[54]=0x05;BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(74),InputCrc(b.AsSpan(0,74)));
        if(Decode(0x0CE6,b)!=new Cell("main",55,false,10))throw new Exception("DualSense BT fixture");
        b[10]^=1;if(Decode(0x0CE6,b)!=null)throw new Exception("Sony CRC fixture");
        b=new byte[78];b[0]=0x11;b[32]=0x03;BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(74),InputCrc(b.AsSpan(0,74)));
        if(Decode(0x09CC,b)!=new Cell("main",35,false,10)||Decode(0x09CC,new byte[]{1,0,0})!=null||Decode(0x1234,b)!=null)throw new Exception("DS4 BT fixture");
        if(Level(2,1)!="low"||Level(3,3)!="full"||Level(1,3)!=null||Level(255,3)!=null||Level(2,4)!=null)throw new Exception("XInput fixture");
    }
}
