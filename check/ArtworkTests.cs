using JellyStatus;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using System.Reflection;
public class ProvidersMock:DispatchProxy {
    public static BaseItem SeriesItem=new Series{Id=Guid.NewGuid()};
    public static bool Missing;
    protected override object? Invoke(MethodInfo? method,object?[]? args){
        if(method?.Name=="GetItemById")return SeriesItem;
        if(method?.Name!="GetAvailableRemoteImages")throw new NotSupportedException();
        string? image=args![0] switch{Movie=>"poster",Episode=>Missing?null:"still",Series=>"series",_=>null};
        var list=new List<RemoteImageInfo>{new(){Type=ImageType.Primary,Url="https://jellyfin.example.test/item?api_key=secret"}};
        if(image!=null)list.Add(new(){Type=ImageType.Primary,Url="https://image.tmdb.org/t/p/w500/"+image+".jpg"});
        return Task.FromResult<IEnumerable<RemoteImageInfo>>(list);
    }
    public static async Task Test(){
        var art=new Artwork(Create<IProviderManager,ProvidersMock>(),Create<ILibraryManager,ProvidersMock>());
        async Task Verify(BaseItem media,string expected){
            var p=new Playback(Guid.NewGuid(),"s",null,media.Id,"item",false,0,60000,1800000000000,media,SeriesItem.Id);
            var url=await art.Get(p,p.Seen,default);
            if(url!="https://image.tmdb.org/t/p/w500/"+expected+".jpg")throw new Exception("Missing "+expected);
        }
        await Verify(new Movie{Id=Guid.NewGuid()},"poster");
        await Verify(new Episode{Id=Guid.NewGuid()},"still");
        Missing=true;await Verify(new Episode{Id=Guid.NewGuid()},"series");
        Console.WriteLine("Poster, still and series fallback passed");
    }
}
