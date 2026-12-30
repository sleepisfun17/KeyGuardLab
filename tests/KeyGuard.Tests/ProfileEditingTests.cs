using KeyGuard.App.ViewModels;
using KeyGuard.Core.Profiles;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ProfileEditingTests
{
    private static readonly KeyboardProfile Typing = new() { Name = "Typing" };
    private static readonly KeyboardProfile Gaming = new() { Name = "Gaming" };
    private static readonly KeyboardProfile Work = new() { Name = "Work" };

    [Fact]
    public void NamesMustBePresentAndUniqueIgnoringCase()
    {
        KeyboardProfile[] profiles = [Typing, Gaming];

        Assert.NotNull(MainViewModel.ProfileNameError(profiles, ""));
        Assert.NotNull(MainViewModel.ProfileNameError(profiles, "gaming"));
        Assert.NotNull(MainViewModel.ProfileNameError(profiles, "GAMING", Typing));
        Assert.Null(MainViewModel.ProfileNameError(profiles, "TYPING", Typing));
        Assert.Null(MainViewModel.ProfileNameError(profiles, "Office", Typing));
    }

    [Fact]
    public void TheOnlyProfileCannotBeDeleted()
    {
        Assert.False(MainViewModel.CanDeleteProfile(1));
        Assert.True(MainViewModel.CanDeleteProfile(2));
    }

    [Fact]
    public void DeletingSelectsTheNextProfileOrThePreviousOneAtTheEnd()
    {
        KeyboardProfile[] profiles = [Typing, Gaming, Work];

        Assert.Same(Gaming, MainViewModel.ProfileAfterDelete(profiles, Typing));
        Assert.Same(Work, MainViewModel.ProfileAfterDelete(profiles, Gaming));
        Assert.Same(Gaming, MainViewModel.ProfileAfterDelete(profiles, Work));
    }

    [Fact]
    public void RenamingNotifiesPickers()
    {
        var profile = new KeyboardProfile();
        var changed = new List<string?>();
        profile.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        profile.Name = "Office";
        profile.Name = "Office";

        Assert.Equal([nameof(KeyboardProfile.Name)], changed);
    }

    [Theory]
    [InlineData(0, false, "0 ms leaves filtering off")]
    [InlineData(0, true, "0 ms leaves filtering off")]
    [InlineData(15, false, "Using profile default (15 ms)")]
    [InlineData(15, true, "Override · profile default is 15 ms")]
    public void ThresholdHintReflectsProfileDefaultAndOverrideState(int defaultMs, bool hasOverride, string expected) =>
        Assert.Equal(expected, MainViewModel.FormatThresholdHint(defaultMs, hasOverride));
}
