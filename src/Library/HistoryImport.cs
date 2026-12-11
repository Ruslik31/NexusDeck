sealed partial class Deck
{
    static Entry[] CleanHistoryImport(List<Entry> rows) => LibraryStore.CleanHistoryImport(rows);
}
