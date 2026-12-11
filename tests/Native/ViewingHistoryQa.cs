using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyViewingHistory()
    {
        var core = main.CoreWebView2;
        var report = await core.ExecuteScriptAsync(
            """
            (() => {
             const checks={};
             const historyPanel=$('viewHistory');
             const card=(uid,modId,game,name,author)=>({uid,modId,game,name,author});
             const sky=card('912345678',12345678,'skyrimspecialedition','QA SkyUI','Nexus Author');
             const cyber=card('923456',23456,'cyberpunk2077','QA Archive Helper','Other Author');
             const old=new Date(2026,0,9,12);
             const recent=new Date(2026,0,10,12);
             const rows=()=>[...document.querySelectorAll('.view-history-row')];
             const filter=(id,value)=>{const e=$(id);e.value=value;e.dispatchEvent(new Event('input',{bubbles:true}));};
             clearViewingHistory();
             localStorage.setItem('qaUnrelatedDownloadData','preserve');
             document.querySelector('#nav button[data-view="history"]').click();
             checks.navigation=!historyPanel.hidden&&$('cards').closest('section').hidden&&$('catalog').hidden;
             checks.empty=rows().length===0&&!!historyPanel.querySelector('.empty');
             // UI entry point used by both catalog and library.
             showCatalogDetails({mod:sky,gameName:'Skyrim',mark:{kind:'none'}});
             checks.realCardOpening=viewingRows.length===1&&viewingRows[0].mod.uid===sky.uid;
             $('dialog').close();
             clearViewingHistory();
             recordViewingHistory(sky,{kind:'none'},'Skyrim',old);
             recordViewingHistory(cyber,{kind:'downloaded'},'Cyberpunk 2077',old);
             recordViewingHistory({...sky,uid:'skyrimspecialedition:12345678'},{kind:'none'},'Skyrim',recent);
             checks.deduplicates=rows().length===2&&viewingRows[0].openedAt===recent.toISOString();
             viewingRows=[];
             viewingRows=readViewingHistory();
             checks.persists=viewingRows.length===2&&viewingRows[0].openedAt===recent.toISOString();
             renderViewingHistory();
             filter('viewHistorySearch','nexus author');
             checks.search=rows().length===1&&rows()[0].textContent.includes('QA SkyUI');
             $('viewHistoryReset').click();
             const picker=$('viewHistoryGame');picker.value='cyberpunk2077';picker.dispatchEvent(new Event('change'));
             checks.game=rows().length===1&&rows()[0].textContent.includes('QA Archive Helper');
             $('viewHistoryReset').click();
             filter('viewHistoryKind','downloaded');
             checks.status=rows().length===1&&rows()[0].textContent.includes('QA Archive Helper');
             $('viewHistoryReset').click();
             filter('viewHistoryFrom','2026-01-10');filter('viewHistoryTo','2026-01-10');
             checks.date=rows().length===1&&rows()[0].textContent.includes('QA SkyUI')&&!!rows()[0].querySelector('time')?.dateTime;
             $('viewHistoryReset').click();
             updateViewingHistoryMarks({'skyrimspecialedition:12345678':{kind:'update'}});
             filter('viewHistoryKind','update');
             checks.asyncStatus=rows().length===1&&readViewingHistory()[0].mark.kind==='update';
             $('viewHistoryReset').click();
             checks.longAlias=readViewingHistory()[0].mod.uid==='skyrimspecialedition:12345678';
             const show=showModFromLibrary;
             let reopened;
             showModFromLibrary=m=>reopened=m;
             try{rows()[0].querySelector('.name').click();}
             finally{showModFromLibrary=show;}
             checks.reopens=!!reopened&&reopened.modId===sky.modId;
             $('viewHistoryClear').click();
             checks.confirmClear=$('dialog').open&&rows().length===2;
             $('modal').querySelector('.primary').click();
             checks.clears=rows().length===0&&localStorage.getItem(viewingHistoryKey)===null&&!$('dialog').open;
             document.querySelector('#nav button[data-view="library"]').click();
             checks.separateStorage=localStorage.getItem('qaUnrelatedDownloadData')==='preserve';
             localStorage.removeItem('qaUnrelatedDownloadData');
             checks.libraryRestored=historyPanel.hidden&&!$('cards').closest('section').hidden;
             return checks;
            })()
            """
        );
        var checks = JsonSerializer.Deserialize<Dictionary<string, bool>>(report) ?? new();
        await core.ExecuteScriptAsync(
            """
            (()=>{selectView('history',true);clearViewingHistory();
             for(const [modId,name] of [[117908,'NPCs Learn to Aim'],[189092,'Helmet Overlays Enhanced Edition']])
              recordViewingHistory({uid:'skyrimspecialedition:'+modId,game:'skyrimspecialedition',modId,name},{kind:'none'},'Skyrim Special Edition');
            })()
            """
        );
        async Task<bool> Is(string js) => (await core.ExecuteScriptAsync(js)) == "true";
        for (int tries = 0; tries < 90; tries++)
        {
            if (await Is("document.querySelectorAll('.view-history-row .has-view-cover img').length===2"))
                break;
            await Task.Delay(150);
        }
        checks["oldRowsLoadRealCovers"] = await Is(
            """
            [...document.querySelectorAll('.view-history-row .art')].length===2&&
            [...document.querySelectorAll('.view-history-row .art')].every(x=>x.querySelector('img')?.naturalWidth>0&&getComputedStyle(x.querySelector('strong')).display==='none')
            """
        );
        checks["recoveredCoversPersist"] = await Is(
            "readViewingHistory().filter(x=>x.mod.image.startsWith('https://')).length===2"
        );
        await core.ExecuteScriptAsync(
            """
            (()=>{const first=viewingRows[0],stored=first.mod.image;
             recordViewingHistory({...first.mod,image:''},first.mark,first.gameName);
             return stored===viewingRows[0].mod.image;
            })()
            """
        );
        checks["retainsCoverOnReopen"] = await Is("viewingRows[0].mod.image.startsWith('https://')");
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-view-history.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
