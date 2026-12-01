using KeyGuard.Core.Windows;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ForegroundBypassRulesTests
{
    [Theory]
    [InlineData(@"C:\Games\Riot\valorant-win64-shipping.EXE")]
    [InlineData(@"D:\Steam\r5apex.exe")]
    [InlineData(@"D:\Steam\CS2.EXE")]
    [InlineData(@"C:\Riot Games\League of Legends.exe")]
    [InlineData(@"C:\Steam\dota2.exe")]
    public void DefaultRulesMatchExecutableNamesWithoutCaseSensitivity(string path)
    {
        var rules = new ForegroundBypassRules(ForegroundBypassRules.DefaultExecutables);
        Assert.True(rules.Matches(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\Games\backup-cs2.exe")]
    [InlineData(@"C:\Games\cs2.exe.old")]
    [InlineData(@"C:\Games\cs2.exe\launcher.exe")]
    public void DefaultRulesRejectUnresolvedPathsAndPartialMatches(string? path)
    {
        var rules = new ForegroundBypassRules(ForegroundBypassRules.DefaultExecutables);
        Assert.False(rules.Matches(path));
    }

    [Fact]
    public void AnAbsoluteRuleMatchesOnlyThatNormalizedInstallPath()
    {
        var rules = new ForegroundBypassRules([@"  C:\Games\Test Game.exe  "]);
        Assert.True(rules.Matches("c:/games/./TEST GAME.exe"));
        Assert.False(rules.Matches(@"D:\Games\Test Game.exe"));
    }

    [Theory]
    [InlineData("*.exe")]
    [InlineData(@"games\test.exe")]
    [InlineData("test.exe.old")]
    public void ListEditorRejectsPatternsAndRelativePaths(string entry) =>
        Assert.False(ForegroundBypassRules.IsValidEntry(entry));
}
