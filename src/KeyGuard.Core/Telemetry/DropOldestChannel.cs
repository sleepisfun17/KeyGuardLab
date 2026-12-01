using System.Threading.Channels;

namespace KeyGuard.Core.Telemetry;

/// <summary>A bounded channel for one producer and one consumer.</summary>
internal sealed class DropOldestChannel<T> : Channel<T> where T : struct
{
    private readonly Slot[] _slots;
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _published;
    private long _consumed;
    private bool _completed;
    private Exception? _completionError;

    public DropOldestChannel(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _slots = new Slot[capacity];
        Reader = new ReaderEndpoint(this);
        Writer = new WriterEndpoint(this);
    }

    private ref Slot GetSlot(long sequence) => ref _slots[(int)((sequence - 1) % _slots.Length)];

    private long NextSequence(long published) =>
        Math.Max(_consumed + 1, published - _slots.Length + 1);

    private bool HasReadableItem()
    {
        long published = Volatile.Read(ref _published);
        long next = NextSequence(published);
        return next <= published && Volatile.Read(ref GetSlot(next).Sequence) == next;
    }

    private void CompleteIfDrained()
    {
        if (!Volatile.Read(ref _completed) || Volatile.Read(ref _consumed) != Volatile.Read(ref _published))
        {
            return;
        }

        if (_completionError is { } error)
        {
            _drained.TrySetException(error);
        }
        else
        {
            _drained.TrySetResult();
        }
    }

    private struct Slot
    {
        public long Sequence;
        public T Item;
    }

    private sealed class WriterEndpoint(DropOldestChannel<T> channel) : ChannelWriter<T>
    {
        public override bool TryWrite(T item)
        {
            if (channel._completed)
            {
                return false;
            }

            long sequence = channel._published + 1;
            ref Slot slot = ref channel.GetSlot(sequence);

            // A negative stamp marks an overwrite in progress. Publish only the finished item.
            Interlocked.Exchange(ref slot.Sequence, -sequence);
            slot.Item = item;
            Volatile.Write(ref slot.Sequence, sequence);
            Volatile.Write(ref channel._published, sequence);
            return true;
        }

        public override ValueTask<bool> WaitToWriteAsync(CancellationToken cancellationToken = default) =>
            cancellationToken.IsCancellationRequested
                ? ValueTask.FromCanceled<bool>(cancellationToken)
                : ValueTask.FromResult(!Volatile.Read(ref channel._completed));

        public override bool TryComplete(Exception? error = null)
        {
            if (channel._completed)
            {
                return false;
            }

            channel._completionError = error;
            Volatile.Write(ref channel._completed, true);
            channel.CompleteIfDrained();
            return true;
        }
    }

    private sealed class ReaderEndpoint(DropOldestChannel<T> channel) : ChannelReader<T>
    {
        public override Task Completion => channel._drained.Task;

        public override bool TryRead(out T item)
        {
            item = default;
            long published = Volatile.Read(ref channel._published);
            long next = channel.NextSequence(published);
            if (next > published)
            {
                return false;
            }

            ref Slot slot = ref channel.GetSlot(next);
            if (Volatile.Read(ref slot.Sequence) != next)
            {
                return false;
            }

            T candidate = slot.Item;
            // Keep the copy between the two stamp reads, including for multiword samples.
            Thread.MemoryBarrier();
            if (Volatile.Read(ref slot.Sequence) != next)
            {
                return false;
            }

            item = candidate;
            Volatile.Write(ref channel._consumed, next);
            channel.CompleteIfDrained();
            return true;
        }

        public override async ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool completed = Volatile.Read(ref channel._completed);
                if (channel.HasReadableItem())
                {
                    return true;
                }

                if (completed)
                {
                    await Completion.ConfigureAwait(false);
                    return false;
                }

                // Only the consumer waits. The hook producer never signals or wakes a reader.
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
