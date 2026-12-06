'use strict';
const historyUrl='https://www.nexusmods.com/users/myaccount?tab=download+history';
const status=document.getElementById('status'), save=document.getElementById('save');
document.getElementById('open').onclick=()=>chrome.tabs.create({url:historyUrl});
save.onclick=async()=>{
 save.disabled=true;
 try{
  const [tab]=await chrome.tabs.query({active:true,currentWindow:true});
  if(!tab?.id||!tab.url){status.textContent='Открой историю на сайте Nexus Mods.';return;}
  const u=new URL(tab.url);
  if(u.origin!=='https://www.nexusmods.com'||!u.pathname.endsWith('/users/myaccount')||u.searchParams.get('tab')?.toLowerCase()!=='download history'){
    status.textContent='Сначала открой историю загрузок. Если нужно, войди на сайте.';return;
  }
  status.textContent='Читаю историю…';
  const [{result}]=await chrome.scripting.executeScript({target:{tabId:tab.id},files:['history.js']});
  if(!result?.entries?.length){status.textContent=result?.message??'История не загрузилась.';return;}
  const url=URL.createObjectURL(new Blob([JSON.stringify({format:'nexus-deck-history-v1',entries:result.entries})],{type:'application/json'}));
  const link=document.createElement('a');link.href=url;link.download='NexusDeck-history.json';document.body.append(link);link.click();link.remove();setTimeout(()=>URL.revokeObjectURL(url),2000);
  status.textContent='Файл сохранён. В Nexus Deck нажми «Импорт истории» → «Из файла».';
 }catch{status.textContent='Не удалось прочитать историю. Проверь, что она открыта и сайт показывает загрузки.';}
 finally{save.disabled=false;}
};