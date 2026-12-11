using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyRealRefresh()
    {
        string? failure = null;
        try
        {
            if (library.Count == 0 || key.Length == 0)
                throw new InvalidOperationException("No local library or account");
            await Refresh();
        }
        catch (Exception e)
        {
            failure = e is HttpRequestException http ? "HTTP " + http.StatusCode : e.GetType().Name;
        }
        Save(
            "refresh-verification.json",
            new
            {
                total = library.Count,
                processed = refreshDone,
                planned = refreshTotal,
                updates = library.Count(m => m.changed == true),
                current = library.Count(m => m.changed == false),
                unknown = library.Count(m => !m.changed.HasValue),
                noDownloadDate = library.Count(m => !m.changed.HasValue && string.IsNullOrEmpty(m.downloaded)),
                failure,
            }
        );
    }
}
