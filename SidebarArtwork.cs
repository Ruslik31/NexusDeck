using System.Text.Json;

sealed partial class Deck {
 async Task SidebarArtwork(string value){
  if(value.Length>1800)return;
  var domains=value.Split(',').Where(ValidGame).Distinct(StringComparer.Ordinal).Take(20).ToArray();
  if(domains.Length==0)return;
  try{
   var vars=domains.Select((value,i)=>(value,key:"d"+i)).ToDictionary(x=>x.key,x=>x.value,StringComparer.Ordinal);
   var keys=vars.Keys.ToArray();
   var args=string.Join(",",keys.Select(k=>"$"+k+":String"));
   var fields=string.Join(" ",keys.Select(k=>k+":game(domainName:$"+k+"){id domainName name artworkSchema}"));
   var query="query DeckSidebar("+args+"){gameArtwork{schemaV1{tile} schemaV2{thumbnail}} "+fields+"}";
   var reply=await Request(CatalogApi,"",new{query,variables=vars});
   var data=Child(reply,"data");
   var definition=Child(data,"gameArtwork");
   var thumb=S(Child(definition,"schemaV2"),"thumbnail");
   var tile=S(Child(definition,"schemaV1"),"tile");
   var result=new List<object>();
   for(int i=0;i<keys.Length;i++){
    var game=Child(data,keys[i]);
    if(!int.TryParse(S(game,"id"),out var id)||id<=0||S(game,"domainName")!=domains[i])continue;
    var primary=(S(game,"artworkSchema")=="V2"?thumb:tile).Replace("{gameId}",id.ToString());
    var fallback=tile.Replace("{gameId}",id.ToString());
    result.Add(new{game=domains[i],name=S(game,"name"),primary,fallback});
   }
   Send(new{type="sidebarArtwork",rows=result});
  }catch{/* Keep the initials when Nexus artwork is unavailable. */}
 }
}
