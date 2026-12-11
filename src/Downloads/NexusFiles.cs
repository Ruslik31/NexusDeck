// The file list of a mod, as the download window reads it. Property names are the JSON the UI reads.
sealed partial class Deck
{
    sealed record NexusFile(
        int id,
        string name,
        string version,
        string category,
        long date,
        long bytes,
        bool primary,
        List<string>? changes = null,
        string? downloaded = null,
        string description = ""
    );

    sealed record FilePicker(
        string uid,
        string title,
        int defaultId,
        List<NexusFile> files,
        bool preferFirefox,
        bool hasFirefox
    );
}
