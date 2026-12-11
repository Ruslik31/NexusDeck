sealed partial class Deck
{
    async Task VerifyGameOrder()
    {
        var core = main.CoreWebView2;
        var result = await core.ExecuteScriptAsync(
            """
            (() => {
             const checked={};
             const set=(el,value)=>{el.value=value;el.dispatchEvent(new Event('change'));};
             const date=days=>new Date(Date.now()-days*86400000).toISOString();
             const make=(game,modId,days)=>({uid:game+':'+modId,game,modId,name:game,downloaded:date(days)});
             const library=[make('skyrimspecialedition',1,60),make('skyrimspecialedition',2,61),make('skyrimspecialedition',3,62),
              make('cyberpunk2077',1,2),make('cyberpunk2077',2,3)];
             state={...state,demo:false,entries:library};
             const rail=()=>document.querySelector('#games [data-domain]')?.dataset.domain;
             const picker=()=>[...$('catGameRows').querySelectorAll('[data-domain]')].find(x=>x.dataset.domain)?.dataset.domain;
             const first=id=>$(id).options[1]?.value;
             view='library';paint();
             checked.recentDefault=rail()==='cyberpunk2077'&&picker()==='cyberpunk2077';
             settings();
             checked.settingsDefault=$('sidebarGameSort').value==='recent';
             set($('sidebarGameSort'),'total');
             checked.sidebarSettings=rail()==='skyrimspecialedition'&&picker()==='skyrimspecialedition';
             checked.storage=JSON.parse(DeckDiskStorage.preferences.getItem('nexusDeck.gameOrder.v1')).sidebar==='total';
             $('dialog').close();
             set($('catGameSort'),'recent');
             checked.libraryOverride=picker()==='cyberpunk2077'&&rail()==='skyrimspecialedition';
             // Catalog remote results deliberately omit the player's games, as on a different server page.
             catStarted=catRendered=true;catGameRows=[{domain:'anothergame',name:'Another Game',count:200}];
             view='catalog';paint();
             checked.catalogPinsPersonalGames=picker()==='skyrimspecialedition'&&!!$('catGameRows').querySelector('[data-domain="anothergame"]');
             catGame='cyberpunk2077';
             drawGamePicker();
             checked.filterRetained=$('catGameRows').querySelector('[data-domain="cyberpunk2077"]').getAttribute('aria-pressed')==='true';
             view='collections';paint();
             checked.collectionInherits=first('ndcGame')==='skyrimspecialedition';
             $('ndcGame').value='skyrimspecialedition';set($('collectionGameSort'),'recent');
             checked.collectionOverride=first('ndcGame')==='cyberpunk2077'&&$('ndcGame').value==='skyrimspecialedition';
             view='history';
             for(const entry of [library[0],library[3]])recordViewingHistory(entry,null,label(entry.game));
             paint();
             checked.historyInherits=first('viewHistoryGame')==='skyrimspecialedition';
             set($('historyGameSort'),'recent');
             checked.historyOverride=first('viewHistoryGame')==='cyberpunk2077'&&rail()==='skyrimspecialedition';
             view='library';paint();
             checked.libraryOverrideKept=$('catGameSort').value==='recent'&&picker()==='cyberpunk2077';
             state={...state,entries:[...library,make('skyrimspecialedition',4,1),make('skyrimspecialedition',5,1),make('skyrimspecialedition',6,1)]};
             paint();
             checked.newDownloadsReorder=picker()==='skyrimspecialedition';
             return checked;
            })()
            """
        );
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-game-order.json"), result);
    }
}
