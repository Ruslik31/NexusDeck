using System.Text.Json;

sealed partial class Deck
{
    static async Task NativeChecks()
    {
        var ex = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var good =
            TryNxm(
                $"nxm://skyrimspecialedition/mods/12604/files/12345?key=TEST_SAMPLE_KEY&expires={ex}",
                out var parsed
            ) && parsed is { mod: 12604, file: 12345 };
        var rejects =
            !TryNxm("https://nexusmods.com/mods/1", out _)
            && !TryNxm("nxm://evil@skyrimspecialedition/mods/1/files/1?key=TEST_SAMPLE_KEY&expires=1", out _)
            && !CdnAllowed(new Uri("https://nexusmods.com.evil.example/a"))
            && !CdnAllowed(new Uri("http://cdn.nexusmods.com/a"));
        var unsignedUrl = "nxm://skyrimspecialedition/mods/12604/files/12345";
        var managerLinks =
            TryNxm(unsignedUrl, out var managerLink, false)
            && managerLink is { mod: 12604, file: 12345 }
            && !TryNxm(unsignedUrl, out _)
            && !TryNxm(unsignedUrl + "?key=EXPIRED_TEST_KEY&expires=1", out _, false);
        using var source = new MemoryStream(new byte[296192]);
        using var destination = new MemoryStream();
        var total = await CopyDownload(source, destination, 296192, _ => { }, CancellationToken.None);
        bool shortRejected = false;
        try
        {
            await CopyDownload(new MemoryStream([1, 2]), new MemoryStream(), 3, _ => { }, CancellationToken.None);
        }
        catch (IOException)
        {
            shortRejected = true;
        }
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-native-io.json"),
            JsonSerializer.Serialize(
                new
                {
                    good,
                    rejects,
                    managerLinks,
                    bytes = total,
                    shortRejected,
                    filename = SafeArchiveName("..\\..\\CON.exe", "asset"),
                }
            )
        );
    }
}
