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
   await core.ExecuteScriptAsync("document.querySelector('#ndcList .ndc-actions button:last-child').click();document.querySelector('#ndcSaved').click()");
   checks["savedLocally"]=await Wait("document.querySelectorAll('#ndcList .ndc-card').length===1 && document.querySelector('#ndcList .ndc-actions button:last-child').getAttribute('aria-pressed')==='true'");
  }
  await core.ExecuteScriptAsync("window.DeckCollections.openLink({game:'skyrimspecialedition',slug:'qdurkx',name:'Gate To Sovngarde'})");
  checks["realCollectionDetail"]=await Wait("document.querySelector('#ndcDetail h1')?.textContent.includes('Sovngarde')");
  if(checks["realCollectionDetail"]){
   checks["revisionChoices"]=await Wait("document.querySelector('#ndcDetail .ndc-detail-tools select')?.options.length>1");
   checks["formattedDescription"]=await Wait("document.querySelector('#ndcDetail .cat-text h3,#ndcDetail .cat-text ul,#ndcDetail .cat-text strong')!==null");
   checks["nativeModList"]=await Wait("document.querySelector('#ndcDetail .ndc-native-search + div .ndc-row .ndc-link')!==null");
   checks["detailSearch"]=await Wait("(()=>{const q=document.querySelector('#ndcDetail .ndc-native-search input');if(!q)return false;q.value='nothing-qa-5373429';q.dispatchEvent(new Event('input'));return document.querySelector('#ndcDetail .ndc-native-search + div .ndc-row .ndc-link')===null;})()");
  }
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
