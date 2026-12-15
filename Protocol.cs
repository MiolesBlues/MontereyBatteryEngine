namespace Monterey.Batteries;

public record Cell(string Part, int Percent, bool? Charging, int Step);
public record Reading(string Source, Cell[] Cells, string Identity, string? Model = null);
public static class Protocol
{
    static readonly HashSet<int> Headphones = new() {0x2003,0x2005,0x2006,0x2007,0x2009,0x200A,0x200C,0x200D,0x2010,0x2017,0x201F,0x2025,0x202D};
    static readonly HashSet<int> Earbuds = new() {0x2002,0x200B,0x200E,0x200F,0x2011,0x2012,0x2013,0x2014,0x2016,0x2019,0x201B,0x2024,0x2026,0x2027};
    public static Reading? Apple(byte[] b)
    {
        if (b.Length != 27 || b[0]!=7 || b[1]!=0x19 || b[2]!=1) return null;
        int model = b[3] | b[4]<<8;
        int lo=b[6]&15, hi=b[6]>>4;
        var cells=new List<Cell>();
        if (Headphones.Contains(model))
        {
            // Single-battery variant. For Max 2 only the level was hardware-verified.
            if(lo<=10) cells.Add(new("main",lo*10,null,10));
            else if(hi<=10) cells.Add(new("main",hi*10,null,10));
        }
        else if(Earbuds.Contains(model))
        {
            bool flip=(b[5]&0x40)!=0;
            Add("left",flip?lo:hi,flip?0x20:0x10);
            Add("right",flip?hi:lo,flip?0x10:0x20);
            if(model!=0x2026) Add("case",b[7]&15,0x40); // Solo Buds case has no independent battery.
        }
        void Add(string part,int n,int flag) { if(n<=10) cells.Add(new(part,n*10,(b[7]&flag)!=0,10)); }
        return cells.Count==0?null:new("apple-ble",cells.ToArray(),"advertisement",$"{model:X4}");
    }
    public static Reading? FastPair(byte[] b)
    {
        // WinRT AD type 0x16 includes the little-endian 16-bit UUID.
        if(b.Length<4 || b[0]!=0x2c || b[1]!=0xfe || b[2]!=0) return null;
        int pos=3; bool filter=false,salt=false; Cell[]? cells=null;
        while(pos<b.Length)
        {
            int header=b[pos++], n=header>>4, type=header&15;
            if(n==0 || pos+n>b.Length) return null;
            if(type is 0 or 2) filter=true;
            if(type==1 && n==2) salt=true;
            if(type is 3 or 4 && n==3)
            {
                var list=new List<Cell>(); string[] parts={"left","right","case"};
                for(int i=0;i<3;i++){int v=b[pos+i]&127;if(v<=100)list.Add(new(parts[i],v,(b[pos+i]&128)!=0,1));}
                cells=list.ToArray();
            }
            pos+=n;
        }
        return filter&&salt&&cells is {Length:>0}?new("fast-pair",cells,"advertisement"):null;
    }
    public static void SelfTest()
    {
        var a=Apple(Convert.FromHexString("0719012D202BF28F00000000000000000000000000000000000000"));
        if(a?.Model!="202D" || a.Cells.Single().Percent!=20)throw new Exception("Max 2 fixture failed");
        var earbuds = Convert.FromHexString("07190102202B428300000000000000000000000000000000000000");
        var e = Apple(earbuds);
        if(e == null || !e.Cells.Select(c=>c.Percent).OrderBy(n=>n).SequenceEqual(new[]{20,30,40}))throw new Exception("Apple component scaling fixture failed");
        // Synthetic model-ID fixtures, not hardware captures. The Max 2 fixture preserves its decoded fields; unused capture bytes are zeroed.
        foreach(int model in new[]{0x2017,0x2025})
        {
            var packet=Convert.FromHexString("0719012D202BF28F00000000000000000000000000000000000000");
            packet[3]=(byte)(model&255); packet[4]=(byte)(model>>8);
            var r=Apple(packet);
            if(r==null || r.Model!=$"{model:X4}" || r.Cells.Length!=1 || r.Cells[0]!=new Cell("main",20,null,10))throw new Exception($"Apple headset fixture {model:X4} failed");
        }
        foreach(int model in new[]{0x2016,0x2019,0x201B,0x2024,0x2026,0x2027})
        {
            var packet=(byte[])earbuds.Clone();
            packet[3]=(byte)(model&255); packet[4]=(byte)(model>>8);
            var r=Apple(packet);
            var expected=model==0x2026?new[]{20,40}:new[]{20,30,40};
            if(r==null || r.Model!=$"{model:X4}" || !r.Cells.Select(c=>c.Percent).OrderBy(n=>n).SequenceEqual(expected) || (model==0x2026 && r.Cells.Any(c=>c.Part=="case")))throw new Exception($"Apple earbud fixture {model:X4} failed");
        }
        var unknown=(byte[])earbuds.Clone(); unknown[3]=0xFF; unknown[4]=0xFF;
        if(Apple(unknown)!=null)throw new Exception("Unknown Apple model accepted");
        var empty=(byte[])earbuds.Clone(); empty[6]=0xFF; empty[7]=0xFF;
        if(Apple(empty)!=null)throw new Exception("Unavailable Apple cells accepted");
        if(Apple(new byte[]{7,25})!=null)throw new Exception("Truncated Apple accepted");
        var f=FastPair(Convert.FromHexString("2CFE0040112233442101023350A8FF"));
        if(f==null || f.Cells.Length!=2 || f.Cells[0].Percent!=80 || f.Cells[1].Percent!=40 || f.Cells[1].Charging!=true)throw new Exception("Fast Pair fixture failed");
        if(FastPair(Convert.FromHexString("2CFE004011"))!=null)throw new Exception("Truncated Fast Pair accepted");
    }
}
