'use strict';
let nativeSectionSerial=0,nativeSection=null;
function clearInlineNexus(){nativeSection=null;}
function mountNativeSection(pane,mod,tab){
 const root=el('section','nd-section');
 pane.append(root);
 const state={root,mod,tab,id:'',page:1,item:0};
 nativeSection=state;requestNativeSection(state);
}
function requestNativeSection(state,page=1,item=0,fresh=false){
 if(nativeSection!==state)return;
 state.page=page;state.item=item;state.id=String(++nativeSectionSerial);
 state.root.dataset.state='loading';
 const note=el('p','nd-section-note',t("Загружаю данные Nexus…"));note.setAttribute('role','status');
 state.root.replaceChildren(note);
 catSend('loadNexusSection',{value:state.id,uid:state.mod.uid,tab:state.tab,page:String(page),item:String(item),fresh:fresh?'1':'0'});
}
function readMedia(raw){
 try{
  const u=new URL(raw);if(u.protocol!=='https:'||u.port||u.username||u.password)return null;
  let id='';
  if(/\.(nexusmods\.com|nexus-cdn\.com)$/.test(u.hostname)&&/\.(mp4|webm)$/i.test(u.pathname))return {src:u.href,poster:'',direct:true};
  if(['www.youtube.com','youtube.com','m.youtube.com','youtu.be'].includes(u.hostname)){
   id=u.hostname==='youtu.be'?u.pathname.slice(1):u.searchParams.get('v')||u.pathname.match(/^\/(?:embed|shorts)\/([^/]+)$/)?.[1];
   if(!/^[\w-]{11}$/.test(id||''))return null;
   return {src:'https://www.youtube-nocookie.com/embed/'+id+'?autoplay=1',poster:'https://i.ytimg.com/vi/'+id+'/hqdefault.jpg'};
  }
  if(['vimeo.com','www.vimeo.com','player.vimeo.com'].includes(u.hostname)&&(id=u.pathname.match(/^\/(?:video\/)?(\d{1,15})$/)?.[1]))
   return {src:'https://player.vimeo.com/video/'+id+'?autoplay=1',poster:''};
 }catch{}
 return null;
}
function showNexusVideo(media,title,anchor){
 closeGalleryViewer();
 const node=el('div','media-viewer'),top=el('div','media-viewer-actions'),frame=el(media.direct?'video':'iframe','nd-video-player');
 node.setAttribute('role','dialog');node.setAttribute('aria-modal','true');node.setAttribute('aria-label',t("Просмотр видео"));
 const close=btn(t("Закрыть ×"),'secondary',closeGalleryViewer);
 top.append(el('strong','',title),close);
 frame.title=title;
 if(media.direct){
  frame.controls=true;frame.autoplay=true;frame.playsInline=true;
  frame.addEventListener('error',()=>{if(frame.isConnected)frame.replaceWith(el('p','nd-section-note',t("Не удалось воспроизвести видео с Nexus.")));});
 }else{
  frame.allow='autoplay; encrypted-media; picture-in-picture; fullscreen';
  frame.allowFullscreen=true;frame.referrerPolicy='strict-origin-when-cross-origin';
  frame.setAttribute('sandbox','allow-scripts allow-same-origin allow-presentation');
 }
 frame.src=media.src;
 node.addEventListener('keydown',e=>{if(e.key==='Escape'){e.preventDefault();e.stopPropagation();closeGalleryViewer();}});
 node.append(top,frame);$('dialog').append(node);galleryViewer={node,anchor};close.focus();
}
function renderNativeSection(state,data){
 const {root,tab,page,item}=state,groups=Array.isArray(data.groups)?data.groups:[];
 root.dataset.state=data.state||'unavailable';root.replaceChildren();
 const toolbar=el('div','nd-section-bar'),status=el('span','nd-section-note');
 status.setAttribute('role','status');
 const search=el('input','nd-section-search');search.type='search';search.placeholder=t("Поиск на этой странице");search.setAttribute('aria-label',search.placeholder);
 search.oninput=()=>{
  const q=search.value.toLocaleLowerCase().trim();
  root.querySelectorAll('.nd-filter').forEach(x=>{x.hidden=!!q&&!((x.dataset.search||'')+' '+x.textContent).toLocaleLowerCase().includes(q);});
 };
 if(item)toolbar.append(btn(t("← К списку"),'secondary',()=>requestNativeSection(state,page)));
 toolbar.append(status);
 if(['posts','bugs','forum','articles'].includes(tab)&&data.state==='ok'&&!item)toolbar.append(search);
 toolbar.append(btn(t("Обновить"),'secondary',()=>requestNativeSection(state,page,item,true)));
 root.append(toolbar);
 if(!['ok','empty'].includes(data.state)){
  status.textContent={blocked:t("Nexus не открыл этот раздел для гостя."), 'page-unavailable':t("Nexus не вернул эту страницу.")}[data.state]||t("Не удалось получить данные этого раздела.");
  if(page>1)toolbar.append(btn(t("← Назад"),'secondary',()=>requestNativeSection(state,page-1)));
  if(data.lastChanged)root.append(el('p','nd-section-note',t("Последнее изменение: {0}",sectionDate(data.lastChanged))));
  root.append(el('div','nd-empty',t("Можно повторить запрос или открыть раздел на Nexus вручную.")));return;
 }
 const count=groups.reduce((n,g)=>n+(Array.isArray(g.rows)?g.rows.length:0),0);
 status.textContent=data.total?new Intl.NumberFormat(DeckLocale.language).format(data.total)+t(" всего на Nexus"):data.lastChanged?t("Последнее изменение: {0}",sectionDate(data.lastChanged)):data.info||'';
 for(const group of groups){
  const rows=Array.isArray(group.rows)?group.rows:[],box=el('section','nd-group');
  box.append(el('h3','nd-group-title',group.titleKey?t(group.titleKey):group.title||''));
  if(tab==='logs'&&group.state==='blocked'){box.append(el('div','nd-empty',t("Nexus не открыл этот раздел для гостя.")));root.append(box);continue;}
  if(tab==='logs'&&group.state==='unavailable'){box.append(el('div','nd-empty',t("Nexus не отдал записи этого журнала.")));root.append(box);continue;}
  if(!rows.length){box.append(el('div','nd-empty',t("В этом разделе пока ничего нет.")));root.append(box);continue;}
  if(tab==='images'){
   const grid=el('div','nd-media mod-gallery'),images=rows.map(r=>({...r,full:imageSource(r.url),thumb:imageSource(r.image)})).filter(r=>r.full);
   for(const [i,row] of images.entries()){
    const show=btn('','media-tile',()=>showGalleryViewer(images.map(x=>x.full),i,show));
    show.setAttribute('aria-label',row.title||t("Открыть изображение ")+(i+1));show.title=row.title||'';
    const img=el('img');img.src=row.thumb||row.full;img.alt=row.title||'';img.loading='lazy';img.referrerPolicy='no-referrer';
    img.addEventListener('error',()=>{if(img.src!==row.full)img.src=row.full;},{once:true});show.append(img);grid.append(show);
   }
   box.append(grid);
  }else if(tab==='videos'){
   const grid=el('div','nd-media nd-videos');
   for(const row of rows){
    const media=readMedia(row.url);
    const card=btn('','nd-video',()=>{if(media)showNexusVideo(media,row.title||t("Видео мода"),card);});
    const preview=el('span','nd-video-preview');if(media?.poster){const img=el('img');img.src=media.poster;img.alt='';img.loading='lazy';preview.append(img);}
    preview.append(el('span','nd-play','▶'));
    card.append(preview,el('b','',row.title||t("Видео")),el('small','',row.info||''));card.disabled=!media;grid.append(card);
   }
   box.append(grid);
  }else if(tab==='stats'){
   const grid=el('div','nd-stat-grid');
   for(const row of rows){const stat=el('div','nd-stat');stat.append(el('small','',row.title),el('b','',row.info||sectionDate(row.date)||'—'));grid.append(stat);}
   box.append(grid);
  }else if(tab==='logs'){
   const area=el('div','nd-activity');
   if(rows.some(x=>x.error))area.append(el('div','nd-empty',t("Nexus не отдал записи этого журнала.")));
   else for(const row of rows){
    const event=el('article','nd-log-event'),label=el('b','',{'Mod published':t("Мод опубликован"),'Mod updated':t("Мод обновлён"),'File added':t("Добавлен файл"),'File updated':t("Обновлён файл")}[row.title]||row.title||t("Активность"));
    event.append(label);
    if(row.date)event.append(el('small','',row.date.replace(/ \| Action by:.*$/,'')+(row.author?' · '+row.author:'')));
    if(row.body)event.append(descriptionBlock(row.body,data.emoticons));area.append(event);
   }   if(!area.textContent.trim())area.append(el('div','nd-empty',t("Записей пока нет.")));
   box.append(area);
  }else{
   for(const row of rows){
    if(row.body&&(['posts','bugs','forum','docs'].includes(tab)||item)){
     const entry=el('article','nd-comment nd-filter'),head=el('header','nd-comment-head');
     const avatar=imageSource(row.image);if(avatar){const pic=el('img');pic.src=avatar;pic.alt='';pic.loading='lazy';head.append(pic);}
     if(row.author||row.title)head.append(el('strong','nd-author',row.author||row.title));
     if(row.pinned)head.append(el('span','tag',t("Закреплено")));
     else if(row.label)head.append(el('span','tag',row.label));
     if(row.date)head.append(el('time','',sectionDate(row.date)));
     const content=descriptionBlock(row.body,data.emoticons);content.classList.add('nd-body');
     if(head.childElementCount)entry.append(head);entry.append(content);box.append(entry);
    }else{
     const entry=el('article','nd-entry nd-filter'),line=el('div','nd-entry-line');
     const title=row.title||t("Без названия");
     if(row.id&&['bugs','forum','articles'].includes(tab))line.append(btn(title,'nd-entry-button',()=>requestNativeSection(state,page,row.id)));
     else line.append(el('strong','',title));
     if(row.label)line.append(el('span','tag',bugLabel(row.label)));
     const meta=[row.author,row.info,row.replies?t("Ответы: {0}",row.replies):'',sectionDate(row.date)].filter(Boolean);
     entry.append(line);if(meta.length)entry.append(el('small','',meta.join(' · ')));
     box.append(entry);
    }
   }
  }
  root.append(box);
 }
 if(tab==='posts'&&root.querySelector('.nd-body'))DeckTranslation.mount(root,state.mod.uid+':posts:'+page);
 if(!count&&!groups.length)root.append(el('div','nd-empty',t("В этом разделе пока ничего нет.")));
 if(!item&&data.pages>1&&['posts','bugs','forum','articles'].includes(tab)){
  const pager=el('div','nd-pager'),prev=btn(t("← Назад"),'secondary',()=>requestNativeSection(state,page-1)),next=btn(t("Дальше →"),'secondary nd-next',()=>requestNativeSection(state,page+1));
  prev.disabled=page<=1;next.disabled=page>=data.pages;
  pager.append(prev,el('span','nd-page',page+' / '+data.pages),next);root.append(pager);
 }
}
function sectionDate(raw){return raw?formatDate(raw,raw):'';}
function bugLabel(raw){return {'New issue':t("Новый"),'Not a bug':t("Не баг"),'Fixed':t("Исправлен"),'Being looked at':t("На проверке"),'Known issue':t("Известен"),'Duplicate':t("Дубликат")}[raw]||raw;}
