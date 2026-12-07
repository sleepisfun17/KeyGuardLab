using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
using Xunit;

namespace KeyGuard.Tests;

public sealed class PendingTelemetryTests
{
    [Fact]
    public void FailedWriteKeepsBatchesAndALaterSuccessDrainsThemInOrder()
    {
        var pending = new Queue<TelemetryBatch>();
        MainViewModel.EnqueuePending(pending, Batch("first"));
        MainViewModel.EnqueuePending(pending, Batch("second"));

        Assert.Equal("disk full", MainViewModel.DrainPending(pending, _ => throw new IOException("disk full")));
        Assert.Equal(["first", "second"], pending.Select(batch => batch.Id));

        var written = new List<string>();
        Assert.Null(MainViewModel.DrainPending(pending, batch => written.Add(batch.Id)));
        Assert.Equal(["first", "second"], written);
        Assert.Empty(pending);
    }

    [Fact]
    public void QueueDropsTheOldestBatchesAtItsLimit()
    {
        var pending = new Queue<TelemetryBatch>();
        for (int i = 0; i < MainViewModel.MaximumPendingBatches + 2; i++)
        {
            MainViewModel.EnqueuePending(pending, Batch(i.ToString()));
        }

        Assert.Equal(MainViewModel.MaximumPendingBatches, pending.Count);
        Assert.Equal("2", pending.Peek().Id);
    }

    private static TelemetryBatch Batch(string id) => new(id, "typing", DateTimeOffset.UnixEpoch, [], []);
}
