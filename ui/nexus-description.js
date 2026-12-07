'use strict';
// A Nexus description may mix BBCode with HTML (<br />, paragraphs, tables).
// Templates are inert. Only freshly created, allowlisted nodes reach the app DOM.
const NexusDescription=(()=>{
 const tokens=new Map(Object.entries({
  b:'strong',i:'em',u:'u',s:'s',strike:'s',h1:'h2',h2:'h3',h3:'h4',
  quote:'blockquote',code:'pre',table:'table',tr:'tr',td:'td',th:'th',
  spoiler:'nd-spoiler',list:'ul',ol:'ol',ul:'ul',li:'li',center:'nd-center',
  left:'nd-left',right:'nd-right',size:'nd-size',color:'nd-color',url:'nd-link',
  img:'nd-image',youtube:'nd-youtube',line:'hr',hr:'hr',br:'br',font:'span'
 }));
 const safe=new Set('a strong b em i u s del strike span div section p br hr ul ol li dl dt dd h1 h2 h3 h4 h5 h6 blockquote pre code kbd table thead tbody tfoot tr td th img details summary sub sup small mark figure figcaption'.split(' '));
 const banned=new Set('script style iframe frame frameset object embed svg math video audio source track link base meta input select textarea button form template noscript'.split(' '));
 const entities={'&':'&amp;','"':'&quot;',"'":'&#39;','<':'&lt;','>':'&gt;'};
 const escapeAttr=v=>v.replace(/[&"'<>]/g,c=>entities[c]);
 function mixedMarkup(source){
  // Do not transform BBCode inside existing HTML attributes, comments or code.
  const sourceHasBlocks=/<(?:br\b|p\b|div\b|ul\b|ol\b|pre\b)/i.test(source);
  const stack=[];let literal=0;
  return source.replace(/<!--[\s\S]*?-->|<\/?[a-z][a-z0-9-]*(?:\s+(?:"[^"]*"|'[^']*'|[^"'><])*)?\s*\/?>|\[(\/?)([a-z][a-z0-9]*|\*)(?:=([^\]\r\n]{0,2048}))?\]|\r?\n/gi,(all,closing,key,arg)=>{
   if(all[0]==='<'){if(/^<(?:pre|code|script|style)(?:\s|>)/i.test(all))literal++;
    if(/^<\/(?:pre|code|script|style)\s*>$/i.test(all)&&literal)literal--;
    return all;
   }
   if(literal||stack.at(-1)?.key==='code'&&key?.toLowerCase()!=='code')return all;
   if(!key)return sourceHasBlocks?'':'<br>';
   key=key.toLowerCase();arg=(arg||'').trim().replace(/^(["'])(.*)\1$/,'$2');
   if(key==='*'){
    if(closing)return stack.at(-1)?.key==='*'?(stack.pop(),'</li>'):'';
    if(stack.at(-1)?.key==='*')stack.pop();
    if(!stack.some(x=>x.key==='list'||x.tag==='ul'||x.tag==='ol'))return '• ';
    stack.push({key,tag:'li'});return '<li>';
   }
   let tag=tokens.get(key);if(!tag)return all;
   if(closing){
    const index=stack.findLastIndex(x=>x.key===key);
    if(index<0)return '';
    return stack.splice(index).reverse().map(x=>'</'+x.tag+'>').join('');
   }
   if(key==='list'&&/^(?:\d+|[aAiI])$/.test(arg))tag='ol';
   if(tag==='br'||tag==='hr')return '<'+tag+'>';
   stack.push({key,tag});return '<'+tag+(arg?' data-value="'+escapeAttr(arg)+'"':'')+'>';
  });
 }
 function webUrl(raw){
  if(typeof raw!=='string'||!raw.trim()||raw.length>2048)return null;
  try{
   const url=new URL(raw.trim(),'https://www.nexusmods.com/');
   if(!['https:','http:'].includes(url.protocol)||url.username||url.password||!url.hostname.includes('.')||url.hostname.endsWith('.local'))return null;
   return url;
  }catch{return null;}
 }
 function imageAllowed(url){
  return url?.protocol==='https:'&&(/(^|\.)(nexusmods\.com|nexus-cdn\.com)$/.test(url.hostname)||url.hostname==='i.imgur.com');
 }
 function render(source,openExternal){
  const tpl=document.createElement('template');tpl.innerHTML=mixedMarkup(String(source||'').slice(0,160000));
  const result=document.createDocumentFragment();let visited=0,images=0;
  function link(parent,raw,title,build){
   const url=webUrl(raw);
   if(!url){if(build)build(parent);else if(title)parent.append(document.createTextNode(title));return;}
   const a=document.createElement('a');a.href=url.href;a.rel='noopener noreferrer';
   a.addEventListener('click',e=>{e.preventDefault();openExternal(url.href);});
   if(build)build(a);else a.textContent=title||url.hostname;
   parent.append(a);
  }
  function imageInto(parent,raw,alt){
   const url=webUrl(raw);if(!url||images>=60)return;
   if(!imageAllowed(url)){link(parent,url.href,alt||'Открыть изображение ↗');return;}
   images++;
   const image=document.createElement('img');image.loading='lazy';image.referrerPolicy='no-referrer';
   image.alt=alt||'Иллюстрация к моду';image.src=url.href;parent.append(image);
  }
  function copy(node,parent,depth){
   if(++visited>12000||depth>100)return;
   if(node.nodeType===3){parent.append(document.createTextNode(node.data));return;}
   if(node.nodeType!==1||node.namespaceURI!=='http://www.w3.org/1999/xhtml')return;
   const name=node.localName,contents=out=>{for(const child of node.childNodes)copy(child,out,depth+1);};
   if(banned.has(name))return;
   const param=node.getAttribute('data-value')||'';
   if(name==='a'||name==='nd-link'){
    const raw=name==='a'?node.getAttribute('href'):param||node.textContent;
    link(parent,raw,'',contents);return;
   }
   if(name==='img'||name==='nd-image'){imageInto(parent,name==='img'?node.getAttribute('src'):node.textContent,node.getAttribute('alt')||'');return;}
   if(name==='nd-youtube'){
    const id=node.textContent.trim();
    if(/^[A-Za-z0-9_-]{11}$/.test(id))link(parent,'https://www.youtube.com/watch?v='+id,'Смотреть на YouTube ↗');
    return;
   }
   const converted={'nd-center':'div','nd-left':'div','nd-right':'div','nd-size':'span','nd-color':'span','nd-spoiler':'details'}[name];
   if(!converted&&!safe.has(name)){contents(parent);return;}
   const out=document.createElement(converted||name);
   if(['nd-center','nd-left','nd-right'].includes(name))out.className=name;
   if(name==='nd-size'&&/^[1-7]$/.test(param))out.className='nd-size-'+param;
   if(name==='nd-color'){
    const colors={red:'#ff9292',orange:'#ffb561',yellow:'#f3df86',green:'#94de9b',blue:'#93cbff',purple:'#d8afff',pink:'#ffb7d7',gray:'#c4bcb5',grey:'#c4bcb5',white:'#ffffff'};
    const color=colors[param.toLowerCase()]||(/^#[a-f0-9]{6}$/i.test(param)?param:'');
    if(color)out.style.color=color;
   }
   if(name==='td'||name==='th')for(const prop of ['colspan','rowspan']){
    const v=node.getAttribute(prop);if(v&&/^[1-9]\d?$/.test(v)&&Number(v)<=20)out.setAttribute(prop,v);
   }
   if(name==='nd-spoiler'){
    const summary=document.createElement('summary');summary.textContent=param||'Спойлер';out.append(summary);
   }
   contents(out);parent.append(out);
  }
  for(const node of tpl.content.childNodes)copy(node,result,0);
  return result;
 }
 return {render};
})();
