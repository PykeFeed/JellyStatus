using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MediaBrowser.Controller.Session;
using Jellyfin.Data.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using JellyStatus;
bool native=!args.Contains("--managed");
if(native){
if(args.Contains("--bundle-only")){
    foreach(var name in new[]{"libatomic.so.1","libasound.so.2","libpulse.so.0","libX11.so.6"}){
        if(System.Runtime.InteropServices.NativeLibrary.TryLoad(name,out var h)){
            System.Runtime.InteropServices.NativeLibrary.Free(h);
            throw new Exception("Isolation test requires absent system library: "+name);
        }
    }
    var report=Dependencies.Check();
    var bundled=report.Where(p=>p.Value=="Available · bundled").ToList();
    if(bundled.Count!=28||!report.Values.Any(x=>x.StartsWith("Loaded")))throw new Exception(string.Join("\n",report));
    var maps=File.ReadAllText("/proc/self/maps");
    if(bundled.Any(p=>!maps.Contains("/dependencies/other_dependencies/linux-x64/"+p.Key)))throw new Exception("Expected plugin-local mapping");
    Console.WriteLine("All 28 libraries loaded from plugin ZIP; all four missing system libraries confirmed absent");
}
using(var second=new Sdk(123456789012345678)){
for(int i=0;i<3;i++){
using var sdk=new Sdk(123456789012345678);
Console.WriteLine(Sdk.PresenceScopes());
if(!sdk.Watch("Película 🎞","Jellyfin",true).Result) return 1;
if(!sdk.Watch("Movie","Watching on Jellyfin",true,"https://image.tmdb.org/t/p/w500/sample.jpg",1800000000000,1800000060000).Result)return 3;
if(!sdk.Watch("Song","Artist",true,null,0,0,2,2).Result)return 4;
if(!sdk.Watch("Movie","Playing",true,null,0,0,3,0,"Película 🎞").Result)return 5;
sdk.Tick();
var task=sdk.Authenticate("offline-test-only");for(int j=0;j<100 && !task.IsCompleted;j++){sdk.Tick();Thread.Sleep(10);}Console.WriteLine(task.Status);if(!task.IsCompleted)return 2;
}
}
Console.WriteLine("Concurrent SDK initialization, image and timestamp readback passed");
}
var user=Guid.NewGuid();
void Assert(bool ok){if(!ok)throw new Exception("Test failed");}
var b=new Bridge(null!,new FakePaths().Make(),new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
const string root="https://nas.example.test/media";
const string redirect=root+"/JellyStatus/Callback";
const string page=root+"/web/index.html#!/configurationpage?name=JellyStatus";
var ctrl=new JellyStatusController(b);
void Reset()=>ctrl.ControllerContext=new ControllerContext { HttpContext=new DefaultHttpContext() };
Reset();
var body=new JellyStatusController.RequestData("123456789012345678",user.ToString(),redirect,page);
Assert(ctrl.Begin(body with{Page="https://evil.example/web/"}) is BadRequestResult);
Assert(ctrl.Begin(body with{Url=redirect+"?other"}) is BadRequestResult);
foreach(var denied in new[]{true,false}){
 Reset();
 var result=(OkObjectResult)ctrl.Begin(body);
 var link=new Uri((string)result.Value!.GetType().GetProperty("Url")!.GetValue(result.Value)!);
 var query=Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(link.Query);
 var cookie=ctrl.Response.Headers.SetCookie.ToString();
 Assert(cookie.Contains("httponly")&&cookie.Contains("secure")&&cookie.Contains("samesite=lax"));
 Assert(query["redirect_uri"]==redirect && query["code_challenge_method"]=="S256");
 var qs="?state="+query["state"]+(denied?"&error=access_denied":"&code=test");
 IActionResult Return(string q,string c){
    Reset();
    ctrl.Request.QueryString=new QueryString(q);
    ctrl.Request.Headers.Cookie=c;
    return ctrl.Callback();
 }
 var token=cookie.Split(';')[0];
 Assert(Return(qs,"") is BadRequestObjectResult);
 Assert(Return(qs+"&state=bad",token) is BadRequestObjectResult);
 var local=(LocalRedirectResult)Return(qs,token);
 Assert(local.Url=="/media/web/index.html#!/configurationpage?name=JellyStatus");
 Assert(Return(qs,token) is BadRequestObjectResult);
 Assert(b.Message==(denied?"Authorization canceled":"Linking"));
}
Console.WriteLine("Automatic OAuth callback, cancellation, PKCE, cookie, redirect and replay tests passed");
Features.Run(native);
Integration.Run();
await ProvidersMock.Test();
return 0;
public class FakePaths:System.Reflection.DispatchProxy{
 public static string Dir=Directory.CreateTempSubdirectory().FullName;
 public MediaBrowser.Common.Configuration.IApplicationPaths Make()=>Create<MediaBrowser.Common.Configuration.IApplicationPaths,FakePaths>();
 protected override object? Invoke(System.Reflection.MethodInfo? m,object?[]? args)=>m?.Name=="get_DataPath"?Dir:throw new NotSupportedException();
}
