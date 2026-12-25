using JellyStatus;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Jellyfin.Data.Enums;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
internal sealed class FakeSdk(ulong id):IPresence{
 public int Connection{get;private set;}
 public bool Disposed;
 public int Clears;
 public List<Card> Cards=new();
 public void Dispose(){Disposed=true;}
 public void Connect()=>Connection=3;
 public ulong Identity()=>id;
 public void Tick(){}
 public void Clear()=>Clears++;
 public Task<Sdk.Tokens> Login(string code,string verifier,string redirect)=>Task.FromResult(new Sdk.Tokens(code,"refresh",DateTimeOffset.UtcNow.AddDays(1)));
 public Task<Sdk.Tokens> Refresh(string refresh)=>throw new Exception();
 public Task<bool> Authenticate(string access)=>Task.FromResult(true);
 public Task<bool> Publish(Card card){Cards.Add(card);return Task.FromResult(true);}
}
internal static class Integration {
 static void Check(bool ok,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){if(!ok)throw new Exception("Check failed at "+line);}
 public static void Run(){
 var dp=new EphemeralDataProtectionProvider();
 var paths=new FakePaths().Make();
 var b=new Bridge(null!,paths,dp);
 var created=new List<FakeSdk>();
 b.Factory=id=>{var sdk=new FakeSdk((ulong)(created.Count%2+1));created.Add(sdk);return sdk;};
 var a=Guid.NewGuid();var c=Guid.NewGuid();
 var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
 void Process(long seconds){for(int i=0;i<4;i++)b.Process(now+seconds*1000,default);}
 void Link(Guid user){
 var q=QueryHelpers.ParseQuery(new Uri(b.StartLink(123,user,"https://example.org/JellyStatus/Callback","/web/",user.ToString())).Query);
 Check(b.Finish(q["state"].ToString(),"demo",user.ToString(),false)!=null);
 }
 Link(a);Link(c);Process(0);
 Check(created.Count==2&&created.All(x=>x.Disposed));
 var files=Directory.GetFiles(FakePaths.Dir,"jellystatus.account.*");
 Check(files.Length==2&&files.All(f=>!File.ReadAllText(f).Contains("demo")));
 var s1=new SessionInfo(null!,NullLogger.Instance){Id="s1",UserId=a,PlayState=new()};
 var s2=new SessionInfo(null!,NullLogger.Instance){Id="s2",UserId=c,PlayState=new()};
 var movie=new PlaybackProgressEventArgs{Session=s1,MediaInfo=new(){Id=Guid.NewGuid(),Name="Movie",Type=BaseItemKind.Movie,RunTimeTicks=TimeSpan.FromMinutes(90).Ticks},PlaySessionId="m",PlaybackPositionTicks=TimeSpan.FromMinutes(10).Ticks};
 var ep=new PlaybackProgressEventArgs{Session=s2,MediaInfo=new(){Id=Guid.NewGuid(),Name="Episode",Type=BaseItemKind.Episode,SeriesName="Show",ParentIndexNumber=2,IndexNumber=5},PlaySessionId="e"};
 b.OnPlay(null,movie);b.OnPlay(null,ep);Process(1);
 Check(created.Count==4);
 var one=created[2];var two=created[3];
 Check(one.Cards.Single().Title=="Movie"&&two.Cards.Single().Title=="Show · S02E05 Episode");
 Check(one.Cards[0].End-one.Cards[0].Start==5400000);
 b.OnPlay(null,movie);Process(4);Check(one.Cards.Count==1);
 movie.PlaybackPositionTicks=TimeSpan.FromMinutes(60).Ticks;
 b.OnPlay(null,movie);Process(7);Check(one.Cards[1].Start<one.Cards[0].Start);
 movie.IsPaused=true;b.OnPlay(null,movie);Process(10);
 Check(one.Cards.Last().Start==0&&one.Cards.Last().State.Contains("1:00:00"));
 movie.IsPaused=false;b.OnPlay(null,movie);Process(13);Check(one.Cards.Last().Start>0);
 b.OnStop(null,new PlaybackStopEventArgs{Session=s1,PlaySessionId="old"});Process(14);Check(one.Clears==0);
 b.OnStop(null,new PlaybackStopEventArgs{Session=s1,PlaySessionId="m"});Process(15);
 Check(one.Clears==1&&!one.Disposed&&!two.Disposed&&two.Clears==0);
 Process(29);Check(!one.Disposed);
 Process(30);Check(one.Disposed&&!two.Disposed);
 b.OnEnd(null,new SessionEventArgs{SessionInfo=s2});Process(31);Check(two.Clears==1);
 Process(46);Check(two.Disposed);
 Check(b.Test(a,now+47000)); Process(47);
 var test=created.Last();Check(test.Cards.Single().Title.Contains("Connection test"));
 Process(76);Check(test.Clears==0);
 Process(77);Check(test.Clears==1);Process(92);Check(test.Disposed);
 b.Update(a,new Preferences{Hidden=[Guid.NewGuid()]});
 b.OnPlay(null,movie);Process(93);Check(created.Count==5);
 b.Update(a,new Preferences{Ignore="Test"}); movie.ClientName="Test";b.OnPlay(null,movie);Process(94);
 Check(created.Count==5);
 Console.WriteLine("30-second presence test, timeout and blocked connections passed");
 b.Forget(a);Process(95);Check(!File.Exists(Path.Combine(FakePaths.Dir,"jellystatus.account."+a.ToString("N"))));
 var previous=Path.Combine(FakePaths.Dir,"jellystatus.account");
 File.Move(previous+"."+c.ToString("N"),previous);
 var restored=new Bridge(null!,paths,dp);restored.Load();
 Check(!File.Exists(previous)&&File.Exists(previous+"."+c.ToString("N")));
 Check(JsonSerializer.Serialize(restored.Status()).Contains(c.ToString()));
 Check(Artwork.PublicImage("https://image.tmdb.org/t/p/w500/a.jpg")!=null);
 foreach(var bad in new[]{"http://image.tmdb.org/t/p/x","https://10.1.1.1/image","https://example.ts.net/item","https://image.tmdb.org/t/p/abc?api_key=no","https://image.tmdb.org.example.com/a"})Check(Artwork.PublicImage(bad)==null);
 var sessions=new Sessions();
 var sample=Playback.Read(s1,movie,now)!;
 sessions.Put(sample);sessions.Put(sample with{Session="other",Seen=now+1000,Paused=true});
 Check(sessions.Current(a,now+2000)==sample);
 sessions.Stop("s1");Check(sessions.Current(a,now+2000)!.Paused);
 Check(sessions.Current(a,now+122000)==null);
 Directory.Delete(FakePaths.Dir,true);
 Console.WriteLine("Two users, event routing, playback, selective idle disconnect, artwork filtering and migration passed");
 }
}
