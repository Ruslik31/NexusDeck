public class DownloadRulesTests
{
    static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly long Later = Now.AddHours(1).ToUnixTimeSeconds();

    [Fact]
    public void AuthorizedNxmLinkIsRead()
    {
        Assert.True(
            DownloadRules.TryNxm(
                $"nxm://skyrimspecialedition/mods/266/files/1000?key=abcDEF12_-=&expires={Later}&user_id=1",
                out var link,
                now: Now
            )
        );
        Assert.Equal(new Nxm("skyrimspecialedition", 266, 1000, "abcDEF12_-=", Later), link);
    }

    [Theory]
    [InlineData("nxm://skyrimspecialedition/mods/266/files/1000")] // no key
    [InlineData("nxm://skyrimspecialedition/mods/266/files/1000?key=short&expires=EXP")]
    [InlineData("nxm://skyrimspecialedition/mods/266/files/1000?key=abcdefgh12&expires=1")] // expired
    [InlineData("nxm://skyrimspecialedition/mods/266/files/1000?key=abc%20defgh12&expires=EXP")]
    [InlineData("https://skyrimspecialedition/mods/266/files/1000?key=abcdefgh12&expires=EXP")]
    [InlineData("nxm://Skyrim SE/mods/266/files/1000?key=abcdefgh12&expires=EXP")]
    [InlineData("nxm://user@skyrimspecialedition/mods/266/files/1000?key=abcdefgh12&expires=EXP")]
    [InlineData("nxm://skyrimspecialedition:99/mods/266/files/1000?key=abcdefgh12&expires=EXP")]
    [InlineData("nxm://skyrimspecialedition/mods/266/files/1000?key=abcdefgh12&expires=EXP#x")]
    [InlineData("nxm://skyrimspecialedition/mods/0/files/1000?key=abcdefgh12&expires=EXP")]
    [InlineData("nxm://skyrimspecialedition/mods/266/files/1000/x?key=abcdefgh12&expires=EXP")]
    [InlineData("nxm://skyrimspecialedition/mods/99999999999/files/1?key=abcdefgh12&expires=EXP")]
    public void BadNxmLinksAreRejected(string text) =>
        Assert.False(DownloadRules.TryNxm(text.Replace("EXP", Later.ToString()), out _, now: Now));

    [Fact]
    public void TooLongLinkIsRejected() =>
        Assert.False(DownloadRules.TryNxm("nxm://a/mods/1/files/1?key=" + new string('a', 2100), out _, now: Now));

    [Fact]
    public void BareLinkIsAcceptedOnlyWithoutAuthorization()
    {
        Assert.True(DownloadRules.TryNxm(" nxm://fallout4/mods/5/files/6 ", out var link, requireAuthorization: false));
        Assert.Equal(new Nxm("fallout4", 5, 6, "", 0), link);
        Assert.False(DownloadRules.TryNxm("nxm://fallout4/mods/5/files/6", out _, requireAuthorization: true));
    }

    [Theory]
    [InlineData("https://cf-files.nexusmods.com/x.zip", true)]
    [InlineData("https://premium.NEXUS-CDN.com/x.zip", true)]
    [InlineData("http://cf-files.nexusmods.com/x.zip", false)]
    [InlineData("https://cf-files.nexusmods.com:8443/x.zip", false)]
    [InlineData("https://u:p@cf-files.nexusmods.com/x.zip", false)]
    [InlineData("https://nexusmods.com.evil.example/x.zip", false)]
    [InlineData("https://evilnexusmods.com/x.zip", false)]
    public void OnlyNexusHostsServeDownloads(string url, bool allowed) =>
        Assert.Equal(allowed, DownloadRules.CdnAllowed(new Uri(url)));

    [Theory]
    [InlineData("Mod Name-1.2.zip", "Mod Name-1.2.zip")]
    [InlineData(" \"..evil/..\\name?.7z\". ", "evil_.._name_.7z")]
    [InlineData("CON.zip", "_CON.zip")]
    [InlineData("lpt1 .rar", "_lpt1 .rar")]
    [InlineData("readme.txt", "readme.txt.bin")]
    [InlineData("", "fallback.zip")]
    [InlineData("???", "___.bin")]
    [InlineData("...", "fallback.zip")]
    public void ArchiveNamesAreSafe(string raw, string expected) =>
        Assert.Equal(expected, DownloadRules.SafeArchiveName(raw, "fallback.zip"));

    [Fact]
    public void OverlongNameFallsBack() =>
        Assert.Equal("fallback.zip", DownloadRules.SafeArchiveName(new string('a', 161) + ".zip", "fallback.zip"));
}
