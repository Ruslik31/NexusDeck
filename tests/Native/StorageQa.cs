using System.Text;
using System.Text.Json;

sealed partial class Deck
{
 async Task VerifyStorageUi(Microsoft.Web.WebView2.Core.CoreWebView2 core)
 {
  var checks=new Dictionary<string,bool>();
  async Task<string> Js(string js)=>await core.ExecuteScriptAsync(js);
  async Task Reload(bool seed)
  {
   if(seed)await InjectDiskStorage(core);
   var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
   void OnReady(object? o,Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
   {if(e.IsSuccess)ready.TrySetResult();}
   core.NavigationCompleted+=OnReady;
   try{core.Reload();await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));}
   finally{core.NavigationCompleted-=OnReady;}
  }
  async Task WaitFor(Func<bool> done)
  {for(int i=0;i<60&&!done();i++)await Task.Delay(50);}
  await Js("""
   (()=>{localStorage.setItem('deckLayout','list');localStorage.setItem('deckCatalogLayout','list');
    localStorage.setItem('nexusDeck.translation.target','es');localStorage.setItem('nexusDeck.translation.auto','true');
    localStorage.setItem('nexusDeck.viewingHistory.v1',JSON.stringify([{openedAt:'2026-03-10T12:30:00Z',
     mod:{uid:'skyrimspecialedition:12345',game:'skyrimspecialedition',modId:12345,name:'Synthetic'} }]));
   })()
   """);
  await Reload(false);
  await WaitFor(()=>storage.Web.ContainsKey("deckLayout")&&storage.ReadHistory()!=null);
  checks["settingsImportedFromRealWebView"]=storage.Web.GetValueOrDefault("deckLayout")=="list"&&storage.Web.GetValueOrDefault("deckCatalogLayout")=="list";
  checks["translatorChoicesPreserved"]=await Js("DeckTranslation.targetLanguage()==='es'")== "true"&&storage.Web.GetValueOrDefault("nexusDeck.translation.auto")=="true";
  checks["historyMigratedFromRealWebView"]=storage.ReadHistory()?.Contains("Synthetic")==true&&await Js("viewingRows[0]?.mod.name==='Synthetic'")=="true";
  await Js("""
   recordViewingHistory({uid:'skyrimspecialedition:23456',game:'skyrimspecialedition',modId:23456,name:'New synthetic'},{kind:'none'},'QA')
   """);
  await WaitFor(()=>storage.ReadHistory()?.Contains("New synthetic")==true);
  checks["newHistoryDoesNotUpdateLegacyCopy"]=await Js("!(localStorage.getItem('nexusDeck.viewingHistory.v1')||'').includes('New synthetic')")=="true";
  await Js("setLayout('grid');DeckDiskStorage.preferences.removeItem('nexusDeck.translation.target');clearViewingHistory()");
  await WaitFor(()=>storage.Web.GetValueOrDefault("deckLayout")=="grid"&&storage.ReadHistory()=="[]");
  await Js("localStorage.clear()");
  await Reload(true);
  checks["loadsFromDiskWithoutMirror"]=await Js("layout==='grid'&&catalogLayout==='list'&&DeckTranslation.targetLanguage()!=='es'&&viewingRows.length===0")=="true";
  checks["historyClearPersisted"]=storage.ReadHistory()=="[]";
  checks["diskHasTargetTombstone"]=storage.Web.ContainsKey("nexusDeck.translation.target")&&storage.Web["nexusDeck.translation.target"]==null;
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-storage-ui.json"),JsonSerializer.Serialize(checks));
 }

 void VerifyStorage()
 {
  var temp=Path.Combine(Path.GetTempPath(),"NexusDeck-QA","storage-"+Guid.NewGuid().ToString("N"));
  string local=Path.Combine(temp,"local"),roaming=Path.Combine(temp,"roaming"),app=Path.Combine(temp,"app");
  var checks=new Dictionary<string,bool>();
  void Put(string p,string s)=>DeckStorage.AtomicWrite(p,Encoding.UTF8.GetBytes(s));
  try
  {
   Put(Path.Combine(local,"mods.json"),"[1]");
   Put(Path.Combine(local,"stars.json"),"{}");
   Put(Path.Combine(roaming,"stars.json"),"{\"saved\":true}");
   Put(Path.Combine(local,"key.dat"),"synthetic-dpapi-bytes");
   Put(Path.Combine(local,"sync-preferences.json"),"{\"history\":false,\"mods\":true}");
   Put(Path.Combine(local,"interface-locale.json"),"\"ja\"");
   Put(Path.Combine(local,"nexus-session","session.marker"),"existing");
   var store=new DeckStorage(local,roaming,app);
   store.Initialize();
   checks["migratesDataWithoutRemovingLegacy"]=File.ReadAllText(store.Data("mods.json"))=="[1]"&&File.Exists(store.Profile("mods.json"));
   checks["existingRoamingWins"]=File.ReadAllText(store.Data("stars.json"))=="{\"saved\":true}";
   checks["copiesOpaqueCredential"]=File.ReadAllText(store.Data("key.dat"))=="synthetic-dpapi-bytes";
   checks["sessionStaysLocal"]=File.Exists(store.Profile("nexus-session/session.marker"))&&!Directory.Exists(store.Data("nexus-session"));
   checks["settingsMigrateBesideExe"]=File.Exists(Path.Combine(app,"settings.json"))&&store.Read("interface-locale.json","")=="ja"&&!File.Exists(store.Data("interface-locale.json"));
   checks["syncSettingsMigrate"]=!store.Read("sync-preferences.json", new SyncOptions()).history;
   using(var incoming=JsonDocument.Parse("""{"deckLayout":"list","unknown":"discard","nexusDeck.translation.target":"es"}"""))store.SaveWeb(incoming.RootElement,true);
   using(var incoming=JsonDocument.Parse("""{"deckLayout":"grid"}"""))store.SaveWeb(incoming.RootElement,true);
   checks["webMigrationDoesNotOverwrite"]=store.Web["deckLayout"]=="list"&&!store.Web.ContainsKey("unknown");
   using(var incoming=JsonDocument.Parse("""{"nexusDeck.translation.target":null}"""))store.SaveWeb(incoming.RootElement,false);
   store.Save("interface-locale.json","");
   using(var rows=JsonDocument.Parse("""[{"openedAt":"2026-01-01"}]"""))store.SaveHistory(rows.RootElement);
   checks["historySavedInRoaming"]=File.Exists(store.Data(DeckStorage.HistoryFile))&&store.ReadHistory()?.Contains("openedAt")==true;
   using(var rows=JsonDocument.Parse("[]"))store.SaveHistory(rows.RootElement);
   File.Delete(store.Data("key.dat"));
   File.Delete(store.Data("mods.json"));
   var reopened=new DeckStorage(local,roaming,app);
   reopened.Initialize();
   checks["noResurrectionAfterDisconnect"]=!File.Exists(store.Data("key.dat"))&&!File.Exists(store.Data("mods.json"));
   checks["explicitHistoryClearSurvives"]=reopened.ReadHistory()=="[]";
   checks["explicitResetSurvives"]=reopened.Read("interface-locale.json","invalid")==""&&reopened.Web.ContainsKey("nexusDeck.translation.target")&&reopened.Web["nexusDeck.translation.target"]==null;
   var portable=Path.Combine(temp,"portable");
   Put(Path.Combine(portable,"NexusDeck.portable"),"");
   var portableStore=DeckStorage.ForApplication(portable,local,roaming);
   portableStore.Initialize();
   portableStore.Save("mods.json",new[]{2});
   checks["portableStoresDataBesideExe"]=portableStore.Data("mods.json")==Path.Combine(portable,"portable-data","data","mods.json")&&File.ReadAllText(portableStore.Data("mods.json"))=="[2]";
   checks["portableProfileAndDownloadsAreIsolated"]=portableStore.Profile("nexus-session")==Path.Combine(portable,"portable-data","profile","nexus-session")&&DeckStorage.PortableDownloads(portable)==Path.Combine(portable,"portable-data","downloads");
   checks["portableDoesNotTouchInstalledData"]=!File.Exists(store.Data("mods.json"))&&DeckStorage.PortableDownloads(app)==null;
   checks["updateUsesCorrectEdition"]=AppUpdatePolicy.Detect(portable,null)==AppUpdateMode.Portable&&AppUpdatePolicy.Detect(app,app+Path.DirectorySeparatorChar)==AppUpdateMode.Installed&&AppUpdatePolicy.Detect(app,portable)==AppUpdateMode.Manual;
   checks["updateDoesNotInterruptActiveWork"]=AppUpdatePolicy.MayApply(false,false,false,false)&&!AppUpdatePolicy.MayApply(true,false,false,false)&&!AppUpdatePolicy.MayApply(false,true,false,false)&&!AppUpdatePolicy.MayApply(false,false,true,false)&&!AppUpdatePolicy.MayApply(false,false,false,true);
   var fakeSetup=Path.Combine(temp,"NexusDeck-9.9.9-win-x64-Setup.exe");
   Put(fakeSetup,"not a real installer");
   try{AppUpdatePolicy.StartVerifiedSetup(fakeSetup,new string('0',64),app,"en");checks["setupRejectsChangedBytes"]=false;}
   catch(InvalidDataException){checks["setupRejectsChangedBytes"]=true;}
   var blocked=Path.Combine(temp,"not-a-directory");
   File.WriteAllText(blocked,"occupied");
   var readOnly=new DeckStorage(Path.Combine(temp,"local-2"),Path.Combine(temp,"roaming-2"),blocked);
   readOnly.Initialize();readOnly.Save("prefer-firefox.json",false);
   var recovered=new DeckStorage(Path.Combine(temp,"local-2"),Path.Combine(temp,"roaming-2"),blocked);
   recovered.Initialize();
   checks["readOnlyAppDirectoryFallsBack"]=File.Exists(Path.Combine(temp,"local-2","settings-fallback.json"))&&!recovered.Read("prefer-firefox.json",true);
  }
  catch{checks["completed"]=false;}
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-storage.json"),JsonSerializer.Serialize(checks));
 }
}
