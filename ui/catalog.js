'use strict';
let catalogRequest=0,gameRequest=0,categoryRequest=0,detailRequest=0,catPage=0,catTotal=0,catRows=[],catGameRows=[],catCanMoreGames=false,catNextGameOffset=0,catBusy=false,catHasError=false,catStarted=false,catTimer,catGamesTimer,catGame='',catGameName='';
const catNum=new Intl.NumberFormat('ru-RU');
const catSend=(action,data)=>window.chrome?.webview?.postMessage({action,...data});
function syncCatalogVisibility(){
 const active=view==='catalog',panel=$('catalog');
 panel.hidden=!active;document.querySelectorAll('.hero,.metrics,.collection').forEach(n=>n.hidden=active);
 $('exports').hidden=active;
 if(!active)return;
 if(!catStarted){catStarted=true;loadCatalogGames();loadCatalogCategories();loadCatalog(0);}
 else drawCatalog();
}
function loadCatalog(page=0){
 catPage=page;catBusy=true;catHasError=false;drawCatalog();
 catSend('catalogSearch',{value:String(++catalogRequest),term:$('catQuery').value,game:catGame,category:$('catCategory').value,sort:$('catSort').value,page:String(page)});
}
function loadCatalogGames(append=false){
 if(!append){catGameRows=[];catNextGameOffset=0;}
 $('catGameMore').hidden=true;
 catSend('catalogGames',{value:String(++gameRequest),term:$('catGameQuery').value,offset:String(append?catNextGameOffset:0)});
}
function setCatalogGames(){
 const menu=$('catGame');const items=[new Option('Все игры','')];
 if(catGame&&!catGameRows.some(r=>r.domain===catGame))items.push(new Option(catGameName||catGame,catGame));
 for(const g of catGameRows)items.push(new Option(g.name+' · '+catNum.format(g.count),g.domain));
 if(!catGameRows.length&&$('catGameQuery').value.trim())items.push(new Option('Игры не найдены','__none',false,false));
 menu.replaceChildren(...items);if(menu.lastChild?.value==='__none')menu.lastChild.disabled=true;menu.value=catGame;
 $('catGameMore').hidden=!catCanMoreGames;
}
function loadCatalogCategories(){
 $('catCategory').replaceChildren(new Option('Все категории',''));
 $('catCategory').disabled=true;
 catSend('catalogCategories',{value:String(++categoryRequest),game:catGame});
}
function cardCatalog(c){
 const m=c.mod;games[m.game]=c.gameName||m.game;
 const box=el('article','card cat-card'),fav=btn(state.stars[m.uid]?'★':'☆','favor'+(state.stars[m.uid]?' on':''),()=>send('star',m.uid));
 fav.setAttribute('aria-label','Избранное: '+m.name);fav.setAttribute('aria-pressed',String(!!state.stars[m.uid]));
 const body=el('div','body');const title=btn(m.name,'name',()=>showCatalogDetails(c));title.title=m.name;
 body.append(title,el('div','by',[m.author,c.category].filter(Boolean).join(' · ')),el('p','cat-summary',m.summary||'Краткого описания нет.'));
 const meta=el('div','meta');meta.append(el('span','tag', '↓ '+catNum.format(c.downloads)),el('span','', '★ '+catNum.format(m.endorsements)),el('span','',m.version?'v'+m.version:''));body.append(meta);
 const bar=el('div','cat-actions');bar.append(btn('↓ Файлы','primary',()=>showFiles(m)),el('small','',m.downloaded?'Уже скачан':formatDate(m.updated)));
 body.append(bar);box.append(artwork(m),fav,body);return box;
}
function drawCatalog(){
 const out=$('catCards');$('catRetry').hidden=!catHasError;
 if(catBusy){$('catStatus').textContent='Загружаю каталог…';out.replaceChildren(el('div','empty','Загружаю моды с Nexus Mods…'));}
 else if(catHasError){$('catStatus').textContent='Ошибка подключения';out.replaceChildren(el('div','empty','Не удалось получить каталог. Можно повторить запрос.'));}
 else{
  $('catStatus').textContent='Найдено: '+catNum.format(catTotal);
  out.replaceChildren(...catRows.map(cardCatalog));if(!catRows.length)out.append(el('div','empty','Моды не найдены. Попробуй изменить поиск или сбросить фильтры.'));
 }
 const pages=Math.max(1,Math.min(416,Math.ceil(catTotal/24)));
 $('catPage').textContent=catBusy?'':(catPage+1)+' / '+pages;
 $('catPrev').disabled=catBusy||catPage===0;$('catNext').disabled=catBusy||catHasError||catPage+1>=pages;
}
let catDetailCard=null;
function showCatalogDetails(c){
 fileView=null;catDetailCard=c;
 drawCatalogDetails(c,null);
 catSend('catalogDetails',{value:c.mod.uid,tab:String(++detailRequest)});
}
function drawCatalogDetails(c,d){
 const m=c.mod;
 const row=el('div','row');row.append(btn('↓ Выбрать файл','primary',()=>{catDetailCard=null;showFiles(m);}),btn('Страница Nexus ↗','secondary',()=>send('open',m.uid)),btn('Изменения ↗','secondary',()=>send('open',m.uid,'logs')));
 const nodes=[el('div','caption',c.gameName+' · '+c.category),el('h2','',m.name),el('p','',m.summary),el('p','',[m.author,m.version?'v'+m.version:'',formatDate(m.updated),'Загрузки: '+catNum.format(c.downloads)].filter(Boolean).join(' · ')),row];
 if(d?.description){

  const details=el('details','cat-description');details.open=true;
  const body=el('div','cat-text');body.append(NexusDescription.render(d.description,url=>send('openDescriptionLink',url)));
  details.append(el('summary','','Полное описание'),body);nodes.push(details);
 }
 if(d?.requirements?.length){const req=el('ul','cat-requirements');for(const r of d.requirements)if(r.name)req.append(el('li','',r.name));if(req.children.length)nodes.push(el('h3','','Зависимости на Nexus'),req);}
 if(!d)nodes.push(el('p','','Загружаю описание и зависимости…'));
 else if(d.error)nodes.push(el('p','','Полное описание временно недоступно. Его можно открыть на Nexus.'));
 modal(nodes);
}
function catalogPage(page){loadCatalog(page);$('catalog').scrollIntoView({block:'start'});}
$('catQuery').oninput=()=>{clearTimeout(catTimer);++catalogRequest;catBusy=true;drawCatalog();catTimer=setTimeout(()=>loadCatalog(0),380);};
$('catGameQuery').oninput=()=>{clearTimeout(catGamesTimer);catGamesTimer=setTimeout(()=>loadCatalogGames(),350);};
$('catGameMore').onclick=()=>loadCatalogGames(true);
$('catGame').onchange=()=>{
 pickCatalogGame($('catGame').value,catGameRows.find(x=>x.domain===$('catGame').value)?.name);

};
function pickCatalogGame(domain,title){
 catGame=domain;catGameName=title||label(domain);setCatalogGames();
 loadCatalogCategories();loadCatalog(0);
}
$('catCategory').onchange=$('catSort').onchange=()=>loadCatalog(0);
$('catReset').onclick=()=>{
 clearTimeout(catTimer);clearTimeout(catGamesTimer);
 $('catQuery').value=$('catGameQuery').value='';$('catSort').value='updated';catGame=catGameName='';setCatalogGames();
 loadCatalogGames();loadCatalogCategories();loadCatalog(0);
};
$('catRetry').onclick=()=>loadCatalog(catPage);
$('catPrev').onclick=()=>catalogPage(Math.max(0,catPage-1));
$('catNext').onclick=()=>catalogPage(catPage+1);
$('dialog').addEventListener('close',()=>{catDetailCard=null;});
window.chrome?.webview?.addEventListener('message',e=>{
 const d=e.data;
 if(d.type==='catalogResults'&&d.id===String(catalogRequest)){catRows=d.rows;catTotal=d.total;catPage=d.page;catBusy=catHasError=false;drawCatalog();}
 if(d.type==='catalogError'&&d.id===String(catalogRequest)){catBusy=false;catHasError=true;drawCatalog();}
 if(d.type==='catalogGames'&&d.id===String(gameRequest)){
  if(d.error){catCanMoreGames=false;notice('Не удалось загрузить список игр. Измени запрос и попробуй снова.');}
  else {catGameRows.push(...d.rows.filter(g=>!catGameRows.some(x=>x.domain===g.domain)));catNextGameOffset=d.offset+60;catCanMoreGames=d.next;}
  setCatalogGames();
 }
 if(d.type==='catalogCategories'&&d.id===String(categoryRequest)){for(const v of d.rows)$('catCategory').append(new Option(v,v));$('catCategory').disabled=!d.rows.length;}
 if(d.type==='catalogDetails'&&d.id===String(detailRequest)&&catDetailCard?.mod.uid===d.uid&&$('dialog').open&&fileView===null)drawCatalogDetails(catDetailCard,d);
 if(d.type==='catalogReset'){catRows=[];catTotal=0;catStarted=false;if(view==='catalog')syncCatalogVisibility();}
});

window.qaCatalog=async()=>{
 const wait=async(f,ms=12000)=>{const end=Date.now()+ms;while(Date.now()<end){if(f())return true;await new Promise(r=>setTimeout(r,80));}return false;};
 const result={};
 try{
  selectView('catalog',true);
  result.tab=!$('catalog').hidden&&document.querySelector('.collection').hidden;
  result.games=await wait(()=>$('catGame').options.length>5);
  $('catGameQuery').value='Skyrim';loadCatalogGames();
  result.gameSearch=await wait(()=>catGameRows.length>0&&catGameRows.some(r=>r.domain==='skyrimspecialedition')&&catGameRows.length<12);
  $('catGame').value='skyrimspecialedition';$('catQuery').value='SkyUI';$('catSort').value='likes';$('catGame').onchange();
  result.search=await wait(()=>!catBusy&&!catHasError&&catRows[0]?.mod.name==='SkyUI');
  result.categoryList=await wait(()=>Array.from($('catCategory').options).some(o=>o.value==='User Interface'));
  $('catCategory').value='User Interface';loadCatalog();
  result.filter=await wait(()=>!catBusy&&!catHasError&&catRows.length>0&&catRows.every(x=>x.category==='User Interface'));
  const first=catRows[0]?.mod.uid;$('catNext').click();
  result.pagination=await wait(()=>catPage===1&&!catBusy&&!catHasError&&catRows.length>0&&catRows[0]?.mod.uid!==first);
  if(catPage!==0)$('catPrev').click();
  await wait(()=>catPage===0&&!catBusy&&!catHasError&&catRows[0]?.mod.name==='SkyUI');
  $('catCards').querySelector('.name')?.click();
  result.details=await wait(()=>$('dialog').open&&!!$('dialog').querySelector('.cat-description'));
  result.dependencies=!!$('dialog').querySelector('.cat-requirements li');
  $('dialog').querySelector('.row .primary')?.click();
  result.files=await wait(()=>$('dialog').open&&!!$('dialog').querySelector('.file-select'));
  const list=$('dialog').querySelector('.file-select');
  result.versionPicker=!!list?.value&&list.options.length>1;
  if($('dialog').open)$('dialog').close();
  $('catCards').querySelector('.favor')?.click();
  result.favorite=await wait(()=>!!state.stars[catRows[0]?.mod.uid]);
  selectView('stars',true);
  result.stars=!!Array.from($('cards').querySelectorAll('.name')).find(b=>b.textContent==='SkyUI');
  selectView('catalog',true);
  $('catQuery').value='3D HUD Quests Markers';$('catCategory').value='';$('catSort').value='relevance';loadCatalog();
  result.exactMod=await wait(()=>!catBusy&&!catHasError&&catRows.some(x=>x.mod.modId===202257));
  if(result.exactMod){
   showCatalogDetails(catRows.find(x=>x.mod.modId===202257));
   result.formattedDescription=await wait(()=>!!$('modal').querySelector('.cat-text li'));
   const desc=$('modal').querySelector('.cat-text');
   result.realBreaks=!!desc?.querySelector('br');result.realLists=(desc?.querySelectorAll('li').length||0)>=15;
   result.realEmphasis=!!desc?.querySelector('strong')&&!!desc?.querySelector('.nd-size-4');
   result.realLinks=!!desc?.querySelector('a[href^="https://www.nexusmods.com/"]');
   result.noRawMarkup=!!desc&&!/<br|\[\/?\*]/i.test(desc.textContent);
  }
  const fixture=el('div');
  fixture.append(NexusDescription.render('<p id="untrusted">[b]bold[/b] [i]italic[/i] [url=file:///nowhere]blocked address[/url]<br><a href="/skyrimspecialedition/mods/202257">relative</a></p>[list=1][*]One[*]Two[/list][spoiler=More]Details[/spoiler]<form><input></form><iframe src="about:blank"></iframe>',()=>{}));
  result.mixed=!!fixture.querySelector('p>strong')&&!!fixture.querySelector('p>em')&&fixture.querySelectorAll('ol>li').length===2&&!!fixture.querySelector('details>summary');
  result.allowlist=fixture.querySelectorAll('a').length===1&&!fixture.querySelector('[id],form,input,iframe')&&fixture.querySelector('a').hostname==='www.nexusmods.com';
 }catch(e){result.error=String(e);}
 window.qaCatalogResult=result;
};
