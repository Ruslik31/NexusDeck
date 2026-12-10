'use strict';
window.DeckCollections=(()=>{
 const web=window.chrome?.webview, jobs=new Map(), seen=new WeakMap();
 let seq=0, root, list, status, top, bottom, detail, filter, form, gameWords, gameSelect, query, sort, savedOnly, active=false, started=false;
 let listRev=0, gameRev=0, detailRev=0, owner=null, detailCard=null;
 const validGame=value=>typeof value==='string'&&/^[a-z0-9][a-z0-9_-]{0,80}$/.test(value);
 const validSlug=value=>typeof value==='string'&&/^[a-z0-9][a-z0-9_-]{0,79}$/.test(value);
 const num=value=>new Intl.NumberFormat(DeckLocale.language).format(Number(value)||0);
 const saveKey='nexusDeck.collections.saved.v1';
 let saved=[];
 try{const parsed=JSON.parse(DeckDiskStorage.preferences.getItem(saveKey)||'[]');if(Array.isArray(parsed))saved=parsed.filter(validCard).slice(0,250);}catch{}
 function validCard(row){return !!row&&validGame(row.game)&&validSlug(row.slug)&&typeof row.name==='string'&&row.name.length>0;}
 const key=row=>row.game+'/'+row.slug;
 const favorite=row=>saved.some(item=>key(item)===key(row));
 function toggle(row){
  saved=favorite(row)?saved.filter(item=>key(item)!==key(row)):[row,...saved].slice(0,250);
  try{DeckDiskStorage.preferences.setItem(saveKey,JSON.stringify(saved));}catch{}
 }
 function call(action,data={}){
  return new Promise((resolve,reject)=>{
   if(!web){reject(new Error());return;}
   const value='collections-'+(++seq);
   const timer=setTimeout(()=>{jobs.delete(value);reject(new Error());},21000);
   jobs.set(value,{resolve,reject,timer});
   web.postMessage({action,value,...data});
  });
 }
 web?.addEventListener('message',e=>{
  const msg=e.data;
  if(!['collectionResults','modCollectionResults','collectionDetail','collectionGames'].includes(msg?.type))return;
  const job=jobs.get(msg.id);if(!job)return;
  jobs.delete(msg.id);clearTimeout(job.timer);if(msg.error)job.reject(new Error());else job.resolve(msg.result??msg.rows);
 });
 const button=(label,css,fn)=>{const b=btn(label,css,fn);b.type='button';return b;};
 const search=(caption,max=100)=>{const e=el('input');e.type='search';e.maxLength=max;e.placeholder=caption;return e;};
 function labelFor(title,control,css){const l=el('label',css);l.append(el('span','',title),control);return l;}
 function live(e){e.setAttribute('role','status');return e;}
 function image(raw){const src=imageSource(raw);if(!src)return null;const img=el('img');img.src=src;img.alt='';img.loading='lazy';img.referrerPolicy='no-referrer';return img;}
 function official(raw){
  try{const u=new URL(raw);return u.protocol==='https:'&&['www.nexusmods.com','nexusmods.com','next.nexusmods.com','collections.nexusmods.com'].includes(u.hostname)&&!u.port&&!u.username&&!u.password?u.href:'';}catch{return '';}
 }
 const onNexus=(text,url)=>official(url)?button(text,'secondary',()=>send('openDescriptionLink',official(url))):null;
 function collectionLink(raw){
  if(!official(raw))return null;
  const u=new URL(raw),m=u.pathname.match(/^\/(?:games\/)?([a-z0-9][a-z0-9_-]{0,80})\/collections\/([a-z0-9][a-z0-9_-]{0,79})(?:\/revisions\/([1-9][0-9]{0,6}))?\/?$/);
  return m?{game:m[1],slug:m[2],revision:Number(m[3])||0,name:m[2]}:null;
 }
 function favoriteButton(row,after){
  const b=button('','secondary',()=>{toggle(row);sync();after?.();});
  function sync(){const marked=favorite(row);b.textContent=marked?'★':'☆';b.setAttribute('aria-pressed',String(marked));b.title=t(marked?"Убрать из избранного":"В избранное");b.setAttribute('aria-label',b.title);}
  sync();return b;
 }
 function metadata(row){
  const box=el('div','ndc-metadata'),identity=el('div','ndc-identity'),stats=el('div','ndc-stats');
  identity.append(el('strong','',row.gameName||label(row.game)));
  if(row.author)identity.append(el('span','',row.author));
  if(row.adult)identity.append(el('span','ndc-adult','18+'));
  function chip(icon,text,caption){
   const badge=el('span','ndc-chip'),symbol=el('span','ndc-chip-icon',icon);
   symbol.setAttribute('aria-hidden','true');badge.title=caption;badge.setAttribute('aria-label',caption);
   badge.append(symbol,el('span','',text));stats.append(badge);
  }
  if(Number.isFinite(row.modCount))chip('▤',num(row.modCount),t("Модов: {0}",num(row.modCount)));
  if(row.endorsements)chip('★',num(row.endorsements),t("Одобрения")+': '+num(row.endorsements));
  if(row.ratingCount&&row.rating!=null){
   const score=new Intl.NumberFormat(DeckLocale.language,{style:'percent',maximumFractionDigits:1}).format(row.rating/100);
   chip('♥',score,t("Рейтинг")+': '+score+' · '+num(row.ratingCount));
  }
  if(row.downloads)chip('↓',num(row.downloads),t("Загрузки")+': '+num(row.downloads));
  box.append(identity,stats);
  if(row.updated){const time=el('time','ndc-updated',formatDate(row.updated));time.dateTime=row.updated;time.title=t("Обновлён")+': '+time.textContent;box.append(time);}
  return box;
 }
 function card(row,enter,rerender){
  const box=el('article','ndc-card'),art=el('div','ndc-art'),thumb=image(row.image);
  const placeholder=()=>art.replaceChildren(el('span','ndc-art-placeholder','▤'));
  placeholder();
  if(thumb){
   thumb.className='ndc-art-front';art.append(thumb);
   const fit=()=>{
    if(!thumb.naturalHeight||!thumb.naturalWidth)return;
    const ratio=thumb.naturalWidth/thumb.naturalHeight;
    if(ratio<1.38||ratio>2.42){
     art.classList.add('ndc-art-contain');
     const backdrop=image(row.image);backdrop.className='ndc-art-back';art.prepend(backdrop);
    }
    art.querySelector('.ndc-art-placeholder')?.remove();
   };
   thumb.addEventListener('load',fit,{once:true});thumb.addEventListener('error',placeholder,{once:true});
   if(thumb.complete&&thumb.naturalHeight){fit();thumb.removeEventListener('load',fit);}
  }
  const base=el('div','ndc-card-main'),title=el('h3'),actions=el('div','ndc-actions');
  const open=button(row.name,'ndc-link',()=>enter(row));open.title=row.name;title.append(open);
  actions.append(button(t("Открыть коллекцию"),'secondary',()=>enter(row)),favoriteButton(row,rerender));
  base.append(title,metadata(row));if(row.summary?.trim())base.append(el('p','ndc-summary',row.summary.trim()));base.append(actions);
  box.append(art,base);return box;
 }
 function pager(where,result,reload){
  where.replaceChildren();if(!result||!result.pageSize){where.hidden=true;return;}
  const count=Math.max(1,Math.min(416,Math.ceil(result.total/result.pageSize)));
  where.hidden=count===1;if(where.hidden)return;
  const prev=button(t("← Назад"),'secondary',()=>reload(result.page-1)),next=button(t("Дальше →"),'secondary',()=>reload(result.page+1));
  prev.disabled=result.page===0;next.disabled=result.page>=count-1;
  const jump=el('form','catalog-jump'),n=el('input');jump.noValidate=true;
  n.type='text';n.inputMode='numeric';n.pattern='[0-9]+';n.maxLength=5;n.autocomplete='off';n.value=String(result.page+1);n.setAttribute('aria-label',t("Страница"));
  const total=el('span','',t("из ")+num(count));total.setAttribute('data-page-total','');
  const go=el('button','secondary',t("Перейти"));go.type='submit';jump.append(el('span','',t("Страница")),n,total,go);
  n.oninput=()=>n.removeAttribute('aria-invalid');
  jump.onsubmit=e=>{
   e.preventDefault();const raw=n.value.trim(),p=Number(raw);
   if(!/^\d+$/.test(raw)||p<1||p>count){
    n.setAttribute('aria-invalid','true');notice(t("Введи номер страницы от 1 до {0}.",num(count)));n.focus();n.select();return;
   }
   n.value=String(p);n.removeAttribute('aria-invalid');if(p-1!==result.page)reload(p-1);
  };
  where.append(prev,jump,next);
 }
 function drawList(result){
  const rows=(result.rows||[]).filter(validCard);status.textContent=rows.length?t("Коллекций: {0}",num(result.total)):t("Коллекции не найдены.");
  list.replaceChildren(...rows.map(row=>card(row,openFromList,()=>{if(savedOnly.checked)load(0);})));pager(top,result,changePage);pager(bottom,result,changePage);
 }
 function changePage(n){load(n);root.scrollIntoView({block:'start'});}
 async function load(n){
  const version=++listRev;
  status.textContent=t("Загружаю…");list.replaceChildren();pager(top,null);pager(bottom,null);
  const term=query.value.trim(), game=gameSelect.value, currentSort=sort.value, adult=$('ndcAdult').checked?'any':'';
  try{
   let result;
   if(savedOnly.checked){
    const lower=term.toLocaleLowerCase();const pool=saved.filter(x=>(adult||!x.adult)&&(!game||x.game===game)&&(!lower||[x.name,x.summary,x.author].some(v=>String(v||'').toLocaleLowerCase().includes(lower))));
    if(currentSort==='new')pool.sort((a,b)=>(b.updated||'').localeCompare(a.updated||''));
    if(currentSort==='likes'||currentSort==='rating')pool.sort((a,b)=>Number(b[currentSort==='likes'?'endorsements':'rating']||0)-Number(a[currentSort==='likes'?'endorsements':'rating']||0));
    result={rows:pool.slice(n*24,n*24+24),total:pool.length,page:n,pageSize:24};
   }else result=await call('collectionSearch',{game,term,sort:currentSort,page:String(n),adult});
   if(version===listRev)drawList(result);
  }catch{if(version===listRev)status.replaceChildren(t("Не удалось загрузить коллекции."),' ',button(t("Повторить"),'secondary',()=>load(n)));}
 }
 function drawGameRows(rows){
  const previous=gameSelect.selectedOptions[0];gameSelect.replaceChildren(new Option(t("Все игры"),''));
  if(previous?.value&&!rows.some(x=>x.domain===previous.value))gameSelect.append(previous);
  for(const item of rows)if(validGame(item.domain))gameSelect.append(new Option(item.name||label(item.domain),item.domain));
  gameSelect.value=previous?.value||'';
 }
 async function games(term){
  const version=++gameRev;
  try{const items=await call('collectionGamesSearch',{term});if(version===gameRev)drawGameRows(items||[]);}catch{}
 }
 function init(){
  if(root)return;
  root=$('deckCollections');list=$('ndcList');status=$('ndcStatus');top=$('ndcTop');bottom=$('ndcBottom');detail=$('ndcDetail');filter=$('ndcCatalog');form=$('ndcFilters');
  query=$('ndcQuery');gameWords=$('ndcGameWords');gameSelect=$('ndcGame');sort=$('ndcSort');savedOnly=$('ndcSaved');
  drawGameRows(['skyrimspecialedition','cyberpunk2077','baldursgate3','fallout4','stardewvalley'].map(domain=>({domain,name:label(domain)})));
  form.onsubmit=e=>{e.preventDefault();load(0);};
  gameSelect.onchange=sort.onchange=savedOnly.onchange=$('ndcAdult').onchange=()=>load(0);
  let timer;gameWords.oninput=()=>{clearTimeout(timer);timer=setTimeout(()=>games(gameWords.value.trim()),250);};
 }
 function sync(){
  init();const was=active;active=view==='collections';root.hidden=!active;
  if(!active){if(was){detailRev++;detailCard=null;owner=null;filter.hidden=false;detail.hidden=true;detail.replaceChildren();}return;}
  if(!started){started=true;games('');load(0);}
 }
 function openFromList(row){show(row,0,null);}
 function openFromMod(row,d){
  if(!validCard(row))return;
  const v=view;
  $('dialog').close();
  selectView('collections');
  show(row,0,()=>{selectView(v);showCatalogDetails(d.c,'collections');});
 }
 function browseForGame(domain){
  if(!validGame(domain))return;
  $('dialog').close();selectView('collections');closeDetail(false);
  if(!Array.from(gameSelect.options).some(o=>o.value===domain))gameSelect.append(new Option(label(domain),domain));
  gameSelect.value=domain;query.value='';savedOnly.checked=false;load(0);root.scrollIntoView({block:'start'});
 }
 function closeDetail(back=true){
  detailRev++;detailCard=null;filter.hidden=false;detail.hidden=true;detail.replaceChildren();const restore=owner;owner=null;
  if(back&&restore)restore();else if(active){root.scrollIntoView({block:'start'});$('ndcQuery').focus({preventScroll:true});}
 }
 async function show(row,revision=0,returnTo=owner,scroll=true){
  if(!validCard(row))return;
  detailCard=row;owner=returnTo;const version=++detailRev;
  filter.hidden=true;detail.hidden=false;
  const back=()=>button(t("← Назад"),'secondary',()=>closeDetail());
  detail.replaceChildren(back(),live(el('p','ndc-meta',t("Загружаю…"))));if(scroll)root.scrollIntoView({block:'start'});
  try{
   const data=await call('collectionDetails',{game:row.game,slug:row.slug,revision:String(revision),adult:$('ndcAdult').checked?'any':''});
   if(version!==detailRev||!active)return;
   renderDetail(data,back());
  }catch{
   if(version!==detailRev||!active)return;
   const retry=button(t("Повторить"),'secondary',()=>show(row,revision,returnTo,false));
   const site=onNexus(t("Страница Nexus ↗"),row.url||'https://www.nexusmods.com/'+row.game+'/collections/'+row.slug);
   detail.replaceChildren(back(),live(el('p','ndc-meta',t("Не удалось открыть коллекцию."))),retry,...(site?[site]:[]));
  }
 }
 function subsection(title){const block=el('section','ndc-body');block.append(el('h3','',title));return block;}
 function renderDetail(data,back){
  const row=validCard(data.card)?data.card:detailCard;
  const selected=data.selected||{},hero=el('section','ndc-hero'),heading=el('div'),avatar=image(row.image);
  if(avatar){hero.append(avatar);avatar.addEventListener('error',()=>{avatar.remove();hero.classList.add('ndc-noart');},{once:true});}else hero.classList.add('ndc-noart');
  const actions=el('div','ndc-actions');
  const site=onNexus(t("Страница Nexus ↗"),selected.url||row.url);
  const handoff=onNexus(row.schemaId===2?t("Открыть в Wabbajack на Nexus ↗"):t("Открыть для Vortex на Nexus ↗"),selected.url||row.url);
  if(data.vortexAvailable&&selected.managerUrl){actions.append(button(t("Установить через Vortex"),'primary',()=>send('collectionManagerOpen',selected.managerUrl)));if(site)actions.append(site);}
  else if(handoff)actions.append(handoff);else if(site)actions.append(site);
  actions.append(favoriteButton(row));
  heading.append(el('div','caption',t("Коллекции")),el('h1','',row.name),metadata(row),el('p','',row.summary||''),actions);
  hero.append(heading);
  const tools=el('div','ndc-detail-tools'),revisions=el('select');
  const selectedNo=Number(selected.revision??row.revision);
  const options=new Map((data.revisions||[]).map(r=>[Number(typeof r==='number'?r:r.revision??r.revisionNumber),r]));
  if(selectedNo>0&&!options.has(selectedNo))options.set(selectedNo,selected);
  for(const [rev,r] of [...options].sort((a,b)=>b[0]-a[0])){
   if(!Number.isInteger(rev)||rev<1)continue;
   const date=r?.updated||r?.created;revisions.add(new Option('v'+rev+(date?' · '+formatDate(date):''),String(rev)));
  }
  if(revisions.options.length){revisions.value=String(selectedNo);revisions.onchange=()=>show(row,Number(revisions.value),owner,false);tools.append(labelFor(t("Версия коллекции"),revisions));}
  const sizes=(Number(selected.totalSize)>0?num(Math.round(Number(selected.totalSize)/1048576))+' MB':'');
  if(sizes||selected.gameVersions?.length)tools.append(el('p','ndc-meta',[sizes,(selected.gameVersions||[]).map(v=>typeof v==='string'?v:v.version||v.name).filter(Boolean).join(', ')].filter(Boolean).join(' · ')));
  detail.replaceChildren(back,hero,tools);
  const download=window.DeckCollectionDownloads?.controls(row,selected);if(download?.children.length)detail.append(download);
  const tags=[...(data.badges||[]),row.category,...(data.tags||[])].filter(Boolean);
  if(tags.length){const chips=el('div','ndc-chips');for(const tag of new Set(tags))chips.append(el('span','tag',tag));detail.append(chips);}
  const gallery=(data.media||[]).map(item=>({title:item.title,src:imageSource(item.url)})).filter(item=>item.src);
  if(gallery.length){const gallerySection=subsection(t("Изображения")),strip=el('div','ndc-gallery');gallery.forEach((item,index)=>{const a=button('','secondary',()=>showGalleryViewer(gallery.map(x=>x.src),index,a));a.setAttribute('aria-label',item.title||t("Изображения"));a.append(image(item.src));strip.append(a);});gallerySection.append(strip);detail.append(gallerySection);}
  if(data.description){const desc=subsection(t("Описание"));desc.append(descriptionBlock(CollectionMarkdown.markup(data.description),null,true));detail.append(desc);}
  if(selected.installationInfo){const instructions=subsection(t("Инструкции по установке"));instructions.append(descriptionBlock(CollectionMarkdown.markup(selected.installationInfo),null,true));detail.append(instructions);}
  if(selected.changelog){const changes=subsection(t("Список изменений"));changes.append(descriptionBlock(CollectionMarkdown.markup(selected.changelog),null,true));detail.append(changes);}
  const items=Array.isArray(selected.items)?selected.items:[];
  const contents=subsection(t("Состав коллекции")),controls=el('div','ndc-native-search'),q=search(t("Поиск по названию мода…")),choice=el('select'),matches=live(el('span','ndc-meta')),output=el('div'), more=button(t("Показать ещё"),'secondary',()=>{limit+=60;draw(false);});
  q.setAttribute('aria-label',q.placeholder);
  for(const [value,name] of [['',t("Все")],['required',t("Обязательные")],['optional',t("Необязательные")]])choice.add(new Option(name,value));
  choice.setAttribute('aria-label',t("Состав коллекции"));controls.append(q,choice,matches);
  let limit=60;
  function draw(reset=true){
   if(reset)limit=60;
   const term=q.value.trim().toLocaleLowerCase();
   const filtered=items.filter(item=>(!choice.value||(choice.value==='optional')===!!item.optional)&&(!term||[item.name,item.modName,item.fileName].some(v=>String(v||'').toLocaleLowerCase().includes(term))));
   matches.textContent=t("Модов: {0}",num(filtered.length));
   output.replaceChildren(...filtered.slice(0,limit).map(item=>{
    const line=el('div','ndc-row'),name=item.modName||item.name||item.fileName||'—';
    const gid=item.game||row.game,id=Number(item.modId);
    if(validGame(gid)&&Number.isSafeInteger(id)&&id>0)line.append(button(name,'ndc-link',()=>offerDeckLink('https://www.nexusmods.com/'+gid+'/mods/'+id)));
    else line.append(el('strong','',name));
    line.append(el('span','ndc-meta',[item.fileName&&item.fileName!==name?item.fileName:'',item.version,item.optional?t("Необязательно"):t("Обязательно")].filter(Boolean).join(' · ')));return line;
   }));
   if(!filtered.length)output.append(el('p','ndc-meta',t("По этим фильтрам ничего не нашлось.")));
   more.hidden=filtered.length<=limit;
  }
  q.oninput=()=>draw();choice.onchange=()=>draw();draw();contents.append(controls,output,more);detail.append(contents);
  if(selected.resources?.length){
   const links=subsection(t("Внешние ресурсы"));
   for(const resource of selected.resources){const line=el('div','ndc-row'),link=deckLinkRoutes.valid(resource.url);line.append(link?button(resource.name,'ndc-link',()=>offerDeckLink(link.href)):el('strong','',resource.name),el('span','ndc-meta',[resource.author,resource.version,resource.optional?t("Необязательно"):t("Обязательно")].filter(Boolean).join(' · ')));links.append(line);}
   detail.append(links);
  }
 }
 function renderModPane(d,pane){
  if(!d?.c?.mod?.uid||d.c.mod.modId<=0){pane.append(el('p','ndc-meta',t("Коллекции не найдены.")));return;}
  let entry=seen.get(d);
  if(!entry){entry={page:0,result:null,pending:false,error:false};seen.set(d,entry);}
  const node=el('section'),message=live(el('p','ndc-meta')),results=el('div','ndc-grid'),pages=el('nav','catalog-pages');
  node.append(message,results,pages);pane.append(node);
  function paint(){
   if(d.tab!=='collections'||!node.isConnected)return;
   results.replaceChildren();message.replaceChildren();pager(pages,null);
   if(entry.pending){message.textContent=t("Загружаю…");return;}
   if(entry.error){message.append(t("Не удалось загрузить коллекции."),' ',button(t("Повторить"),'secondary',()=>request(entry.page)));return;}
   const result=entry.result;if(!result)return;
   message.textContent=result.total?t("Коллекций: {0}",num(result.total)):t("Коллекции не найдены.");
   for(const row of (result.rows||[]).filter(validCard))results.append(card(row,x=>openFromMod(x,d)));
   pager(pages,result,request);
  }
  async function request(n){
   if(entry.pending)return;entry.page=n;entry.pending=true;entry.error=false;entry.render?.();
   try{entry.result=await call('modCollections',{uid:d.c.mod.uid,sort:'likes',page:String(n),adult:$('ndcAdult').checked?'any':''});}
   catch{entry.error=true;}finally{entry.pending=false;entry.render?.();}
  }
  entry.render=paint;paint();if(!entry.result&&!entry.pending&&!entry.error)request(0);
 }
 function openLink(row){
  init();if(!validCard(row))return;
  const v=view, previous=detailCard, previousOwner=owner;
  selectView('collections');
  show(row,row.revision||0,v!=='collections'?()=>selectView(v):previous&&key(row)!==key(previous)?()=>show(previous,previous.revision||0,previousOwner):previousOwner);
 }
 return {sync,renderModPane,browseForGame,collectionLink,openLink};
})();
