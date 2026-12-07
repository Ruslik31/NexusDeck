using System.Text.Json;

sealed partial class Deck{
 async Task VerifySync(){
  await Task.Delay(250);
  var checks=new Dictionary<string,bool>();
  var known=new Entry("101","Original","skyrimspecialedition",101,downloaded:"2025-03-10T01:00:00Z",changed:true);
  library=[known];
  var next=new Entry("102","Imported","skyrimspecialedition",102);
  checks["mergeAppendsWithoutLosingHistory"]=MergeHistory([next,next,known with{name="Overwrite"},next with{uid="bad"}])==(1,1)&&library.Count==2&&library[0]==known;
  checks["staleApiCannotOverwriteDate"]=ChooseRefreshBaseline(known,"2025-02-01T01:00:00Z","2025-03-07T01:00:00Z",true)==(known.downloaded,false);
  checks["newerApiPreservesServerStatus"]=ChooseRefreshBaseline(known,"2025-04-01T01:00:00Z","2025-04-05T01:00:00Z",false)==("2025-04-01T01:00:00Z",false);
  viewerMarks[known.uid]=new("none");
  checks["knownHistoryBeatsAbsentViewerMark"]=MarkFor(known).kind=="update";
  async Task<JsonElement> Js(string js)=>JsonSerializer.Deserialize<JsonElement>(await main.CoreWebView2.ExecuteScriptAsync(js));
  static void Add(Dictionary<string,bool> output, JsonElement values){
   foreach(var row in values.EnumerateObject())output[row.Name]=row.Value.ValueKind==JsonValueKind.True;
  }
  Add(checks,await Js("""
    (()=>{state={...state,demo:false,connected:true,entries:Array.from({length:42},(_,i)=>({uid:String(1000+i),name:'Тест '+i,game:'skyrimspecialedition',modId:i+1,changed:false}))};
     selectView('library',true);setLayout('list');document.querySelector('#cards [data-uid="1017"]').scrollIntoView();
     const target=document.querySelector('#cards [data-uid="1017"]');
     target.querySelector('button').focus({preventScroll:true});
     const top=target.getBoundingClientRect().top,y=scrollY;
     state.entries.unshift({uid:'999',name:'Скачан только что',game:'skyrimspecialedition',modId:99,downloaded:'2026-01-01'});
     paint(true);
     const now=document.querySelector('#cards [data-uid="1017"]');
     settings();
     const toggles=document.querySelectorAll('.sync-settings input').length===2;
     $('dialog').close();
     return {libraryAnchor:Math.abs(now.getBoundingClientRect().top-top)<2&&scrollY>y,libraryFocus:document.activeElement?.closest('[data-uid]')===now,toggles};
    })()
   """));
  Add(checks,await Js("""
    (()=>{catStarted=true;selectView('catalog',true);catRows=Array.from({length:24},(_,i)=>({mod:{uid:String(2000+i),name:'Мод '+i,game:'skyrimspecialedition',modId:i+1},gameName:'Skyrim',tags:[],downloads:5}));
     catTotal=200;catPage=3;catBusy=false;catHasError=false;drawCatalog();
     const target=document.querySelector('#catCards [data-uid="2012"]');target.scrollIntoView();
     const top=target.getBoundingClientRect().top;
     catRows=[catRows.at(-1),...catRows.slice(0,-1)];drawCatalog(true);
     return {sameCatalogPage:catPage===3&&$('catPagerTop').querySelector('input').value==='4',catalogAnchor:Math.abs(document.querySelector('#catCards [data-uid="2012"]').getBoundingClientRect().top-top)<2};
    })()
   """));
  File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"qa-sync.json"),JsonSerializer.Serialize(checks));
 }
}