using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace JellyStatus;

[ApiController,Route("JellyStatus/Me"),Authorize,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class SelfServiceController(Bridge bridge,IUserManager users):ControllerBase {
    // Never accept a target profile or an application ID from self-service clients.
    internal Guid Self=>Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value,out var id)?id:Guid.Empty;
    [AllowAnonymous,HttpGet] public IActionResult Page(){
        if(bridge.Server()==null)return Content("Self-service is disabled. Contact your Jellyfin administrator.","text/plain");
        if(Request.Path.Value?.EndsWith('/')==true)return LocalRedirect(Request.PathBase+Request.Path.Value.TrimEnd('/'));
        Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'";
        Response.Headers["Referrer-Policy"]="no-referrer";
        return File(typeof(Plugin).Assembly.GetManifestResourceStream("JellyStatus.me.html")!,"text/html; charset=utf-8");
    }
    [AllowAnonymous,HttpGet("editor.js")] public IActionResult Editor()=>File(
        typeof(Plugin).Assembly.GetManifestResourceStream("JellyStatus.editor.js")!,"text/javascript");
    [HttpGet("Profile")] public IActionResult Profile(){
        if(bridge.Server()==null)return Forbid();
        var user=Self==Guid.Empty?null:users.GetUserById(Self);
        if(user==null)return Forbid();
        return Ok(new{Profile=bridge.Personal(Self),Libraries=bridge.Libraries(user),Enabled=bridge.Server()!=null});
    }
    [HttpPost("Profile")] public IActionResult Update([FromBody]Preferences prefs){
        if(Self==Guid.Empty||!prefs.Valid())return BadRequest();
        if(bridge.Server()==null)return Forbid();
        bridge.Update(Self,prefs);return Ok(bridge.Personal(Self));
    }
    [HttpPost("Forget")] public IActionResult Forget(){
        if(Self==Guid.Empty||bridge.Server()==null)return Forbid();
        bridge.Forget(Self);return Ok(new{Accepted=true});
    }
    [HttpPost("Test")] public IActionResult Test()=>Self!=Guid.Empty&&bridge.Server()!=null&&bridge.Test(Self,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())?Ok(new{Accepted=true}):BadRequest();
    [HttpPost("Begin")] public IActionResult Begin(){
        var settings=bridge.Server();
        if(Self==Guid.Empty||settings==null)return Forbid();
        var callback=new Uri(settings.Redirect);
        if(!string.Equals(Request.Headers.Origin.ToString(),callback.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase))return BadRequest();
        var cookie=Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        Response.Cookies.Append("JellyStatusLink",cookie,new CookieOptions{
            Secure=callback.Scheme=="https",HttpOnly=true,SameSite=SameSiteMode.Lax,Path=callback.AbsolutePath,MaxAge=TimeSpan.FromMinutes(10),IsEssential=true});
        return Ok(new{Url=bridge.StartLink(ulong.Parse(settings.App),Self,settings.Redirect,
            callback.AbsolutePath[..^"Callback".Length]+"Me#return",cookie)});
    }
}
