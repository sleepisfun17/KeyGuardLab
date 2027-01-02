using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.Persistence;

/// <summary>Presses and chatter of one key in all profiles.</summary>
/// <param name="AllPresses">Also counts switches that have since been changed.</param>
internal readonly record struct KeyUse(long AllPresses, long Presses, long Chatter);

/// <summary>Counts of both keys of a swap. "Before" is the switch each key had until then.</summary>
internal sealed record SwapTest(SwitchChange Change, KeyUse KeyBefore, KeyUse KeyAfter, KeyUse OtherBefore, KeyUse OtherAfter);

internal enum SwapOutcome { Waiting, FollowedSwitch, StayedOnKey, Gone, Both, OneKeyUnknownBefore }

/// <param name="Key">The key the outcome is about: the one that chattered before, or the one that chatters now.</param>
/// <param name="Waiting">Presses each key still needs.</param>
internal sealed record SwapResult(SwapOutcome Outcome, PhysicalKey Key, PhysicalKey Other,
    IReadOnlyList<(PhysicalKey Key, long Presses)> Waiting);

/// <summary>Finds keys to swap a chattering switch with, and reads what the swap showed.</summary>
internal static class SwapAdvisor
{
    public const int MaximumSuggestions = 3;
    public const int MinimumChatter = 10;
    public const double MinimumRate = 0.01;
    public const int MinimumPresses = 100;
    public const int MaximumPresses = 1000;
    private const int ClearChatter = 10;
    private const int LikelyChatter = 5;
    private const double LikelyRate = 0.005;
    private const double RareShare = 0.005;
    private const long RarePresses = 20;

    // Home, PgUp, End, PgDn: they neither type nor delete anything.
    private static readonly int[] MovesOnly = [0x147, 0x149, 0x14F, 0x151];
    // Esc, Tab, Backspace, Enter, modifiers, locks, F keys, PrtSc, Ins, Del, Win and Menu act on the open app or on Windows.
    private static readonly HashSet<int> Acts =
    [
        0x01, 0x0E, 0x0F, 0x1C, 0x1D, 0x2A, 0x36, 0x38, 0x39, 0x3A, 0x45, 0x46, 0x57, 0x58, .. Enumerable.Range(0x3B, 10),
        0x11C, 0x11D, 0x137, 0x138, 0x145, 0x152, 0x153, 0x15B, 0x15C, 0x15D
    ];

    public static bool NeedsTest(KeyUse use) =>
        use.Chatter >= MinimumChatter && ChatterRanking.Rate(use.Presses, use.Chatter) >= MinimumRate;

    /// <summary>Rarely used small keys without chatter that are safe to tap many times, best first.</summary>
    public static IReadOnlyList<PhysicalKey> Suggest(PhysicalKey key, KeyboardLayout layout,
        IReadOnlyDictionary<PhysicalKey, KeyUse> use)
    {
        long rare = Math.Max(RarePresses, (long)(use.Values.Sum(item => item.AllPresses) * RareShare));
        return layout.Keys
            .Where(geometry => geometry.Key is { } candidate && candidate != key && KeyboardLayouts.IsSmall(geometry) &&
                !Acts.Contains(KeyAddress.Encode(candidate)))
            .Select(geometry => geometry.Key!.Value)
            .Where(candidate => use.GetValueOrDefault(candidate) is { Chatter: 0 } counts && counts.AllPresses <= rare)
            .OrderBy(candidate => MovesOnly.Contains(KeyAddress.Encode(candidate)) ? 0 : 1)
            .ThenBy(candidate => use.GetValueOrDefault(candidate).AllPresses)
            .Take(MaximumSuggestions)
            .ToArray();
    }

    public static SwapResult Evaluate(SwapTest test)
    {
        PhysicalKey key = test.Change.Key;
        PhysicalKey other = test.Change.Other!.Value;
        bool keyBefore = NeedsTest(test.KeyBefore);
        bool otherBefore = NeedsTest(test.OtherBefore);
        double rate = Math.Max(keyBefore ? Rate(test.KeyBefore) : 0, otherBefore ? Rate(test.OtherBefore) : 0);
        // Rare chatter needs more presses before its absence means anything.
        long needed = rate == 0 ? MinimumPresses
            : Math.Clamp((long)Math.Ceiling(ClearChatter / rate), MinimumPresses, MaximumPresses);

        var waiting = new List<(PhysicalKey, long)>();
        foreach (var (candidate, after) in new[] { (key, test.KeyAfter), (other, test.OtherAfter) })
        {
            bool clear = after.Chatter >= ClearChatter && Chatters(after);
            if (!clear && after.Presses < needed)
            {
                waiting.Add((candidate, needed - after.Presses));
            }
        }
        if (waiting.Count > 0)
        {
            return new SwapResult(SwapOutcome.Waiting, key, other, waiting);
        }

        bool keyAfter = Chatters(test.KeyAfter);
        bool otherAfter = Chatters(test.OtherAfter);
        if (keyAfter && otherAfter)
        {
            return new SwapResult(SwapOutcome.Both, key, other, []);
        }
        if (!keyAfter && !otherAfter)
        {
            return new SwapResult(SwapOutcome.Gone, key, other, []);
        }
        if (keyBefore == otherBefore)
        {
            // Nothing says which key had the chatter before, so name the one that has it now.
            return keyAfter
                ? new SwapResult(SwapOutcome.OneKeyUnknownBefore, key, other, [])
                : new SwapResult(SwapOutcome.OneKeyUnknownBefore, other, key, []);
        }

        var (source, partner, stayed) = keyBefore ? (key, other, keyAfter) : (other, key, otherAfter);
        return new SwapResult(stayed ? SwapOutcome.StayedOnKey : SwapOutcome.FollowedSwitch, source, partner, []);
    }

    private static double Rate(KeyUse use) => ChatterRanking.Rate(use.Presses, use.Chatter);

    private static bool Chatters(KeyUse use) => use.Chatter >= LikelyChatter && Rate(use) >= LikelyRate;
}
