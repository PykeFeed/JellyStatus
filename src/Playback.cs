using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using System.Text;
namespace JellyStatus;

internal record Card(string Title,string State,string? Image,ulong Start,ulong End,Guid Item,int Type=3,int Display=0,string Name=""){
    // Keep the original timestamps across ordinary progress notifications.
    public bool Equivalent(Card other)=>Type==other.Type && Display==other.Display && Name==other.Name && Title==other.Title && State==other.State &&
        Item==other.Item && Image==other.Image && Math.Abs((long)Start-(long)other.Start)<2000 &&
        Math.Abs((long)End-(long)other.End)<2000;
}
internal record Playback(Guid User,string Session,string? PlayId,Guid Item,string Title,bool Paused,
    long Position,long Duration,long Seen,BaseItem? Media,Guid? Series){
    public string Kind="Movie",Client="",Device="",Name="",Show="",Number="",Year="",Artist="",Album="",Channel="",Genre="";
    public Guid[]? Libraries;
    internal static string Limit(string text){
        var trimmed=new StringBuilder();
        int bytes=0;
        foreach(var r in text.EnumerateRunes()){
            bytes+=r.Utf8SequenceLength;
            if(bytes>126)break;
            trimmed.Append(r.ToString());
        }
        return trimmed.Length<2?trimmed+" · Jellyfin":trimmed.ToString();
    }
    // The now-playing details may omit genres, so they come from the library item.
    // Episodes rarely have their own and use the series genres instead.
    static string Genres(BaseItem? media,string[]? listed){
        var found=media?.Genres??[];
        if(found.Length==0&&media is MediaBrowser.Controller.Entities.TV.Episode ep)
            try{found=ep.Series?.Genres??[];}catch(Exception){}
        if(found.Length==0)found=listed??[];
        return string.Join(", ",found.Where(g=>!string.IsNullOrWhiteSpace(g)).Take(3));
    }
    internal static Playback? Read(SessionInfo session,PlaybackProgressEventArgs? e,long now){
        var item=e?.MediaInfo??session.NowPlayingItem;
        if(item==null||session.UserId==Guid.Empty)return null;
        var kind=item.Type.ToString() switch{
            "Movie"=>"Movie","Episode"=>"Episode","Audio"=>"Music",
            "TvChannel" or "LiveTvChannel" or "LiveTvProgram" or "Program" or "TvProgram"=>"Live TV",_=>null};
        if(kind==null)return null;
        var number=kind=="Episode"?$"S{item.ParentIndexNumber:00}E{item.IndexNumber:00}":"";
        var artist=string.Join(", ",item.Artists??[]);
        var channel=item.ChannelName??item.Name??"Live TV";
        var name=kind=="Live TV"?item.CurrentProgram?.Name??item.Name:item.Name;
        var title=kind switch{
            "Episode"=>$"{item.SeriesName} · {number} {name}",
            "Music" when artist.Length>0=>$"{name} · {artist}",
            "Live TV" when name!=channel=>$"{name} · {channel}",
            _=>name??"Jellyfin"};
        var duration=Math.Max(0,item.RunTimeTicks.GetValueOrDefault()/TimeSpan.TicksPerMillisecond);
        var position=Math.Max(0,(e?.PlaybackPositionTicks??session.PlayState?.PositionTicks??0)/TimeSpan.TicksPerMillisecond);
        var media=e?.Item??session.FullNowPlayingItem;
        return new(session.UserId,session.Id,e?.PlaySessionId,item.Id,title,
            e?.IsPaused??session.PlayState?.IsPaused??false,position,duration,now,
            media?.Id==item.Id?media:null,item.SeriesId){
            Kind=kind,Name=name??"",Show=item.SeriesName??"",Year=item.ProductionYear?.ToString()??"",
            Artist=artist,Album=item.Album??"",Channel=kind=="Live TV"?channel:"",Number=number,
            Genre=Genres(media?.Id==item.Id?media:null,item.Genres),
            Client=e?.ClientName??session.Client??"",Device=e?.DeviceName??session.DeviceName??""};
    }
    static string Clock(long ms){
        var t=TimeSpan.FromMilliseconds(ms);
        return $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}";
    }
    internal Card Render(string? image,Preferences? settings=null){
        var prefs=settings??new();
        bool progress=prefs.Progress&&Kind!="Live TV";
        long pos=Duration>0?Math.Min(Position,Duration):Position;
        long start=Math.Max(1,Seen-pos);
        var status=Paused?"Paused"+(progress?" · "+Clock(pos)+(Duration>0?" / "+Clock(Duration):""):""):
            (Kind=="Music"?"Listening on ":Kind=="Live TV"?"Live on ":"Watching on ")+(prefs.Client&&Client.Length>0?Client:"Jellyfin");
        var title=prefs.Expand(prefs.Details,this,status);
        var state=prefs.Expand(prefs.State,this,status);
        var name=prefs.Expand(prefs.AppName,this,status);
        return new(Limit(title.Length==0?Kind:title),Limit(state.Length==0?status:state),
            prefs.Artwork?image:null,Paused||!progress?0:(ulong)start,
            Paused||!progress||Duration==0?0:(ulong)(start+Duration),Item,Kind=="Music"?2:3,prefs.Display,name.Length==0?"":Limit(name));
    }
}

internal sealed class Sessions {
    readonly Dictionary<string,Playback> playing=new();
    public void Put(Playback item)=>playing[item.Session]=item;
    public void Stop(string session,Guid item=default,string? playId=null){
        if(!playing.TryGetValue(session,out var old))return;
        if(item!=Guid.Empty && old.Item!=item)return;
        if(!string.IsNullOrEmpty(playId)&&!string.IsNullOrEmpty(old.PlayId)&&old.PlayId!=playId)return;
        playing.Remove(session);
    }
    public void Resolve(Guid user,Func<Playback,Guid[]> lookup){
        foreach(var p in playing.Values)if(p.User==user&&p.Libraries==null)p.Libraries=lookup(p);
    }
    public Playback? Current(Guid user,long now,Preferences? prefs=null){
        foreach(var p in playing.Values.Where(x=>now-x.Seen>=120000).ToArray())playing.Remove(p.Session);
        return playing.Values.Where(p=>p.User==user&&(prefs==null||prefs.Allows(p))).OrderBy(p=>p.Paused).ThenByDescending(p=>p.Seen).FirstOrDefault();
    }
}

internal sealed class Artwork(IProviderManager providers,ILibraryManager library){
    readonly Dictionary<Guid,(long Until,Task<string?> Value)> cache=new();
    readonly SemaphoreSlim limit=new(3);
    internal static string? PublicImage(string? url){
        if(!Uri.TryCreate(url,UriKind.Absolute,out var u)||u.Scheme!="https"||!u.IsDefaultPort||
            u.UserInfo!=""||u.Query!=""||u.Fragment!=""||u.AbsoluteUri.Length>256)return null;
        return u.Host switch{
            "image.tmdb.org" when u.AbsolutePath.StartsWith("/t/p/",StringComparison.Ordinal)=>u.AbsoluteUri,
            "artworks.thetvdb.com" or "assets.fanart.tv" or "images.fanart.tv" or "image.tvmaze.com"=>u.AbsoluteUri,
            _=>null
        };
    }
    internal Task<string?> Get(Playback p,long now,CancellationToken ct){
        if(cache.TryGetValue(p.Item,out var old)&&old.Until>now)return old.Value;
        if(cache.Count>=256)cache.Remove(cache.Keys.First());
        var task=Task.Run(()=>Resolve(p,ct));
        cache[p.Item]=(now+1800000,task);
        return task;
    }
    async Task<string?> Resolve(Playback p,CancellationToken ct){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try{
            await limit.WaitAsync(timeout.Token);
            try{
                var item=p.Media??library.GetItemById(p.Item);
                var result=await Find(item,timeout.Token);
                if(result==null && p.Series is Guid id)result=await Find(library.GetItemById(id),timeout.Token);
                return result;
            }finally{limit.Release();}
        }catch(Exception){return null;}
    }
    async Task<string?> Find(BaseItem? item,CancellationToken ct){
        if(item==null)return null;
        var direct=PublicImage(item.PrimaryImagePath);
        if(direct!=null)return direct;
        var images=await providers.GetAvailableRemoteImages(item,new RemoteImageQuery(string.Empty){ImageType=ImageType.Primary,IncludeAllLanguages=true},ct);
        return images.Where(x=>x.Type==ImageType.Primary).Select(x=>PublicImage(x.Url)).FirstOrDefault(x=>x!=null);
    }
}
