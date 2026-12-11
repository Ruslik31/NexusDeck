using System.Text.Json;

sealed partial class Deck
{
    void VerifyHistoryImport()
    {
        var rows = Enumerable
            .Range(1, 1500)
            .Select(i => new Entry(i.ToString(), "QA " + i, "skyrimspecialedition", i))
            .ToList();
        rows.Add(new Entry("invalid", "ignored", "skyrimspecialedition"));
        rows.Add(rows[0]);
        var cleaned = CleanHistoryImport(rows);
        var added = MergeHistory(cleaned).added;
        bool refusesOversized = false;
        try
        {
            CleanHistoryImport(Enumerable.Repeat(rows[0], 10001).ToList());
        }
        catch (InvalidOperationException)
        {
            refusesOversized = true;
        }
        var checks = new
        {
            cleaned = cleaned.Length,
            merged = added,
            refusesOversized,
            passed = cleaned.Length == 1500 && added == 1500 && refusesOversized,
        };
        File.WriteAllText(
            Path.Combine(AppContext.BaseDirectory, "qa-history-import.json"),
            JsonSerializer.Serialize(checks)
        );
    }
}
