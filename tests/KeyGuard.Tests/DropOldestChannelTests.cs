using KeyGuard.Core.Telemetry;
using Xunit;

namespace KeyGuard.Tests;

public sealed class DropOldestChannelTests
{
    [Fact]
    public async Task FullChannelDropsOnlyTheOldestUnreadItemAndDrainsOnCompletion()
    {
        var channel = new DropOldestChannel<int>(2);
        Assert.True(channel.Writer.TryWrite(1));
        Assert.True(channel.Writer.TryWrite(2));
        Assert.True(channel.Writer.TryWrite(3));
        Assert.True(channel.Writer.TryComplete());
        Assert.False(channel.Writer.TryWrite(4));
        Assert.False(channel.Reader.Completion.IsCompleted);

        Assert.True(channel.Reader.TryRead(out int first));
        Assert.Equal(2, first);
        Assert.True(channel.Reader.TryRead(out int second));
        Assert.Equal(3, second);
        Assert.False(channel.Reader.TryRead(out _));
        Assert.False(await channel.Reader.WaitToReadAsync(TestContext.Current.CancellationToken));
        await channel.Reader.Completion;
    }
}
