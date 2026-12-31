(function(){
'use strict';
const read=(o,k)=>o[k]??o[k[0].toLowerCase()+k.slice(1)];
const key=v=>String(v).toLowerCase().replace(/-/g,'');
window.jellyStatusEditor=function(root,profile,libraries,save,test){
 root.replaceChildren();
 const p=read(profile,'Settings'),fields={},hidden=new Set(read(p,'Hidden').map(key));
 function el(tag,text,parent=root){
   const x=document.createElement(tag);if(text)x.textContent=text;parent.append(x);return x;
 }
 function input(title,name,kind='checkbox',parent=root){
   const label=el('label','',parent);label.style.cssText='display:block;margin:.75em 0';
   const x=el('input','',label);x.type=kind;
   if(kind==='checkbox'){x.checked=!!read(p,name);label.append(' '+title);}
   else {
     label.prepend(title);x.value=read(p,name)||'';x.maxLength=name==='Ignore'?1000:256;
     x.style.cssText='width:100%;padding:.65em;box-sizing:border-box;margin-top:.3em';
   }
   fields[name]=x;return x;
 }
 el('h3','Activity');
 for(const [k,label] of Object.entries({Enabled:'Share activity',Movies:'Movies',Episodes:'Episodes',Music:'Music',LiveTv:'Live TV',Artwork:'Show artwork',Progress:'Show progress',Paused:'Show paused activity',Client:'Include client name'}))input(label,k);
 el('h3','Privacy');
 input('Ignore clients or devices (exact names separated by commas)','Ignore','text');
 el('p','Check libraries to hide. If any library is hidden, items with unknown library membership are also hidden.');
 const known=new Set();
 for(const lib of libraries){
   const id=key(read(lib,'Id'));known.add(id);
   const label=el('label');label.style.display='block';
   const x=el('input','',label);x.type='checkbox';x.checked=hidden.has(id);
   x.onchange=()=>x.checked?hidden.add(id):hidden.delete(id);
   label.append(' Hide '+read(lib,'Name'));
 }
 if(!libraries.length)el('p','No libraries available.');
 for(const id of [...hidden])if(!known.has(id)){
   const label=el('label');label.style.display='block';
   const x=el('input','',label);x.type='checkbox';x.checked=true;
   x.onchange=()=>x.checked?hidden.add(id):hidden.delete(id);label.append(' Keep unavailable library hidden');
 }
 el('h3','Discord status');
 const label=el('label','Status line ');
 const select=el('select','',label);
 ['Application name','State','Details'].forEach((s,i)=>select.add(new Option(s,i)));
 select.value=String(read(p,'Display'));
 input('App name','AppName','text');
 el('p','Shown after Watching or Listening to. Leave empty to use your Discord application name.');
 input('Details template','Details','text');input('State template','State','text');
 el('p','Fields · {title} {name} {year} {series} {episode} {artist} {album} {channel} {type} {genre} {client} {status}');
 el('p','Use {title} ({year}) and {status} for the defaults. Empty results fall back to the media type or playback status.');
 const message=el('p');message.setAttribute('role','status');
 function action(text,fn){
   const b=el('button',text);b.type='button';b.className='raised emby-button';
   b.onclick=async()=>{b.disabled=true;try{await fn();}catch{message.textContent='Request failed. Check sign-in, settings and server status.';}finally{b.disabled=false;}};
   return b;
 }
 action('Save preferences',async()=>{
   if(!fields.Details.value.trim()){message.textContent='Enter a details template.';return;}
   const data={Hidden:[...hidden],Display:Number(select.value)};
   for(const [name,x] of Object.entries(fields))data[name]=x.type==='checkbox'?x.checked:x.value;
   await save(data);message.textContent='Preferences saved.';
 });
 action('Test presence · 30 seconds',async()=>{
   await test();message.textContent='Test requested. Check Discord from another account. Your activity will resume automatically.';
 }).disabled=!read(profile,'Linked');
};
})();
