namespace JellyStatus;
internal interface IPresence:IDisposable {
    int Connection{get;}
    void Connect();
    ulong Identity();
    void Tick();
    void Clear();
    Task<Sdk.Tokens> Login(string code,string verifier,string redirect);
    Task<Sdk.Tokens> Refresh(string refresh);
    Task<bool> Authenticate(string access);
    Task<bool> Publish(Card card);
}
internal record Account(ulong App,Guid User,Sdk.Tokens Tokens,ulong Discord=0);
internal record Login(ulong App,string Code,string Verifier,string Redirect);

// One instance per linked profile. Only the bridge loop touches the native clients.
// No SDK request is awaited on that loop, so a stalled profile cannot block others.
internal sealed class Profile(Guid user,Func<ulong,IPresence> create,Action<Account> save):IDisposable{
    internal Account? Saved;
    internal Login? Request;
    internal string Status="Linked · idle";
    internal bool Active=>client!=null;
    internal void Invalidate(){
        if(client?.Connection==3)client.Clear();
        sent=null;
        if(update!=null)sending=null;
    }
    internal void Pump()=>client?.Tick();
    IPresence? client;
    Account? current;
    Task<Sdk.Tokens>? exchange;
    Task<bool>? auth,update;
    Card? sent,sending;
    long deadline,idle,next,retry;
    bool connected,verified,refreshing;
    Guid failedImage;
    public void Dispose(){
        client?.Dispose();client=null;
        exchange=null;auth=null;update=null;current=null;sent=sending=null;
        connected=verified=refreshing=false;idle=deadline=next=0;
        failedImage=Guid.Empty;loginApp=0;
    }
    internal void Fail(Exception e,long now){
        Dispose();Request=null;retry=now+30000;
        Status=e is DllNotFoundException or BadImageFormatException?"Check SDK and native dependencies":
            e is DuplicateIdentity?"Discord account already linked to another profile":
            $"Connection or authorization failed ({e.GetType().Name})";
    }
    internal void Link(Login request){
        Dispose();Request=request;retry=0;Status="Linking";
    }
    internal void Step(Card? desired,long now){
        if(client==null){
            if(now<retry||Request==null&&(Saved==null||desired==null))return;
            client=create(Request?.App??Saved!.App);
            deadline=now+60000;
            if(Request is {} login){
                exchange=client.Login(login.Code,login.Verifier,login.Redirect);
                Request=null;
                loginApp=login.App;
            }else {current=Saved;Status="Connecting";}
        }
        if(desired==null && Request==null && exchange==null && !verified && current==Saved&&loginApp==0 && Saved!=null && !refreshing){
            Dispose();Status="Linked · idle";return;
        }
        if(verified && desired==null){
            if(idle==0){
                idle=now+15000;
                if(client.Connection==3)client.Clear();
                sent=null;Status="Playback stopped · disconnecting";
            }
            if(now>=idle&&!refreshing){Dispose();Status="Linked · idle";return;}
        }else if(desired!=null)idle=0;
        if(deadline!=0 && now>=deadline)throw new TimeoutException();
        if(exchange!=null){
            if(!exchange.IsCompleted)return;
            var tokens=exchange.GetAwaiter().GetResult();exchange=null;
            if(tokens.Until<=DateTimeOffset.FromUnixTimeMilliseconds(now).AddMinutes(5))throw new InvalidOperationException();
            if(refreshing){
                if(tokens.Refresh.Length==0)tokens=tokens with{Refresh=current!.Tokens.Refresh};
                current=current! with{Tokens=tokens};save(current);Saved=current;refreshing=false;
            }else current=new(loginApp,user,tokens);
            auth=client.Authenticate(tokens.Access);
        }
        if(auth!=null){
            if(!auth.IsCompleted)return;
            if(!auth.GetAwaiter().GetResult())throw new InvalidOperationException();
            auth=null;deadline=now+60000;
            if(!connected){client.Connect();connected=true;Status="Connecting";}
        }
        if(update!=null){
            if(!update.IsCompleted)return;
            var ok=update.GetAwaiter().GetResult();update=null;
            if(sending==null){client.Clear();sent=null;}else if(!ok){
                if(sending?.Image==null)throw new InvalidOperationException();
                failedImage=sending.Item;sent=null;
            }else if(idle==0){sent=sending;Status=sending.Item==Guid.Empty?"Test · SDK accepted activity":"Playing · SDK accepted activity";}
            else {client.Clear();sent=null;}
            deadline=0;
        }
        if(current!.Tokens.Until<=DateTimeOffset.FromUnixTimeMilliseconds(now).AddMinutes(5)){
            refreshing=true;exchange=client.Refresh(current.Tokens.Refresh);deadline=now+45000;return;
        }
        if(!connected){auth=client.Authenticate(current.Tokens.Access);return;}
        if(client.Connection!=3){
            sent=null;
            if(deadline==0)deadline=now+60000;
            return;
        }
        if(!verified){
            var discord=client.Identity();
            if(discord==0)return;
            if(current.Discord!=0&&current.Discord!=discord)throw new InvalidOperationException();
            current=current with{Discord=discord};
            if(current!=Saved)save(current);
            Saved=current;verified=true;Status="Connected";
            if(desired==null){Dispose();Status="Linked · idle";return;}
        }
        deadline=0;
        if(desired==null||now<next)return;
        if(failedImage!=Guid.Empty&&desired.Item==failedImage)desired=desired with{Image=null};
        if(sent!=null&&sent.Equivalent(desired))return;
        sending=desired;update=client.Publish(desired);
        next=now+2000;deadline=now+45000;
    }
    ulong loginApp;
}
internal sealed class DuplicateIdentity:Exception {}
