using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Deck
{
 NexusSiteReader? siteReader;

 void OpenNexusReader(string uid,string tab)
 {
  var mod=FindMod(uid);
  if(mod is null || mod.modId<=0 || !ValidGame(mod.game) || !NexusReaderRoutes.IsTab(tab))
  {
   Notice("Не удалось открыть раздел Nexus Mods: не найден мод или раздел.");
   return;
  }
  if(siteReader is null || siteReader.IsDisposed)
  {
   siteReader=new NexusSiteReader(FileAt("nexus-reader"),Open);
   siteReader.HandleCreated+=(_,_)=>ApplyDarkCaption(siteReader);
   siteReader.SelectMod(mod,tab);
   siteReader.Show(this);
  }
  else
  {
   siteReader.SelectMod(mod,tab);
   if(siteReader.WindowState==FormWindowState.Minimized)siteReader.WindowState=FormWindowState.Normal;
   siteReader.Activate();
  }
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

sealed class NexusSiteReader : Form
{
 readonly WebView2 web=new(){Dock=DockStyle.Fill};
 readonly Label status=new(){AutoSize=true,Margin=new(12,8,2,6)};
 readonly FlowLayoutPanel strip=new(){Dock=DockStyle.Fill,AutoSize=true,Padding=new(8,4,8,4),WrapContents=true};
 readonly Dictionary<string,Button> tabs=new(StringComparer.Ordinal);
 readonly Action<string> openExternal;
 readonly string folder;
 readonly System.Windows.Forms.Timer statusTimer=new(){Interval=2200};
 Entry? current;
 string selected="description";
 Uri? section;
 Uri? fallback;
 bool ready;
 bool permanentError;
 bool closed;
 ulong navigationId;
 int checks;
 bool checking;

 public NexusSiteReader(string cacheFolder,Action<string> open)
 {
  folder=cacheFolder;openExternal=open;
  StartPosition=FormStartPosition.CenterParent;Size=new(1130,825);MinimumSize=new(690,490);
  ShowInTaskbar=false;BackColor=Color.FromArgb(22,22,24);ForeColor=Color.FromArgb(235,235,237);
  web.DefaultBackgroundColor=BackColor;web.AllowExternalDrop=false;
  var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new(0)};
  layout.RowStyles.Add(new(SizeType.AutoSize));
  layout.RowStyles.Add(new(SizeType.AutoSize));
  layout.RowStyles.Add(new(SizeType.Percent,100));
  var top=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,Padding=new(8,6,8,2),WrapContents=true};
  top.Controls.Add(MakeButton("← Назад",()=>{if(ready&&web.CanGoBack)web.GoBack();}));
  top.Controls.Add(MakeButton("Обновить",()=>{if(ready)SelectTab(selected);else if(!permanentError)Message("Подключаем просмотр Nexus Mods…");}));
  top.Controls.Add(MakeButton("На Nexus ↗",()=>{if((fallback??section) is Uri uri)openExternal(uri.AbsoluteUri);}));
  top.Controls.Add(status);
  foreach(var (key,label) in NexusReaderRoutes.Tabs)
  {
   var button=MakeButton(label,()=>SelectTab(key));tabs.Add(key,button);strip.Controls.Add(button);
  }
  layout.Controls.Add(top,0,0);layout.Controls.Add(strip,0,1);layout.Controls.Add(web,0,2);Controls.Add(layout);
  statusTimer.Tick+=async (_,_)=>await DetectPageIssue();
  Shown+=async (_,_)=>await InitializeView();
  FormClosed+=(_,_)=>{closed=true;statusTimer.Stop();statusTimer.Dispose();};
 }

 Button MakeButton(string label,Action action)
 {
  var b=new Button{Text=label,AutoSize=true,FlatStyle=FlatStyle.Flat,AutoSizeMode=AutoSizeMode.GrowAndShrink,
   UseVisualStyleBackColor=false,BackColor=Color.FromArgb(41,42,46),ForeColor=ForeColor,Padding=new(7,3,7,3)};
  b.FlatAppearance.BorderColor=Color.FromArgb(75,77,82);b.Click+=(_,_)=>action();return b;
 }

 void MarkTab()
 {
  foreach(var item in tabs)item.Value.BackColor=item.Key==selected?Color.FromArgb(54,73,91):Color.FromArgb(41,42,46);
 }

 public void SelectMod(Entry mod,string tab)
 {
  current=mod;Text="Nexus Deck · "+mod.name;
  SelectTab(tab);
 }

 void SelectTab(string tab)
 {
  if(current is null)return;
  selected=tab;section=NexusReaderRoutes.Section(current.game,current.modId,tab);fallback=null;MarkTab();
  if(ready)web.CoreWebView2.Navigate(section.AbsoluteUri);
  else if(!permanentError)Message("Подключаем просмотр Nexus Mods…");
 }

 void Message(string value)=>status.Text=value;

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
    navigationId=e.NavigationId;fallback=null;statusTimer.Stop();
    if(u.AbsolutePath.TrimEnd('/')==section.AbsolutePath&&(NexusReaderRoutes.TabOf(u)??"description") is string tab&&NexusReaderRoutes.IsTab(tab))
    {
     selected=tab;section=NexusReaderRoutes.Section(current!.game,current.modId,tab);MarkTab();
    }
    fallback=u;
    Message("Загружаем раздел Nexus Mods…");
   };
   core.NewWindowRequested+=(_,e)=>
   {
    e.Handled=true;
    if(section is not null&&Uri.TryCreate(e.Uri,UriKind.Absolute,out var u)&&NexusReaderRoutes.AllowsPage(u,section))
     core.Navigate(u.AbsoluteUri);
    else Message("Эта ссылка доступна только на сайте Nexus Mods.");
   };
   core.NavigationCompleted+=(_,e)=>
   {
    if(e.NavigationId!=navigationId)return;
    if(!e.IsSuccess||e.HttpStatusCode>=400)
    {
     Message(e.HttpStatusCode is 401 or 403?"Nexus не открыл этот раздел для гостя. Попробуй на сайте.":
      e.HttpStatusCode==404?"Раздел не найден или отключён автором.":"Не удалось загрузить раздел. Обнови или открой на Nexus.");
     return;
    }
    Message("Гостевой просмотр · для публикации открой на Nexus");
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
