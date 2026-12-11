using System.Text.Json;

sealed partial class Deck
{
    readonly Dictionary<string, Entry> recentViewingCards = new();

    void RememberViewedMod(JsonElement p)
    {
        var uid = S(p, "value");
        var game = CatInput(p, "game", 81);
        if (!ValidGame(game) || !int.TryParse(S(p, "modId"), out int id) || id <= 0)
            return;
        if (
            (!ulong.TryParse(uid, out var packed) || (uint)packed != (uint)id || (packed >> 32) == 0)
            && uid != game + ":" + id
        )
            return;
        if (FindMod(uid) != null && !recentViewingCards.ContainsKey(uid))
            return;
        if (recentViewingCards.Count >= 2500 && !recentViewingCards.ContainsKey(uid))
            recentViewingCards.Remove(recentViewingCards.Keys.First());
        var image = CatInput(p, "image", 1024);
        if (
            !Uri.TryCreate(image, UriKind.Absolute, out var u)
            || u.Scheme != "https"
            || !u.IsDefaultPort
            || u.UserInfo.Length != 0
            || !(
                u.Host.EndsWith(".nexusmods.com", StringComparison.Ordinal)
                || u.Host.EndsWith(".nexus-cdn.com", StringComparison.Ordinal)
                || u.Host == "i.imgur.com"
            )
        )
            image = "";
        var name = CatInput(p, "name", 180);
        recentViewingCards[uid] = new(
            uid,
            name == "" ? L("Mod {0}", id) : name,
            game,
            id,
            CatInput(p, "author", 100),
            image: image,
            version: CatInput(p, "version", 60)
        );
    }
}
