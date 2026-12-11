sealed partial class Deck
{
    // modRelations and loadNexusSection share one guest WebView: a new request replaces the one in flight.
    const string NexusReaderSlot = "nexus-reader";

    // The dependents site read may use 8 s; the API fallback needs the rest to search large lists.
    static readonly TimeSpan NexusReaderBudget = TimeSpan.FromSeconds(24);

    static object UnavailableSection() => NexusPages.Unavailable();

    NexusSectionSource? sectionSource;

    NexusSectionSource SectionSource()
    {
        if (sectionSource is null)
        {
            sectionSource = new NexusSectionSource(ProfileAt("nexus-data-guest"));
            Controls.Add(sectionSource.Control);
            sectionSource.Control.SendToBack();
        }
        return sectionSource;
    }

    // Request "loadNexusSection": replies with the extracted section, or the router's failure shape.
    async Task<object?> LoadNexusSection(NexusSectionRequest request, BridgeRequest call)
    {
        var tab = request.Tab ?? "";
        var mod = FindMod(request.Uid ?? "");
        if (mod is null || mod.modId <= 0 || !ValidGame(mod.game) || !NexusReaderRoutes.IsTab(tab))
            return UnavailableSection();
        return await nexusPages.LoadSectionAsync(
            mod,
            tab,
            Math.Clamp(request.Page, 1, 1000),
            Math.Max(request.Item, 0),
            request.Fresh == "1",
            call.Cancel
        );
    }
}
