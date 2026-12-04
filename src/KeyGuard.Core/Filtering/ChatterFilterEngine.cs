using System.Diagnostics;

namespace KeyGuard.Core.Filtering;

public readonly record struct PhysicalKey(ushort ScanCode, bool IsExtended = false)
{
    internal bool IsSupported => ScanCode is > 0 and <= byte.MaxValue;
    internal int Index => ScanCode + (IsExtended ? 256 : 0);

    // Some Windows keyboard input reports Right Shift with the extended flag.
    internal static PhysicalKey FromWindowsScanCode(ushort scanCode, bool isExtended) =>
        new(scanCode, isExtended && scanCode != 0x36);
}

public readonly record struct ChatterSample(PhysicalKey Key, long Timestamp, long GapTicks);

public readonly record struct FilterDecision(bool Suppress, ChatterSample? Chatter = null);

/// <summary>Evaluates input on one thread. Thresholds can be updated from the settings thread.</summary>
public sealed class ChatterFilterEngine
{
    public const int MaximumThresholdMilliseconds = 120;

    private readonly long[] _thresholds = new long[512];
    private readonly KeyState[] _keys = new KeyState[512];

    public ChatterFilterEngine(
        IReadOnlyDictionary<PhysicalKey, int>? keyThresholdMilliseconds = null,
        int defaultThresholdMilliseconds = 0)
    {
        Array.Fill(_thresholds, ToThresholdTicks(defaultThresholdMilliseconds));
        if (keyThresholdMilliseconds is null)
        {
            return;
        }

        foreach (var (key, milliseconds) in keyThresholdMilliseconds)
        {
            SetThreshold(key, milliseconds);
        }
    }

    public void SetThreshold(PhysicalKey key, int milliseconds)
    {
        if (!key.IsSupported)
        {
            throw new ArgumentException("A threshold requires a supported scan code.", nameof(key));
        }

        Volatile.Write(ref _thresholds[key.Index], ToThresholdTicks(milliseconds));
    }

    public FilterDecision Process(PhysicalKey key, bool isDown, bool isInjected = false, long? timestamp = null)
    {
        if (isInjected || !key.IsSupported)
        {
            return default;
        }

        int index = key.Index;
        ref KeyState state = ref _keys[index];
        long threshold = Volatile.Read(ref _thresholds[index]);
        if (threshold == 0 && state.Press != PressState.Suppressed)
        {
            state.Press = isDown ? PressState.Forwarded : PressState.Up;
            state.HasRelease = false;
            return default;
        }

        if (!isDown)
        {
            PressState previousPress = state.Press;
            state.Press = PressState.Up;
            if (previousPress == PressState.Suppressed)
            {
                return new FilterDecision(Suppress: true);
            }

            if (previousPress == PressState.Forwarded)
            {
                state.LastRelease = timestamp ?? Stopwatch.GetTimestamp();
                state.HasRelease = true;
            }

            return default;
        }

        // A down with no intervening up can be typematic repeat, even after a suppressed down.
        if (state.Press == PressState.Up && state.HasRelease)
        {
            long now = timestamp ?? Stopwatch.GetTimestamp();
            long gap = now - state.LastRelease;
            if (gap >= 0 && gap < threshold)
            {
                state.Press = PressState.Suppressed;
                return new FilterDecision(Suppress: true, new ChatterSample(key, now, gap));
            }
        }

        state.Press = PressState.Forwarded;
        return default;
    }

    internal void Reset() => Array.Clear(_keys);

    private static long ToThresholdTicks(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(milliseconds, MaximumThresholdMilliseconds);
        return (Stopwatch.Frequency * milliseconds + 999) / 1000;
    }

    private struct KeyState
    {
        public PressState Press;
        public long LastRelease;
        public bool HasRelease;
    }

    private enum PressState : byte
    {
        Up,
        Forwarded,
        Suppressed
    }
}
