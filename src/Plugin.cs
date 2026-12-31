using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace JellyStatus;

public sealed class Plugin(IApplicationPaths paths,IXmlSerializer xml):BasePlugin<BasePluginConfiguration>(paths,xml),IHasWebPages
{
    public override string Name=>"JellyStatus";
    public override Guid Id=>new("f4640e53-b2d1-43b8-ac44-597e00b75046");
    public IEnumerable<PluginPageInfo> GetPages()=>[new(){Name=Name,EmbeddedResourcePath="JellyStatus.settings.html",
        EnableInMainMenu=true,DisplayName=Name,MenuIcon="sports_esports"}];
}
public sealed class Services:IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services,IServerApplicationHost host){
        services.AddDataProtection();
        services.AddSingleton<Bridge>();
        services.AddHostedService(sp=>sp.GetRequiredService<Bridge>());
    }
}
[ApiController,Route("JellyStatus"),Authorize(Policy=MediaBrowser.Common.Api.Policies.RequiresElevation)]
public sealed class JellyStatusController(Bridge bridge):ControllerBase
{
    [HttpGet("Diagnostics")] public object Diagnostics()=>Dependencies.Check();
    [HttpGet("Server")] public object Server()=>new{Configuration=bridge.Server()};
    [HttpPost("Server")] public IActionResult Configure([FromBody]ServerSettings settings){
        if(settings.App==""){bridge.SetServer(null);return Ok(new{Enabled=false});}
        if(!ulong.TryParse(settings.App,out var app)||app==0||
           !Uri.TryCreate(settings.Redirect,UriKind.Absolute,out var u)||(u.Scheme!="https"&&u.Scheme!="http")||
           u.UserInfo!=""||u.Query!=""||u.Fragment!=""||!u.AbsolutePath.EndsWith("/JellyStatus/Callback",StringComparison.Ordinal))
            return BadRequest();
        bridge.SetServer(new(app.ToString(),u.AbsoluteUri));return Ok(new{Enabled=true});
    }
    [HttpPost("Reset")] public IActionResult Reset(){bridge.Reset();return Ok(new{Accepted=true});}
    [HttpGet("Profile/{id:guid}")] public IActionResult Profile(Guid id)=>id==Guid.Empty?BadRequest():Ok(bridge.Personal(id));
    [HttpGet("Libraries")] public object Libraries()=>bridge.Libraries(null);
    [HttpPost("Profile/{id:guid}")] public IActionResult Update(Guid id,[FromBody]Preferences prefs){
        if(id==Guid.Empty||!prefs.Valid())return BadRequest();
        bridge.Update(id,prefs);return Ok(bridge.Personal(id));
    }
    [HttpPost("Test/{id:guid}")] public IActionResult Test(Guid id)=>bridge.Test(id,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())?Ok(new{Accepted=true}):BadRequest();
    public record RequestData(string App,string User,string Url,string Page);
    [HttpGet("Status")] public object StatusInfo(){Response.Headers.CacheControl="no-store";return bridge.Status();}
    [HttpPost("Begin")] public IActionResult Begin([FromBody]RequestData data){
        if(!ulong.TryParse(data.App,out var id)||id==0||!Guid.TryParse(data.User,out var user)||user==Guid.Empty)return BadRequest();
        if(!Uri.TryCreate(data.Url,UriKind.Absolute,out var callback) ||
           (callback.Scheme!="https" && callback.Scheme!="http") ||
           callback.UserInfo.Length!=0 || callback.Query.Length!=0 || callback.Fragment.Length!=0 ||
           !callback.AbsolutePath.EndsWith("/JellyStatus/Callback",StringComparison.Ordinal) ||
           !Uri.TryCreate(data.Page,UriKind.Absolute,out var page) || page.UserInfo.Length!=0 ||
           page.GetLeftPart(UriPartial.Authority)!=callback.GetLeftPart(UriPartial.Authority) ||
           !page.AbsolutePath.Contains("/web/") || page.AbsolutePath.StartsWith("//") ||
           page.Fragment.Length>2048)return BadRequest();
        // Bind the callback to the browser that started the administrator session.
        var browser=WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        Response.Headers.CacheControl="no-store";
        Response.Cookies.Append("JellyStatusLink",browser,new CookieOptions{
            HttpOnly=true,Secure=callback.Scheme=="https",SameSite=SameSiteMode.Lax,
            Path=callback.AbsolutePath,MaxAge=TimeSpan.FromMinutes(10),IsEssential=true});
        var url=bridge.StartLink(id,user,callback.AbsoluteUri,page.AbsolutePath+page.Fragment,browser);
        return Ok(new{Url=url});
    }
    [AllowAnonymous,HttpGet("Callback")]
    public IActionResult Callback(){
        Response.Headers.CacheControl="no-store";
        Response.Headers["Referrer-Policy"]="no-referrer";
        var q=Request.Query;
        var target=bridge.Finish(q["state"].ToString(),q["code"].ToString(),
            Request.Cookies["JellyStatusLink"],q.ContainsKey("error"));
        if(target==null)return BadRequest("Invalid or expired sign-in. Start again in the same Jellyfin browser.");
        Response.Cookies.Delete("JellyStatusLink",new CookieOptions{Path=target.Value.Path});
        return LocalRedirect(target.Value.Page);
    }
    public record Selection(Guid User);
    [HttpPost("Forget")] public IActionResult Forget([FromBody]Selection input){
        if(input.User==Guid.Empty)return BadRequest();
        bridge.Forget(input.User);return Ok(new{Accepted=true});
    }
}
public sealed partial class Bridge(ISessionManager sessions,IApplicationPaths paths,IDataProtectionProvider protection,IProviderManager? providers=null,ILibraryManager? library=null):BackgroundService
{
    record Link(ulong App,Guid User,string State,string Verifier,DateTimeOffset Until,
        string Redirect,string Page,string Browser);

    readonly object gate=new();
    readonly IDataProtector protector=protection.CreateProtector("JellyStatus.credentials.v1");
    readonly string path=Path.Combine(paths.DataPath,"jellystatus.account");
    readonly Dictionary<string,Link> pending=new();
    readonly Dictionary<Guid,Profile> profiles=new();
    readonly Dictionary<Guid,Login> approvals=new();
    readonly Sessions plays=new();
    readonly Channel<Action> queue=Channel.CreateUnbounded<Action>(new(){SingleReader=true});
    readonly Artwork? artwork=providers!=null&&library!=null?new(providers,library):null;
    internal Func<ulong,IPresence> Factory=id=>new Sdk(id);
    internal object Status(){
        lock(gate)return new{Message,Profiles=profiles.Select(x=>new{User=x.Key,Message=x.Value.Status,Linked=x.Value.Saved!=null}).ToArray()};
    }
    public volatile string Message="Waiting for setup";
    static string RandomText()=>WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    internal string StartLink(ulong app,Guid user,string redirect,string page,string browser){
        var link=new Link(app,user,RandomText(),RandomText(),DateTimeOffset.UtcNow.AddMinutes(10),redirect,page,browser);
        lock(gate){
            foreach(var item in pending.Values.Where(x=>x.User==user||x.Until<DateTimeOffset.UtcNow).ToArray())pending.Remove(item.State);
            pending.Add(link.State,link);
        }
        var challenge=WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(link.Verifier)));
        return $"https://discord.com/oauth2/authorize?client_id={app}&response_type=code&redirect_uri={Uri.EscapeDataString(link.Redirect)}&scope=openid%20sdk.social_layer_presence&state={link.State}&code_challenge={challenge}&code_challenge_method=S256";
    }
    internal (string Page,string Path)? Finish(string state,string code,string? browser,bool denied){
        lock(gate){
            if(!pending.TryGetValue(state,out var link) || link.Until<DateTimeOffset.UtcNow ||
               browser!=link.Browser || (!denied && (string.IsNullOrWhiteSpace(code)||code.Length>4096)))return null;
            pending.Remove(state);
            if(denied)Message="Authorization canceled";
            else {
                Message="Linking";
                approvals[link.User]=new(link.App,code,link.Verifier,link.Redirect);
                queue.Writer.TryWrite(()=>{
                    if(approvals.Remove(link.User,out var login))Get(link.User).Link(login);
                });
            }
            return (link.Page,new Uri(link.Redirect).AbsolutePath);
        }
    }
    string FileFor(Guid user)=>path+"."+user.ToString("N");
    Profile Get(Guid user){
        if(!profiles.TryGetValue(user,out var p)){
            p=new(user,Factory,Save);profiles[user]=p;
        }
        return p;
    }
    internal void Forget(Guid user){
        lock(gate){
            tests.Remove(user);
            foreach(var l in pending.Values.Where(l=>l.User==user).ToArray())pending.Remove(l.State);
            approvals.Remove(user);
            if(!profiles.ContainsKey(user))return;
            File.Delete(FileFor(user));
            profiles.Remove(user,out var existing);
            queue.Writer.TryWrite(()=>{
                existing?.Dispose();
            });
            Message="Profile unlinked";
        }
    }
    void Save(Account a){
        if(a.Discord!=0 && profiles.Any(x=>x.Key!=a.User&&x.Value.Saved?.Discord==a.Discord))throw new DuplicateIdentity();
        var file=FileFor(a.User);
        File.WriteAllText(file+".tmp",protector.Protect(JsonSerializer.Serialize(a)));
        File.Move(file+".tmp",file,true);
    }
    internal void Load(){
        foreach(var file in Directory.EnumerateFiles(paths.DataPath,"jellystatus.account*").OrderByDescending(x=>x.Length)){
            if(file!=path && !Guid.TryParseExact(Path.GetExtension(file).TrimStart('.'),"N",out _))continue;
            try{
                var a=JsonSerializer.Deserialize<Account>(protector.Unprotect(File.ReadAllText(file)))!;
                if(a.User==Guid.Empty||file!=path&&file!=FileFor(a.User))throw new InvalidDataException();
                if(file==path){
                    if(!File.Exists(FileFor(a.User)))Save(a);
                    else if(!profiles.ContainsKey(a.User))continue;
                    File.Delete(path);
                }
                Get(a.User).Saved??=a;Message="Profiles loaded";
            }catch(Exception){Message="An account could not be loaded. Check protection keys.";}
        }
    }
    internal object Libraries(Jellyfin.Database.Implementations.Entities.User? user){
        if(library==null)return Array.Empty<object>();
        return library.GetVirtualFolders().Where(f=>Guid.TryParse(f.ItemId,out var id)&&
            (user==null||library.GetItemById(id)?.IsVisible(user,false)==true))
            .Select(f=>new{Id=Guid.Parse(f.ItemId!),f.Name}).ToArray();
    }
    Guid[] Membership(Playback p){
        try{
            if(library==null)return [];
            var media=p.Media??library.GetItemById(p.Item);
            return media==null?[]:library.GetCollectionFolders(media).Select(f=>f.Id).ToArray();
        }catch(Exception){return [];}
    }
    internal void OnPlay(object? sender,PlaybackProgressEventArgs e){
        if(e.Session is {} session)Capture(session,e,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }
    void Capture(SessionInfo session,PlaybackProgressEventArgs? e,long now){
        var id=session.Id;
        if(string.IsNullOrEmpty(id))return;
        var value=Playback.Read(session,e,now);
        queue.Writer.TryWrite(()=>{if(value==null)plays.Stop(id);else plays.Put(value);});
    }
    internal void OnStop(object? sender,PlaybackStopEventArgs e){
        if(e.Session?.Id is not {} id)return;
        var item=e.Item?.Id??e.MediaInfo?.Id??Guid.Empty;
        var playId=e.PlaySessionId;
        queue.Writer.TryWrite(()=>plays.Stop(id,item,playId));
    }
    internal void OnEnd(object? sender,SessionEventArgs e){
        if(e.SessionInfo?.Id is {} id)queue.Writer.TryWrite(()=>plays.Stop(id));
    }
    internal bool Process(long now,CancellationToken ct){
        lock(gate){
            for(int i=0;i<512&&queue.Reader.TryRead(out var work);i++){
                try{work();}catch(Exception){Message="Unable to update profile. Check server storage.";}
            }
            foreach(var (user,p) in profiles){
                var before=p.Status;
                try{
                    var prefs=Options(user);
                    if(prefs.Hidden.Length>0)plays.Resolve(user,Membership);
                    var play=plays.Current(user,now,prefs);
                    if(tests.TryGetValue(user,out var until)){
                        if(now<until&&prefs.Enabled){
                            p.Step(new Card("JellyStatus · Connection test","Testing Discord activity",null,
                                (ulong)(until-30000),(ulong)until,Guid.Empty,3,prefs.Display,
                                string.IsNullOrWhiteSpace(prefs.AppName)||prefs.AppName.Contains('{')?"":Playback.Limit(prefs.AppName.Trim())),now);
                            if(before!=p.Status)Message=p.Status;
                            continue;
                        }
                        tests.Remove(user);
                    }
                    var image=play==null||p.Saved==null||!prefs.Artwork?null:artwork?.Get(play,now,ct);
                    p.Step(play?.Render(image?.IsCompletedSuccessfully==true?image.Result:null,prefs),now);
                }catch(Exception e){p.Fail(e,now);}
                if(p.Status!=before || Message=="Linking"&&p.Status=="Linking")Message=p.Status;
            }
            var active=profiles.Values.FirstOrDefault(p=>p.Active);
            active?.Pump();
            return active!=null;
        }
    }
    protected override async Task ExecuteAsync(CancellationToken ct){
        lock(gate)Load();
        sessions.PlaybackStart+=OnPlay;
        sessions.PlaybackProgress+=OnPlay;
        sessions.PlaybackStopped+=OnStop;
        sessions.SessionEnded+=OnEnd;
        try{
            foreach(var session in sessions.Sessions){
                if(session.NowPlayingItem!=null&&session.LastPlaybackCheckIn>DateTime.UtcNow.AddMinutes(-2))
                    Capture(session,null,new DateTimeOffset(DateTime.SpecifyKind(session.LastPlaybackCheckIn,DateTimeKind.Utc)).ToUnixTimeMilliseconds());
            }
            while(!ct.IsCancellationRequested){
                bool active=Process(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),ct);
                if(active)await Task.Delay(100,ct);
                else {
                    using var wake=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    wake.CancelAfter(TimeSpan.FromSeconds(30));
                    try{await queue.Reader.WaitToReadAsync(wake.Token);}
                    catch(OperationCanceledException) when(!ct.IsCancellationRequested){}
                }
            }
        }finally{
            sessions.PlaybackStart-=OnPlay;
            sessions.PlaybackProgress-=OnPlay;
            sessions.PlaybackStopped-=OnStop;
            sessions.SessionEnded-=OnEnd;
            lock(gate)foreach(var p in profiles.Values)p.Dispose();
        }
    }
}
