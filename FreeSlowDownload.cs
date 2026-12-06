using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Deck {
 const string SlowScript="slow-download.js";
 string LoadSlowScript()=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"ui",SlowScript));
 static bool IsNexusFilePage(Uri url,Entry mod,int fileId){
  if(url.Scheme!="https"||url.Host!="www.nexusmods.com"||!url.IsDefaultPort||url.UserInfo.Length!=0)return false;
  string raw=url.AbsolutePath.TrimEnd('/');
  if(raw!=$"/{mod.game}/mods/{mod.modId}"&&raw!=$"/games/{mod.game}/mods/{mod.modId}")return false;
  return System.Web.HttpUtility.ParseQueryString(url.Query)["file_id"]==fileId.ToString();
 }
 async Task DownloadStandardFree(Entry mod,int fileId,Transfer job,CancellationToken cancel){
  var dir=TargetFolder();
  Directory.CreateDirectory(dir);
  var temp=Path.Combine(dir,"."+job.Id+".part");
  using var hidden=new WebView2{Bounds=new Rectangle(0,0,Math.Max(900,ClientSize.Width),Math.Max(650,ClientSize.Height))};
  CoreWebView2DownloadOperation? operation=null;
  var finished=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
  bool allowedClick=false,clicked=false, started=false;
  try{
   Controls.Add(hidden);hidden.SendToBack();
   var env=await CoreWebView2Environment.CreateAsync(null,FileAt("nexus-session")).WaitAsync(TimeSpan.FromSeconds(15),cancel);
   await hidden.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(15),cancel);
   var web=hidden.CoreWebView2;
   web.Settings.IsWebMessageEnabled=false;
   web.Settings.AreHostObjectsAllowed=false;
   web.Settings.AreDevToolsEnabled=false;
   web.Settings.AreDefaultContextMenusEnabled=false;
   web.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
   web.NewWindowRequested+=(_,e)=>e.Handled=true;
   web.NavigationStarting+=(_,e)=>{
    if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out var next)||!CdnAllowed(next)){
     e.Cancel=true;
     if(!started)finished.TrySetException(new InvalidOperationException("Сайт запросил внешний вход. Открой «Импорт истории» и войди в Nexus внутри Deck."));
    }
   };
   web.NavigationCompleted+=(_,e)=>{
    allowedClick=e.IsSuccess&&e.HttpStatusCode is >=200 and <400;
    if(!allowedClick&&!clicked&&!started)finished.TrySetException(new InvalidOperationException("Nexus не открыл страницу в Deck. Проверь вход через «Импорт истории»."));
   };
   web.DownloadStarting+=(_,e)=>{
    e.Handled=true;
    if(!clicked||started||!Uri.TryCreate(e.DownloadOperation.Uri,UriKind.Absolute,out var u)||!CdnAllowed(u)){e.Cancel=true;return;}
    started=true;operation=e.DownloadOperation;
    string name=SafeArchiveName(Path.GetFileName(e.ResultFilePath),job.Name+(job.Version.Length>0?" "+job.Version:""));
    e.ResultFilePath=temp;
    job.Status="active";job.Message="Обычная загрузка Nexus";if(operation.TotalBytesToReceive is ulong total&&total<=long.MaxValue)job.Expected=(long)total;
    BroadcastDownloads();
    operation.BytesReceivedChanged+=(_,_)=>{job.Loaded=operation.BytesReceived;if(!IsDisposed)BroadcastDownloads();};
    void Report(){
     if(operation.State==CoreWebView2DownloadState.Completed)finished.TrySetResult(name);
     if(operation.State==CoreWebView2DownloadState.Interrupted)finished.TrySetException(new InvalidOperationException("Nexus прервал загрузку: "+operation.InterruptReason+"."));
    }
    operation.StateChanged+=(_,_)=>Report();Report();
   };
   using var budget=CancellationTokenSource.CreateLinkedTokenSource(cancel);
   budget.CancelAfter(TimeSpan.FromSeconds(50));
   web.Navigate($"https://www.nexusmods.com/{mod.game}/mods/{mod.modId}?tab=files&file_id={fileId}");
   var script=LoadSlowScript();
   job.Message="Открываю страницу файла в фоновом режиме.";BroadcastDownloads();
   while(!started&&!finished.Task.IsCompleted){
    await Task.Delay(350,budget.Token);
    if(!allowedClick||clicked||!Uri.TryCreate(web.Source,UriKind.Absolute,out var page))continue;
    if(page.Host=="users.nexusmods.com")throw new InvalidOperationException("Войди в Nexus через «Импорт истории». Вход в Firefox не переносится в Deck.");
    if(!IsNexusFilePage(page,mod,fileId))continue;
    // The usual page handler fires the normal Free download and its normal timer. Never alter it.
    clicked=true;
    var state=await web.ExecuteScriptAsync(script).WaitAsync(budget.Token);
    if(state=="\"challenge\""||state=="\"login\"")throw new InvalidOperationException("Nexus просит войти или пройти проверку. Открой «Импорт истории» и повтори.");
    clicked=state is "\"clicked\"" or "\"already\"";
    if(clicked){job.Message="Выбран Slow Download. Жду штатный таймер Nexus.";BroadcastDownloads();}
   }
   var filename=await finished.Task.WaitAsync(started?cancel:budget.Token);
   if(!File.Exists(temp)||new FileInfo(temp).Length<=0)throw new IOException("Скачанный файл пуст.");
   string path=Path.Combine(dir,filename);
   for(int suffix=2;File.Exists(path);suffix++)path=Path.Combine(dir,$"{Path.GetFileNameWithoutExtension(filename)} ({suffix}){Path.GetExtension(filename)}");
   File.Move(temp,path);job.Status="complete";job.Message=Path.GetFileName(path);Notice("Скачано: "+job.Message);
  }catch(OperationCanceledException) when(!cancel.IsCancellationRequested){
   throw new InvalidOperationException("Nexus не начал скачивание. Если нужно, войди через «Импорт истории». Можно использовать NXM-ссылку.");
  }finally{
   if(operation?.State==CoreWebView2DownloadState.InProgress)operation.Cancel();
   if(File.Exists(temp))try{File.Delete(temp);}catch{}
  }
 }
}
