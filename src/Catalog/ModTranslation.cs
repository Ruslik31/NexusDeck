using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    // The current interface is Russian-only. This is the locale handoff for future UI localization.
    const string AppLanguage = "ru";
    static readonly HttpClient deckTranslator = new(
        new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }
    )
    {
        Timeout = TimeSpan.FromSeconds(15),
    };
    static readonly Regex visibleTextBlocks = new(
        @"\A(?:[^<>]|<a i=(?:[0-9]{1,3}|""[0-9]{1,3}"")>|</a>)+\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking
    );
    static readonly Regex translateLanguage = new(
        @"\A[a-z]{2,3}(?:-[A-Z][a-z]{3}|-[A-Z]{2})?\z",
        RegexOptions.CultureInvariant
    );
    readonly Dictionary<(string lang, string input), string> translationMemory = new();
    readonly SemaphoreSlim translationSlot = new(1, 1);
    int translationRequests;

    async Task TranslateBlocks(JsonElement message)
    {
        var id = S(message, "value");
        var language = S(message, "language");
        if (id.Length is 0 or > 48)
            return;
        void Error(string error) =>
            Send(
                new
                {
                    type = "translatedBlocks",
                    id,
                    language,
                    error,
                }
            );
        var source = Child(message, "blocks");
        if (
            !translateLanguage.IsMatch(language)
            || source.ValueKind != JsonValueKind.Array
            || source.GetArrayLength() is 0 or > 24
        )
        {
            Error(L("Invalid translation request."));
            return;
        }
        var input = new List<string>();
        int total = 0;
        foreach (var item in source.EnumerateArray())
        {
            var text = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (
                text is null
                || text.Length is 0 or > 1000
                || (total += text.Length) > 10000
                || !visibleTextBlocks.IsMatch(text)
            )
            {
                Error(L("Couldn't prepare the text for translation."));
                return;
            }
            input.Add(text);
        }
        if (translationRequests >= 3)
        {
            Error(L("The translation queue is busy. Try again in a moment."));
            return;
        }
        translationRequests++;
        bool acquired = false;
        try
        {
            acquired = await translationSlot.WaitAsync(TimeSpan.FromSeconds(9));
            if (!acquired)
            {
                Error(L("The translation queue is busy. Try again in a moment."));
                return;
            }
            var missing = input
                .Distinct(StringComparer.Ordinal)
                .Where(s => !translationMemory.ContainsKey((language, s)))
                .ToArray();
            if (missing.Length > 0)
            {
                var fetched = await RequestTranslation(language, missing);
                if (translationMemory.Count + missing.Length > 1600)
                {
                    var keep = input.ToHashSet(StringComparer.Ordinal);
                    foreach (
                        var key in translationMemory
                            .Keys.Where(k => k.lang != language || !keep.Contains(k.input))
                            .ToArray()
                    )
                        translationMemory.Remove(key);
                }
                for (int i = 0; i < missing.Length; i++)
                    translationMemory[(language, missing[i])] = fetched[i];
            }
            Send(
                new
                {
                    type = "translatedBlocks",
                    id,
                    language,
                    blocks = input.Select(s => translationMemory[(language, s)]).ToArray(),
                }
            );
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.TooManyRequests)
        {
            Error(L("Google is temporarily rate-limiting requests. Try again later; the original is preserved."));
        }
        catch (Exception e)
            when (e is HttpRequestException or JsonException or InvalidDataException or OperationCanceledException)
        {
            Error(L("Google didn't return a translation. The original is preserved."));
        }
        finally
        {
            if (acquired)
                translationSlot.Release();
            translationRequests--;
        }
    }

    // TWP-like grouping, independent adapter for Google's website translation endpoint.
    // No copied browser key, login, Nexus account details, URL, or cookies are sent.
    static async Task<string[]> RequestTranslation(string language, string[] input)
    {
        string endpoint =
            "https://translate.googleapis.com/translate_a/t?client=gtx&sl=auto&format=html&tl="
            + Uri.EscapeDataString(language);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Accept.ParseAdd("application/json");
        request.Content = new FormUrlEncodedContent(
            input.Select(s => new KeyValuePair<string, string>("q", "<pre>" + s + "</pre>"))
        );
        using var res = await deckTranslator.SendAsync(request);
        res.EnsureSuccessStatusCode();
        if (res.Content.Headers.ContentLength > 300_000)
            throw new InvalidDataException();
        var bytes = await res.Content.ReadAsByteArrayAsync();
        if (bytes.Length > 300_000)
            throw new InvalidDataException();
        using var payload = JsonDocument.Parse(bytes);
        if (
            payload.RootElement.ValueKind != JsonValueKind.Array
            || payload.RootElement.GetArrayLength() != input.Length
        )
            throw new InvalidDataException();
        return payload
            .RootElement.EnumerateArray()
            .Select(row =>
            {
                if (row.ValueKind == JsonValueKind.Array && row.GetArrayLength() > 0)
                    row = row[0];
                if (row.ValueKind != JsonValueKind.String || row.GetString() is not { Length: > 0 and <= 12000 } text)
                    throw new InvalidDataException();
                return text;
            })
            .ToArray();
    }
}
