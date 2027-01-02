using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;

namespace KeyGuard.App.ViewModels;

internal sealed record SwapSuggestion(PhysicalKey Key, string Name, string Presses)
{
    // Screen readers use this as the item's name.
    public override string ToString() => $"{Name}, {Presses}";
}

/// <summary>The swap test in the Key Inspector: what to swap, how far the test is, or its result.</summary>
internal sealed record SwapCard(string Title, string Text, IReadOnlyList<SwapSuggestion> Suggestions, bool IsWaiting)
{
    public bool HasSuggestions => Suggestions.Count != 0;

    public static SwapCard? ForSuggestions(PhysicalKey key, IReadOnlyList<PhysicalKey> candidates,
        IReadOnlyDictionary<PhysicalKey, KeyUse> use)
    {
        if (candidates.Count == 0)
        {
            return null;
        }

        string name = KeyboardLayouts.NameFor(key);
        return new SwapCard("Is it the switch or the keyboard?",
            $"Swap the switch in {name} with one of these, then see which key chatters. They are rarely used and have no chatter. " +
            "This is easy only if your switches pull out without soldering.",
            candidates.Select(candidate => new SwapSuggestion(candidate, KeyboardLayouts.NameFor(candidate),
                use.GetValueOrDefault(candidate).AllPresses is var presses && presses == 1 ? "1 press" : $"{presses:N0} presses")).ToArray(),
            IsWaiting: false);
    }

    public static SwapCard ForTest(SwapTest test)
    {
        SwapResult result = SwapAdvisor.Evaluate(test);
        string key = KeyboardLayouts.NameFor(result.Key);
        string other = KeyboardLayouts.NameFor(result.Other);
        var (title, text) = result.Outcome switch
        {
            SwapOutcome.Waiting => ("Testing the swap",
                $"Presses still needed: {string.Join(" and ", result.Waiting.Select(item => $"{item.Presses:N0} more on {KeyboardLayouts.NameFor(item.Key)}"))}. " +
                "Type as usual, or tap the key at a normal speed."),
            SwapOutcome.FollowedSwitch => ("The chatter followed the switch",
                $"The switch now in {other} is faulty, so replace it. The socket of {key} looks fine."),
            SwapOutcome.StayedOnKey => ($"The chatter stayed on {key}",
                $"The switch now in {other} looks fine. Check the socket or solder of {key}."),
            SwapOutcome.Gone => ("The chatter is gone",
                "It was probably a loose or dirty contact. Keep using both keys and watch them."),
            SwapOutcome.Both => ("Both keys chatter",
                $"There may be two faults. Test {key} and {other} with a switch you know is good."),
            _ => ($"Only {key} chatters now",
                $"There is no clear chatter saved from before the swap. If {other} had it then, the switch now in {key} is faulty. " +
                $"If {key} had it, check its socket or solder.")
        };
        return new SwapCard(title, text, [], result.Outcome == SwapOutcome.Waiting);
    }

    // The list is rebuilt on each refresh, so compare its items.
    public bool Equals(SwapCard? other) => other is not null && Title == other.Title && Text == other.Text &&
        IsWaiting == other.IsWaiting && Suggestions.SequenceEqual(other.Suggestions);

    public override int GetHashCode() => HashCode.Combine(Title, Text, IsWaiting, Suggestions.Count);
}
