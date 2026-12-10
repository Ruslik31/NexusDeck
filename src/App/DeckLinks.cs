using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
 static readonly Dictionary<string,string> DeckModTabs=new(StringComparer.OrdinalIgnoreCase)
 {
  ["description"]="desc",["files"]="files",["requirements"]="req",["posts"]="posts",
  ["images"]="images",["videos"]="videos",["docs"]="docs",["articles"]="articles",
  ["bugs"]="bugs",["stats"]="stats",["forum"]="forum",["logs"]="activity",
  ["activity"]="activity",["changelog"]="logs"
 };

 static bool TryDeckModLink(string raw,out string domain,out int modId,out string tab)
 {
  domain="";modId=0;tab="";
  if(raw.Length is 0 or >2100||raw.Any(char.IsControl)||
     !Uri.TryCreate(raw,UriKind.Absolute,out var url)||
     url.Scheme!="https"||!url.IsDefaultPort||url.UserInfo.Length!=0||
     url.IdnHost is not ("www.nexusmods.com" or "nexusmods.com"))
   return false;
  var match=Regex.Match(url.AbsolutePath,@"^/(?:games/)?([a-z0-9][a-z0-9_-]{0,80})/mods/([1-9][0-9]{0,9})/?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(!match.Success||!int.TryParse(match.Groups[2].Value,NumberStyles.None,CultureInfo.InvariantCulture,out modId)||modId<=0)return false;
  domain=match.Groups[1].Value.ToLowerInvariant();
  if(!ValidGame(domain))return false;
  var selector="description";var sawTab=false;
  foreach(var piece in url.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
  {
   var pair=piece.Split('=',2);
   var key=Uri.UnescapeDataString(pair[0]);
   if(Regex.IsMatch(key,@"^utm_[a-z0-9_]+$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)||
      key.Equals("source_placement",StringComparison.OrdinalIgnoreCase))continue;
   if(sawTab||pair.Length!=2||!key.Equals("tab",StringComparison.OrdinalIgnoreCase))return false;
   var value=Uri.UnescapeDataString(pair[1]);
   if(!Regex.IsMatch(value,@"^[a-z]+$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return false;
   selector=value;sawTab=true;
  }
  if(url.Fragment.Length>0)
  {
   if(url.Fragment!="#requirements"||!selector.Equals("description",StringComparison.OrdinalIgnoreCase))return false;
   selector="requirements";
  }
  return DeckModTabs.TryGetValue(selector,out tab!);
 }

 async Task<CatalogCard> FindLinkedCard(string domain,int modId,CancellationToken cancel)
 {
  var cached=catalogCards.Values.FirstOrDefault(c=>c.mod.game==domain&&c.mod.modId==modId);
  if(cached is not null)return cached;
  var known=library.FirstOrDefault(c=>c.game==domain&&c.modId==modId);
  var gameId=await ResolveGameId(known??new Entry("", "",domain,modId),cancel);
  if(gameId.Length==0)throw new InvalidOperationException();
  const string q="query DeckLinkedMod($modId:ID!,$gameId:ID!){mod(modId:$modId,gameId:$gameId){uid modId name author summary thumbnailUrl pictureUrl updatedAt version endorsements downloads category uploader{memberId name avatar modCount} tags{name retired} game{id domainName name}}}";
  var result=await CatalogQuery(q,new{modId=modId.ToString(CultureInfo.InvariantCulture),gameId},"mod",cancel);
  var uid=S(result,"uid");var game=Child(result,"game");
  if(!Regex.IsMatch(uid,@"^\d{1,22}$")||CatNumber(result,"modId")!=modId||!S(game,"domainName").Equals(domain,StringComparison.OrdinalIgnoreCase)||string.IsNullOrWhiteSpace(S(result,"name")))
   throw new InvalidOperationException();
  var cover=S(result,"thumbnailUrl");var full=S(result,"pictureUrl");
  var mod=new Entry(uid,S(result,"name"),domain,modId,S(result,"author"),S(result,"summary"),cover.Length>0?cover:full,
   S(result,"version"),S(result,"updatedAt"),known?.downloaded,known?.changed,(int)Math.Min(int.MaxValue,CatNumber(result,"endorsements")));
  var card=new CatalogCard(mod,S(game,"name"),S(result,"category"),CatNumber(result,"downloads"),gameId,MarkFor(mod),CatalogTags(result),full,ParseModAuthor(Child(result,"uploader")));
  if(catalogCards.Count>=2500&&!catalogCards.ContainsKey(uid))catalogCards.Remove(catalogCards.Keys.First());
  catalogCards[uid]=card;
  return card;
 }

 async Task ResolveDeckLink(JsonElement message)
 {
  var id=S(message,"value");
  if(!Regex.IsMatch(id,@"^deck-link-\d{1,10}$"))return;
  if(!TryDeckModLink(S(message,"url"),out var domain,out var modId,out var tab))
  {
   Send(new{type="deckLinkResolved",id,error=L("This address can only open in a browser.")});return;
  }
  try
  {
   using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(17));
   var card=await FindLinkedCard(domain,modId,timeout.Token);
   Send(new{type="deckLinkResolved",id,card,tab});
  }
  catch
  {
   Send(new{type="deckLinkResolved",id,error=L("Couldn't load this mod in Nexus Deck. You can open it in a browser.")});
  }
 }
 async Task VerifyDeckLinks()
 {
  var core=main.CoreWebView2;
  var checks=new Dictionary<string,bool>();
  async Task<bool> Is(string expression)=>await core.ExecuteScriptAsync(expression)=="true";
  var publicBase="https://www.nexusmods.com/skyrimspecialedition/mods/189092";
  checks["strictHost"]=
   !TryDeckModLink("https://www.nexusmods.com.evil.example/skyrimspecialedition/mods/189092",out _,out _,out _)&&
   !TryDeckModLink("https://www.nexusmods.com@evil.example/skyrimspecialedition/mods/189092",out _,out _,out _)&&
   !TryDeckModLink("https://nexusmods.com:444/skyrimspecialedition/mods/189092",out _,out _,out _);
  checks["noExactDownloadRoutes"]=
   !TryDeckModLink(publicBase+"?tab=files&file_id=1234",out _,out _,out _)&&
   !TryDeckModLink(publicBase+"?tab=forum&thread=1234",out _,out _,out _)&&
   !TryDeckModLink(publicBase+"?tab=posts#comment-1234",out _,out _,out _);
  checks["trackingAndGamesAlias"]=TryDeckModLink("https://www.nexusmods.com/games/skyrimspecialedition/mods/189092?utm_source=abc&tab=files&source_placement=modpage",out _,out _,out var alias)&&alias=="files"&&
   !TryDeckModLink(publicBase+"?utm_source=abc&tab=files&file_id=1234",out _,out _,out _);
  checks["exactTabs"]=TryDeckModLink(publicBase+"?tab=logs",out var domain,out var mid,out var nativeTab)&&
    (domain,mid,nativeTab)==("skyrimspecialedition",189092,"activity")&&
    TryDeckModLink(publicBase+"#requirements",out _,out _,out nativeTab)&&nativeTab=="req";
  await core.ExecuteScriptAsync("offerDeckLink('https://example.com/public')");
  checks["outsideBrowserOnly"]=await Is("document.querySelector('.deck-link-actions').children.length===2&&document.querySelector('.deck-link-state').textContent===t('This link can only open in a browser.')");
  await core.ExecuteScriptAsync("dismissDeckLink(false);offerDeckLink('javascript:alert(1)')");
  checks["unsafeNoChoice"]=await Is("!document.querySelector('.deck-link-panel')");
  await core.ExecuteScriptAsync("offerDeckLink("+JsonSerializer.Serialize(publicBase+"?tab=files")+")");
  checks["offeredBoth"]=await Is("document.querySelector('.deck-link-actions').children.length===3");
  await core.ExecuteScriptAsync("document.querySelector('.deck-link-actions button').click()");
  for(var i=0;i<60;i++)
  {
   await Task.Delay(250);
   if(await Is("document.querySelector('#mod-tab-files')?.getAttribute('aria-selected')==='true'")){checks["realPublicModFilesTab"]=true;break;}
  }
  checks.TryAdd("realPublicModFilesTab",false);
  async Task Paste(string value,bool enter=false)
  {
   await core.ExecuteScriptAsync("(()=>{const input=$('catQuery');input.value="+JsonSerializer.Serialize(value)+
    ";input.dispatchEvent(new Event('input',{bubbles:true}));"+
    (enter?"input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));":"")+"})()");
  }
  async Task<bool> WaitFor(string expression)
  {
   for(var i=0;i<60;i++){if(await Is(expression))return true;await Task.Delay(250);}return false;
  }
  await core.ExecuteScriptAsync("$('dialog').close();selectView('catalog',true)");
  await Paste("SkyUI",true);
  checks["searchBoxOrdinaryText"]=await WaitFor("!catBusy&&!catHasError&&catRows.some(row=>row.mod.name==='SkyUI')");
  await Paste(publicBase+"?unrelated="+new string('a',120)+"&tab=files&file_id=1234#anything");
  checks["searchBoxPastedMod"]=await WaitFor("modSheet?.c.mod.modId===189092&&modSheet?.tab==='files'&&$('catQuery').value==='SkyUI'");
  await core.ExecuteScriptAsync("$('dialog').close()");
  await Paste("https://www.nexusmods.com/users/4613231?tab=user+files&utm_source=copy#mods",true);
  checks["searchBoxPastedAuthor"]=await WaitFor("authorContext?.profile.memberId===4613231&&authorContext?.scope==='published'");
  await core.ExecuteScriptAsync("leaveDeckAuthor()");
  await Paste("nexusmods.com/games/skyrimspecialedition/mods/?utm_source=copy");
  checks["searchBoxPastedGame"]=await WaitFor("catGame==='skyrimspecialedition'&&$('catQuery').value===''&&!catBusy&&!catHasError&&catRows.length>0");
  await Paste("189092",true);
  checks["searchBoxSelectedGameModId"]=await WaitFor("modSheet?.c.mod.modId===189092&&modSheet?.tab==='desc'&&catGame==='skyrimspecialedition'");
  await core.ExecuteScriptAsync("$('dialog').close()");
  await core.ExecuteScriptAsync("(()=>{const input=$('catQuery');const enter=value=>{input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));};enter("+
   JsonSerializer.Serialize(publicBase+"?tab=files")+");enter('SkyUI');})()");
  checks["searchBoxStaleLinkIgnored"]=await WaitFor("!catBusy&&!catHasError&&$('catQuery').value==='SkyUI'&&!$('dialog').open");
  await Task.Delay(500);
  checks["searchBoxStaleLinkIgnored"]&=await Is("!$('dialog').open");

  checks["preservedOneWindow"]=Application.OpenForms.Count==1;
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-deck-links.json"),JsonSerializer.Serialize(checks));
 }
}
