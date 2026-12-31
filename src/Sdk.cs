using System.Runtime.InteropServices;
using System.Text;
namespace JellyStatus;

internal sealed class Sdk : IPresence
{
    internal static string LibraryPath=>Path.Combine(Path.GetDirectoryName(typeof(Sdk).Assembly.Location)!,"dependencies","discord_sdk",
        OperatingSystem.IsLinux()?"libdiscord_partner_sdk.so":OperatingSystem.IsMacOS()?"libdiscord_partner_sdk.dylib":"discord_partner_sdk.dll");
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetStatusDisplayType",CallingConvention=CallingConvention.Cdecl)]
    static extern void Display(ref nint a,ref int display);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_StatusDisplayType",CallingConvention=CallingConvention.Cdecl)]
    static extern byte ReadDisplay(ref nint a,out int display);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Type",CallingConvention=CallingConvention.Cdecl)]
    static extern int ReadType(ref nint a);
    static Sdk()
    {
        NativeLibrary.SetDllImportResolver(typeof(Sdk).Assembly,(name,asm,path)=>{
            if(name!="jellystatus_native") return 0;
            return NativeRuntime.Load(LibraryPath);
        });
    }
    [StructLayout(LayoutKind.Sequential)]
    readonly struct Str(nint ptr,nuint size)
    {
        public readonly nint Data=ptr;
        public readonly nuint Size=size;
        public override string ToString()=>Marshal.PtrToStringUTF8(Data,checked((int)Size))??"";
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void Result(ref nint result,nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void Exchange(ref nint result,Str access,Str refresh,int kind,int seconds,Str scopes,nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void Release(nint data);
    static readonly Release FreeCallback = p=>GCHandle.FromIntPtr(p).Free();
    static readonly Result Done = (ref nint r,nint p)=>{
        try { ((TaskCompletionSource<bool>)GCHandle.FromIntPtr(p).Target!).TrySetResult(Ok(ref r)!=0); }
        finally { DropResult(ref r); }
    };
    internal record Tokens(string Access,string Refresh,DateTimeOffset Until);
    static readonly Exchange Received = (ref nint r,Str a,Str b,int k,int s,Str scopes,nint p)=>{
        var t=(TaskCompletionSource<Tokens>)GCHandle.FromIntPtr(p).Target!;
        try {
            if(Ok(ref r)==0 || k!=1 || a.Size==0 || s<=0) t.TrySetException(new InvalidOperationException("Discord authorization failed"));
            else t.TrySetResult(new Tokens(a.ToString(),b.ToString(),DateTimeOffset.UtcNow.AddSeconds(s)));
        } catch(Exception e){t.TrySetException(e);}
        finally {DropResult(ref r);Free(a.Data);Free(b.Data);Free(scopes.Data);}
    };
    [DllImport("jellystatus_native",EntryPoint="Discord_Free",CallingConvention=CallingConvention.Cdecl)]
    static extern void Free(nint ptr);
    [DllImport("jellystatus_native",EntryPoint="Discord_RunCallbacks",CallingConvention=CallingConvention.Cdecl)]
    static extern void Pump();
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_Init",CallingConvention=CallingConvention.Cdecl)]
    static extern void Init(ref nint c);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_Drop",CallingConvention=CallingConvention.Cdecl)]
    static extern void Drop(ref nint c);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_SetApplicationId",CallingConvention=CallingConvention.Cdecl)]
    static extern void SetId(ref nint c,ulong id);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_GetDefaultPresenceScopes",CallingConvention=CallingConvention.Cdecl)]
    static extern void Scopes(out Str s);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_Connect",CallingConvention=CallingConvention.Cdecl)]
    static extern void ConnectNative(ref nint c);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_Disconnect",CallingConvention=CallingConvention.Cdecl)]
    static extern void Disconnect(ref nint c);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_GetStatus",CallingConvention=CallingConvention.Cdecl)]
    static extern int Status(ref nint c);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_ClearRichPresence",CallingConvention=CallingConvention.Cdecl)]
    static extern void ClearNative(ref nint c);
    [DllImport("jellystatus_native",EntryPoint="Discord_ClientResult_Drop",CallingConvention=CallingConvention.Cdecl)]
    static extern void DropResult(ref nint r);
    [DllImport("jellystatus_native",EntryPoint="Discord_ClientResult_Successful",CallingConvention=CallingConvention.Cdecl)]
    static extern byte Ok(ref nint r);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Init",CallingConvention=CallingConvention.Cdecl)]
    static extern void NewActivity(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Drop",CallingConvention=CallingConvention.Cdecl)]
    static extern void DropActivity(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetType",CallingConvention=CallingConvention.Cdecl)]
    static extern void Type(ref nint a,int type);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetName",CallingConvention=CallingConvention.Cdecl)]
    static extern void Name(ref nint a,Str value);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Name",CallingConvention=CallingConvention.Cdecl)]
    static extern void ReadName(ref nint a,out Str value);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetDetails",CallingConvention=CallingConvention.Cdecl)]
    static extern void Details(ref nint a,ref Str value);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetState",CallingConvention=CallingConvention.Cdecl)]
    static extern void State(ref nint a,ref Str value);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Details",CallingConvention=CallingConvention.Cdecl)]
    static extern byte ReadDetails(ref nint a,out Str value);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_UpdateToken",CallingConvention=CallingConvention.Cdecl)]
    static extern void Update(ref nint c,int type,Str token,Result cb,Release free,nint data);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_UpdateRichPresence",CallingConvention=CallingConvention.Cdecl)]
    static extern void Publish(ref nint c,ref nint a,Result cb,Release free,nint data);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_GetToken",CallingConvention=CallingConvention.Cdecl)]
    static extern void Get(ref nint c,ulong id,Str code,Str verifier,Str redirect,Exchange cb,Release free,nint data);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_RefreshToken",CallingConvention=CallingConvention.Cdecl)]
    static extern void Renew(ref nint c,ulong id,Str token,Exchange cb,Release free,nint data);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityAssets_Init",CallingConvention=CallingConvention.Cdecl)]
    static extern void NewAssets(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityAssets_Drop",CallingConvention=CallingConvention.Cdecl)]
    static extern void DropAssets(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityAssets_SetLargeImage",CallingConvention=CallingConvention.Cdecl)]
    static extern void Large(ref nint a,ref Str url);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityAssets_LargeImage",CallingConvention=CallingConvention.Cdecl)]
    static extern byte GetLarge(ref nint a,out Str url);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetAssets",CallingConvention=CallingConvention.Cdecl)]
    static extern void Assets(ref nint a,ref nint b);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Assets",CallingConvention=CallingConvention.Cdecl)]
    static extern byte GetAssets(ref nint a,out nint b);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityTimestamps_Init",CallingConvention=CallingConvention.Cdecl)]
    static extern void NewTimes(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityTimestamps_Drop",CallingConvention=CallingConvention.Cdecl)]
    static extern void DropTimes(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityTimestamps_SetStart",CallingConvention=CallingConvention.Cdecl)]
    static extern void SetStart(ref nint a,ulong time);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityTimestamps_SetEnd",CallingConvention=CallingConvention.Cdecl)]
    static extern void SetEnd(ref nint a,ulong time);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityTimestamps_Start",CallingConvention=CallingConvention.Cdecl)]
    static extern ulong Start(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_ActivityTimestamps_End",CallingConvention=CallingConvention.Cdecl)]
    static extern ulong End(ref nint a);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_SetTimestamps",CallingConvention=CallingConvention.Cdecl)]
    static extern void Times(ref nint a,ref nint t);
    [DllImport("jellystatus_native",EntryPoint="Discord_Activity_Timestamps",CallingConvention=CallingConvention.Cdecl)]
    static extern byte GetTimes(ref nint a,out nint t);
    [DllImport("jellystatus_native",EntryPoint="Discord_Client_GetCurrentUserV2",CallingConvention=CallingConvention.Cdecl)]
    static extern byte GetUser(ref nint a,out nint u);
    [DllImport("jellystatus_native",EntryPoint="Discord_UserHandle_Id",CallingConvention=CallingConvention.Cdecl)]
    static extern ulong UserId(ref nint u);
    [DllImport("jellystatus_native",EntryPoint="Discord_UserHandle_Drop",CallingConvention=CallingConvention.Cdecl)]
    static extern void DropUser(ref nint u);
    nint client;
    readonly ulong id;
    public Sdk(ulong app){id=app;Init(ref client);SetId(ref client,id);}
    public static string PresenceScopes(){
        Scopes(out var s);try{return s.ToString();}finally{Free(s.Data);}
    }
    public int Connection=>Status(ref client);
    public void Connect()=>ConnectNative(ref client);
    public ulong Identity(){
        if(GetUser(ref client,out var u)==0)return 0;
        try{return UserId(ref u);}finally{DropUser(ref u);}
    }
    public void Clear()=>ClearNative(ref client);
    public void Tick()=>Pump();
    static nint Pin(object o)=>GCHandle.ToIntPtr(GCHandle.Alloc(o));
    public unsafe Task<Tokens> Login(string code,string verifier,string redirect){
        var t=new TaskCompletionSource<Tokens>();
        fixed(byte* a=Encoding.UTF8.GetBytes(code),b=Encoding.UTF8.GetBytes(verifier),c=Encoding.UTF8.GetBytes(redirect))
            Get(ref client,id,new((nint)a,(nuint)Encoding.UTF8.GetByteCount(code)),new((nint)b,(nuint)verifier.Length),
                new((nint)c,(nuint)redirect.Length),Received,FreeCallback,Pin(t));
        return t.Task;
    }
    public unsafe Task<Tokens> Refresh(string token){
        var t=new TaskCompletionSource<Tokens>();
        var bytes=Encoding.UTF8.GetBytes(token);
        fixed(byte* a=bytes) Renew(ref client,id,new((nint)a,(nuint)bytes.Length),Received,FreeCallback,Pin(t));
        return t.Task;
    }
    public unsafe Task<bool> Authenticate(string token){
        var t=new TaskCompletionSource<bool>();
        var bytes=Encoding.UTF8.GetBytes(token);
        fixed(byte* a=bytes) Update(ref client,1,new((nint)a,(nuint)bytes.Length),Done,FreeCallback,Pin(t));
        return t.Task;
    }
    public Task<bool> Publish(Card card)=>Watch(card.Title,card.State,false,card.Image,card.Start,card.End,card.Type,card.Display,card.Name);
    public unsafe Task<bool> Watch(string title,string state,bool test=false,string? image=null,ulong start=0,ulong end=0,int type=3,int display=0,string name=""){
        nint a=0;NewActivity(ref a);
        try {
            Type(ref a,type);Display(ref a,ref display);
            var x=Encoding.UTF8.GetBytes(title); var y=Encoding.UTF8.GetBytes(state);
            fixed(byte* p=x,q=y){
                var d=new Str((nint)p,(nuint)x.Length);var s=new Str((nint)q,(nuint)y.Length);
                Details(ref a,ref d);State(ref a,ref s);
            }
            if(name.Length>0){
                var bytes=Encoding.UTF8.GetBytes(name);
                fixed(byte* ptr=bytes)Name(ref a,new((nint)ptr,(nuint)bytes.Length));
            }
            if(image!=null){
                nint assets=0;NewAssets(ref assets);
                try{
                    var bytes=Encoding.UTF8.GetBytes(image);
                    fixed(byte* ptr=bytes){
                        var url=new Str((nint)ptr,(nuint)bytes.Length);
                        Large(ref assets,ref url);
                    }
                    Assets(ref a,ref assets);
                }finally{DropAssets(ref assets);}
            }
            if(start>0){
                nint times=0;NewTimes(ref times);
                try{
                    SetStart(ref times,start);
                    if(end>start)SetEnd(ref times,end);
                    Times(ref a,ref times);
                }finally{DropTimes(ref times);}
            }
            if(test){
                if(ReadType(ref a)!=type||ReadDisplay(ref a,out var mode)==0||mode!=display)return Task.FromResult(false);
                if(name.Length>0){
                    ReadName(ref a,out var shown);
                    try{if(shown.ToString()!=name)return Task.FromResult(false);}finally{Free(shown.Data);}
                }
                if(start>0){
                    if(GetTimes(ref a,out var t0)==0)return Task.FromResult(false);
                    try{if(Start(ref t0)!=start||End(ref t0)!=end)return Task.FromResult(false);}
                    finally{DropTimes(ref t0);}
                }
                if(image!=null){
                    if(GetAssets(ref a,out var b)==0)return Task.FromResult(false);
                    try{
                        if(GetLarge(ref b,out var u)==0)return Task.FromResult(false);
                        try{if(u.ToString()!=image)return Task.FromResult(false);}finally{Free(u.Data);}
                    }finally{DropAssets(ref b);}
                }
                if(ReadDetails(ref a,out var read)==0)return Task.FromResult(false);
                try{return Task.FromResult(read.ToString()==title);}finally{Free(read.Data);}
            }
            var t=new TaskCompletionSource<bool>();
            Publish(ref client,ref a,Done,FreeCallback,Pin(t));
            return t.Task;
        } finally {DropActivity(ref a);}
    }
    public void Dispose(){
        if(client==0)return;
        if(Connection==3)Clear();
        Disconnect(ref client); Pump(); Drop(ref client);client=0;
    }
}
