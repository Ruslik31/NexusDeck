using System.Text.Json;

sealed partial class Deck
{
    void VerifyWindowChrome()
    {
        SetSectionTitle("tracked");
        string tracked = Text;
        SetSectionTitle("unexpected");
        bool preservesTitle = Text == tracked;
        SetSectionTitle("catalog");
        string catalog = Text;
        bool dark =
            OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)
            && (
                DwmGetWindowAttribute(Handle, DwmImmersiveDark, out int enabled, sizeof(int)) == 0 && enabled != 0
                || DwmGetWindowAttribute(Handle, DwmImmersiveDarkLegacy, out enabled, sizeof(int)) == 0 && enabled != 0
            );
        bool darkCaptionColorSet = ApplyDarkCaption(this);
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-window-chrome.json"),
            System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    dark,
                    darkCaptionColorSet,
                    tracked,
                    catalog,
                    preservesTitle,
                }
            )
        );
    }
}
