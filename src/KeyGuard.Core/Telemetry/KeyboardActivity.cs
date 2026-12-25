using System.Diagnostics;
using System.Threading.Channels;
using KeyGuard.Core.Filtering;

namespace KeyGuard.Core.Telemetry;

public readonly record struct KeyPressCounts(PhysicalKey Key, uint Presses, uint Blocked);

public readonly record struct KeyInterval(PhysicalKey Key, long GapTicks, bool Blocked);

/// <summary>Accumulates counts for one hook session and streams recent short intervals to one reader.</summary>
public sealed class KeyboardActivity
{
    private static readonly long IntervalLimit = Stopwatch.Frequency * ChatterFilterEngine.MaximumThresholdMilliseconds / 1000;
    private readonly KeyState[] _keys = new KeyState[512];
    private readonly DropOldestChannel<KeyInterval> _intervals = new(1024);
    private bool _trackRecentPresses;

    public ChannelReader<KeyInterval> Intervals => _intervals.Reader;

    public bool TrackRecentPresses
    {
        set => Volatile.Write(ref _trackRecentPresses, value);
    }

    public bool WasPressedAfter(PhysicalKey key, long timestamp) =>
        key.IsSupported && Volatile.Read(ref _keys[key.Index].VisualPressTimestamp) > timestamp;

    /// <summary>Whether a press was blocked as chatter after <paramref name="timestamp"/>.</summary>
    public bool WasBlockedAfter(PhysicalKey key, long timestamp) =>
        key.IsSupported && Volatile.Read(ref _keys[key.Index].VisualBlockTimestamp) > timestamp;

    public bool IsKeyDown(PhysicalKey key) =>
        key.IsSupported && Volatile.Read(ref _keys[key.Index].IsDown);

    internal void Observe(PhysicalKey key, bool isDown, ChatterSample? chatter)
    {
        if (!key.IsSupported)
        {
            return;
        }

        ref KeyState state = ref _keys[key.Index];
        if (!isDown)
        {
            if (state.IsDown)
            {
                Volatile.Write(ref state.IsDown, false);
                state.Release = Stopwatch.GetTimestamp();
                state.HasRelease = true;
            }

            return;
        }

        if (state.IsDown)
        {
            return;
        }

        Volatile.Write(ref state.IsDown, true);
        if (Volatile.Read(ref _trackRecentPresses))
        {
            long now = Stopwatch.GetTimestamp();
            Volatile.Write(ref state.VisualPressTimestamp, now);
            if (chatter.HasValue)
            {
                Volatile.Write(ref state.VisualBlockTimestamp, now);
            }
        }

        // Keep each press and its blocked flag in the same atomic snapshot.
        Interlocked.Add(ref state.Counts, chatter.HasValue ? (1L << 32) + 1 : 1);
        if (chatter is { } blocked)
        {
            _intervals.Writer.TryWrite(new KeyInterval(key, blocked.GapTicks, Blocked: true));
        }
        else if (state.HasRelease)
        {
            long gap = Stopwatch.GetTimestamp() - state.Release;
            if (gap >= 0 && gap <= IntervalLimit)
            {
                _intervals.Writer.TryWrite(new KeyInterval(key, gap, Blocked: false));
            }
        }
    }

    public IReadOnlyList<KeyPressCounts> DrainCounts()
    {
        var counts = new List<KeyPressCounts>();
        for (int index = 0; index < _keys.Length; index++)
        {
            if (Volatile.Read(ref _keys[index].Counts) == 0)
            {
                continue;
            }

            ulong packed = (ulong)Interlocked.Exchange(ref _keys[index].Counts, 0);
            var key = new PhysicalKey((ushort)(index & 255), index >= 256);
            counts.Add(new KeyPressCounts(key, (uint)packed, (uint)(packed >> 32)));
        }

        return counts;
    }

    internal void Complete(Exception? error) => _intervals.Writer.TryComplete(error);

    internal void ResetPressState()
    {
        foreach (ref KeyState state in _keys.AsSpan())
        {
            Volatile.Write(ref state.IsDown, false);
            state.HasRelease = false;
        }
    }

    private struct KeyState
    {
        public bool IsDown;
        public bool HasRelease;
        public long Release;
        public long Counts;
        public long VisualPressTimestamp;
        public long VisualBlockTimestamp;
    }
}
