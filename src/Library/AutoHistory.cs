using System.Globalization;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed partial class Deck
{
    // The personal API key can verify the Nexus user ID, not start a website session.
    // Read the website only with an existing session and only if both IDs agree.
    const string HistoryAccountIdScript = """
        (() => {
         const links = document.querySelectorAll('.rj-profile-tray-content .user-profile-menu-section--link > a[href]');
         const ids = new Set();
         for (const link of links) {
          const url = new URL(link.getAttribute('href'), location.origin);
          if (url.origin !== 'https://www.nexusmods.com') continue;
          const match = url.pathname.match(/^\/users\/(\d{1,20})\/?$/);
          if (match) ids.add(match[1]);
         }
         return ids.size === 1 ? [...ids][0] : null;
        })()
        """;

    static bool IsAutoHistoryPage(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var page)
        && page.Scheme == "https"
        && page.Host == "www.nexusmods.com"
        && page.IsDefaultPort
        && page.UserInfo.Length == 0
        && page.AbsolutePath == "/users/myaccount"
        && System.Web.HttpUtility.ParseQueryString(page.Query)["tab"] == "download history";

    async Task<HistoryResult?> ReadSavedNexusHistory()
    {
        var secret = key;
        if (secret.Length == 0 || session != null || IsDisposed || !Directory.Exists(ProfileAt("nexus-session")))
            return null;
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var cancel = budget.Token;
        using var site = new WebView2
        {
            Bounds = new Rectangle(0, 0, Math.Max(900, ClientSize.Width), Math.Max(650, ClientSize.Height)),
            TabStop = false,
        };
        try
        {
            // Use the same Deck profile as the explicit login; there is no password or cookie extraction.
            Controls.Add(site);
            site.SendToBack();
            var env = await CoreWebView2Environment.CreateAsync(null, ProfileAt("nexus-session")).WaitAsync(cancel);
            await site.EnsureCoreWebView2Async(env).WaitAsync(cancel);
            var web = site.CoreWebView2;
            web.Settings.IsWebMessageEnabled = false;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.DownloadStarting += (_, e) =>
            {
                e.Handled = true;
                e.Cancel = true;
            };
            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var navigations = 0;
            web.NavigationStarting += (_, e) =>
            {
                ++navigations;
                if (!IsAutoHistoryPage(e.Uri))
                {
                    e.Cancel = true;
                    loaded.TrySetResult(false);
                }
            };
            web.NavigationCompleted += (_, e) =>
                loaded.TrySetResult(
                    e.IsSuccess && e.HttpStatusCode is >= 200 and < 300 && IsAutoHistoryPage(web.Source)
                );
            web.Navigate(HistoryUrl);
            if (!await loaded.Task.WaitAsync(cancel))
                return null;

            var generation = navigations;
            string? accountId = null;
            // The tray may hydrate just after NavigationCompleted. Give it a short, bounded window.
            for (var attempt = 0; attempt < 8 && accountId == null; attempt++)
            {
                if (generation != navigations || !IsAutoHistoryPage(web.Source))
                    return null;
                var found = await web.ExecuteScriptAsync(HistoryAccountIdScript).WaitAsync(cancel);
                accountId = JsonSerializer.Deserialize<string>(found);
                if (accountId == null)
                    await Task.Delay(250, cancel);
            }
            if (accountId == null)
                return null;
            var account = await Request("https://api.nexusmods.com/v1/users/validate.json", secret, cancel: cancel);
            var apiId = Child(account, "user_id");
            if (
                apiId.ValueKind is not (JsonValueKind.Number or JsonValueKind.String)
                || !ulong.TryParse(apiId.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id == 0
                || !string.Equals(id.ToString(CultureInfo.InvariantCulture), accountId, StringComparison.Ordinal)
                || secret != key
                || generation != navigations
                || !IsAutoHistoryPage(web.Source)
            )
                return null;

            var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ui", "auto-history.js"));
            // Guard identity on both sides of the asynchronous fetch, in the same page context.
            var expression =
                $"(async()=>{{const identity=()=>({HistoryAccountIdScript}); const expected={JsonSerializer.Serialize(accountId)}; if(identity()!==expected)return null; const result=await ({script}); return identity()===expected?result:null;}})()";
            var raw = await web.CallDevToolsProtocolMethodAsync(
                    "Runtime.evaluate",
                    JsonSerializer.Serialize(
                        new
                        {
                            expression,
                            awaitPromise = true,
                            returnByValue = true,
                        }
                    )
                )
                .WaitAsync(cancel);
            if (secret != key || generation != navigations || !IsAutoHistoryPage(web.Source))
                return null;
            using var result = JsonDocument.Parse(raw);
            if (result.RootElement.TryGetProperty("exceptionDetails", out _))
                return null;
            var value = Child(Child(result.RootElement, "result"), "value");
            return value.ValueKind == JsonValueKind.Object ? value.Deserialize<HistoryResult>(json) : null;
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or InvalidOperationException
                        or OperationCanceledException
                        or System.Runtime.InteropServices.COMException
                        or JsonException
                        or IOException
                        or TimeoutException
            )
        {
            return null;
        }
        finally
        {
            if (!IsDisposed)
                Controls.Remove(site);
        }
    }
}
