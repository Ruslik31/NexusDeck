using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyCatalogAuthors()
    {
        var core = main.CoreWebView2;
        async Task<JsonElement> Js(string js) =>
            JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(js));
        async Task<bool> Is(string js) => (await Js(js)).ValueKind == JsonValueKind.True;
        async Task<bool> Until(string js)
        {
            for (int i = 0; i < 95; i++)
            {
                if (await Is(js))
                    return true;
                await Task.Delay(130);
            }
            return false;
        }
        var checks = new Dictionary<string, bool>();
        await Js(
            """
            (()=>{selectView('catalog',true);$('catQuery').value='sasnikol';$('catSearchMode').value='author';$('catSearchMode').onchange();})()
            """
        );
        checks["searchByAuthor"] = await Until(
            """
            !catBusy&&!catHasError&&catRows.length>0&&catRows.every(x=>x.mod.author.toLowerCase().includes('sasnikol'))&&!$('catOpenAuthor').hidden
            """
        );
        await Js("document.getElementById('catOpenAuthor').click()");
        checks["resolvedPublicAccount"] = await Until(
            "authorContext?.profile?.memberId===4613231&&!$('catAuthorPanel').hidden"
        );
        checks["profileAvatar"] = await Until("document.getElementById('catAuthorAvatar')?.naturalWidth>0");
        checks["publishedListUsesAccountId"] = await Until(
            """
            !catBusy&&!catHasError&&authorContext?.scope==='published'&&catRows.length>0&&catRows.every(x=>x.uploader?.memberId===4613231)
            """
        );
        await Js(
            """
            (()=>{$('catAuthorMode').value='credited';$('catAuthorMode').onchange();})()
            """
        );
        checks["creditsMode"] = await Until(
            """
            !catBusy&&!catHasError&&authorContext?.scope==='credited'&&catRows.length>0&&catRows.every(x=>x.mod.author.toLowerCase().includes('sasnikol'))
            """
        );
        await Js("document.getElementById('catAuthorBack').click()");
        checks["backRestoresSearch"] = await Until(
            "!authorContext&&!catBusy&&$('catAuthorPanel').hidden&&$('catQuery').value==='sasnikol'&&$('catSearchMode').value==='author'"
        );
        await Js(
            """
            (()=>{const c=catRows.find(x=>x.uploader?.memberId===4613231&&x.mod.author==='sasnikol');if(c)showCatalogDetails(c);})()
            """
        );
        checks["cardHasAuthorLink"] = await Is(
            "document.querySelector('.mod-meta .deck-author-link')?.textContent==='sasnikol'"
        );
        await Js("document.querySelector('.mod-meta .deck-author-link')?.click()");
        checks["cardOpensAuthor"] = await Until(
            "authorContext?.profile?.memberId===4613231&&view==='catalog'&&!document.getElementById('dialog').open"
        );
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-catalog-authors.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
