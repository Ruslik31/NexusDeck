'use strict';
const $=id=>document.getElementById(id);
let state={entries:[],stars:{},demo:true,user:'',connected:false,busy:false},view='library',game='',shown=48,layout='grid',timer;
try{layout=DeckDiskStorage.preferences.getItem('deckLayout')==='list'?'list':'grid'}catch{}
const games={skyrimspecialedition:'Skyrim Special Edition',cyberpunk2077:'Cyberpunk 2077',baldursgate3:"Baldur’s Gate 3",stardewvalley:'Stardew Valley',fallout4:'Fallout 4',enshrouded:'Enshrouded'};
const titles={collections:t("Коллекции"),tracked:t("Отслеживаемые"),catalog:t("Каталог"),library:t("Библиотека"),updates:t("Обновления"),stars:t("Избранное"),history:t("История просмотров"),unknown:t("Без статуса")};
const heading={collections:t("Коллекции"),tracked:t("Отслеживаемые моды"),catalog:t("Каталог Nexus Mods"),library:t("Загрузки"),updates:t("Доступны обновления"),stars:t("Избранное"),history:t("История просмотров"),unknown:t("Без статуса")};
const label=g=>Object.hasOwn(games,g)?games[g]:String(g||'').replace(/[-_]+/g,' ').replace(/(^|\s)\p{L}/gu,x=>x.toLocaleUpperCase());
const send=(action,value='',tab='')=>window.chrome?.webview?.postMessage({action,value,tab});
function el(tag,css,txt){const node=document.createElement(tag);if(css)node.className=css;if(txt!==undefined)node.textContent=txt;return node;}
function btn(txt,css,cb){const b=el('button',css,txt);b.onclick=cb;return b;}
const deckDateOptions={year:'numeric',month:'short',day:'numeric'};
const deckDateOnly=new Intl.DateTimeFormat(DeckLocale.language,{...deckDateOptions,timeZone:'UTC'});
const deckDateAndTime=new Intl.DateTimeFormat(DeckLocale.language,{...deckDateOptions,hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
function formatDate(raw,fallback='—'){
 const value=typeof raw==='string'?raw.trim():raw;
 let date,precise=false;
 if(typeof value==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(value)){
  date=new Date(value+'T00:00:00Z');
  if(!Number.isFinite(+date)||date.toISOString().slice(0,10)!==value)return fallback;
 }else if(typeof value==='number'||typeof value==='string'&&/^-?\d{9,15}$/.test(value)){
  const epoch=Number(value);
  if(!Number.isSafeInteger(epoch)||epoch<=0)return fallback;
  date=new Date(epoch<1e11?epoch*1000:epoch);precise=true;
 }else if(typeof value==='string'&&/^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d{1,9})?)?(?:Z|[+-]\d{2}:?\d{2})$/i.test(value)){
  const start=value.slice(0,10),day=new Date(start+'T00:00:00Z');
  if(!Number.isFinite(+day)||day.toISOString().slice(0,10)!==start)return fallback;
  date=new Date(value.replace(' ','T'));precise=true;
 }else return fallback;
 return Number.isFinite(+date)?(precise?deckDateAndTime:deckDateOnly).format(date):fallback;
}
function status(m){return m.changed===true?[t("Есть обновление"),'yes']:m.changed===false?[t("Актуально"),'no']:[t("Не проверено"),''];}
function selectView(v,reset=false){if(reset&&typeof leaveDeckAuthor==='function'&&authorContext){leaveDeckAuthor(v);return;}view=v;if(reset)game='';shown=48;if(v==='history')viewingShown=48;if(v==='tracked')requestTrackedLibrary();paint();if(view==='history')$('viewHistory').scrollIntoView({block:'nearest'});else if(view==='collections')$('deckCollections').scrollIntoView({block:'start'});else if(view==='catalog')$('catalog').scrollIntoView({block:'nearest'});else $('cards').closest('section').scrollIntoView({block:'nearest'});}
function notice(s){$('toast').hidden=false;$('toast').textContent=s;clearTimeout(timer);timer=setTimeout(()=>$('toast').hidden=true,6200);}
function names(xs){return [...new Set(xs.map(m=>m.game))].sort((a,b)=>label(a).localeCompare(label(b),DeckLocale.language));}

let trackedLibrary=[],trackedLibraryState='idle',trackedLibraryId=0,trackedLibraryAt=0,lastSection='';
function libraryBaseRows(){
 if(view==='tracked')return trackedLibrary;
 const rows=state.entries;
 if(view==='stars')return [...rows,...(state.catalogPins||[])].filter(x=>state.stars[x.uid]);
 if(view==='updates')return rows.filter(x=>x.changed===true);
 if(view==='current')return rows.filter(x=>x.changed===false);
 if(view==='unknown')return rows.filter(x=>x.changed==null);
 return rows;
}
function requestTrackedLibrary(force=false){
 if(trackedLibraryState==='loading')return;
 if(!force&&trackedLibraryState==='ready'&&Date.now()-trackedLibraryAt<90000)return;
 trackedLibraryState='loading';renderTrackedNotice();send('trackedMods',String(++trackedLibraryId),force?'refresh':'');
}
function renderTrackedNotice(){
 const n=$('trackedNotice');n.hidden=view!=='tracked';if(n.hidden)return;
 n.replaceChildren();
 const descriptions={idle:t("Загрузить отслеживаемые моды с Nexus."),loading:t("Загружаю отслеживаемые моды…"),connect:t("Подключи аккаунт Nexus, чтобы увидеть отслеживаемые моды."),error:t("Не удалось получить отслеживаемые моды."),ready:trackedLibrary.length?t("Модов на отслеживании: ")+trackedLibrary.length:t("На Nexus пока нет отслеживаемых модов.")};
 n.append(el('span','',descriptions[trackedLibraryState]));
 if(trackedLibraryState==='connect')n.append(btn(t("Подключить Nexus"),'secondary',settings));
 else if(trackedLibraryState!=='loading')n.append(btn(t("↻ Обновить список"),'secondary',()=>requestTrackedLibrary(true)));
}
function receiveTrackedLibrary(d){
 if(d.id!==String(trackedLibraryId))return;
 trackedLibraryState=d.connect?'connect':d.error?'error':'ready';
 if(d.rows&&!d.error)trackedLibrary=d.rows;
 if(d.gameNames)for(const [domain,name] of Object.entries(d.gameNames))if(name)games[domain]=name;
 if(trackedLibraryState==='ready')trackedLibraryAt=Date.now();
 requestSidebarArtwork(trackedLibrary.map(m=>m.game));
 if(view==='tracked')paint(true);
}
function neatRow(m,c=null){
 const row=el('article','card dense-mod'),name=btn(m.name,'name',()=>c?showCatalogDetails(c):details(m));name.title=m.name;row.dataset.uid=m.uid;
 const info=el('div','dense-info'),detailsLine=el('div','dense-details'),stats=el('div','dense-details'),actions=el('div','dense-actions');
 const meta=[m.author,[c?.gameName||label(m.game),c?.category].filter(Boolean).join(' / ')].filter(Boolean).join(' · ');
 info.append(name,typeof appendAuthorBy==='function'?appendAuthorBy(el('small','dense-by'),m.author,c?.uploader,[c?.gameName||label(m.game),c?.category].filter(Boolean).join(' / ')):el('small','dense-by',meta),el('small','dense-summary',m.summary||''));
 detailsLine.append(el('span','',m.version?'v'+m.version:t("Версия не указана")),el('small','',m.updated?t("Обновлён ")+formatDate(m.updated):t("Дата обновления неизвестна")));
 if(c)detailsLine.append(el('small','','↓ '+catNum.format(c.downloads)+' · ★ '+catNum.format(m.endorsements)));
 else if(m.endorsements>0)detailsLine.append(el('small','','★ '+m.endorsements.toLocaleString(DeckLocale.language)));
 if(c||view==='tracked')stats.append(catalogBadge(c||{mod:m}));
 else{
  const [txt,cls]=status(m);stats.append(el('span','tag '+cls,txt));
  if(m.downloaded)stats.append(el('small','',t("Скачан ")+formatDate(m.downloaded)));
 }
 if(m.modId){const get=btn(t("↓ Файлы"),'secondary',()=>c?showCatalogDetails(c,'files'):showModFromLibrary(m,'files'));get.setAttribute('aria-label',t("Файлы: ")+m.name);actions.append(get);if(c)actions.prepend(makeCatalogDownloadPair(c,true));}
 const fav=btn(state.stars[m.uid]?'★':'☆','dense-star secondary',()=>send('star',m.uid));
 fav.setAttribute('aria-label',t("Избранное: ")+m.name);fav.setAttribute('aria-pressed',String(!!state.stars[m.uid]));
 actions.append(fav);row.append(artwork(m),info,detailsLine,stats,actions);return row;
}
function rememberListPosition(list){
 const y=scrollY,x=scrollX;
 if(!list||list.hidden||!list.getClientRects().length)return ()=>{};
 const nodes=[...list.children],visible=nodes.filter(n=>n.dataset.uid&&n.getBoundingClientRect().bottom>0&&n.getBoundingClientRect().top<innerHeight);
 const anchors=visible.map(n=>[n.dataset.uid,n.getBoundingClientRect().top]);
 const active=document.activeElement,activeCard=active?.closest('[data-uid]');
 const buttonIndex=activeCard&&list.contains(activeCard)?[...activeCard.querySelectorAll('button')].indexOf(active):-1;
 return ()=>{
  const current=new Map([...list.children].map(n=>[n.dataset.uid,n]));
  const anchor=anchors.find(([uid])=>current.has(uid));
  if(buttonIndex>=0&&!active.isConnected)current.get(activeCard.dataset.uid)?.querySelectorAll('button')[buttonIndex]?.focus({preventScroll:true});
  if(anchor){const [uid,top]=anchor;window.scrollTo(x,scrollY+current.get(uid).getBoundingClientRect().top-top);}
  else window.scrollTo(x,y);
 };
}
function syncSettings(){
 const box=el('div','sync-settings');
 const date=value=>value?new Date(value).toLocaleString(DeckLocale.language,{dateStyle:'short',timeStyle:'short'}):t("ещё не запускалась");
 const add=(name,caption,checked,sub)=>{
  const label=el('label','sync-toggle'),check=el('input');check.type='checkbox';check.checked=checked;
  check.onchange=()=>send('syncPrefs',name,String(check.checked));label.append(check,el('span','',caption));
  box.append(label);const hint=el('small','sync-hint',sub);hint.dataset.syncDetail=name;box.append(hint);
 };
 add('history',t("Автоимпорт истории"),state.syncHistoryAuto!==false,state.historySyncState==='unavailable'?t("Проверь вход через «Импорт истории»."):state.lastImported?t("Последняя синхронизация: ")+date(state.lastImported):t("После входа на сайте Nexus внутри Deck."));
 add('mods',t("Автопроверка обновлений"),state.syncModsAuto!==false,t("Последняя проверка: ")+date(state.lastChecked));
 return box;
}
function paint(keepPosition=false){
 const restore=keepPosition&&view!=='history'?rememberListPosition(view==='catalog'?$('catCards'):$('cards')):()=>{};
 if(typeof syncCatalogVisibility==='function')syncCatalogVisibility();
 window.DeckCollections?.sync();
 const rows=state.entries, updates=rows.filter(m=>m.changed===true).length, xgames=view==='history'?viewingHistoryGames().map(([id])=>id):names(view==='catalog'?rows:libraryBaseRows());
 if(view!==lastSection){lastSection=view;document.title='Nexus Deck · '+titles[view];send('setSection',view);}
 $('viewHistory').hidden=view!=='history';$('cards').closest('section').hidden=['catalog','history','collections'].includes(view);$('exports').hidden=['catalog','history','collections'].includes(view);
 for(const n of document.querySelectorAll('.hero,.metrics'))n.hidden=['catalog','tracked','history','collections'].includes(view);
 $('railTracked').textContent=trackedLibraryState==='ready'?String(trackedLibrary.length):'';
 $('mode').textContent=state.demo?t("ДЕМО · ПРИМЕРЫ"):state.connected?'NEXUS MODS · '+state.user:t("ЛОКАЛЬНАЯ БИБЛИОТЕКА");
 $('account').textContent=state.connected?state.user+'  ▾':t("Подключить Nexus");
 $('crumb').textContent=titles[view];$('heading').textContent=heading[view];
 $('railCount').textContent=rows.length||'';$('railUpdates').textContent=updates||'';
 $('refresh').disabled=state.busy;$('refresh').textContent=state.busy?(state.refreshTotal?t("Проверено ")+state.refreshDone+' / '+state.refreshTotal:t("Проверяю…")):t("↻   Проверить обновления");
 $('import').disabled=state.busy;
 document.querySelectorAll('#nav button').forEach(b=>b.classList.toggle('selected',b.dataset.view===view));
 drawSidebarGames(xgames);
 const metrics=$('metrics');metrics.replaceChildren();
 for(const [icon,num,txt,cls,dest] of [['▦',rows.length,t("Модов в библиотеке"),'','library'],['↻',updates,t("С обновлениями"),'warm','updates'],['✓',rows.filter(m=>m.changed===false).length,t("Без обновлений"),'green','current'],['?',rows.filter(m=>m.changed==null).length,t("Без статуса"),'','unknown']]){
  const b=btn('','metric '+cls,()=>selectView(dest,true));const body=el('div');body.append(el('strong','',num),el('small','',txt));b.append(el('span','',icon),body);metrics.append(b);
 }
 if(!keepPosition&&view!=='catalog'&&game&&!xgames.includes(game)&&!(view==='tracked'&&trackedLibraryState==='loading'))game='';
 if(view!=='history'&&typeof updateGamePickerContext==='function')updateGamePickerContext();
 renderTrackedNotice();
 if(view==='history'){document.body.classList.remove('library-list');renderViewingHistory();}
 else if(view!=='catalog'&&view!=='collections')draw();
 restore();
}
titles.current=t("Актуальные");heading.current=t("Без обновлений");
function draw(){
 document.body.classList.toggle('library-list',view!=='catalog'&&layout==='list');
 const search=$('search').value.toLocaleLowerCase().trim(),order=$('order').value;
 let rows=libraryBaseRows().filter(m=>(!game||m.game===game)&&(!search||[m.name,m.author,label(m.game)].join(' ').toLocaleLowerCase().includes(search)));
 rows.sort((a,b)=>order==='name'?a.name.localeCompare(b.name,DeckLocale.language):order==='likes'?b.endorsements-a.endorsements:order==='updated'?(b.updated||'').localeCompare(a.updated||''):(b.downloaded||'').localeCompare(a.downloaded||''));
 const out=$('cards');out.classList.toggle('list',layout==='list');$('gridBtn').classList.toggle('active',layout==='grid');$('listBtn').classList.toggle('active',layout==='list');
 out.replaceChildren(...rows.slice(0,shown).map(x=>layout==='list'?neatRow(x):card(x)));if(!rows.length&&!(view==='tracked'&&(!search&&!game||trackedLibraryState!=='ready')))out.append(el('div','empty',search||game?t("По этим фильтрам ничего не нашлось."):state.entries.length?t("В этом разделе пока пусто."):t("Импортируй историю, чтобы заполнить библиотеку.")));
 $('more').hidden=rows.length<=shown;
}
function artwork(m){
 const art=el('div','art');const palette=[['#ae5e3b','#32261d'],['#317c85','#222d39'],['#618c58','#27382b'],['#7c6061','#342c30'],['#577990','#293843']];
 const [a,b]=palette[[...m.game].reduce((v,c)=>v+c.charCodeAt(0),0)%palette.length];
 art.style.setProperty('--a',a);art.style.setProperty('--b',b);
 art.append(el('strong','',label(m.game).split(/[\s’-]+/).slice(0,2).map(s=>s[0]||'').join('').slice(0,2).toUpperCase()));
 try{const u=new URL(m.image);if(u.protocol==='https:'&&/\.(nexusmods\.com|nexus-cdn\.com)$/.test(u.hostname)){const img=el('img');img.alt='';img.loading='lazy';img.referrerPolicy='no-referrer';img.onerror=()=>img.remove();img.src=u.href;art.append(img);}}catch{}
 art.append(el('span','game-tag',label(m.game)));return art;
}
function card(m){
 const box=el('article','card'),fav=btn(state.stars[m.uid]?'★':'☆','favor'+(state.stars[m.uid]?' on':''),()=>send('star',m.uid));
 fav.setAttribute('aria-label',t("Избранное: ")+m.name);fav.setAttribute('aria-pressed',String(!!state.stars[m.uid]));
 if(m.modId){const get=btn('↓','grab',()=>showFiles(m));get.setAttribute('aria-label',t("Скачать ")+m.name);get.title=t("Выбрать файл для скачивания");box.append(get);}
 box.dataset.uid=m.uid;const body=el('div','body');const name=btn(m.name,'name',()=>details(m));name.title=m.name;
 body.append(name,typeof appendAuthorBy==='function'?appendAuthorBy(el('div','by'),m.author,null,'',t("Автор: ")):el('div','by',m.author?t("Автор: ")+m.author:'Nexus Mods'));
 const [txt,css]=status(m), meta=el('div','meta');meta.append(el('span','tag '+css,txt),el('span','',m.downloaded?formatDate(m.downloaded):m.version?'v'+m.version:''));body.append(view==='tracked'?catalogBadge({mod:m}):meta);
 if(m.updated)body.append(el('small','cat-updated',t("Обновлён ")+formatDate(m.updated)));
 box.append(artwork(m),fav,body);return box;
}
function modal(nodes){if(typeof clearInlineNexus==='function')clearInlineNexus();$('modal').replaceChildren(...nodes);if(!$('dialog').open)$('dialog').showModal();}
function details(m){ if(m.modId&&typeof showModFromLibrary==="function"){showModFromLibrary(m);return;} fileView=null;
 const [txt,css]=status(m), row=el('div','row');row.append(el('span','tag '+css,txt));
 if(m.modId){row.append(btn(t("Страница Nexus ↗"),'primary',()=>send('open',m.uid)),btn(t("Скачать"),'primary',()=>showFiles(m)),btn(t("Изменения ↗"),'secondary',()=>send('open',m.uid,'logs')));}
 modal([el('div','caption',label(m.game)),el('h2','',m.name),el('p','',m.summary||t("Описание не загружено.")),el('p','',t("Скачан: ")+formatDate(m.downloaded)+t(" · Последнее обновление: ")+formatDate(m.updated)),el('p','',m.version?t("Версия на Nexus: ")+m.version+t(" · Рекомендации: ")+m.endorsements:t("Версия на Nexus: неизвестна")),row]);
}
function settings(){ fileView=null;
 const appUpdateRow=el('div','row');
 appUpdateRow.append(el('span','tag','Nexus Deck '+(state.programVersion||'')),btn(t("Проверить обновление программы"),'secondary',()=>send('appUpdateCheck')));
 const key=el('input');key.type='password';key.autocomplete='off';key.spellcheck=false;key.placeholder=t("Личный API-ключ Nexus Mods");key.setAttribute('aria-label',key.placeholder);
 const keyHelp=el('p','',t("Открой страницу доступа к API по кнопке ниже. В своём аккаунте Nexus Mods создай или скопируй Personal API Key, вставь его сюда и нажми «Подключить ключ»."));keyHelp.id='nexus-api-key-help';key.setAttribute('aria-describedby',keyHelp.id);
 const a=el('div','row'),b=el('div','row');
 a.append(btn(t("Открыть доступ API ↗"),'secondary',()=>send('keypage')),btn(t("Подключить ключ"),'primary',()=>{const v=key.value;key.value='';$('dialog').close();send('savekey',v);}));
 b.append(btn(t("Показать демо"),'secondary',()=>{$('dialog').close();send('demo');}),btn(t("Моя библиотека"),'secondary',()=>{$('dialog').close();send('showlibrary');}),btn(t("Отключить и очистить"),'secondary',()=>{$('dialog').close();send('disconnect');}));
 modal([el('div','caption',t("НАСТРОЙКИ")),el('h2','',state.connected?t("Аккаунт: ")+state.user:t("Подключение Nexus Mods")),keyHelp,key,a,el('p','',t("Ключ нужен для проверки обновлений, отслеживаемых модов и загрузок. Для импорта истории войди на сайте Nexus Mods в тот же аккаунт. Ключ хранится на этом ПК в зашифрованном виде.")),el('p','',t("Статус считается относительно последнего скачивания с Nexus, а не файлов, установленных в игре.")),b,appUpdateRow,DeckLocale.settings(),el('h3','',t("Синхронизация")),syncSettings(),...(typeof DeckTranslation!=='undefined'&&typeof DeckTranslation.settings==='function'?[el('h3','',t("Перевод")),DeckTranslation.settings()]:[]),el('h3','',t("Внешний вид")),deckLayoutSettings(),el('p','',t("Масштаб: Ctrl + колёсико или Ctrl + «+» / «−»; сброс: Ctrl + 0."))]);
}
for(const button of document.querySelectorAll('#nav button'))button.onclick=()=>selectView(button.dataset.view,true);
$('account').onclick=$('settings').onclick=settings;
$('appUpgrade').onclick=()=>send('appUpdateCheck');
window.chrome?.webview?.addEventListener('message',e=>{
 if(e.data?.type!=='appUpdate')return;
 const control=$('appUpgrade'),version=String(e.data.version||'');
 control.hidden=!/^\d+\.\d+\.\d+$/.test(version);
 control.textContent=control.hidden?'':t("Обновить Nexus Deck до {0}",version);
});
$('import').onclick=()=>send('history');$('refresh').onclick=()=>send('refresh');$('exports').onclick=()=>send('export');
$('close').onclick=()=>$('dialog').close();
$('search').oninput=()=>{shown=48;draw();};$('order').onchange=draw;
$('more').onclick=()=>{shown+=48;draw();};$('gridBtn').onclick=()=>setLayout('grid');$('listBtn').onclick=()=>setLayout('list');
function setLayout(v){layout=v;try{DeckDiskStorage.preferences.setItem('deckLayout',v);}catch{}draw();}
window.chrome?.webview?.addEventListener('message',e=>{if(e.data.type==='state'){state=e.data;paint(true);const preferences=document.querySelector('.sync-settings');if(preferences){const hints=syncSettings().querySelectorAll('.sync-hint');preferences.querySelectorAll('.sync-hint').forEach((hint,i)=>hint.textContent=hints[i].textContent);}}if(e.data.type==='checkProgress')$('refresh').textContent=t("Проверено ")+e.data.refreshDone+' / '+e.data.refreshTotal;if(e.data.type==='notice')notice(e.data.message);if(e.data.type==='trackedMods')receiveTrackedLibrary(e.data);
 if(e.data.type==='catalogReset'||e.data.type==='catalogAuthChanged'){
  ++trackedLibraryId;trackedLibrary=[];trackedLibraryState='idle';trackedLibraryAt=0;
  if(view==='tracked')requestTrackedLibrary(true);
 }});
window.qa=()=>{
 const tests={demo:state.demo&&state.entries.length===6,cards:document.querySelectorAll('.card').length===6};
 $('search').value='skyui';draw();tests.search=document.querySelectorAll('.card').length===1;$('search').value='';
 view='updates';draw();tests.updates=document.querySelectorAll('.card').length===3;
 view='library';game='cyberpunk2077';draw();tests.game=document.querySelectorAll('.card').length===2;game='';
 setLayout('list');tests.list=$('cards').classList.contains('list');setLayout('grid');
 $('cards').querySelector('.name')?.click();tests.details=$('dialog').open;$('dialog').close();
 settings();tests.key=$('dialog').querySelector('input').type==='password';$('dialog').close();
 paint();return tests;
};
let fileView=null,websiteBadgeRequest=0;
function displayedFileDownload(file){
 const local=file.downloaded||'',site=file.siteDownloaded||'';
 // Website only exposes a calendar day. Keep a precise local timestamp on the same day.
 return site.slice(0,10)>local.slice(0,10)?site:local||site;
}
function requestFileBadges(uid,scope){
 const id=String(++websiteBadgeRequest);
 window.chrome?.webview?.postMessage({action:'siteFileMarks',value:uid,tab:id,scope});
 return id;
}
const categories=[['MAIN',t("Основные файлы")],['UPDATE',t("Патчи и обновления")],['OPTIONAL',t("Дополнительные")],['MISCELLANEOUS',t("Прочие")],['OLD_VERSION',t("Старые версии")]];
function startManagerDownload(uid,fileId){
 if(!fileId)return;
 send('managerDownload',uid,String(fileId));
 openDownloads();
}
function showFiles(mod){
 fileView={uid:mod.uid,mod};
 modal([el('div','caption',t("СКАЧИВАНИЕ")),el('h2','',mod.name),el('p','',t("Загружаю список файлов с Nexus Mods…"))]);
 send('files',mod.uid);
}
function displayBytes(n){if(!n||n<1)return '';if(n<1024)return n+t(" Б");if(n<1048576)return (n/1024).toLocaleString(DeckLocale.language,{maximumFractionDigits:1})+t(" КБ");if(n<1073741824)return (n/1048576).toLocaleString(DeckLocale.language,{maximumFractionDigits:1})+t(" МБ");return (n/1073741824).toLocaleString(DeckLocale.language,{maximumFractionDigits:2})+t(" ГБ");}
function renderFilePicker(model){
 if(!$('dialog').open||fileView?.uid!==model.uid)return;
 const desc=el('p','',t("Выбери файл. Deck запустит обычную загрузку Nexus в фоне. Для Free используется вход через «Импорт истории»."));
 const rows=el('div','row'), site=btn(t("Файлы на сайте ↗"),'secondary',()=>send('open',model.uid,'files'));
 if(!model.files.length){
  rows.append(site);modal([el('div','caption',t("СКАЧИВАНИЕ")),el('h2','',model.title),el('p','',t("Nexus не показал доступных файлов для скачивания.")),rows]);return;
 }
 const list=el('select','file-select');list.setAttribute('aria-label',t("Версия файла"));
 let choose=document.createElement('label');choose.className='file-label';choose.append(el('span','',t("Файл и версия")),list);
 for(const [category,title] of categories){
  const files=model.files.filter(f=>f.category===category);if(!files.length)continue;
  const group=document.createElement('optgroup');group.label=title;group.dataset.fileCategory=category;
  for(const f of files){const text=[f.name,f.version?'v'+f.version:'',displayBytes(f.bytes)].filter(Boolean).join(' · ');
    group.append(new Option((displayedFileDownload(f)?"☁✓ ":"")+text,String(f.id),false,f.id===model.defaultId));}
  list.append(group);
 }
 list.value=String(model.defaultId);
 const meta=el('div','file-meta'), selectedDescription=el('div','file-picker-description');
 const drawDescription=()=>{
  const description=fileDescription(model.files.find(f=>String(f.id)===list.value));
  selectedDescription.replaceChildren(...(description?[description]:[]));
  selectedDescription.hidden=!description;
 };
 const browser=el('select','file-browser');browser.setAttribute('aria-label',t("Браузер"));
 browser.append(new Option(t("Браузер по умолчанию"),'default'));
 if(model.hasFirefox)browser.append(new Option('Firefox','firefox'));
 browser.value=model.preferFirefox&&model.hasFirefox?'firefox':'default';
 browser.onchange=()=>send('chooseBrowser',browser.value);
 const drawMeta=()=>{const f=model.files.find(f=>String(f.id)===list.value);meta.textContent=f?
  [f.id===model.defaultId&&f.category==='MAIN'?t("Последний основной файл"):categories.find(c=>c[0]===f.category)?.[1],formatDate(f.date,''),displayBytes(f.bytes),displayedFileDownload(f)?t("Скачан: ")+formatDate(displayedFileDownload(f)): ''].filter(Boolean).join(' · '):'';};
 list.onchange=()=>{drawMeta();drawDescription();};drawMeta();drawDescription();
 fileView.noteReceipt=(id,date,site=false)=>{
  const f=model.files.find(file=>file.id===id),option=[...list.options].find(x=>Number(x.value)===id);
  if(!f||!option||!list.isConnected)return;
  if(site)f.siteDownloaded=date;else f.downloaded=date;
  option.text=(displayedFileDownload(f)?'☁✓ ':'')+option.text.replace(/^☁✓ /,'');
  drawMeta();
 };
 fileView.clearSiteMarks=()=>{
  for(const f of model.files.filter(f=>f.siteDownloaded))fileView.noteReceipt(f.id,'',true);
  fileView.websiteId='';
 };
 const download=btn(t("Скачать в фоне"),'primary',()=>{
  if (!list.value)return;
  if(!window.qaFileMode){void DeckDependencies.prompt(model.uid,Number(list.value));return;}
  window.chrome.webview.postMessage({action:(window.qaFileMode&&!window.qaNative)?'download':'nativeDownload',value:model.uid,tab:list.value,browser:browser.value});if(!window.qaFileMode)openDownloads();
 });
 download.id='download-selected';
 const manager=btn(t("В менеджер модов"),'secondary',()=>startManagerDownload(model.uid,list.value));
 rows.append(download,manager,site,btn(t("Вставить NXM"),'secondary',()=>authLink({uid:model.uid,fileId:Number(list.value),message:t("Если Nexus уже выдал ссылку на выбранный файл, можно использовать её.")})));
 modal([el('div','caption',t("СКАЧИВАНИЕ")),el('h2','',model.title),desc,choose,meta,selectedDescription,rows]);
 if(!window.qaFileMode)fileView.websiteId=requestFileBadges(model.uid,'library');
 if(window.qaFileMode){
  const old=list.querySelector('optgroup[data-file-category="OLD_VERSION"] option');const chosen=list.selectedOptions[0];
  window.qaFileModel={latest:chosen?.parentElement.dataset.fileCategory==='MAIN',defaultMatches:chosen?.value===String(model.defaultId),latestByDate:model.files.filter(f=>f.category==='MAIN').every(f=>f.date<=(model.files.find(f=>f.id===model.defaultId)?.date||0)),hasChoice:list.options.length>1,oldVisible:!!old};
  if(old){list.value=old.value;window.qaFileModel.chosen=Number(old.value);}
  else window.qaFileModel.chosen=model.defaultId;
  download.click();
 }
}
window.qaFiles=()=>{
 window.qaFileMode=true;
 const exists=state.entries.find(m=>m.uid==='d1');
 if(exists)showFiles(exists);else window.fileQaResult={noDemo:true};
};
window.chrome?.webview?.addEventListener('message',e=>{
 if(e.data.type==='files')renderFilePicker(e.data.data);
 if(e.data.type==='downloadReceipt'&&fileView?.uid===e.data.uid&&$('dialog').open)
  fileView.noteReceipt?.(e.data.fileId,e.data.downloaded);
 if(e.data.type==='siteFileMarks'&&e.data.scope==='library'&&fileView?.uid===e.data.uid&&fileView.websiteId===e.data.id&&$('dialog').open)
  for(const row of e.data.rows||[])fileView.noteReceipt?.(row.fileId,row.downloaded,true);
 if(e.data.type==='siteFileMarksReset')fileView?.clearSiteMarks?.();
 if(e.data.type==='filesError'){
  if(window.qaFileMode)window.fileQaResult={error:e.data.message};
  if(fileView?.uid!==e.data.uid||!$('dialog').open)return;
  modal([el('div','caption',t("СКАЧИВАНИЕ")),el('h2','',fileView.mod.name),el('p','',e.data.message),btn(t("Файлы на сайте ↗"),'secondary',()=>send('open',e.data.uid,'files'))]);
 }
 if(e.data.type==='downloadQa'&&window.qaFileMode)window.fileQaResult={...window.qaFileModel,url:e.data.url};
});

let downloads=[];
function authLink(data){
 const input=el('input');input.type='password';input.autocomplete='off';input.placeholder='nxm://…';input.setAttribute('aria-label',t("Разрешение Nexus на выбранный файл"));
 const row=el('div','row');
 row.append(btn(t("Начать загрузку"),'primary',()=>{
  const text=input.value.trim();if(!text){notice(t("Вставь NXM-ссылку на этот файл."));return;}
  input.value='';$('dialog').close();
  window.chrome.webview.postMessage({action:'nativeDownload',value:data.uid,tab:String(data.fileId),link:text});
 }),btn(t("Открыть файл на Nexus ↗"),'secondary',()=>send('open',data.uid,'files')));
 modal([el('div','caption',t("РАЗРЕШЕНИЕ NEXUS")),el('h2','',t("Нужна ссылка от Nexus Mods")),el('p','',data.message),el('p','',t("Для бесплатного аккаунта выбери на сайте «Mod Manager Download» и подтверди загрузку. Если у тебя есть выданная Nexus ссылка nxm://, вставь её сюда: файл загрузится в Nexus Deck. Браузер открывается только по отдельной кнопке «Открыть файл на Nexus».")),input,row]);
}
function drawDownloads(){
 const node=$('downloadRows');if(!node)return;
 node.replaceChildren();
 if(!downloads.length){node.append(el('p','',t("Пока нет загрузок в этом сеансе.")));return;}
 const labels={queued:t("В очереди"),link:t("Получаю ссылку"),authorization:t("Нужно разрешение"),active:t("Скачивается"),complete:t("Готово"),handedOff:t("Передано менеджеру"),cancelled:t("Отменено"),error:t("Ошибка")};
 for(const d of downloads){
  const item=el('div','transfer');const head=el('div','transfer-head');head.append(el('b','',d.name+(d.version?' · '+d.version:'')),el('span','tag',labels[d.status]||d.status));item.append(head);
  if(d.status==='active'){const bar=el('progress');if(d.expected){bar.max=d.expected;bar.value=d.loaded;}item.append(bar,el('small','',displayBytes(d.loaded)+(d.expected?t(" из ")+displayBytes(d.expected):'')));}
  if(d.queuedAt)item.append(el('small','',d.completedAt?t("Завершено ")+formatDate(d.completedAt):t("Добавлено ")+formatDate(d.queuedAt)));
  if(d.message)item.append(el('p','transfer-info',d.message));
  if(['queued','link','active'].includes(d.status))item.append(btn(t("Отменить"),'secondary',()=>send('cancelDownload',d.id)));
  if(d.manager&&d.status==='error')item.append(btn(t("Открыть файл на Nexus"),'secondary',()=>send('managerWebsite',d.modUid,String(d.fileId))));
  node.append(item);
 }
}
function refreshDownloadBadge(){$('downloadQueue').textContent=t("↓ Загрузки")+(downloads.some(x=>x.status==='active'||x.status==='link'||x.status==='queued')||window.DeckCollectionDownloads?.hasActive()?' •':'');}
function openDownloads(){
 const list=el('div','transfer-list');list.id='downloadRows';modal([el('div','caption','NEXUS MODS'),el('h2','',t("Загрузки")),...(window.DeckCollectionDownloads?[window.DeckCollectionDownloads.queueNode()]:[]),list,btn(t("Открыть папку загрузок"),'secondary',()=>send('downloadsFolder'))]);drawDownloads();
}
$('downloadQueue').onclick=openDownloads;
window.chrome?.webview?.addEventListener('message',e=>{
 if(e.data.type==='transfers'){downloads=e.data.rows;refreshDownloadBadge();drawDownloads();}
 if(e.data.type==='nxmRequired')authLink(e.data);
 if(e.data.type==='nativeQa'&&window.qaFileMode)window.fileQaResult={...window.qaFileModel,native:e.data.linkRequired,selected:e.data.fileId};
});
const sidebarArtwork=new Map(),sidebarRequested=new Set();
function sidebarImageUrl(raw){
 try{const u=new URL(raw);return u.protocol==='https:'&&u.hostname==='images.nexusmods.com'&&!u.username&&!u.password&&u.pathname.startsWith('/images/games/')?u.href:'';}catch{return '';}
}
function sidebarBadge(g){
 const badge=el('span','rail-game-icon'),title=label(g);
 badge.setAttribute('aria-hidden','true');
 badge.append(el('span','rail-game-fallback',title.split(/[\s_-]+/).filter(Boolean).slice(0,2).map(p=>p[0]).join('').toLocaleUpperCase()||'◇'));
 const item=sidebarArtwork.get(g);
 if(item){
  const urls=[...new Set([item.primary,...(item.alternates||[]),item.fallback].map(sidebarImageUrl).filter(Boolean))];
  if(urls.length){
   const img=el('img');img.alt='';img.referrerPolicy='no-referrer';img.decoding='async';
   img.onload=()=>badge.classList.add('has-game-icon');
   img.onerror=()=>{urls.shift();if(urls.length)img.src=urls[0];else{badge.classList.remove('has-game-icon');img.remove();}};
   img.src=urls[0];badge.append(img);
  }
 }
 return badge;
}
function requestSidebarArtwork(domains){
 const missing=[...new Set(domains)].filter(g=>!sidebarRequested.has(g));
 for(let i=0;i<missing.length;i+=20){
  const batch=missing.slice(i,i+20);batch.forEach(g=>sidebarRequested.add(g));send('sidebarArtwork',batch.join(','));
 }
}
function drawSidebarGames(xgames){
 const rack=$('games');rack.replaceChildren();
 const visible=xgames.slice(0,14);if(view!=='history')requestSidebarArtwork(visible);
 for(const g of visible){
  const b=btn('','',()=>{
   if(view==='collections'){window.DeckCollections?.browseForGame(g);return;}
  if(view==='catalog'){pickCatalogGame(catGame===g?'':g,label(g));return;}
   game=game===g?'':g;shown=48;paint();
  });
  b.title=label(g);b.classList.toggle('selected',g===(view==='catalog'?catGame:game));
  b.append(sidebarBadge(g),el('span','game-name',label(g)));rack.append(b);
 }
}
window.chrome?.webview?.addEventListener('message',e=>{
 if(e.data.type!=='sidebarArtwork')return;
 for(const row of e.data.rows||[]){sidebarArtwork.set(row.game,row);if(row.name)games[row.game]=row.name;}
 drawSidebarGames(view==='history'?viewingHistoryGames().map(([id])=>id):names(view==='catalog'?state.entries:libraryBaseRows()));
});

wireViewingHistory();paint();send('ready');