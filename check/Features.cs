using System.Text.Json;
using JellyStatus;
using System.Security.Claims;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.Library;
using Jellyfin.Data.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
internal static class Features {
  static void Check(bool value,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){
    if(!value)throw new Exception("Feature failure "+line);
  }
  public static void Run(bool native){
    var dp=new EphemeralDataProtectionProvider();
    var paths=new FakePaths().Make();
    var b=new Bridge(null!,paths,dp);
    var a=Guid.NewGuid();var other=Guid.NewGuid();var lib=Guid.NewGuid();
    var self=new SelfServiceController(b,null!){ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext()}};
    Check(self.Update(new()) is BadRequestResult);
    Check(new Preferences().Display==2); // status line defaults to Details
    self.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim("Jellyfin-UserId",a.ToString())],"Jellyfin"));
    var prefs=new Preferences{Music=true,LiveTv=true,Details="{artist} / {name}",State="{album} · {client}",Display=2,Client=true};
    Check(self.Update(prefs) is ForbidResult);
    Check(self.Begin() is ForbidResult);
    b.SetServer(new("123","https://media.example.test/JellyStatus/Callback"));
    Check(self.Update(prefs) is OkObjectResult);
    Check(self.Self==a&&b.Options(a).Music&&!b.Options(other).Music);
    Check(new Bridge(null!,paths,dp).Options(a).Details==prefs.Details);
    Check(!b.Test(other,0));
    self.Request.Headers.Origin="https://wrong.example.test";Check(self.Begin() is BadRequestResult);
    self.Request.Headers.Origin="https://media.example.test";Check(self.Begin() is OkObjectResult);
    // Plain HTTP is accepted on any address; the link cookie must not be Secure there.
    var lan="http://192.168.1.2:8096";
    var admin=new JellyStatusController(b){ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext()}};
    Check(admin.Configure(new("123","ftp://192.168.1.2/JellyStatus/Callback")) is BadRequestResult);
    Check(admin.Configure(new("123",lan+"/JellyStatus/Callback")) is OkObjectResult);
    self.Request.Headers.Origin=lan;Check(self.Begin() is OkObjectResult);
    var httpCookie=self.Response.Headers.SetCookie[^1]!;
    Check(httpCookie.Contains("httponly")&&!httpCookie.Contains("secure"));
    Check(admin.Begin(new("123",a.ToString(),lan+"/JellyStatus/Callback",lan+"/web/index.html")) is OkObjectResult);
    Check(!admin.Response.Headers.SetCookie.ToString().Contains("secure"));
    // Reset removes every JellyStatus file and nothing else.
    var rp=new FakePaths().Make();var rb=new Bridge(null!,rp,dp);
    rb.SetServer(new("123",lan+"/JellyStatus/Callback"));rb.Update(a,prefs);
    var saved=Path.Combine(rp.DataPath,"jellystatus.account."+a.ToString("N"));
    var keep=Path.Combine(rp.DataPath,"jellystatus.notes.txt");
    File.WriteAllText(saved,"x");File.WriteAllText(keep,"x");
    Check(new JellyStatusController(rb).Reset() is OkObjectResult);
    Check(rb.Server()==null&&!File.Exists(saved)&&File.Exists(keep)&&rb.Options(a).Details=="{title} ({year})");
    Check(Directory.GetFiles(rp.DataPath,"jellystatus.*").Length==1);
    var session=new SessionInfo(null!,NullLogger.Instance){UserId=a,Id="device",PlayState=new()};
    var e=new PlaybackProgressEventArgs{Session=session,ClientName="Music app",DeviceName="Kitchen",
        MediaInfo=new(){Id=Guid.NewGuid(),Name="Track",Type=BaseItemKind.Audio,Artists=["Band"],Album="Album",RunTimeTicks=2200000000}};
    var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    var song=Playback.Read(session,e,now)!;
    var film=song with{Title="Film",Year="2026"};
    Check(new Preferences().Expand("{title} ({year})",film,"")=="Film (2026)");
    Check(new Preferences().Expand("{title} ({year})",film with{Title="Film (2026)"},"")=="Film (2026)");
    Check(new Preferences().Expand("{title} ({year})",film with{Year=""},"")=="Film");
    var genres=film with{Genre="Animation, Comedy"};
    Check(new Preferences().Expand("{status} · {genre}",genres,"Watching")=="Watching · Animation, Comedy");
    Check(new Preferences().Expand("{status} · {genre}",film,"Watching")=="Watching");
    Check(new Preferences().Expand("{genre} · {status}",film,"Watching")=="Watching");
    Check(new Preferences().Expand("{title} ({genre})",film,"")=="Film");
    Check(new Preferences().Expand("{genre}",film,"")=="");
    Check(film.Render(null).Name==""&&film.Render(null,new(){AppName="  "}).Name=="");
    Check(film.Render(null,new(){AppName="Movie Night"}).Name=="Movie Night"&&film.Render(null,new(){AppName="{title}"}).Name=="Film");
    Check(!film.Render(null).Equivalent(film.Render(null,new(){AppName="Movie Night"})));
    Check(!new Preferences{AppName=new('x',257)}.Valid()&&!new Preferences{AppName=null!}.Valid());
    Check(JsonSerializer.Deserialize<Preferences>("{\"Details\":\"{title}\"}")!.Valid());
    var library=new MediaBrowser.Controller.Entities.Movies.Movie{Id=Guid.NewGuid(),Genres=["Animation","Comedy","Family","Drama"]};
    var movie=new PlaybackProgressEventArgs{Session=session,Item=library,MediaInfo=new(){Id=library.Id,Name="Klaus",Type=BaseItemKind.Movie}};
    Check(Playback.Read(session,movie,now)!.Genre=="Animation, Comedy, Family");
    var card=song.Render(null,prefs);
    Check(!new Preferences().Allows(song)&&prefs.Allows(song)&&card.Type==2&&card.Display==2);
    Check(card.Title=="Band / Track"&&card.State=="Album · Music app");
    Check(!(prefs with{Ignore="Other, KITchen"}).Allows(song));
    Check(!(prefs with{Ignore="Music APP"}).Allows(song));
    Check(!(prefs with{Hidden=[lib]}).Allows(song));
    song.Libraries=[lib];
    Check(!(prefs with{Hidden=[lib]}).Allows(song));
    Check((prefs with{Hidden=[Guid.NewGuid()]}).Allows(song));
    Check(!(prefs with{Paused=false}).Allows(song with{Paused=true}));
    var privateCard=song.Render("https://image.tmdb.org/t/p/x",prefs with{Artwork=false,Progress=false});
    Check(privateCard.Start==0&&privateCard.End==0&&privateCard.Image==null);
    e.MediaInfo.Type=BaseItemKind.TvChannel;e.MediaInfo.CurrentProgram=new(){Name="News"};
    var tv=Playback.Read(session,e,now)!;
    Check(prefs.Allows(tv)&&tv.Render(null).End==0&&tv.Render(null).Start==0&&tv.Render(null).Type==3&&tv.Title.Contains("News"));
    if(native){var dep=Dependencies.Check();
    Check(dep.Values.Any(x=>x.StartsWith("Loaded")));}
    Console.WriteLine("Diagnostics, profile isolation, self-service, music, live TV, templates and privacy passed");
  }
}
