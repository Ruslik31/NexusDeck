sealed partial class Deck
{
    // Screen.WorkingArea and Form.Bounds share WinForms coordinates, including DPI virtualization.
    // Size relative to the available work area; do not scale the physical resolution a second time.
    static Rectangle StartupBounds(Rectangle workingArea)
    {
        int width = Math.Max(1, Math.Min(workingArea.Width * 94 / 100, Math.Max(1800, workingArea.Height * 165 / 100)));
        int height = Math.Max(1, Math.Min(workingArea.Height * 94 / 100, Math.Max(880, workingArea.Height * 80 / 100)));
        return new Rectangle(
            workingArea.Left + (workingArea.Width - width) / 2,
            workingArea.Top + (workingArea.Height - height) / 2,
            width,
            height
        );
    }

    void ApplyStartupWindowBounds()
    {
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        var initial = StartupBounds(work);
        MinimumSize = new Size(Math.Min(860, initial.Width), Math.Min(610, initial.Height));
        StartPosition = FormStartPosition.Manual;
        Bounds = initial;
    }

    void VerifyStartupWindow()
    {
        var work = Screen.FromControl(this).WorkingArea;
        var expected = StartupBounds(work);
        var narrow = new Rectangle(-1280, 0, 1280, 680);
        var small = new Rectangle(0, 0, 800, 540);
        var large = new Rectangle(0, 0, 3840, 2120);
        bool FitsScaled(int percent)
        {
            var scaled = new Rectangle(0, 0, 1920 * 100 / percent, 1040 * 100 / percent);
            var proposed = StartupBounds(scaled);
            return scaled.Contains(proposed)
                && proposed.Width >= scaled.Width * 9 / 10
                && proposed.Height < scaled.Height;
        }
        var checks = new Dictionary<string, bool>
        {
            ["actualStartupBounds"] = Bounds == expected,
            ["fhd"] = StartupBounds(new Rectangle(0, 0, 1920, 1040)) == new Rectangle(60, 80, 1800, 880),
            ["smallerSecondary"] = StartupBounds(narrow).Width == 1203 && narrow.Contains(StartupBounds(narrow)),
            ["smallScreen"] = small.Contains(StartupBounds(small)),
            ["scale125"] = FitsScaled(125),
            ["scale150"] = FitsScaled(150),
            ["scale200"] = FitsScaled(200),
            ["4k"] = large.Contains(StartupBounds(large)) && StartupBounds(large).Width > 3000,
            ["notMaximized"] = WindowState == FormWindowState.Normal,
            ["resizable"] = FormBorderStyle == FormBorderStyle.Sizable,
        };
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-startup-window.json"),
            System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    width = Width,
                    height = Height,
                    workWidth = work.Width,
                    workHeight = work.Height,
                    passed = checks.Values.All(x => x),
                    checks,
                }
            )
        );
    }
}
