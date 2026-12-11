sealed partial class Deck
{
    // Request "modRelations": replies with the translations or dependents, or the router's failure shape.
    async Task<object?> LoadModRelations(ModRelationsRequest request, BridgeRequest call)
    {
        var uid = BridgeText.Clip(request.Uid, 120);
        var kind = request.Kind;
        if (kind is not ("translations" or "dependents"))
            return UnavailableSection();
        var mod = FindMod(uid);
        if (mod is null || mod.modId <= 0 || !ValidGame(mod.game))
            return UnavailableSection();
        return kind == "translations"
            ? await nexusPages.LoadTranslationsAsync(mod, call.Cancel)
            : await nexusPages.LoadDependentsAsync(
                mod,
                Math.Clamp(request.Page, 1, 10000),
                BridgeText.Clip(request.Term, 100),
                call.Cancel
            );
    }

    // Request "modTranslationResolve": the catalog card of one translation listed on the open mod's tab.
    async Task<object?> ResolveModTranslation(ModTranslationResolveRequest request, BridgeRequest call)
    {
        var uid = BridgeText.Clip(request.Uid, 120);
        var game = BridgeText.Clip(request.Game, 81);
        var modId = request.ModId;
        if (!ValidGame(game) || modId <= 0 || modId > int.MaxValue || !nexusPages.ListsTranslation(uid, game, modId))
            return new { error = true };
        return new { card = await FindLinkedCard(game, (int)modId, call.Cancel) };
    }
}
