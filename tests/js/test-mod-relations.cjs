const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');
const source=fs.readFileSync(path.join(__dirname,'..','..','ui','nexus-extract.js'),'utf8');
const selector=':scope > .tab-description > .accordionitems > dl.accordion > dd > .tabbed-block > table.translation-table';
const node=(props={})=>({textContent:'',getAttribute(){return null;},querySelector(){return null;},querySelectorAll(){return [];},...props});

function row(url,title,language='French',author='Wunduniik Team'){
 const link=node({textContent:language,getAttribute:name=>name==='href'?url:null});
 const notes=node({textContent:title});
 const authorWrapper=node({cloneNode(){
  const copy=node({textContent:'Author:'+author,querySelector:s=>s==='strong'?{remove(){copy.textContent=author;}}:null});
  return copy;
 }});
 return node({querySelector:s=>({
  'td.table-translation-name > a':link,'td.table-translation-notes .sortme':notes,
  'td.table-translation-name .table-author-name':authorWrapper
 })[s]||null});
}
function table(rows,siteOwned=true){
 return node({parentElement:{parentElement:{previousElementSibling:node({querySelector:s=>s==='.translations-summary'&&siteOwned?{}:null})}},
  querySelectorAll:s=>s==='tbody > tr'?rows:[]});
}
async function run(tables){
 const root=node({querySelectorAll:s=>s===selector?tables:[]});
 const window={};
 let done;
 const result=new Promise(resolve=>{done=resolve;});
 Object.defineProperty(window,'__deckParsed',{set(value){this.parsed=value;if(value.data)done(value.data);},get(){return this.parsed;}});
 const context={window,URL,location:{href:'https://www.nexusmods.com/skyrimspecialedition/mods/12604?tab=description'},
  document:{querySelector:s=>s==='.tabcontent-mod-page'?root:null}};
 vm.runInNewContext('('+source+')({tab:"mod-translations",token:"fixture"})',context);
 return JSON.parse(JSON.stringify(await result));
}
test('translations stay native, keep language and author, and canonicalize only exact Nexus mod targets',async()=>{
 const data=await run([table([
  row('https://www.nexusmods.com/skyrimspecialedition/mods/95367?source_placement=translation','SkyUI - Traduction Française'),
  row('/skyrimspecialedition/mods/95367','Duplicate'),
  row('/skyrimspecialedition/mods/95367','Same mod supporting two languages','German'),
  row('https://nexusmods.com.evil.example/skyrimspecialedition/mods/95367','Foreign host'),
  row('javascript:alert(1)','Script URL'),
  row('https://www.nexusmods.com/skyrimspecialedition/mods/9999999999','Number outside int32')
 ]),table([row('/skyrimspecialedition/mods/23','Untrusted lookalike accordion')],false)]);
 assert.equal(data.state,'ok');
 assert.deepEqual(data.rows,[
  {title:'SkyUI - Traduction Française',language:'French',author:'Wunduniik Team',game:'skyrimspecialedition',modId:95367,url:'https://www.nexusmods.com/skyrimspecialedition/mods/95367'},
  {title:'Same mod supporting two languages',language:'German',author:'Wunduniik Team',game:'skyrimspecialedition',modId:95367,url:'https://www.nexusmods.com/skyrimspecialedition/mods/95367'}
 ]);
});
test('translations report proper empty and unavailable states for missing or unparseable sections',async()=>{
 assert.deepEqual(await run([]),{state:'empty',rows:[]});
 assert.deepEqual(await run([table([row('https://example.com/translation','Not listed on Nexus')])]),{state:'unavailable',rows:[]});
});
