using System.Text.Json;

sealed record TrackedGame(string domain,int count);
sealed partial class Deck {
 async Task<TrackedGame[]> GetTrackedGames(string account){
  var data=await Request(ApiRoot+"user/tracked_mods.json",account);
  if(data.ValueKind!=JsonValueKind.Array)throw new InvalidOperationException("Unexpected tracked list");
  var groups=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
  foreach(var row in data.EnumerateArray()){
   var game=new[]{S(row,"domain_name"),S(row,"game_domain"),S(row,"game_domain_name")}.FirstOrDefault(ValidGame);
   string id=S(row,"mod_id");
   if(game is null||!IsCatalogId(id))continue;
   if(!groups.TryGetValue(game,out var ids))groups[game]=ids=new(StringComparer.Ordinal);
   ids.Add(id);
  }
  if(groups.Count==0&&data.GetArrayLength()>0)throw new InvalidOperationException("Unrecognized tracked entries");
  return groups.Select(v=>new TrackedGame(v.Key,v.Value.Count)).ToArray();
 }
 async Task SendTrackedGames(string id){
  string account=key;
  if(account.Length==0){Send(new{type="trackedGames",id,connect=true});return;}
  try{
   var rows=await GetTrackedGames(account);
   if(account==key)Send(new{type="trackedGames",id,rows});
  }catch{
   if(account==key)Send(new{type="trackedGames",id,error=true});
  }
 }
 async Task VerifyTrackedGames(){
  int games=0,mods=0;string status="no-key";
  if(key.Length>0)try{
   var rows=await GetTrackedGames(key);
   games=rows.Length;mods=rows.Sum(x=>x.count);status="ok";
  }catch(Exception e){status=e is HttpRequestException http?"http-"+http.StatusCode:e.GetType().Name;}
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-tracked-games.json"),JsonSerializer.Serialize(new{status,games,mods}));
 }
}
