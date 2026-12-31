const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const me=fs.readFileSync(__dirname+'/../src/me.html','utf8');
new vm.Script(me.split('<script>')[1].split('</script>')[0]);
const elements=[],window={};
function make(tag){
 const e={tag,style:{},children:[],append(...v){this.children.push(...v)},prepend(){},setAttribute(){},add(){},replaceChildren(){this.children=[]}};
 elements.push(e);return e;
}
vm.runInNewContext(fs.readFileSync(__dirname+'/../src/editor.js','utf8'),{window,document:{createElement:make},Option:class{}});
(async()=>{
 let stored,tested=false;
 const opts={hidden:[],display:2,details:'{title}',state:'{status}',ignore:'Infuse',music:true,appName:'Movie Night'};
 const guid='f4640e53-b2d1-43b8-ac44-597e00b75046';
 window.jellyStatusEditor(make('section'),{settings:opts,linked:true},[{id:guid,name:'Private'}],async v=>stored=v,async()=>tested=true);
 const check=elements.filter(e=>e.type==='checkbox').at(-1);check.checked=true;check.onchange();
 const buttons=elements.filter(e=>e.type==='button');
 await buttons[0].onclick();await buttons[1].onclick();
 assert.equal(stored.Hidden[0],guid.replaceAll('-',''));assert.equal(stored.Music,true);
 assert.equal(stored.Display,2);assert.equal(stored.Ignore,'Infuse');assert.equal(stored.AppName,'Movie Night');assert(tested);
 console.log('Preferences, hidden library selection and test controls passed');
})();
