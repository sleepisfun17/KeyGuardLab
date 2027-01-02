using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using Xunit;

namespace KeyGuard.Tests;

public sealed class KeyTileTests
{
    private static KeyTile Tile(PhysicalKey? key = null) =>
        new(new KeyGeometry("A", key ?? new PhysicalKey(0x1e), 0, 0, 48, 48));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(120, true)]
    public void DebounceMarkShowsOnlyAboveZero(int milliseconds, bool marked)
    {
        KeyTile tile = Tile();
        tile.DebounceMs = milliseconds;

        Assert.Equal(marked, tile.HasDebounce);
        Assert.Equal(marked, tile.Tooltip.Contains($"Debounce {milliseconds} ms", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, "Unused")]
    [InlineData(1, "Rare")]
    [InlineData(300, "Rare")]
    [InlineData(301, "Light")]
    [InlineData(1_800, "Light")]
    [InlineData(4_800, "Moderate")]
    [InlineData(9_000, "Frequent")]
    [InlineData(13_500, "Heavy")]
    [InlineData(13_501, "Highest")]
    [InlineData(30_000, "Highest")]
    public void PressBandsSpreadKeysBelowTheMostUsedOne(long presses, string label)
    {
        KeyTile tile = Tile();
        tile.ShowCounts(presses, 0, mostPresses: 30_000);

        Assert.Equal(label, KeyTile.PressLegend[tile.Heat.PressBand].Label);
        Assert.Equal(KeyTile.PressLegend[tile.Heat.PressBand].TextKey, tile.TextKey);
    }

    [Fact]
    public void ALitKeyHasDarkTextWhateverItsHeat()
    {
        KeyTile tile = Tile();
        string resting = tile.TextKey;
        int changes = 0;
        tile.PropertyChanged += (_, args) => changes += args.PropertyName == nameof(KeyTile.TextKey) ? 1 : 0;

        tile.IsHighlighted = true;
        Assert.Equal("HeatDarkTextBrush", tile.TextKey);

        tile.IsHighlighted = false;
        Assert.Equal(resting, tile.TextKey);

        tile.IsBlockedFlash = true;
        Assert.Equal("HeatDarkTextBrush", tile.TextKey);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void HardwareFunctionKeysNeverShowTheMark()
    {
        var tile = new KeyTile(new KeyGeometry("Fn", null, 0, 0, 48, 48)) { DebounceMs = 12 };

        Assert.False(tile.HasDebounce);
        Assert.DoesNotContain("Debounce", tile.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void TooltipListsDebounceBeforeTheSuggestion()
    {
        KeyTile tile = Tile();
        tile.DebounceMs = 8;
        tile.SuggestedDebounceMs = 14;

        Assert.EndsWith("· Debounce 8 ms · Try 14 ms", tile.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void AChangedSwitchIsMarkedAndNamedInTheTooltip()
    {
        KeyGeometry key = KeyboardLayouts.Presets[2].Keys.First(key => key.Label == "A");
        var tile = new KeyTile(key);
        Assert.False(tile.HasSwitchChange);

        var changed = new List<string?>();
        tile.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        var time = new DateTimeOffset(new DateTime(2026, 12, 31, 5, 55, 0, DateTimeKind.Local));
        var swap = new SwitchChange(1, time, time, key.Key!.Value, new PhysicalKey(0x49, true));
        tile.SwitchChangeText = MainViewModel.DescribeSwitch(swap, key.Key.Value, time.AddDays(3));

        Assert.True(tile.HasSwitchChange);
        Assert.Contains(nameof(KeyTile.HasSwitchChange), changed);
        Assert.Contains(nameof(KeyTile.Tooltip), changed);
        Assert.EndsWith(" · Switch from PgUp since Dec 31", tile.Tooltip);
        Assert.Equal("New switch since Dec 31", MainViewModel.DescribeSwitch(swap with { Other = null }, key.Key.Value, time.AddDays(3)));
    }

    [Fact]
    public void ChangingDebounceNotifiesTheMarkAndTooltip()
    {
        KeyTile tile = Tile();
        var changed = new List<string?>();
        tile.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        tile.DebounceMs = 10;

        Assert.Contains(nameof(KeyTile.HasDebounce), changed);
        Assert.Contains(nameof(KeyTile.Tooltip), changed);
    }

    [Fact]
    public void InheritedProfileDefaultHidesPerKeyCornerAndNotesDefaultInTooltip()
    {
        KeyTile tile = Tile();
        tile.DebounceMs = 15;
        tile.IsDefaultDebounce = true;

        Assert.False(tile.HasDebounce);
        Assert.Contains("Debounce 15 ms (default)", tile.Tooltip, StringComparison.Ordinal);

        tile.IsDefaultDebounce = false;
        tile.DebounceMs = 40;
        Assert.True(tile.HasDebounce);
        Assert.Contains("Debounce 40 ms", tile.Tooltip, StringComparison.Ordinal);
        Assert.DoesNotContain("(default)", tile.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitZeroOverrideNotesDebounceOffInTooltip()
    {
        KeyTile tile = Tile();
        tile.DebounceMs = 0;
        tile.IsZeroOverride = true;

        Assert.False(tile.HasDebounce);
        Assert.Contains("Debounce off (override)", tile.Tooltip, StringComparison.Ordinal);
    }
}
