using System.Globalization;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class NexusReaderRoutes
{
 static readonly HashSet<string> Tabs=["description","images","videos","articles","docs","posts","forum","bugs","logs","stats"];
 public static bool IsTab(string tab)=>Tabs.Contains(tab);
 public static Uri Section(string game,int id,string tab)=>new(
  "https://www.nexusmods.com/"+Uri.EscapeDataString(game)+"/mods/"+id.ToString(CultureInfo.InvariantCulture)+
  "?tab="+(IsTab(tab)?tab:"description"));
}

sealed partial class Deck
{
 NexusSectionSource? sectionSource;
 CancellationTokenSource? sectionRequest;
 readonly Dictionary<string,(DateTime time,JsonElement data)> sectionCache=new();

 async Task LoadNexusSection(JsonElement p)
 {
  var uid=S(p,"uid");var tab=S(p,"tab");var id=S(p,"value");
  var mod=FindMod(uid);
  if(mod is null || mod.modId<=0 || !ValidGame(mod.game) || !NexusReaderRoutes.IsTab(tab) || !int.TryParse(id,out int serial)||serial<=0)return;
  var page=int.TryParse(S(p,"page"),out var pn)?Math.Clamp(pn,1,1000):1;
  var item=int.TryParse(S(p,"item"),out var found)&&found>0?found:0;
  sectionRequest?.Cancel();
  using var work=new CancellationTokenSource(TimeSpan.FromSeconds(24));sectionRequest=work;
  var cacheKey=$"{mod.game}/{mod.modId}/{tab}/{page}/{item}";
  try
  {
   JsonElement data;
   if(S(p,"fresh")!="1"&&sectionCache.TryGetValue(cacheKey,out var cached)&&DateTime.UtcNow-cached.time<TimeSpan.FromMinutes(6))
    data=cached.data;
   else if(tab=="stats")
    data=await QueryNexusStats(mod,work.Token);
   else
   {
    if(sectionSource is null)
    {
     sectionSource=new NexusSectionSource(ProfileAt("nexus-data-guest"));
     Controls.Add(sectionSource.Control);
     sectionSource.Control.SendToBack();
    }
    data=await sectionSource.ReadAsync(mod,tab,page,item,work.Token);
   }
   if((S(data,"state") is "ok" or "empty") &&
      (!data.TryGetProperty("partial",out var partial)||partial.ValueKind!=JsonValueKind.True))
   {
    if(sectionCache.Count>=90&&!sectionCache.ContainsKey(cacheKey))sectionCache.Remove(sectionCache.Keys.First());
    sectionCache[cacheKey]=(DateTime.UtcNow,data);
   }
   if(ReferenceEquals(sectionRequest,work))Send(new{type="nexusSection",id,uid,tab,data});
  }
  catch(OperationCanceledException)
  {
   if(ReferenceEquals(sectionRequest,work))Send(new{type="nexusSection",id,uid,tab,data=new{state="unavailable"}});
  }
  catch
  {
   if(ReferenceEquals(sectionRequest,work))Send(new{type="nexusSection",id,uid,tab,data=new{state="unavailable"}});
  }
  finally{if(ReferenceEquals(sectionRequest,work))sectionRequest=null;}
 }

 async Task<JsonElement> QueryNexusStats(Entry mod,CancellationToken cancel)
 {
  var gid=await ResolveGameId(mod,cancel);
  if(string.IsNullOrEmpty(gid))throw new InvalidOperationException();
  const string q="query DeckCounters($modId:ID!,$gameId:ID!){mod(modId:$modId,gameId:$gameId){downloads endorsements createdAt updatedAt version}}";
  var result=await CatalogQuery(q,new{modId=mod.modId.ToString(CultureInfo.InvariantCulture),gameId=gid},"mod",cancel);
  return JsonSerializer.SerializeToElement(new{state="ok",page=1,pages=1,groups=new[]{new{title=L("Mod details"),rows=new[]{
   new{title=L("Downloads"),info=CatNumber(result,"downloads").ToString("N0",InterfaceCulture),date=""},
   new{title=L("Endorsements"),info=CatNumber(result,"endorsements").ToString("N0",InterfaceCulture),date=""},
   new{title=L("Current version"),info=S(result,"version"),date=""},
   new{title=L("Published on"),info="",date=S(result,"createdAt")},
   new{title=L("Updated"),info="",date=S(result,"updatedAt")}
  }}}});
 }

 async Task VerifyNativeSections()
 {
  var core=main.CoreWebView2;
  var checks=new Dictionary<string,bool>();
  var diag=new Dictionary<string,string>();
  foreach(var sample in new[]{new Entry("greakmemoriesofazur:1","Greak Co-op Local and Parsec","greakmemoriesofazur",1),
   new Entry("skyrimspecialedition:17004","Immersive College of Winterhold","skyrimspecialedition",17004)})
  {
   library.Add(sample);
   await core.ExecuteScriptAsync("showModFromLibrary("+JsonSerializer.Serialize(sample,json)+")");
   var tabs=sample.modId==1?new[]{("activity",".nd-log-event")}:new[]{
    ("posts",".nd-comment"),("bugs",".nd-entry-button"),("images",".nd-media .media-tile"),("videos",".nd-video"),
    ("docs",".nd-body"),("articles",".nd-entry"),("forum",".nd-entry-button"),("stats",".nd-stat")};
   foreach(var (tab,selector) in tabs)
   {
    await core.ExecuteScriptAsync("document.getElementById('mod-tab-"+tab+"').click()");
    string Js(string s)=>JsonSerializer.Serialize(s);
    async Task<JsonElement> Result()=>JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(
      "(() => ({state:document.querySelector('.nd-section')?.dataset.state||'',count:document.querySelectorAll("+Js(selector)+").length,note:document.querySelector('.nd-section [role=status]')?.innerText||''}))()"));
    JsonElement result=default;
    for(int i=0;i<80;i++)
    {
     await Task.Delay(250);
     result=await Result();
     if(S(result,"state") is not ("" or "loading"))break;
    }
    checks[tab+"NativeData"]=S(result,"state")=="ok"&&CatNumber(result,"count")>0;
    checks[tab+"NoBrowserPane"]=Application.OpenForms.Count==1&&sectionSource?.Control.Visible != true;
    diag[tab]=result.GetRawText();
    if(tab=="posts"&&checks[tab+"NativeData"])
    {

     await core.ExecuteScriptAsync("document.querySelector('.nd-section .nd-next')?.click()");
     for(int i=0;i<80;i++)
     {
      await Task.Delay(250);result=await Result();
      if(S(result,"state") is not ("" or "loading"))break;
     }
     diag["postsPage2"]=result.GetRawText();
     checks["postsSecondPage"]=S(result,"state")=="ok"&&await core.ExecuteScriptAsync("document.querySelector('.nd-page')?.textContent.includes('2 /')")== "true";
    }
    if(tab is "bugs" or "forum" or "articles")
    {
     await core.ExecuteScriptAsync("document.querySelector('.nd-entry-button')?.click()");
     for(int i=0;i<80;i++)
     {
      await Task.Delay(250);result=await Result();
      if(S(result,"state") is not ("" or "loading"))break;
     }
     checks[tab+"Detail"]=S(result,"state")=="ok"&&await core.ExecuteScriptAsync("!!document.querySelector('.nd-section .nd-body')")== "true";
    }
    if(tab=="images"&&checks[tab+"NativeData"])
    {
     await core.ExecuteScriptAsync("document.querySelector('.nd-media .media-tile')?.click()");
     checks["galleryFullSize"]=await core.ExecuteScriptAsync("!!document.querySelector('.media-viewer img')&&new URL(document.querySelector('.media-viewer img').src).hostname==='staticdelivery.nexusmods.com'")== "true";
     await core.ExecuteScriptAsync("closeGalleryViewer()");
    }
   }
   await core.ExecuteScriptAsync("document.getElementById('dialog').close()");
  }
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-native-sections.json"),JsonSerializer.Serialize(new{checks,diag}));
 }
}

// The guest collector has no visible surface and no bridge to app or download cookies.
sealed class NexusSectionSource
{
 readonly WebView2 web=new(){Visible=false,Size=new(1024,840),AllowExternalDrop=false};
 public Control Control=>web;
 readonly string folder;
 readonly SemaphoreSlim gate=new(1,1);
 Task? initialization;
 CoreWebView2? core;
 Uri? target;
 bool readingBug;
 readonly string extract=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"ui","nexus-extract.js"));
 public NexusSectionSource(string cacheFolder)=>folder=cacheFolder;

 async Task Init()
 {
  var env=await CoreWebView2Environment.CreateAsync(null,folder).WaitAsync(TimeSpan.FromSeconds(12));
  var options=env.CreateCoreWebView2ControllerOptions();options.IsInPrivateModeEnabled=true;
  _=web.Handle;
  await web.EnsureCoreWebView2Async(env,options).WaitAsync(TimeSpan.FromSeconds(12));
  var c=web.CoreWebView2;
  c.Settings.IsWebMessageEnabled=false;
  c.Settings.AreHostObjectsAllowed=false;
  c.Settings.AreDefaultScriptDialogsEnabled=false;
  c.Settings.IsPasswordAutosaveEnabled=false;
  c.Settings.IsGeneralAutofillEnabled=false;
  c.NewWindowRequested+=(_,e)=>e.Handled=true;
  c.DownloadStarting+=(_,e)=>{e.Handled=true;e.Cancel=true;};
  c.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
  c.ServerCertificateErrorDetected+=(_,e)=>e.Action=CoreWebView2ServerCertificateErrorAction.Cancel;
  c.BasicAuthenticationRequested+=(_,e)=>e.Cancel=true;
  c.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
  c.FrameNavigationStarting+=(_,e)=>e.Cancel=e.Uri!="about:blank"&&
   !(Uri.TryCreate(e.Uri,UriKind.Absolute,out var frame)&&frame.Scheme=="https"&&frame.IsDefaultPort&&frame.IdnHost=="challenges.cloudflare.com");
  c.NavigationStarting+=(_,e)=>
  {
   e.Cancel=target is null||!Uri.TryCreate(e.Uri,UriKind.Absolute,out var uri)||
    uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.IdnHost is not ("nexusmods.com" or "www.nexusmods.com")||
    uri.AbsolutePath.TrimEnd('/')!=target.AbsolutePath.TrimEnd('/')||uri.Query!=target.Query;
  };
  c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
  c.WebResourceRequested+=(_,e)=>
  {
   if(e.Request.Method is "GET" or "HEAD" or "OPTIONS")return;
   if(Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.IsDefaultPort&&
      (u.IdnHost is "nexusmods.com" or "www.nexusmods.com" or "challenges.cloudflare.com")&&
      u.AbsolutePath.StartsWith("/cdn-cgi/challenge-platform/",StringComparison.Ordinal))return;
   if(readingBug&&e.Request.Method=="POST"&&Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out var bug)&&
     bug.Scheme=="https"&&bug.IsDefaultPort&&bug.IdnHost=="www.nexusmods.com"&&bug.Query.Length==0&&
     bug.AbsolutePath=="/Core/Libs/Common/Widgets/ModBugReplyList")return;
   e.Response=env.CreateWebResourceResponse(null,405,"Method Not Allowed","Cache-Control: no-store\r\n");
  };
  core=c;
 }
 static JsonElement Error(string state)=>JsonSerializer.SerializeToElement(new{state});
 public async Task<JsonElement> ReadAsync(Entry mod,string tab,int page,int item,CancellationToken cancel,string term="")
 {
  await gate.WaitAsync(cancel);
  try
  {
   if(initialization?.IsFaulted==true)initialization=null;
   await (initialization??=Init()).WaitAsync(cancel);
   var c=core!;
   readingBug=tab=="bugs"&&item>0;
   target=NexusReaderRoutes.Section(mod.game,mod.modId,tab);
   if(tab=="articles"&&item>0)target=new Uri("https://www.nexusmods.com/"+Uri.EscapeDataString(mod.game)+"/articles/"+item.ToString(CultureInfo.InvariantCulture));
   var completion=new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
   var dom=new TaskCompletionSource();
   bool relations=tab is "mod-translations" or "mod-dependents";
   ulong navId=0;
   EventHandler<CoreWebView2NavigationStartingEventArgs> started=(_,e)=>{if(!e.Cancel)navId=e.NavigationId;};
   EventHandler<CoreWebView2NavigationCompletedEventArgs> done=(_,e)=>{if(e.NavigationId==navId)completion.TrySetResult(e);};
   EventHandler<CoreWebView2DOMContentLoadedEventArgs> ready=(_,e)=>{if(e.NavigationId==navId)dom.TrySetResult();};
   c.NavigationStarting+=started;c.NavigationCompleted+=done;
   if(relations)c.DOMContentLoaded+=ready;
   try
   {
    c.Navigate(target.AbsoluteUri);
    // These tables are present at DOM readiness; ads/media must not hold up the reader.
    if(!relations||await Task.WhenAny(completion.Task,dom.Task).WaitAsync(cancel)==completion.Task){
     var result=await completion.Task.WaitAsync(cancel);
     if(!result.IsSuccess||result.HttpStatusCode>=400)
      return Error(result.HttpStatusCode is 401 or 403 ? "blocked":"unavailable");
    }
   }
   finally{c.NavigationStarting-=started;c.NavigationCompleted-=done;if(relations)c.DOMContentLoaded-=ready;}
   cancel.ThrowIfCancellationRequested();
   var token=Guid.NewGuid().ToString("N");
   var options=JsonSerializer.Serialize(new{tab,page,item,token,modId=mod.modId,term});
   await c.ExecuteScriptAsync("("+extract+")("+options+")").WaitAsync(cancel);
   // Allow the bounded page fetch and optional emoticon reads to finish within the outer cancellation deadline.
   for(int i=0;i<72;i++)
   {
    await Task.Delay(160,cancel);
    var raw=await c.ExecuteScriptAsync("window.__deckParsed?.token==="+JsonSerializer.Serialize(token)+"?window.__deckParsed?.data:null").WaitAsync(cancel);
    if(raw=="null"||raw.Length>700000)continue;
    return JsonSerializer.Deserialize<JsonElement>(raw);
   }
   return Error("unavailable");
  }
  finally
  {
   try{if(cancel.IsCancellationRequested)core?.Stop();}catch{}
   readingBug=false;gate.Release();
  }
 }
}
