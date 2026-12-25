const vm=require('node:vm'),assert=require('node:assert/strict'),fs=require('node:fs');
const html=fs.readFileSync(__dirname+'/../src/settings.html','utf8');
const js=html.split('<script type="text/javascript">')[1].split('</script>')[0];
(async()=>{
for (const origin of ['https://nas.example.test','http://192.168.1.2:8096']){
 const inputs={},events={};let next,body,copied,selected=false;
 const navigator={clipboard:{writeText:async s=>{copied=s}}};
 const document={createElement:()=>({setAttribute(){},append(...children){this.children=children}}),getElementById(id){assert(html.includes('id="'+id+'"'));return inputs[id]??={addEventListener:(k,f)=>events[k]=f,replaceChildren(){this.children=[]},append(x){this.children.push(x)},add(){},focus(){},select(){selected=true}}}};
 next=undefined;
 const location={origin,pathname:'/media/web/index.html',hash:'#!/configurationpage?name=JellyStatus',href:origin+'/',assign:url=>next=url};
 const ApiClient={getUrl:path=>origin+'/media/'+path,ajax:async opts=>{
 if(opts.url.endsWith('Users'))return [{Name:'Test',Id:'user'}];
 if(opts.url.endsWith('Server'))return {};
 if(opts.url.endsWith('Status'))return {Message:'Idle',Profiles:[{User:'user',Message:'Linked'},{User:'other',Message:'Playing'}]};
 body=JSON.parse(opts.data);return {Url:'https://discord.com/oauth2/authorize?state=test'};
 }};
 vm.runInNewContext(js,{confirm:()=>true,ApiClient,navigator,document,location,URL,Option:class{},clearTimeout,setTimeout});
 await events.pageshow();
 assert.equal(inputs.jsProfiles.children.length,2);
 await inputs.jsProfiles.children[1].children[1].onclick();
 assert.equal(body.User,'other');body=undefined;
 document.getElementById('jsApp').value='bad';
 inputs.jsNext.onclick();
 assert.match(inputs.jsError.textContent,/numeric/);
 inputs.jsApp.value='123';
 inputs.jsNext.onclick();
 assert.equal(inputs.jsStep2.hidden,false);
 assert.equal(inputs.jsPortal.href,'https://discord.com/developers/applications/123/oauth2');
 assert.equal(inputs.jsBegin.disabled,false);
 assert.equal(/plain HTTP/.test(inputs.jsHint.textContent),origin.startsWith('http:'));
 assert.equal(inputs.jsCallback.value,origin+'/media/JellyStatus/Callback');
 await inputs.jsCopy.onclick();assert.equal(copied,inputs.jsCallback.value);
 navigator.clipboard.writeText=async()=>{throw Error()};
 await inputs.jsCopy.onclick();assert(selected);assert.match(inputs.jsCopied.textContent,/selected/);
 document.execCommand=c=>c==='copy';
 await inputs.jsCopy.onclick();assert.equal(inputs.jsCopied.textContent,'Copied.');
 inputs.jsSaved.onclick();assert.equal(inputs.jsStep3.hidden,false);
 inputs.jsEdit.onclick();assert.equal(inputs.jsStep2.hidden,false);inputs.jsSaved.onclick();
 inputs.jsUser.value='';await inputs.jsBegin.onclick();assert.equal(next,undefined);
 document.getElementById('jsApp').value='123';inputs.jsUser.value='user';
 await inputs.jsBegin.onclick();
 assert.equal(body.Url,copied);assert.equal(body.Page,origin+location.pathname+location.hash);
 assert.equal(next,'https://discord.com/oauth2/authorize?state=test');
}
// Step 4 appears for a linked setup; Reset needs a second press and No goes back.
{
 const inputs={},events={},calls=[];let linked=true;
 const origin='http://192.168.1.2:8096';
 const document={createElement:()=>({setAttribute(){},append(){}}),getElementById:id=>{assert(html.includes('id="'+id+'"'));return inputs[id]??={addEventListener:(k,f)=>events[k]=f,replaceChildren(){},append(){},add(){}}}};
 const location={origin,pathname:'/web/index.html',hash:'',href:origin+'/'};
 const ApiClient={getUrl:path=>origin+'/'+path,ajax:async opts=>{
  calls.push(opts.url.split('JellyStatus/')[1]||'Users');
  if(opts.url.endsWith('Users'))return [];
  if(opts.url.endsWith('Reset')){linked=false;return {};}
  if(opts.url.endsWith('Status'))return {Message:'Idle',Profiles:linked?[{User:'u',Message:'Linked',Linked:true}]:[]};
  return {};
 }};
 vm.runInNewContext(js,{ApiClient,document,location,URL,Option:class{},clearTimeout,setTimeout});
 await events.pageshow();
 assert.equal(inputs.jsStep4.hidden,false);assert.equal(inputs.jsConfirm.hidden,true);
 assert.match(inputs.jsProgress.textContent,/4 of 4 · Completed/);
 inputs.jsReset.onclick();assert.equal(inputs.jsConfirm.hidden,false);assert.equal(inputs.jsDone.hidden,true);
 inputs.jsNo.onclick();assert.equal(inputs.jsConfirm.hidden,true);assert.equal(inputs.jsDone.hidden,false);
 assert(!calls.includes('Reset'));
 inputs.jsAnother.onclick();assert.equal(inputs.jsStep1.hidden,false);
 await inputs.jsRefresh.onclick?.();
 await events.pageshow();inputs.jsReset.onclick();await inputs.jsYes.onclick();
 assert(calls.includes('Reset'));assert.equal(inputs.jsStep1.hidden,false);assert.equal(inputs.jsStep4.hidden,true);
}
console.log('Settings simulation passed');
})();
