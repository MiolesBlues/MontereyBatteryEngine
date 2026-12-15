namespace Monterey.Batteries;

static class Identity
{
    static readonly Guid LocalMachine = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
    public static bool Valid(Guid id) => id != Guid.Empty && id != LocalMachine;
    public static Guid? Parse(object? value)
    {
        if (value is Guid g && Valid(g)) return g;
        if (value is string s && Guid.TryParse(s,out g) && Valid(g)) return g;
        return null;
    }
    public static Guid? Resolve(string address, IEnumerable<Guid> pnp, IEnumerable<Guid> aep, Action<string> diagnostic)
    {
        var native=pnp.Where(Valid).Distinct().ToArray();
        var association=aep.Where(Valid).Distinct().ToArray();
        if(native.Length>1){diagnostic($"Conflicting PnP containers for {address}; retaining address identity");return null;}
        if(native.Length==1){
            if(association.Any(x=>x!=native[0]))diagnostic($"PnP/AEP container mismatch for {address}; using PnP");
            return native[0];
        }
        if(association.Length>1){diagnostic($"Conflicting AEP containers for {address}; retaining address identity");return null;}
        return association.Length==1?association[0]:null;
    }
    public static string Key(string address,Guid? container)=>container is Guid g?$"bluetooth-container:{g:D}":$"bluetooth:{address}";
    public static void SelfTest(){
        var phone=Guid.Parse("11111111-1111-4111-8111-111111111111");
        var tablet=Guid.Parse("22222222-2222-4222-8222-222222222222");
        void Check(bool ok,string message){if(!ok)throw new Exception("Identity fixture: "+message);}
        var a=Resolve("020000000002",new[]{phone},Array.Empty<Guid>(),_=>{});
        var b=Resolve("020000000003",new[]{phone},Array.Empty<Guid>(),_=>{});
        Check(Key("020000000002",a)==Key("020000000003",b),"same physical device");
        Check(Key("020000000002",a)!=Key("020000000004",tablet),"different containers");
        Check(Resolve("A",new[]{phone,tablet},new[]{phone},_=>{})==null,"ambiguous PnP");
        Check(Resolve("B",Array.Empty<Guid>(),new[]{tablet},_=>{})==tablet,"AEP fallback");
        Check(Resolve("C",new[]{Guid.Empty,LocalMachine},Array.Empty<Guid>(),_=>{})==null,"invalid containers");
        Check(Key("A",null)!=Key("B",null),"no merge by name or missing id");
    }
}
