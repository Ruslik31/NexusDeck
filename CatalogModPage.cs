using System.Text.Json;

sealed record ModDownloadMark(string kind,string? downloaded=null);
sealed record LocalModReceipt(string downloaded,int fileId,bool main,string version);
sealed partial class Deck {
 const string ReceiptFile="catalog-downloads.json";
 Dictionary<string,LocalModReceipt> catalogReceipts=new();
 readonly Dictionary<string,ModDownloadMark> viewerMarks=new();
 readonly HashSet<string> latestPending=new();
 bool CatalogQa=>args.Contains("--qa-catalog");
 static bool IsCatalogId(string id)=>id.Length is >0 and <=22&&id.All(char.IsAsciiDigit);
 static bool HasDate(string? value)=>DateTimeOffset.TryParse(value,out _);
 ModDownloadMark MarkFor(Entry mod){
  var fromLibrary=library.FirstOrDefault(x=>x.uid==mod.uid);
  if(viewerMarks.TryGetValue(mod.uid,out var account)){
   var baseline=fromLibrary?.downloaded??mod.downloaded;
   if(DateTimeOffset.TryParse(account.downloaded,out var server)&&
      (!DateTimeOffset.TryParse(baseline,out var known)||server>=known)&&
      (!catalogReceipts.TryGetValue(mod.uid,out var cached)||!DateTimeOffset.TryParse(cached.downloaded,out var receiptDate)||server>=receiptDate))return account;
   if(account.kind=="none"&&fromLibrary is null&&!HasDate(baseline)&&!catalogReceipts.ContainsKey(mod.uid))return account;
  }
  if(catalogReceipts.TryGetValue(mod.uid,out var receipt)&&
     (!DateTimeOffset.TryParse(fromLibrary?.downloaded,out var previous)||(DateTimeOffset.TryParse(receipt.downloaded,out var localDate)&&localDate>previous))){
   bool? updated=DateTimeOffset.TryParse(mod.updated,out var updatedAt)&&DateTimeOffset.TryParse(receipt.downloaded,out var done)?updatedAt>done:null;
   return new(updated==true?"update":"downloaded",receipt.downloaded);
  }
  var date=fromLibrary?.downloaded??mod.downloaded;
  if(fromLibrary is not null||HasDate(date))
   return new((fromLibrary?.changed??mod.changed)==true?"update":"downloaded",HasDate(date)?date:null);
  return new("unknown");
 }
 async Task ReadViewerMarks(IEnumerable<string> all,CancellationToken cancel=default,bool broadcast=true){
  var account=key;
  var uids=all.Where(IsCatalogId).Distinct().Take(48).ToArray();
  if(account.Length==0||uids.Length==0)return;
  try{
   const string q="query DeckViewer($uids:[ID!]!,$count:Int){modsByUid(uids:$uids,count:$count){nodes{uid viewerDownloaded viewerUpdateAvailable}}}";
   var res=await Request(CatalogApi,account,new{query=q,variables=new{uids,count=uids.Length}},cancel);
   if(cancel.IsCancellationRequested||account!=key||Child(res,"errors").ValueKind==JsonValueKind.Array)return;
   var result=new Dictionary<string,ModDownloadMark>();
   foreach(var row in ArrayOf(Child(Child(Child(res,"data"),"modsByUid"),"nodes"))){
    string id=S(row,"uid"),downloaded=S(row,"viewerDownloaded");
    if(!uids.Contains(id))continue;
    var updated=Child(row,"viewerUpdateAvailable");
    if(HasDate(downloaded))result[id]=new(updated.ValueKind==JsonValueKind.True?"update":"downloaded",downloaded);
    else if(Child(row,"viewerDownloaded").ValueKind==JsonValueKind.Null)result[id]=new("none");
   }
   if(viewerMarks.Count>2500)viewerMarks.Clear();
   foreach(var (id,mark) in result)viewerMarks[id]=mark;
   if(broadcast&&result.Count>0)Send(new{type="catalogMarks",rows=result.ToDictionary(x=>x.Key,x=>FindMod(x.Key) is Entry mod?MarkFor(mod):x.Value)});
  }catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
  catch{/* Catalog remains usable with imported history when the account lookup fails. */}
 }
 void RecordCatalogReceipt(Entry mod,NexusFile file){
  var receipt=new LocalModReceipt(DateTimeOffset.UtcNow.ToString("O"),file.id,file.category=="MAIN",file.version);
  catalogReceipts[mod.uid]=receipt;viewerMarks.Remove(mod.uid);
  try{Save(ReceiptFile,catalogReceipts);}catch{/* File download has already succeeded. */}
  AttachCompletedDownload(mod,file,receipt);
  if(!IsCatalogId(mod.uid))Send(new{type="catalogMarks",rows=new Dictionary<string,ModDownloadMark>{{mod.uid,new("downloaded",receipt.downloaded)}}});
  Send(new{type="refreshVisible",afterDownload=true});
 }
 async Task SendCatalogFiles(string uid,string id){
  var mod=FindMod(uid);
  if(mod is null)return;
  try{Send(new{type="catalogFiles",id,uid,data=await GetFiles(mod)});}
  catch{Send(new{type="catalogFiles",id,uid,error=true});}
 }
 async Task DownloadLatestCatalog(string uid,string id){
  if(!latestPending.Add(uid))return;
  try{
   var mod=FindMod(uid);
   if(mod is null){Send(new{type="latestDone",id,uid,error=L("Не удалось найти мод в каталоге.")});return;}
   if(key.Length==0&&!CatalogQa){Send(new{type="latestDone",id,uid,error=L("Для фоновой загрузки подключи Nexus в настройках.")});return;}
   var picker=await GetFiles(mod);
   var latest=picker.files.FirstOrDefault(f=>f.category=="MAIN");
   if(latest is null){Send(new{type="latestDone",id,uid,choose=true,error=L("У мода нет основного файла. Выбери нужный в «Загрузках».")});return;}
   if(transfers.Any(t=>t.ModUid==uid&&t.FileId==latest.id&&t.Status is "queued" or "link" or "active")){
    Send(new{type="latestDone",id,uid,error=L("Этот файл уже в очереди.")});return;
   }
   if(CatalogQa){Send(new{type="latestDone",id,uid,qa=true,fileId=latest.id,version=latest.version});return;}
   if(transfers.Count(x=>x.Status is "queued" or "link" or "active")>=8){Send(new{type="latestDone",id,uid,error=L("Очередь уже заполнена.")});return;}
   var work=StartBackground(uid,latest.id,"");
   Send(new{type="latestDone",id,uid,version=latest.version});
   await work;
  }catch{Send(new{type="latestDone",id,uid,error=L("Не удалось получить последнюю версию. Попробуй выбрать файл вручную.")});}
  finally{latestPending.Remove(uid);}
 }
}
