using System.Text.RegularExpressions;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Reflection;
namespace JellyStatus;

public sealed record Preferences {
    public bool Enabled {get;init;}=true;
    public bool Movies {get;init;}=true;
    public bool Episodes {get;init;}=true;
    public bool Music {get;init;}
    public bool LiveTv {get;init;}
    public bool Artwork {get;init;}=true;
    public bool Progress {get;init;}=true;
    public bool Paused {get;init;}=true;
    public bool Client {get;init;}
    public string Ignore {get;init;}="";
    public int Display {get;init;}=2;
    public Guid[] Hidden {get;init;}=[];
    // Replaces the Discord application name on the card. Empty keeps the registered name.
    public string AppName {get;init;}="";
    public string Details {get;init;}="{title} ({year})";
    public string State {get;init;}="{status}";
    public bool Valid()=>Display is >=0 and <=2 && Hidden is {Length:<=512} && !Hidden.Contains(Guid.Empty)
        && Ignore is {Length:<=1000} && Details is {Length:>0 and <=256} && State is {Length:<=256} && AppName is {Length:<=256}
        && !string.IsNullOrWhiteSpace(Details);
    internal bool Allows(Playback p){
        if(!Enabled||p.Paused&&!Paused||!(p.Kind switch{"Movie"=>Movies,"Episode"=>Episodes,"Music"=>Music,"Live TV"=>LiveTv,_=>false}))return false;
        if(Ignore.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .Any(x=>x.Equals(p.Client,StringComparison.OrdinalIgnoreCase)||x.Equals(p.Device,StringComparison.OrdinalIgnoreCase)))return false;
        // Live TV and items with unknown membership fail closed whenever a library is hidden.
        return Hidden.Length==0 || p.Libraries is {Length:>0} ids && !Hidden.Intersect(ids).Any();
    }
    internal string Expand(string pattern,Playback p,string status){
        // Without genres, drop the field together with the separator or brackets around it.
        if(p.Genre.Length==0)pattern=Regex.Replace(pattern,@"\s*\(\{genre\}\)|\s*[·|/,-]\s*\{genre\}|^\s*\{genre\}\s*[·|/,-]\s*","");
        var text=Regex.Replace(pattern,@"\{([a-z]+)\}",m=>m.Groups[1].Value switch {
            "title"=>p.Title,"name"=>p.Name,"series"=>p.Show,"episode"=>p.Number,"year"=>p.Year,
            "artist"=>p.Artist,"album"=>p.Album,"channel"=>p.Channel,"type"=>p.Kind,"genre"=>p.Genre,
            "client"=>Client?p.Client:"","status"=>status,_=>m.Value
        });
        // No year leaves "()", and some library titles already end with the year.
        text=p.Year.Length==0?text.Replace("()",""):text.Replace($"({p.Year}) ({p.Year})",$"({p.Year})");
        return text.Trim();
    }
}
public sealed record ServerSettings(string App,string Redirect);
public sealed partial class Bridge {
    readonly Dictionary<Guid,Preferences> options=new();
    readonly Dictionary<Guid,long> tests=new();
    string SettingsFile(Guid id)=>Path.Combine(paths.DataPath,"jellystatus."+id.ToString("N")+".json");
    static void Write<T>(string file,T value){
        File.WriteAllText(file+".tmp",JsonSerializer.Serialize(value));
        File.Move(file+".tmp",file,true);
    }
    internal ServerSettings? Server(){
        lock(gate){
            var file=SettingsFile(Guid.Empty);
            return File.Exists(file)?JsonSerializer.Deserialize<ServerSettings>(File.ReadAllText(file)):null;
        }
    }
    internal void SetServer(ServerSettings? settings){
        lock(gate){
            if(settings==null)File.Delete(SettingsFile(Guid.Empty));else Write(SettingsFile(Guid.Empty),settings);
            pending.Clear();
        }
    }
    // Erases everything JellyStatus saved: app setup, linked accounts and sharing preferences.
    internal void Reset(){
        lock(gate){
            pending.Clear();approvals.Clear();tests.Clear();options.Clear();
            foreach(var p in profiles.Values.ToArray())queue.Writer.TryWrite(()=>p.Dispose());
            profiles.Clear();
            foreach(var file in Directory.EnumerateFiles(paths.DataPath,"jellystatus.*"))
                if(Regex.IsMatch(Path.GetFileName(file),@"^jellystatus\.(account(\.[0-9a-f]{32})?|[0-9a-f]{32}\.json)(\.tmp)?$"))File.Delete(file);
            Message="Waiting for setup";
        }
    }
    internal Preferences Options(Guid id){
        if(id==Guid.Empty)throw new ArgumentException();
        lock(gate){
            if(options.TryGetValue(id,out var prefs))return prefs;
            var file=SettingsFile(id);
            if(!File.Exists(file))return options[id]=new();
            var saved=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file));
            if(saved==null||!saved.Valid())throw new InvalidDataException();
            return options[id]=saved;
        }
    }
    internal void Update(Guid id,Preferences prefs){
        if(id==Guid.Empty||!prefs.Valid())throw new ArgumentException();
        lock(gate){
            Write(SettingsFile(id),prefs);options[id]=prefs;
            tests.Remove(id);
            queue.Writer.TryWrite(()=>{if(profiles.TryGetValue(id,out var p))p.Invalidate();});
        }
    }
    internal bool Test(Guid id,long now){
        lock(gate){
            if(!profiles.TryGetValue(id,out var p)||p.Saved==null||!Options(id).Enabled)return false;
            if(!tests.ContainsKey(id))tests[id]=now+30000;
            queue.Writer.TryWrite(()=>{});
            return true;
        }
    }
    internal object Personal(Guid id){
        lock(gate){
            profiles.TryGetValue(id,out var p);
            return new{Settings=Options(id),Linked=p?.Saved!=null,Message=p?.Status??"Not linked",Testing=tests.ContainsKey(id)};
        }
    }
}

internal static class Dependencies {
    internal static Dictionary<string,string> Check(){
        var result=new Dictionary<string,string>{{"Platform",RuntimeInformation.RuntimeIdentifier}};
        string file=Sdk.LibraryPath;
        var name=Path.GetFileName(file);
        if(!File.Exists(file)){result[name]="Missing from plugin ZIP";return result;}
        try {
            var lib=NativeRuntime.Load(file);
            foreach(var item in NativeRuntime.Report)result[item.Key]=item.Value;
            var missing=typeof(Sdk).GetMethods(BindingFlags.Static|BindingFlags.NonPublic)
                .Select(m=>m.GetCustomAttribute<DllImportAttribute>()?.EntryPoint)
                .Where(n=>n!=null&&!NativeLibrary.TryGetExport(lib,n,out _)).ToList();
            result[name]=missing.Count==0?"Loaded · all required exports present":"Missing "+string.Join(", ",missing);
        }catch(Exception ex){result[name]="Cannot load: "+ex.Message;}
        return result;
    }
}
