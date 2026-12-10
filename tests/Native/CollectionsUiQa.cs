using System.Text.Json;

sealed partial class Deck {
 async Task VerifyCollectionsUi(){
  var core=main.CoreWebView2;
  var checks=await VerifyCollectionData();
  async Task<bool> Wait(string script){
   for(int i=0;i<80;i++){
    if(await core.ExecuteScriptAsync(script)=="true")return true;
    await Task.Delay(250);
   }
   return false;
  }
  await core.ExecuteScriptAsync("document.querySelector('#nav [data-view=collections]').click()");
  checks["onlyCollectionsVisible"]=await Wait("!document.querySelector('#deckCollections').hidden && document.querySelector('#catalog').hidden && document.querySelector('.collection').hidden && document.querySelector('.hero').hidden");
  checks["realCatalogCards"]=await Wait("document.querySelectorAll('#ndcList .ndc-card').length>=2");
  if(checks["realCatalogCards"]){
   checks["sharedCollectionPager"]=await Wait("""
    (()=>{const fields=[...document.querySelectorAll('#ndcTop .catalog-jump input,#ndcBottom .catalog-jump input')];
     const reference=getComputedStyle(document.querySelector('#catPageInputTop'));
     return fields.length===2&&fields.every(e=>e.type==='text'&&e.inputMode==='numeric'&&e.value==='1'
      &&e.closest('form').querySelector('[data-page-total]').textContent.trim().length>0
      &&['backgroundColor','borderTopLeftRadius','minHeight'].every(k=>getComputedStyle(e)[k]===reference[k]));})()
    """);
   checks["collectionPagerRejectsInvalidInput"]=await Wait("""
    (()=>{const input=document.querySelector('#ndcTop .catalog-jump input');if(!input)return false;
     input.value='1e2';input.form.dispatchEvent(new Event('submit',{cancelable:true}));
     const rejected=input.getAttribute('aria-invalid')==='true';
     input.value='1';input.dispatchEvent(new Event('input'));
     return rejected&&!input.hasAttribute('aria-invalid')&&document.querySelectorAll('#ndcList .ndc-card').length>=2;})()
    """);
   await core.ExecuteScriptAsync("(()=>{const n=document.querySelector('#ndcTop .catalog-jump input');if(n){n.value='2';n.form.requestSubmit();}})()");
   checks["collectionPagerOpensRequestedPage"]=await Wait("[...document.querySelectorAll('#ndcTop .catalog-jump input,#ndcBottom .catalog-jump input')].filter(e=>e.value==='2').length===2");
   await core.ExecuteScriptAsync("document.querySelector('#ndcTop button')?.click()");
   checks["collectionPagerReturnsToFirstPage"]=await Wait("document.querySelector('#ndcTop .catalog-jump input')?.value==='1' && document.querySelectorAll('#ndcList .ndc-card').length>=2");
   checks["collectionCardsSeparateStats"]=await Wait("!!document.querySelector(\'#ndcList .ndc-identity\') && !!document.querySelector(\'#ndcList .ndc-stats .ndc-chip\') && getComputedStyle(document.querySelector(\'#ndcList .ndc-summary\')).webkitLineClamp===\'5\'");
   checks["collectionCoversUniform"]=await Wait("[...document.querySelectorAll(\'#ndcList .ndc-art\')].every(e=>Math.abs(e.clientWidth/e.clientHeight-16/9)<0.035)");
   await core.ExecuteScriptAsync("document.querySelector('#ndcList .ndc-actions button:last-child').click();document.querySelector('#ndcSaved').click()");
   checks["savedLocally"]=await Wait("document.querySelectorAll('#ndcList .ndc-card').length===1 && document.querySelector('#ndcList .ndc-actions button:last-child').getAttribute('aria-pressed')==='true'");
  }
  await core.ExecuteScriptAsync("window.DeckCollections.openLink({game:'skyrimspecialedition',slug:'qdurkx',name:'Gate To Sovngarde'})");
  checks["realCollectionDetail"]=await Wait("document.querySelector('#ndcDetail h1')?.textContent.includes('Sovngarde')");
  if(checks["realCollectionDetail"]){
   checks["collectionDownloadControls"]=await Wait("!!document.querySelector(\'#ndcDetail .ndc-batch button.primary\') && document.querySelector(\'#ndcDetail .ndc-batch input\')?.checked===true");
   var revision=await QueryCollection("skyrimspecialedition","qdurkx",119,default);
   await VerifyCollectionArchives(checks,revision);
   var head=await QueryCollection("skyrimspecialedition","qdurkx",0,default);
   Send(new{type="collectionDownloads",rows=new[]{new{id="qa",game="skyrimspecialedition",slug="qdurkx",name=head.card.name,revision=head.selected.revision,total=10,success=3,finished=3,state="active",current="archive.zip",code="",hasFolder=true,issueCount=0,issues=Array.Empty<object>(),loaded=50,expected=100}}});
   checks["collectionShowsCountAndProgress"]=await Wait("document.querySelector(\'#ndcDetail .ndc-batch progress\')?.value===35 && document.querySelector(\'#ndcDetail .ndc-download-stat\')?.textContent.includes(\'3 / 10\')");
   await core.ExecuteScriptAsync("openDownloads()");
   checks["collectionProgressVisibleInQueue"]=await Wait("document.querySelector(\'#collectionDownloadRows progress\')?.value===35");
   await core.ExecuteScriptAsync("document.querySelector(\'#dialog\').close()");
   checks["revisionChoices"]=await Wait("document.querySelector('#ndcDetail .ndc-detail-tools select')?.options.length>1");
   checks["formattedDescription"]=await Wait("document.querySelector('#ndcDetail .cat-text h3,#ndcDetail .cat-text ul,#ndcDetail .cat-text strong')!==null");
   checks["nativeModList"]=await Wait("document.querySelector('#ndcDetail .ndc-native-search + div .ndc-row .ndc-link')!==null");
   checks["detailSearch"]=await Wait("(()=>{const q=document.querySelector('#ndcDetail .ndc-native-search input');if(!q)return false;q.value='nothing-qa-5373429';q.dispatchEvent(new Event('input'));return document.querySelector('#ndcDetail .ndc-native-search + div .ndc-row .ndc-link')===null;})()");
  }
  await core.ExecuteScriptAsync("document.querySelector('#ndcAdult').checked=true;window.DeckCollections.openLink({game:'skyrimspecialedition',slug:'xxsqm4',name:'Immersive & Adult'})");
  checks["markdownLiveCard"]=await Wait("document.querySelector('#ndcDetail h1')?.textContent.includes('Immersive & Adult')===true");
  if(checks["markdownLiveCard"]){
   checks["markdownLiveDisclosures"]=await Wait("document.querySelectorAll('#ndcDetail .cat-text details>summary').length>=20");
   checks["markdownNoLiteralDelimiters"]=await Wait("!/<\\/?(?:details|summary)|&#x20;|^#{2,6}\\s*$/im.test([...document.querySelectorAll('#ndcDetail .cat-text')].map(e=>e.textContent).join('\\n'))");
   checks["markdownLinkedBanner"]=await Wait("!!document.querySelector('#ndcDetail .cat-text a[href^=\"https://www.patreon.com/\"] img')");
   checks["markdownEmbeddedImages"]=await Wait("[...document.querySelectorAll('#ndcDetail .cat-text img')].some(x=>new URL(x.src).hostname==='media.discordapp.net')&&!!document.querySelector('#ndcDetail .cat-text .nd-description-image img')");
   await core.ExecuteScriptAsync("document.querySelector('#ndcDetail .cat-text details>summary')?.click()");
   checks["markdownDisclosuresToggle"]=await Wait("document.querySelector('#ndcDetail .cat-text details')?.open===true");
   checks["markdownExternalMediaAllowlist"]=await Wait("NexusDescription.collectionImageUrl('https://cdn.discordapp.com/attachments/1/2/example.gif').length>0&&!NexusDescription.collectionImageUrl('https://cdn.discordapp.com.evil.example/attachments/1/2/example.gif')&&!NexusDescription.collectionImageUrl('https://cdn.discordapp.com/elsewhere/example.gif')");
  }
  await core.ExecuteScriptAsync("document.querySelector('#ndcAdult').checked=false");
  var mod=await FindLinkedCard("skyrimspecialedition",12604,default);
  await core.ExecuteScriptAsync("showCatalogDetails("+JsonSerializer.Serialize(mod,json)+",'collections')");
  checks["collectionsInModCard"]=await Wait("document.querySelectorAll('#mod-tab-panel .ndc-card').length>0");
  if(checks["collectionsInModCard"]){
   await core.ExecuteScriptAsync("document.querySelector('#mod-tab-panel .ndc-card .ndc-link').click()");
   checks["collectionOpenedFromMod"]=await Wait("!document.querySelector('#ndcDetail').hidden && !document.querySelector('#dialog').open && document.querySelector('#ndcDetail h1')!==null");
   await core.ExecuteScriptAsync("document.querySelector('#ndcDetail > button').click()");
   checks["backToMod"]=await Wait("document.querySelector('#dialog').open && document.querySelector('#mod-tab-collections')?.getAttribute('aria-selected')==='true'");
  }
  await core.ExecuteScriptAsync("if(document.querySelector('#dialog').open)document.querySelector('#dialog').close()");
  checks["unsafeCollectionLinksRejected"]=await Wait("!window.DeckCollections.collectionLink('https://www.nexusmods.com.evil.example/games/skyrimspecialedition/collections/qdurkx')");
  await core.ExecuteScriptAsync("document.querySelector('#nav [data-view=library]').click()");
  checks["canReturnToLibrary"]=await Wait("document.querySelector('#deckCollections').hidden && !document.querySelector('.collection').hidden");
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-collections-ui.json"),JsonSerializer.Serialize(checks,json));
 }
}
