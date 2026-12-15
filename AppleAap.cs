using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace Monterey.Batteries;

// Optional transport for an already installed MagicAAP profile driver. No driver installation.
// AAP framing: https://github.com/librepods-org/librepods/blob/main/docs/AAP%20Definitions.md
// Interface contract: https://github.com/StarNumber12046/airpods-head-track/blob/main/src/bluetooth.rs
internal static class AppleAap
{
    static readonly Guid InterfaceId = new("9eec98bb-3c54-45d4-a843-7900c4635e08");
    static readonly byte[] Handshake = Convert.FromHexString("00000400010002000000000000000000");
    static readonly byte[] Subscribe = Convert.FromHexString("040004000F00FFFFFFFF");
    static readonly byte[] BatteryHeader = Convert.FromHexString("040004000400");
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid interfaceClass, string? deviceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern uint CM_Get_Device_Interface_ListW(ref Guid interfaceClass, string? deviceId, [Out] char[] buffer, uint length, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true, ExactSpelling=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    internal static Reading? Decode(ReadOnlySpan<byte> packet, string? model=null)
    {
        if(packet.Length<7 || !packet[..6].SequenceEqual(BatteryHeader))return null;
        int count=packet[6];
        if(count<1 || count>4 || packet.Length!=7+5*count)return null;
        var cells=new List<Cell>();var seen=new HashSet<byte>();
        for(int i=0;i<count;i++){
            int offset=7+5*i;byte component=packet[offset], percent=packet[offset+2], status=packet[offset+3];
            string? part=component switch{1=>"main",2=>"right",4=>"left",8=>"case",_=>null};
            if(part==null||!seen.Add(component)||packet[offset+1]!=1||packet[offset+4]!=1)return null;
            if(status==4)continue; // disconnected component: never promote a stale percentage
            if(percent>100||status is not (0 or 1 or 2))return null;
            cells.Add(new(part,percent,status==1?true:status==2?false:null,1));
        }
        return cells.Count==0?null:new("apple-aap",cells.ToArray(),"device-container",model);
    }
    internal static string[] PresentInterfaces()
    {
        var id=InterfaceId;
        for(int retry=0;retry<3;retry++){
            uint result=CM_Get_Device_Interface_List_SizeW(out uint size,ref id,null,0);
            if(result!=0)throw new IOException($"AAP interface size CR=0x{result:X}");
            if(size<=1)return Array.Empty<string>();
            if(size>65536)throw new IOException("AAP interface list too large");
            var buffer=new char[(int)size];
            result=CM_Get_Device_Interface_ListW(ref id,null,buffer,size,0);
            if(result==0)return new string(buffer).Split('\0',StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(result!=0x1A)throw new IOException($"AAP interface list CR=0x{result:X}"); // CR_BUFFER_SMALL
        }
        throw new IOException("AAP interface list changed during enumeration");
    }
    internal static bool IsCandidate(Device d,string? boundAddress)=>d.Kind=="bluetooth"&&d.Connected==true&&
        (d.Name.Contains("AirPods",StringComparison.OrdinalIgnoreCase)||d.Name.Contains("Beats",StringComparison.OrdinalIgnoreCase)||
         (boundAddress!=null&&d.Addresses?.Contains(boundAddress)==true)||d.Reading?.Source=="apple-ble"||d.Alternatives.Any(r=>r.Source=="apple-ble"));
    internal static async Task<Reading?> Query(string path,string? model,Action<string> diagnostic,bool trace)
    {
        // Cancellation is best effort for a third-party kernel driver. The caller also has a wall deadline.
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(5));var token=cts.Token;
        var work=Task.Run<Reading?>(async ()=>{
            try{
                token.ThrowIfCancellationRequested();
                // No sharing: do not compete with another AAP client. No generic path input.
                using var handle=CreateFileW(path,0xC0000000,0,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
                if(handle.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
                token.ThrowIfCancellationRequested();
                using var stream=new FileStream(handle,FileAccess.ReadWrite,1,true);
                await stream.WriteAsync(Handshake.AsMemory(),token);
                // The notification request is session-local; no ANC, feature flags, rename or other settings.
                await Task.Delay(150,token);
                await stream.WriteAsync(Subscribe.AsMemory(),token);
                var buffer=new byte[4096];int packets=0;
                while(packets<128){
                    int n=await stream.ReadAsync(buffer.AsMemory(),token);
                    if(n==0)break;
                    packets++;
                    if(trace)diagnostic($"Apple AAP packet: length={n}, opcode={(n>=6?$"0x{buffer[4]:X2}{buffer[5]:X2}":"unknown")}");
                    var reading=Decode(buffer.AsSpan(0,n),model);
                    if(reading!=null)return reading;
                }
                diagnostic("Apple AAP: no valid battery notification; BLE fallback");return null;
            }catch(OperationCanceledException){return null;}
            catch(Exception e){if(!token.IsCancellationRequested)diagnostic($"Apple AAP: {e.GetType().Name}: {e.Message}; BLE fallback");return null;}
        });
        try{
            var result=await work.WaitAsync(TimeSpan.FromSeconds(6));
            if(result==null&&token.IsCancellationRequested)diagnostic("Apple AAP: notification deadline; BLE fallback");
            return result;
        }catch(TimeoutException){cts.Cancel();diagnostic("Apple AAP: driver I/O deadline; BLE fallback");return null;}
    }
    internal static void SelfTest(){
        var triple=Decode(Convert.FromHexString("04000400040003020164020104016301010801110201"));
        if(triple==null||triple.Cells.Length!=3||triple.Cells.Single(c=>c.Part=="right").Percent!=100||triple.Cells.Single(c=>c.Part=="left").Charging!=true||triple.Cells.Single(c=>c.Part=="case").Percent!=17)throw new Exception("AAP public battery fixture failed");
        var single=Decode(Convert.FromHexString("040004000400010101370201"),"202D");
        if(single?.Cells.Single()!=new Cell("main",55,false,1)||single.Model!="202D")throw new Exception("AAP synthetic single battery fixture failed");
        var zero=Decode(Convert.FromHexString("040004000400010101000001"));
        if(zero?.Cells.Single()!=new Cell("main",0,null,1))throw new Exception("AAP zero fixture failed");
        foreach(var hex in new[]{"040004000400010101370401","040004000400010101FF0201","0400040004000101013702","040004000900010101370201","0400040004000201013702010101380201","040004000400010102370201"})
            if(Decode(Convert.FromHexString(hex))!=null)throw new Exception("AAP invalid/disconnected fixture failed: "+hex);
        var mixed=Decode(Convert.FromHexString("0400040004000202013202010801FF0401"));
        if(mixed?.Cells.Length!=1||mixed.Cells[0].Part!="right")throw new Exception("AAP disconnected component fixture failed");
    }
}
