using System.Text.Json;
using System.Text.RegularExpressions;

sealed partial class Deck
{
    static Entry[] CleanHistoryImport(List<Entry> rows)
    {
        if (rows.Count > 10_000)
            throw new InvalidOperationException(L("This file is too large to import into Nexus Deck history."));
        return rows.Where(m =>
                m != null && m.uid != null && Regex.IsMatch(m.uid, @"^\d{1,22}$") && m.game != null && ValidGame(m.game)
            )
            .DistinctBy(m => m.uid)
            .ToArray();
    }
}
