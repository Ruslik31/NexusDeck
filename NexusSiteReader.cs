using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

using System.Text.Json;

sealed partial class Deck
{
 NexusSiteReader? siteReader;
 string? inlineReaderId;

 void LayoutNexusReader(JsonElement p)
 {
  var uid=S(p,"uid");var tab=S(p,"tab");var id=S(p,"value");
  var mod=FindMod(uid);
  if(mod is null || mod.modId<=0 || !ValidGame(mod.game) || !NexusReaderRoutes.IsTab(tab) ||
     !int.TryParse(id,out int serial) || serial<=0)
  {
   HideNexusReader();
   return;
  }
  var scale=p.TryGetProperty("viewport",out var width)&&width.TryGetDouble(out var cssWidth)&&cssWidth>=300&&cssWidth<10000?main.ClientSize.Width/cssWidth:main.DeviceDpi/96.0;
  int Pixel(string k)=>p.TryGetProperty(k,out var value)&&value.TryGetDouble(out var v)&&double.IsFinite(v)&&Math.Abs(v)<10000
   ? (int)Math.Round(v*scale):0;
  var bounds=Rectangle.Intersect(main.ClientRectangle,new(Pixel("x"),Pixel("y"),Pixel("w"),Pixel("h")));
  if(bounds.Width<30 || bounds.Height<30){HideNexusReader(false);return;}
  if(siteReader is null)
  {
   siteReader=new NexusSiteReader(FileAt("nexus-reader"),ReaderStatus);
   Controls.Add(siteReader);
   siteReader.BringToFront();
  }
  var changed=inlineReaderId!=id;
  inlineReaderId=id;
  var origin=PointToClient(main.PointToScreen(bounds.Location));
  var position=new Rectangle(origin,bounds.Size);
  if(siteReader.Bounds!=position)siteReader.Bounds=position;
  siteReader.Visible=true;
  if(changed)
  {

   siteReader.SelectMod(mod,tab);
  }
 }
 async Task VerifyInlineReader()
 {
  var core=main.CoreWebView2;
  var checks=new Dictionary<string,bool>();

  foreach(var sample in new[]{new Entry("greakmemoriesofazur:1","Greak Co-op Local and Parsec","greakmemoriesofazur",1),
   new Entry("skyrimspecialedition:17004","Immersive College of Winterhold","skyrimspecialedition",17004)})
  {
   library.Add(sample);
   await core.ExecuteScriptAsync("showModFromLibrary("+JsonSerializer.Serialize(sample,json)+")");
   var tabs=sample.modId==1?new[]{("activity","Author's activity","Mod page activity")}:
    new[]{("posts","Comments",""),("bugs","Bug reports",""),("images","Author images","User images"),("videos","Author videos","User videos")};
   foreach(var (tab,first,second) in tabs)
   {
    await core.ExecuteScriptAsync("document.getElementById('mod-tab-"+tab+"').click()");
    bool found=false;string info="";
    for(int i=0;i<42&&!found;i++)
    {
     await Task.Delay(350);
     if(siteReader?.Visible!=true)continue;
     var snapshot=await siteReader.QaBody();
     info=snapshot;
     found=snapshot.Contains(first,StringComparison.OrdinalIgnoreCase)&&snapshot.Contains(second,StringComparison.OrdinalIgnoreCase);
    }
    checks[tab+"Content"]=found;
    checks[tab+"SameWindow"]=siteReader?.Parent==this&&Application.OpenForms.Count==1;
    checks[tab+"Bounds"]=siteReader?.Bounds.Width>=400&&siteReader.Bounds.Height>=150&&ClientRectangle.Contains(siteReader.Bounds);
    checks[tab+"SiteHeaderHidden"]=info.Replace("\\","").Contains("\"embedded\":true",StringComparison.Ordinal);
   }
   await core.ExecuteScriptAsync("document.getElementById('dialog').close()");
   await Task.Delay(150);
   checks["closed"+sample.modId]=siteReader?.Visible==false;
  }
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-inline.json"),JsonSerializer.Serialize(new{checks}));
 }
 void ReaderStatus(string message,bool loaded)
 {
  if(inlineReaderId is not string id)return;

  Send(new{type="inlineReaderStatus",id,message,loaded});
 }

 void HideNexusReader(bool clear=true)
 {
  if(siteReader is not null)siteReader.Visible=false;
  if(!clear)return;
  inlineReaderId=null;
  siteReader?.Deactivate();
 }
}
static class NexusReaderRoutes
{
 public static readonly (string Key,string Label)[] Tabs=
 [
  ("description","Описание"),("images","Изображения"),("videos","Видео"),("articles","Статьи"),
  ("docs","Документация"),("posts","Комментарии"),("forum","Форум"),
  ("bugs","Баги"),("logs","Активность"),("stats","Статистика")
 ];

 public static bool IsTab(string tab)=>Tabs.Any(t=>t.Key==tab);
 public static Uri Section(string game,int id,string tab)=>new(
  "https://www.nexusmods.com/"+Uri.EscapeDataString(game)+"/mods/"+id.ToString(CultureInfo.InvariantCulture)+
  "?tab="+(IsTab(tab)?tab:"description"));

 static bool Secure(Uri u)=>u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0;
 static readonly HashSet<string> deniedKeys=new(StringComparer.OrdinalIgnoreCase)
 {
  "file_id","nmm","download","action","do","csrfKey","token","enable","unsubscribe","report","delete","edit","reply","submit"
 };
 static string Key(string part)=>Uri.UnescapeDataString(part.Split('=',2)[0]);
 public static string? TabOf(Uri uri)
 {
  foreach(var part in uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
  {
   var pieces=part.Split('=',2);
   if(pieces.Length==2&&Key(part)=="tab")return Uri.UnescapeDataString(pieces[1]);
  }
  return null;
 }

 public static bool AllowsPage(Uri u,Uri section)
 {
  if(!Secure(u))return false;
  if(u.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries).Any(p=>deniedKeys.Contains(Key(p))))
   return false;
  if(u.IdnHost=="staticdelivery.nexusmods.com")
   return System.Text.RegularExpressions.Regex.IsMatch(u.AbsolutePath,@"^/mods/[0-9]+/images/[0-9]+(?:/[a-zA-Z0-9_.-]+)*\.(?:jpg|jpeg|png|gif|webp|avif)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  if(u.IdnHost=="forums.nexusmods.com")
   return u.AbsolutePath.StartsWith("/topic/",StringComparison.Ordinal)||
          u.AbsolutePath.StartsWith("/index.php?/topic/",StringComparison.Ordinal)||
          u.AbsolutePath=="/index.php" && u.Query.StartsWith("?/topic/",StringComparison.Ordinal);
  if(u.IdnHost is not ("nexusmods.com" or "www.nexusmods.com"))return false;
  if(u.AbsolutePath.TrimEnd('/')==section.AbsolutePath)
   return TabOf(u) is not string tab || IsTab(tab);
  var prefix=section.AbsolutePath[..section.AbsolutePath.IndexOf("/mods/",StringComparison.Ordinal)];
  foreach(var type in new[]{"/images/","/videos/","/articles/"})
   if(u.AbsolutePath.StartsWith(prefix+type,StringComparison.Ordinal))
   {
    var id=u.AbsolutePath[(prefix.Length+type.Length)..].TrimEnd('/');
    return id.Length>0&&id.All(char.IsAsciiDigit);
   }
  return false;
 }

 public static bool AllowsFrame(string uri)
 {
  if(uri=="about:blank"||uri=="about:srcdoc")return true;
  if(!Uri.TryCreate(uri,UriKind.Absolute,out var u)||!Secure(u))return false;
  return u.IdnHost switch
  {
   "www.nexusmods.com" or "nexusmods.com" => true,
   "challenges.cloudflare.com" => true,
   "www.youtube.com" or "www.youtube-nocookie.com" => u.AbsolutePath.StartsWith("/embed/",StringComparison.Ordinal),
   "player.vimeo.com" => u.AbsolutePath.StartsWith("/video/",StringComparison.Ordinal),
   _=>false
  };
 }

 public static bool IsLogin(Uri uri)=>Secure(uri)&&uri.IdnHost is "users.nexusmods.com" or "account.nexusmods.com";
}

sealed class NexusSiteReader : Panel
{
 readonly WebView2 web=new(){Dock=DockStyle.Fill};
 readonly Action<string,bool> report;

 readonly string folder;
 readonly System.Windows.Forms.Timer statusTimer=new(){Interval=2200};
 Uri? section;
 bool ready;
 bool initializing;
 bool permanentError;
 bool closed;
 ulong navigationId;
 int checks;
 bool checking;
 bool loaded;

 public NexusSiteReader(string cacheFolder,Action<string,bool> status)
 {
  folder=cacheFolder;report=status;
  Visible=false;BackColor=Color.FromArgb(22,22,24);
  web.DefaultBackgroundColor=BackColor;web.AllowExternalDrop=false;web.Visible=false;
  Controls.Add(web);
  statusTimer.Tick+=async (_,_)=>await DetectPageIssue();
  Disposed+=(_,_)=>{closed=true;statusTimer.Stop();statusTimer.Dispose();};
 }

 public void SelectMod(Entry mod,string tab)
 {
  section=NexusReaderRoutes.Section(mod.game,mod.modId,tab);
  loaded=false;web.Visible=false;navigationId=0;statusTimer.Stop();
  if(ready)web.CoreWebView2.Navigate(section.AbsoluteUri);
  else if(!permanentError)
  {
   Message("Подключаем просмотр Nexus Mods…");
   if(!initializing){initializing=true;_ = InitializeView();}
  }
  else Message("Не удалось запустить просмотр Nexus.");
 }

 public void Deactivate()
 {
  section=null;loaded=false;navigationId=0;statusTimer.Stop();
  web.Visible=false;
  if(ready)web.CoreWebView2.Stop();
 }

 void Message(string value)=>report(value,loaded);
 async Task InitializeView()
 {
  try
  {
   var env=await CoreWebView2Environment.CreateAsync(null,folder).WaitAsync(TimeSpan.FromSeconds(20));
   if(closed)return;
   var options=env.CreateCoreWebView2ControllerOptions();
   options.IsInPrivateModeEnabled=true;
   await web.EnsureCoreWebView2Async(env,options).WaitAsync(TimeSpan.FromSeconds(20));
   if(closed)return;
   var core=web.CoreWebView2;
   core.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Dark;
   core.Settings.AreHostObjectsAllowed=false;
   core.Settings.IsWebMessageEnabled=false;
   core.Settings.AreDevToolsEnabled=false;
   core.Settings.AreDefaultScriptDialogsEnabled=false;
   core.Settings.IsPasswordAutosaveEnabled=false;
   core.Settings.IsGeneralAutofillEnabled=false;
   core.Settings.AreBrowserAcceleratorKeysEnabled=false;
   core.Settings.AreDefaultContextMenusEnabled=false;
   core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
   core.ServerCertificateErrorDetected+=(_,e)=>e.Action=CoreWebView2ServerCertificateErrorAction.Cancel;
   core.BasicAuthenticationRequested+=(_,e)=>e.Cancel=true;
   core.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
   core.DownloadStarting+=(_,e)=>{e.Handled=true;e.Cancel=true;Message("Загрузка доступна через вкладку файлов в Nexus Deck.");};
   core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
   core.WebResourceRequested+=(_,e)=>
   {
    if(e.Request.Method is "GET" or "HEAD" or "OPTIONS")return;
    if(Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.IsDefaultPort&&
       ((u.IdnHost is "www.nexusmods.com" or "nexusmods.com" or "challenges.cloudflare.com")&&
         u.AbsolutePath.StartsWith("/cdn-cgi/challenge-platform/",StringComparison.Ordinal) ||
        (u.IdnHost is "www.youtube.com" or "www.youtube-nocookie.com")&&
         u.AbsolutePath=="/youtubei/v1/player"))return;
    e.Response=env.CreateWebResourceResponse(null,405,"Method Not Allowed","Cache-Control: no-store\r\n");
   };
   core.FrameNavigationStarting+=(_,e)=>e.Cancel=!NexusReaderRoutes.AllowsFrame(e.Uri);
   core.NavigationStarting+=(_,e)=>
   {
    if(section is null||!Uri.TryCreate(e.Uri,UriKind.Absolute,out var u)||!NexusReaderRoutes.AllowsPage(u,section))
    {
     e.Cancel=true;
     Message(Uri.TryCreate(e.Uri,UriKind.Absolute,out var blocked)&&NexusReaderRoutes.IsLogin(blocked)?
      "Для этого действия нужен вход. Открой раздел на Nexus.":
      "Эта ссылка доступна только на сайте Nexus Mods.");
     return;
    }
    navigationId=e.NavigationId;statusTimer.Stop();
    Message("Загружаем раздел Nexus Mods…");
   };
   core.NewWindowRequested+=(_,e)=>
   {
    e.Handled=true;
    if(section is not null&&Uri.TryCreate(e.Uri,UriKind.Absolute,out var u)&&NexusReaderRoutes.AllowsPage(u,section))
     core.Navigate(u.AbsoluteUri);
    else Message("Эта ссылка доступна только на сайте Nexus Mods.");
   };
   core.NavigationCompleted+=async (_,e)=>
   {
    if(section is null||e.NavigationId!=navigationId)return;
    if(!e.IsSuccess||e.HttpStatusCode>=400)
    {
     loaded=false;web.Visible=false;
     Message(e.HttpStatusCode is 401 or 403?"Nexus не открыл этот раздел для гостя. Попробуй на сайте.":
      e.HttpStatusCode==404?"Раздел не найден или отключён автором.":"Не удалось загрузить раздел. Обнови или открой на Nexus.");
     return;
    }
    if(Uri.TryCreate(core.Source,UriKind.Absolute,out var page)&&page.IdnHost is "nexusmods.com" or "www.nexusmods.com")
    {
     try
     {
      await core.ExecuteScriptAsync("""
       (() => {
        const panel=document.querySelector('.tabcontent-mod-page');
        if(!panel||document.getElementById('nd-embedded-layout'))return;
        const style=document.createElement('style');style.id='nd-embedded-layout';
        style.textContent=
          'header#head,header#mobile-head,footer#rj-footer,#featured,'+
          '#section.modpage .info-details,#section.modpage .tabs > ul,'+
          '#section.modpage .tabs > .tabnav{display:none!important}'+
          '.tabcontent-mod-page{margin-top:0!important}'+
          '.tabcontent-mod-page > .container{max-width:100%;box-sizing:border-box}';
        document.head.append(style);
        panel.scrollIntoView({block:'start'});
       })()
       """);
     }catch(Exception){}
    }
    if(closed||section is null||e.NavigationId!=navigationId)return;
    loaded=true;web.Visible=true;Message("");
    checks=0;statusTimer.Start();_ = DetectPageIssue();
   };
   ready=true;
   if(section is not null)core.Navigate(section.AbsoluteUri);
  }
  catch(Exception)
  {
   if(closed)return;
   permanentError=true;Message("WebView2 не запустился. Этот раздел можно открыть на Nexus.");
  }

 }

 internal async Task<string> QaBody()
 {
  if(!loaded||web.CoreWebView2 is null)return "";
  try{return await web.CoreWebView2.ExecuteScriptAsync("""
    (()=>JSON.stringify({
      embedded: !!document.querySelector('#nd-embedded-layout')&&
        [...document.querySelectorAll('header#head,header#mobile-head')].every(e=>getComputedStyle(e).display==='none'),
      content:document.body?.innerText?.slice(0,28000)
    }))()
    """);}catch{return "";}
 }
 async Task DetectPageIssue()
 {
  if(checking || closed)return;
  if(++checks>8){statusTimer.Stop();return;}
  checking=true;
  var attempt=navigationId;
  try
  {
   var result=await web.CoreWebView2.ExecuteScriptAsync("""
    (() => {
     const title=document.title;
     const h=[...document.querySelectorAll('h1,h2')].filter(e=>e.getClientRects().length).slice(0,8).map(e=>e.innerText.trim());
     if (/^(just a moment|attention required|access denied)/i.test(title) || h.some(s=>/^(checking your browser|verify you are human)$/i.test(s))) return 'challenge';
     if (h.some(s=>/^(you must log in|please log in to view|log in to [a-z]+ this|sign in to view|adult content)/i.test(s))) return 'login';
     if (h.some(s=>/^(page not found|mod not found|mod hidden|this mod has been hidden)$/i.test(s))) return 'missing';
     const root = location.pathname.replace(/\/$/,'');
     if (/\/mods\/\d+$/.test(root)) {
      const expected = new URLSearchParams(location.search).get('tab');
      const available = new Set([...document.querySelectorAll('a[href]')].map(a=> {
       const u=new URL(a.href,location.href);
       return u.origin===location.origin && u.pathname.replace(/\/$/,'')===root ? u.searchParams.get('tab') : null;
      }).filter(Boolean));
      if(expected && available.size>=4 && !available.has(expected)) return 'unsupported';
     }
     return '';
    })()
    """);
   if(closed||attempt!=navigationId)return;
   if(result is "\"challenge\"")Message("Nexus запрашивает проверку браузера. Если страница не откроется, используй «На Nexus».");
   else if(result is "\"login\"")Message("Nexus ограничивает просмотр этого раздела. Открой на Nexus и войди.");
   else if(result is "\"missing\"")Message("Nexus сообщает, что мод скрыт или страница не найдена.");
   else if(result is "\"unsupported\"")Message("Этот раздел не включён для мода. Его доступность можно проверить на Nexus.");
  }
  catch(Exception){}
  finally{checking=false;}
 }
}
