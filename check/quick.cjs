const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const html=fs.readFileSync(__dirname+'/../src/me.html','utf8');
const js=html.split('<script>')[1].split('</script>')[0];
async function run(base){
const els={},document={getElementById:id=>els[id]??={}};
let authLink='',approved=false,edited=false;
const fetch=async(url,opts)=>{
  assert.equal(url.origin,new URL(base).origin);
  assert(url.href.startsWith(base));
  const p=url.href.slice(base.length);
  if(p.startsWith('JellyStatus/Me/'))assert(opts.headers.Authorization.includes('Token="dummy"'));
  const reply={
    'QuickConnect/Initiate':{Code:'123456',Secret:'one-time'},
    'QuickConnect/Connect?secret=one-time':{Authenticated:true},
    'Users/AuthenticateWithQuickConnect':{AccessToken:'dummy',User:{Name:'Test'}},
    'JellyStatus/Me/Profile':{Profile:{Linked:false,Message:'Not linked'},Enabled:true,Libraries:[]},
    'JellyStatus/Me/Begin':{Url:'https://discord.com/oauth2/authorize?state=abc'}
  }[p];
  if(!reply)throw Error(p);
  if(p==='Users/AuthenticateWithQuickConnect')approved=JSON.parse(opts.body).Secret==='one-time';
  return {ok:true,json:()=>reply};
};
const window={jellyStatusEditor(){edited=true;},open:()=>({location:{replace:url=>authLink=url}})};
vm.runInNewContext(js,{URL,window,document,fetch,location:new URL(base+'JellyStatus/Me'),crypto:{getRandomValues:a=>a.fill(7)},clearTimeout,setTimeout:(fn,ms)=>{if(ms===3000)fn();}});
 await els.start.onclick();assert(approved&&edited);
 await els.link.onclick();assert(authLink.startsWith('https://discord.com/oauth2/authorize'));
}
(async()=>{
 for(const base of ['https://nas.example.test/media/','http://192.168.1.2:8096/media/'])await run(base);
 console.log('Mock Quick Connect and Discord sign-in over HTTPS and HTTP passed');
})();
