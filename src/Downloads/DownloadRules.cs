using System.Text.RegularExpressions;
using static NexusJson;

/// <summary>A download link from Nexus: nxm://game/mods/{mod}/files/{file}?key=...&amp;expires=...</summary>
sealed record Nxm(string game, int mod, int file, string token, long expires);

/// <summary>What Deck accepts as a download link, a download host and an archive name on disk.</summary>
static class DownloadRules
{
    /// <summary>
    /// Reads an nxm link. With <paramref name="requireAuthorization"/>, it must carry a key and an expiry that
    /// hasn't passed; without it, a bare link (no query) is accepted with an empty token.
    /// </summary>
    public static bool TryNxm(string text, out Nxm? link, bool requireAuthorization = true, DateTimeOffset? now = null)
    {
        link = null;
        if (
            text.Length > 2048
            || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u)
            || u.Scheme != "nxm"
            || !ValidGame(u.Host)
            || u.UserInfo != ""
            || !u.IsDefaultPort
            || u.Fragment != ""
        )
            return false;
        var m = Regex.Match(u.AbsolutePath, @"^/mods/(\d+)/files/(\d+)$");
        if (
            !m.Success
            || !int.TryParse(m.Groups[1].Value, out int mod)
            || !int.TryParse(m.Groups[2].Value, out int file)
            || mod <= 0
            || file <= 0
        )
            return false;
        if (!requireAuthorization && u.Query.Length == 0)
        {
            link = new Nxm(u.Host, mod, file, "", 0);
            return true;
        }
        var parameters = System.Web.HttpUtility.ParseQueryString(u.Query);
        var token = parameters["key"] ?? "";
        if (
            !Regex.IsMatch(token, @"^[A-Za-z0-9_=-]{8,500}$")
            || !long.TryParse(parameters["expires"], out long expires)
            || expires <= (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds()
        )
            return false;
        link = new Nxm(u.Host, mod, file, token, expires);
        return true;
    }

    /// <summary>Only HTTPS on the default port to Nexus hosts, without credentials in the URL.</summary>
    public static bool CdnAllowed(Uri u) =>
        u.Scheme == "https"
        && u.IsDefaultPort
        && u.UserInfo.Length == 0
        && (
            u.Host.EndsWith(".nexusmods.com", StringComparison.OrdinalIgnoreCase)
            || u.Host.EndsWith(".nexus-cdn.com", StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>Refuses a folder that is a link or junction, so downloads can't be redirected elsewhere.</summary>
    public static void RequireRealFolder(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Collection folder cannot be a shortcut.");
    }

    /// <summary>
    /// A file name safe for the downloads folder: unsafe characters become '_', reserved Windows names get a
    /// '_' prefix, and anything that isn't a known archive type gets ".bin".
    /// </summary>
    public static string SafeArchiveName(string raw, string fallback)
    {
        raw = raw.Trim(' ', '"', '.');
        if (raw.Length == 0 || raw.Length > 160)
            raw = fallback;
        var safe = new string(
            raw.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' ? c : '_').ToArray()
        ).Trim(' ', '.');
        if (safe.Length == 0)
            safe = "NexusMod";
        var first = safe.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (Regex.IsMatch(first, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$"))
            safe = "_" + safe;
        if (
            !new[] { ".zip", ".7z", ".rar", ".fomod", ".gz", ".tar", ".bz2", ".xz" }.Contains(
                Path.GetExtension(safe),
                StringComparer.OrdinalIgnoreCase
            )
        )
            safe += ".bin";
        return safe;
    }
}
