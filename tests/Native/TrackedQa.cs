using System.Text.Json;

sealed partial class Deck
{
    async Task VerifyTrackedGames()
    {
        int games = 0,
            mods = 0;
        string status = "no-key";
        if (key.Length > 0)
            try
            {
                var rows = await GetTrackedGames(key);
                games = rows.Length;
                mods = rows.Sum(x => x.count);
                status = "ok";
            }
            catch (Exception e)
            {
                status = e is HttpRequestException http ? "http-" + http.StatusCode : e.GetType().Name;
            }
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-tracked-games.json"),
            JsonSerializer.Serialize(
                new
                {
                    status,
                    games,
                    mods,
                }
            )
        );
    }

    async Task VerifyTrackedMods()
    {
        int rows = 0,
            unavailable = 0,
            games = 0,
            withNames = 0,
            withPictures = 0;
        string status = "no-key";
        if (key.Length > 0)
            try
            {
                var result = await GetTrackedMods(key);
                rows = result.rows.Length;
                unavailable = result.unavailable;
                games = result.gameNames.Count;
                withNames = result.rows.Count(r => r.name.Length > 0);
                withPictures = result.rows.Count(r => r.image.Length > 0);
                status = "ok";
            }
            catch (Exception e)
            {
                status = e is HttpRequestException http ? "http-" + http.StatusCode : e.GetType().Name;
            }
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-tracked-mods.json"),
            JsonSerializer.Serialize(
                new
                {
                    status,
                    rows,
                    unavailable,
                    games,
                    withNames,
                    withPictures,
                }
            )
        );
    }
}
