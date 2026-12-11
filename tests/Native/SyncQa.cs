using System.Text.Json;

sealed partial class Deck
{
    async Task VerifySync()
    {
        await Task.Delay(250);
        var checks = new Dictionary<string, bool>();
        var known = new Entry(
            "101",
            "Original",
            "skyrimspecialedition",
            101,
            downloaded: "2025-03-10T01:00:00Z",
            changed: true
        );
        library = [known];
        var next = new Entry("102", "Imported", "skyrimspecialedition", 102);
        checks["mergeAppendsWithoutLosingHistory"] =
            MergeHistory([next, next, known with { name = "Overwrite" }, next with { uid = "bad" }]) == (1, 1)
            && library.Count == 2
            && library[0] == known;
        checks["staleApiCannotOverwriteDate"] =
            ChooseRefreshBaseline(known, "2025-02-01T01:00:00Z", "2025-03-07T01:00:00Z", false)
            == (known.downloaded, true);
        checks["newerApiPreservesServerStatus"] =
            ChooseRefreshBaseline(known, "2025-04-01T01:00:00Z", "2025-04-05T01:00:00Z", false)
            == ("2025-04-01T01:00:00Z", false);
        viewerMarks[known.uid] = new("none");
        checks["knownHistoryBeatsAbsentViewerMark"] = MarkFor(known).kind == "update";
        var oldMain = new NexusFile(41, "Previous main", "2.0", "MAIN", 1, 100, false);
        var latestMain = new NexusFile(42, "Latest main", "2.0", "MAIN", 2, 100, true);
        var optional = new NexusFile(43, "Optional patch", "7.0", "OPTIONAL", 3, 100, false);
        var otherMain = new NexusFile(44, "Another edition", "9.0", "MAIN", 4, 100, false);
        var markWhen = "2026-01-01T01:00:00Z";
        var oldReceipt = new LocalModReceipt(markWhen, 41, true, "2.0");
        var optionalReceipt = new LocalModReceipt(markWhen, 43, false, "7.0");
        var exactReceipt = new LocalModReceipt(
            markWhen,
            43,
            false,
            "7.0",
            [new(43, markWhen, false, "7.0"), new(42, markWhen, true, "2.0")]
        );
        checks["sameVersionDifferentFileIdsDoesNotClearUpdate"] =
            CompareDownloadedMain([latestMain, optional], oldReceipt) == true;
        checks["optionalFileCannotProveCurrent"] =
            CompareDownloadedMain([latestMain, optional], optionalReceipt) == null;
        checks["previousLatestStaysCurrentAfterOptionalDownload"] =
            CompareDownloadedMain([latestMain, optional], exactReceipt) == false;
        checks["otherCurrentMainDoesNotImplyUpdate"] =
            CompareDownloadedMain([otherMain, latestMain], new(markWhen, 44, true, "9.0")) == null;
        checks["explicitAuthorPrimaryBeatsNewerAlternate"] = PrimaryMain([otherMain, latestMain])?.id == 42;
        var eleriumOld = new NexusFile(852552, "EleriumUI 0.6.0", "0.6.0", "MAIN", 1796676550, 100, false);
        var eleriumNew = new NexusFile(853768, "EleriumUI 0.6.1 for 1.6.1170", "0.6.1", "MAIN", 1796850174, 100, false);
        var eleriumReceipt = new LocalModReceipt("2026-12-07T20:56:44Z", 852552, true, "0.6.0");
        var eleriumExact = CompareDownloadedMain([eleriumOld, eleriumNew], eleriumReceipt);
        checks["sameMainDownloadKeepsPositiveNexusStatus"] =
            eleriumExact == null
            && ReconcileReceiptRefreshStatus(eleriumExact, null, eleriumReceipt, "2026-12-07T20:56:31Z", true) == true;
        checks["optionalOrStaleViewerDoesNotChooseAnotherVariant"] =
            ReconcileReceiptRefreshStatus(
                null,
                null,
                eleriumReceipt with
                {
                    main = false,
                },
                "2026-12-07T20:56:31Z",
                true
            ) == null
            && ReconcileReceiptRefreshStatus(null, null, eleriumReceipt, "2026-12-07T19:56:31Z", true) == null;
        checks["exactMainReceiptOverridesViewerFlag"] =
            ReconcileReceiptRefreshStatus(false, null, eleriumReceipt, "2026-12-07T20:56:31Z", true) == false;
        using var linked = JsonDocument.Parse(
            """
             {"files":[{"file_id":41,"category_name":"MAIN"},{"file_id":42,"category_name":"MAIN"},{"file_id":44,"category_name":"MAIN"}],
              "file_updates":[{"old_file_id":41,"new_file_id":42}]}
            """
        );
        using var branches = JsonDocument.Parse(
            """
             {"files":[{"file_id":41,"category_name":"MAIN"},{"file_id":42,"category_name":"MAIN"},{"file_id":44,"category_name":"MAIN"}],
              "file_updates":[{"old_file_id":41,"new_file_id":42},{"old_file_id":41,"new_file_id":44}]}
            """
        );
        checks["linkedMainBeatsUnrelatedNewestFile"] =
            CompareLinkedMainUpdates([oldMain, latestMain, otherMain], oldReceipt, linked.RootElement) == true;
        checks["parallelWithoutUniqueLinkStaysUnknown"] =
            CompareLinkedMainUpdates([oldMain, latestMain, otherMain], oldReceipt, branches.RootElement) == null
            && CompareLinkedMainUpdates(
                [oldMain, latestMain, otherMain],
                new(markWhen, 44, true, "9.0"),
                linked.RootElement
            ) == null;
        checks["fallbackDoesNotClearUpdateFromLocalDate"] =
            ChooseRefreshBaseline(known, "", "2025-03-07T01:00:00Z", null).changed == true;
        var picker = new FilePicker(known.uid, known.name, 42, [oldMain, latestMain, optional], false, false);
        catalogReceipts[known.uid] = exactReceipt;
        var marked = DecorateDownloadedFiles(picker);
        checks["downloadBadgeExactArchives"] = marked
            .files.Select(x => x.downloaded)
            .SequenceEqual(new string?[] { null, markWhen, markWhen });
        catalogReceipts.Remove(known.uid);
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await main.CoreWebView2.ExecuteScriptAsync(js));
        var websiteFixture = await Js(
            """
             (()=>{const box=document.createElement('section');box.className='tabcontent-mod-page';
              box.innerHTML='<dl><dt data-id="41"><div><i title="You downloaded this mod file on 07 Dec 2026"></i></div></dt><dt data-id="42"><div><i title="Uploaded 07 Dec 2026"></i></div></dt><dt data-id="43"><div><i title="You downloaded this mod file on 01 Dec 2026"></i></div></dt><dt data-id="44"><span title="You downloaded this mod file on 05 Dec 2026"></span></dt><dt data-id="45"><div><i title="You downloaded this mod file on 31 Feb 2026"></i></div></dt></dl>';
              document.body.append(box);try{return (FILE_BADGE_SCRIPT)([41,42,44,45]);}finally{box.remove();}
             })()
            """.Replace("FILE_BADGE_SCRIPT", FileBadgeScript, StringComparison.Ordinal)
        );
        var websiteBadges = ParseWebsiteFileMarks(websiteFixture, [41, 42, 44, 45]);
        checks["onlyTrustedExactPositiveWebsiteFileId"] = websiteBadges.SequenceEqual([new(41, "2026-12-07")]);
        checks["exactWebsiteFilesRouteOnly"] =
            IsExactFilesPage("https://www.nexusmods.com/skyrimspecialedition/mods/101?tab=files", known)
            && !IsExactFilesPage("https://www.nexusmods.com/skyrimspecialedition/mods/102?tab=files", known)
            && !IsExactFilesPage("https://www.nexusmods.com/skyrimspecialedition/mods/101?tab=files&extra=1", known)
            && !IsExactFilesPage("https://www.nexusmods.com.example/skyrimspecialedition/mods/101?tab=files", known);
        static void Add(Dictionary<string, bool> output, JsonElement values)
        {
            foreach (var row in values.EnumerateObject())
                output[row.Name] = row.Value.ValueKind == JsonValueKind.True;
        }
        Add(
            checks,
            await Js(
                """
                 (()=>{const mod={uid:'777777',name:'QA badges'};
                  showFiles(mod);
                  const modFilesQa=[
                   {id:11,name:'Latest',version:'2.0',category:'MAIN',date:0,bytes:0},
                   {id:10,name:'Earlier',version:'1.0',category:'OLD_VERSION',date:0,bytes:0,downloaded:'2026-01-01T01:00Z'}];
                  renderFilePicker({uid:mod.uid,title:mod.name,defaultId:11,preferFirefox:false,hasFirefox:false,files:modFilesQa});
                  const list=document.querySelector('.file-select'), old=[...list.options].find(x=>x.value==='10'), fresh=list.selectedOptions[0];
                  const initial=old.text.startsWith('☁✓ ')&&!fresh.text.startsWith('☁✓ ');
                  fileView.noteReceipt(11,'2026-01-02T01:00Z');
                  const updated=fresh.text.startsWith('☁✓ ')&&old.text.startsWith('☁✓ ')&&document.querySelector('.file-meta').textContent.includes(t("Downloaded: "));
                  fileView.noteReceipt(11,'2026-01-02',true);fileView.noteReceipt(10,'2026-01-04',true);
                  const merged=displayedFileDownload(modFilesQa[0])==='2026-01-02T01:00Z'&&displayedFileDownload(modFilesQa[1])==='2026-01-04';
                  fileView.clearSiteMarks();
                  const restored=displayedFileDownload(modFilesQa[1])==='2026-01-01T01:00Z'&&old.text.startsWith('☁✓ ');
                  $('dialog').close();
                  return {visibleFileClouds:initial,receiptUpdatesOpenPicker:updated,keepsLocalTimeAndNewestDate:merged,clearsWebsiteBadgesOnly:restored};
                 })()
                """
            )
        );
        Add(
            checks,
            await Js(
                """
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
                """
            )
        );
        Add(
            checks,
            await Js(
                """
                 (()=>{catStarted=true;selectView('catalog',true);catRows=Array.from({length:24},(_,i)=>({mod:{uid:String(2000+i),name:'Mod '+i,game:'skyrimspecialedition',modId:i+1},gameName:'Skyrim',tags:[],downloads:5}));
                  catTotal=200;catPage=3;catBusy=false;catHasError=false;drawCatalog();
                  const target=document.querySelector('#catCards [data-uid="2012"]');target.scrollIntoView();
                  const top=target.getBoundingClientRect().top;
                  catRows=[catRows.at(-1),...catRows.slice(0,-1)];drawCatalog(true);
                  return {sameCatalogPage:catPage===3&&$('catPagerTop').querySelector('input').value==='4',catalogAnchor:Math.abs(document.querySelector('#catCards [data-uid="2012"]').getBoundingClientRect().top-top)<2};
                 })()
                """
            )
        );
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "qa-sync.json"), JsonSerializer.Serialize(checks));
    }
}
