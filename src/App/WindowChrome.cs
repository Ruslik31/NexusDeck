using System.Runtime.InteropServices;

sealed partial class Deck
{
    static readonly Lazy<Icon?> DeckIcon = new(() =>
        System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)
    );
    const int DwmImmersiveDark = 20,
        DwmImmersiveDarkLegacy = 19,
        DwmBorderColor = 34,
        DwmCaptionColor = 35,
        DwmTextColor = 36;

    static int ColorRef(int r, int g, int b) => r | (g << 8) | (b << 16);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, in int value, int size);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    static bool ApplyDarkCaption(Form form)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) || SystemInformation.HighContrast)
            return false;
        var hwnd = form.Handle;
        int enabled = 1;
        if (DwmSetWindowAttribute(hwnd, DwmImmersiveDark, in enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, DwmImmersiveDarkLegacy, in enabled, sizeof(int));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return false;
        int bg = ColorRef(17, 19, 21),
            fg = ColorRef(233, 236, 239),
            border = ColorRef(41, 45, 48);
        int setBackground = DwmSetWindowAttribute(hwnd, DwmCaptionColor, in bg, sizeof(int));
        int setText = DwmSetWindowAttribute(hwnd, DwmTextColor, in fg, sizeof(int));
        DwmSetWindowAttribute(hwnd, DwmBorderColor, in border, sizeof(int));
        return setBackground == 0 && setText == 0;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (DeckIcon.Value is Icon branded)
            Icon = branded;
        ApplyDarkCaption(this);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        if (!IsHandleCreated)
            return;
        if (!SystemInformation.HighContrast)
        {
            ApplyDarkCaption(this);
            return;
        }
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            return;
        int disabled = 0;
        if (DwmSetWindowAttribute(Handle, DwmImmersiveDark, in disabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(Handle, DwmImmersiveDarkLegacy, in disabled, sizeof(int));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;
        int systemDefault = unchecked((int)0xffffffff);
        DwmSetWindowAttribute(Handle, DwmCaptionColor, in systemDefault, sizeof(int));
        DwmSetWindowAttribute(Handle, DwmTextColor, in systemDefault, sizeof(int));
        DwmSetWindowAttribute(Handle, DwmBorderColor, in systemDefault, sizeof(int));
    }

    string nativeSection = "library";

    void RefreshNativeSectionTitle() => SetSectionTitle(nativeSection);

    void SetSectionTitle(string section)
    {
        string? label = section switch
        {
            "library" => L("Library"),
            "updates" => L("Updates"),
            "stars" => L("Favorites"),
            "tracked" => L("Tracked"),
            "unknown" => L("No data"),
            "current" => L("No updates"),
            "catalog" => L("Catalog"),
            "history" => L("Browsing history"),
            "collections" => L("Collections"),
            _ => null,
        };
        if (label is not null)
        {
            nativeSection = section;
            Text = "Nexus Deck · " + label;
        }
    }
}
