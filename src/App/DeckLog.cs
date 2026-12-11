using System.Text;

// A small local error log, so failures behind the Nexus site and API can be diagnosed on users' PCs.
// Never log API keys, cookies or download links with signatures.
static class DeckLog
{
    const long MaxBytesPerDay = 1_000_000;
    const int KeepDays = 7;
    static readonly object gate = new();
    static string? folder;

    internal static string? Folder => folder;

    internal static void Initialize(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            foreach (
                var old in new DirectoryInfo(directory)
                    .GetFiles("deck-*.log")
                    .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                    .Skip(KeepDays)
            )
                old.Delete();
            folder = directory;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            folder = null;
        }
    }

    internal static void Info(string message) => Write("INFO", message, null);

    internal static void Warn(string message, Exception? error = null) => Write("WARN", message, error);

    internal static void Error(string message, Exception? error = null) => Write("ERROR", message, error);

    static void Write(string level, string message, Exception? error)
    {
        if (folder is null)
            return;
        var now = DateTimeOffset.Now;
        var line =
            now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", System.Globalization.CultureInfo.InvariantCulture)
            + " "
            + level
            + " "
            + message
            + (error is null ? "" : Environment.NewLine + error)
            + Environment.NewLine;
        lock (gate)
        {
            try
            {
                var path = Path.Combine(
                    folder,
                    "deck-" + now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".log"
                );
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytesPerDay)
                    return;
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
