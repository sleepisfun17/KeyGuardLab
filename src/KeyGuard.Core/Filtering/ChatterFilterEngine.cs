using System.Diagnostics;

namespace KeyGuard.Core.Filtering;

public readonly record struct PhysicalKey(ushort ScanCode, bool IsExtended = false)
{
    internal bool IsSupported => ScanCode is > 0 and <= byte.MaxValue;
    internal int Index => ScanCode + (IsExtended ? 256 : 0);

    // Left and right Ctrl, Shift and Alt. They type nothing, so pressing one again cannot duplicate a character.
    internal bool IsModifier => ScanCode is 0x1D or 0x2A or 0x36 or 0x38;

    // Pressing Caps Lock, Num Lock or Scroll Lock again would undo the first press.
    internal bool IsLock => ScanCode is 0x3A or 0x45 or 0x46;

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

    /// <summary>How long a blocked key other than a modifier must stay held before it is restored.</summary>
    internal long HeldRestoreDelayTicks { get; set; } = Stopwatch.Frequency / 2;

    public ChatterFilterEngine(
        IReadOnlyDictionary<PhysicalKey, int>? keyThresholdMilliseconds = null,
        int defaultThresholdMilliseconds = 0)
    {
        ApplyThresholds(defaultThresholdMilliseconds, keyThresholdMilliseconds);
    }

    public void ApplyThresholds(
        int defaultThresholdMilliseconds,
        IReadOnlyDictionary<PhysicalKey, int>? keyThresholdMilliseconds = null)
    {
        long defaultTicks = ToThresholdTicks(defaultThresholdMilliseconds);
        long[]? overrides = null;
        if (keyThresholdMilliseconds is { Count: > 0 })
        {
            overrides = new long[_thresholds.Length];
            Array.Fill(overrides, -1L);
            foreach (var (key, milliseconds) in keyThresholdMilliseconds)
            {
                if (!key.IsSupported)
                {
                    throw new ArgumentException("A threshold requires a supported scan code.", nameof(keyThresholdMilliseconds));
                }

                overrides[key.Index] = ToThresholdTicks(milliseconds);
            }
        }

        for (int index = 0; index < _thresholds.Length; index++)
        {
            long ticks = overrides is not null && overrides[index] >= 0 ? overrides[index] : defaultTicks;
            Volatile.Write(ref _thresholds[index], ticks);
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
            if (previousPress != PressState.Up)
            {
                state.LastRelease = timestamp ?? Stopwatch.GetTimestamp();
                state.HasRelease = true;
            }

            return previousPress == PressState.Suppressed ? new FilterDecision(Suppress: true) : default;
        }

        // A down with no intervening up can be typematic repeat, even after a suppressed down.
        if (state.Press == PressState.Up && state.HasRelease)
        {
            long now = timestamp ?? Stopwatch.GetTimestamp();
            long gap = now - state.LastRelease;
            if (gap >= 0 && gap < threshold)
            {
                state.Press = PressState.Suppressed;
                state.RestoreAt = key.IsLock ? long.MaxValue
                    : key.IsModifier ? state.LastRelease + threshold
                    : now + HeldRestoreDelayTicks;
                return new FilterDecision(Suppress: true, new ChatterSample(key, now, gap));
            }
        }

        state.Press = PressState.Forwarded;
        return default;
    }

    /// <summary>
    /// Sends the missing down for blocked keys that are still held. Call on the input thread.
    /// The callback sends one transition and returns whether Windows accepted it.
    /// </summary>
    /// <returns>Whether any blocked key is still waiting to be restored.</returns>
    internal bool RestoreHeldKeys(long now, Func<PhysicalKey, bool, bool> send)
    {
        bool waiting = false;
        for (int index = 0; index < _keys.Length; index++)
        {
            ref KeyState state = ref _keys[index];
            if (state.Press != PressState.Suppressed || state.RestoreAt == long.MaxValue)
            {
                continue;
            }

            if (now < state.RestoreAt)
            {
                waiting = true;
                continue;
            }

            // Sending can re-enter Process, so a release that arrives meanwhile must already be forwarded.
            var key = new PhysicalKey((ushort)(index & 255), index >= 256);
            state.Press = PressState.Forwarded;
            bool sent = send(key, true);
            if (sent && state.Press != PressState.Forwarded)
            {
                // The key was released while sending. Do not leave it stuck down.
                send(key, false);
            }
            else if (!sent && state.Press == PressState.Forwarded)
            {
                state.Press = PressState.Suppressed;
                state.RestoreAt = long.MaxValue;
            }
        }

        return waiting;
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
        public long RestoreAt;
        public bool HasRelease;
    }

    private enum PressState : byte
    {
        Up,
        Forwarded,
        Suppressed
    }
}
