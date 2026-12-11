// A mod in the library and in catalog results. Property names are the JSON the UI reads and the
// format of mods.json on disk: don't rename them.
sealed record Entry(
    string uid,
    string name,
    string game,
    int modId = 0,
    string author = "",
    string summary = "",
    string image = "",
    string version = "",
    string? updated = null,
    string? downloaded = null,
    bool? changed = null,
    int endorsements = 0
);
