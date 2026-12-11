using System.Text.Json;

public class DownloadQueueTests
{
    static NexusFile File(int id, string name = "Archive") => new(id, name, "1.0", "MAIN", 0, 100, true);

    static Transfer Add(DownloadQueue queue, string uid, int file, int limit = 8, string? folder = null) =>
        queue.TryAdd(uid, File(file), false, folder, limit, out _)!;

    [Fact]
    public void NewDownloadsGoOnTopAsQueued()
    {
        var queue = new DownloadQueue();
        var first = Add(queue, "1", 10);
        var second = Add(queue, "2", 20);
        Assert.Equal([second, first], queue.Items);
        Assert.Equal("queued", first.Status);
        Assert.Equal(100, first.Expected);
        Assert.Equal(("1", 10), (first.ModUid, first.FileId));
        Assert.True(queue.IsQueued("1", 10));
        Assert.False(queue.IsQueued("1", 11));
    }

    [Fact]
    public void SameActiveFileIsRefused()
    {
        var queue = new DownloadQueue();
        Add(queue, "1", 10);
        Assert.Null(queue.TryAdd("1", File(10), false, null, 8, out var refusal));
        Assert.Equal("This file is already queued.", refusal);
        Assert.Single(queue.Items);
    }

    [Fact]
    public void EndedFileCanBeQueuedAgain()
    {
        var queue = new DownloadQueue();
        Add(queue, "1", 10).Status = "error";
        Assert.False(queue.IsQueued("1", 10));
        Assert.NotNull(queue.TryAdd("1", File(10), false, null, 8, out _));
    }

    [Fact]
    public void LimitCountsOnlyActiveDownloads()
    {
        var queue = new DownloadQueue();
        Add(queue, "1", 1).Status = "active";
        Add(queue, "2", 2).Status = "link";
        Add(queue, "3", 3).Status = "complete";
        Assert.Null(queue.TryAdd("4", File(4), false, null, 2, out var refusal));
        Assert.Equal("The queue is full. Wait or cancel one of the downloads.", refusal);
        Assert.NotNull(queue.TryAdd("4", File(4), false, null, 3, out _));
    }

    [Fact]
    public void AuthorizationEntryOfTheSameFileIsReplaced()
    {
        var queue = new DownloadQueue();
        var waiting = Add(queue, "1", 10);
        waiting.Status = "authorization";
        Add(queue, "1", 10);
        Assert.Single(queue.Items);
        Assert.DoesNotContain(waiting, queue.Items);
    }

    [Fact]
    public void OldestEndedDownloadIsDroppedPastTheLimit()
    {
        var queue = new DownloadQueue();
        var oldest = Add(queue, "0", 1);
        for (int i = 1; i < DownloadQueue.Kept; i++)
            Add(queue, i.ToString(), 1).Status = "complete";
        oldest.Status = "queued";
        var endedOldest = queue.Items[^2];
        Add(queue, "new", 1);
        Assert.Equal(DownloadQueue.Kept, queue.Items.Count);
        Assert.Contains(oldest, queue.Items);
        Assert.DoesNotContain(endedOldest, queue.Items);
    }

    [Fact]
    public void ListMayGrowWhenEverythingIsActive()
    {
        var queue = new DownloadQueue();
        for (int i = 0; i <= DownloadQueue.Kept; i++)
            Add(queue, i.ToString(), 1, limit: 100);
        Assert.Equal(DownloadQueue.Kept + 1, queue.Items.Count);
    }

    [Fact]
    public void CancelStopsOnlyActiveDownloads()
    {
        var queue = new DownloadQueue();
        var running = Add(queue, "1", 1);
        var done = Add(queue, "2", 2);
        done.Status = "complete";
        queue.Cancel(running.Id);
        queue.Cancel(done.Id);
        queue.Cancel("missing");
        Assert.True(running.Cancel.IsCancellationRequested);
        Assert.False(done.Cancel.IsCancellationRequested);
    }

    [Fact]
    public void RowsLeaveOutCollectionDownloads()
    {
        var queue = new DownloadQueue();
        Add(queue, "1", 1, folder: @"C:\collection");
        var shown = Add(queue, "2", 2);
        var rows = JsonSerializer.SerializeToElement(
            queue.Rows(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        var row = Assert.Single(rows.EnumerateArray());
        Assert.Equal(shown.Id, row.GetProperty("id").GetString());
        Assert.Equal("2", row.GetProperty("modUid").GetString());
        Assert.Equal("queued", row.GetProperty("status").GetString());
    }
}
