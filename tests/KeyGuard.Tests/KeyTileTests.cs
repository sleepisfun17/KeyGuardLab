using KeyGuard.App.Models;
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
    public void ChangingDebounceNotifiesTheMarkAndTooltip()
    {
        KeyTile tile = Tile();
        var changed = new List<string?>();
        tile.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        tile.DebounceMs = 10;

        Assert.Contains(nameof(KeyTile.HasDebounce), changed);
        Assert.Contains(nameof(KeyTile.Tooltip), changed);
    }
}
