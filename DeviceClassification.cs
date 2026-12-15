using System.Text.RegularExpressions;
namespace Monterey.Batteries;

// A device class describes physical function; Kind continues to describe transport.
internal static class DeviceClassification
{
    public static (string Class,string Source) Resolve(string kind,string name,IEnumerable<string>? categories=null,Reading? reading=null,IEnumerable<uint>? codes=null)
    {
        if(kind=="computer")return ("computer","system");
        if(kind=="controller")return ("gamepad","controller-api");
        if(reading?.Source=="apple-ble" && reading.Model!=null)return ("headphones","apple-model");
        var values=(categories??Array.Empty<string>()).Select(Category).Where(x=>x!=null).Distinct().ToArray();
        if(values.Length==1)return (values[0]!,"windows-category");
        var codClasses=(codes??Array.Empty<uint>()).Select(Cod).Where(x=>x!=null).Distinct().ToArray();
        if(codClasses.Length==1)return (codClasses[0]!,"bluetooth-cod");
        // Human-readable names are only heuristics, not identity or transport evidence.
        var n=name.ToLowerInvariant();
        bool Match(string pattern)=>Regex.IsMatch(n,pattern,RegexOptions.CultureInvariant);
        if(Match(@"\b(ipad|tablet|galaxy tab|surface pro)\b"))return ("tablet","name-heuristic");
        if(Match(@"\b(iphone|smartphone|pixel [0-9]|galaxy [as][0-9]+|phone)\b"))return ("phone","name-heuristic");
        if(Match(@"\b(airpods|headphones?|headsets?|earbuds?|buds|arctis|blackshark|wh-1000xm[0-9]|wf-1000xm[0-9]|quietcomfort|powerbeats)\b"))return ("headphones","name-heuristic");
        if(Match(@"\b(mouse|trackball|mx master|mx anywhere|m650|m720|m705|logitech lift)\b"))return ("mouse","name-heuristic");
        if(Match(@"\b(keyboard|mx keys|mx mechanical|keychron)\b"))return ("keyboard","name-heuristic");
        if(Match(@"\b(gamepad|dualsense|dualshock|xbox controller|wireless controller)\b"))return ("gamepad","name-heuristic");
        if(Match(@"\b(speaker|soundbar)\b"))return ("speaker","name-heuristic");
        if(Match(@"\b(watch|smartwatch)\b"))return ("wearable","name-heuristic");
        return ("unknown","unknown");
    }
    static string? Category(string s)=>s.ToLowerInvariant() switch {
        "audio.headphone" or "audio.headphones" or "audio.headset" => "headphones",
        "audio.speaker" or "audio.loudspeaker" => "speaker",
        "input.mouse" or "input.trackball" => "mouse",
        "input.keyboard" => "keyboard",
        "input.gamecontroller" or "input.gamepad" or "input.joystick" => "gamepad",
        "communication.phone" or "phone" or "phone.smartphone" or "communication.smartphone" => "phone",
        "computer.tablet" or "tablet" => "tablet",
        "computer" or "computer.laptop" or "computer.desktop" => "computer",
        _=>null
    };
    static string? Cod(uint code){
        int major=(int)((code>>8)&31),minor=(int)((code>>2)&63);
        return major switch {
            1 when minor==7 => "tablet",
            1 when minor is 1 or 2 or 3 => "computer",
            2 when minor is 1 or 2 or 3 or 5 => "phone",
            4 when minor is 1 or 2 or 6 => "headphones",
            4 when minor==5 => "speaker",
            5 when (minor&0x30)==0x10 => "keyboard",
            5 when (minor&0x30)==0x20 => "mouse",
            5 when (minor&0x30)==0 && (minor&15) is 1 or 2 => "gamepad",
            7 when minor==1 => "wearable",
            _=>null
        };
    }
    public static Device Apply(Device d,IEnumerable<string>? categories=null,IEnumerable<uint>? codes=null){
        if(d.DeviceClass!="unknown")return d;
        var c=Resolve(d.Kind,d.Name,categories,d.Reading,codes);
        return d with {DeviceClass=c.Class,DeviceClassSource=c.Source};
    }
    public static void SelfTest(){
        if(Resolve("bluetooth","X",codes:new uint[]{0x240418})!=("headphones","bluetooth-cod")||Resolve("bluetooth","iPhone (Example)").Class!="phone"||Resolve("bluetooth","Ipad (Example)").Class!="tablet"||Resolve("bluetooth","AirPods Max - Find My").Class!="headphones"||Resolve("usb-hid","Logitech MX Master 3S").Class!="mouse"||Resolve("usb-hid","Logitech MX Keys Mini").Class!="keyboard"||Resolve("bluetooth","X",new[]{"Audio.Headphone"})!=("headphones","windows-category")||Resolve("bluetooth","X").Class!="unknown"||Resolve("controller","X").Class!="gamepad")throw new Exception("Device class fixture failed");
    }
}
