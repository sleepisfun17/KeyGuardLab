using System.Globalization;
using KeyGuard.App.Models;
using KeyGuard.App.ViewModels;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using Xunit;

namespace KeyGuard.Tests;

public sealed class MomentInputTests
{
    private static readonly DateTime Today = new(2027, 1, 3, 9, 30, 0);

    [Theory]
    [InlineData("17:30", "17:30")]
    [InlineData("1730", "17:30")]
    [InlineData("930", "09:30")]
    [InlineData("9:05", "09:05")]
    [InlineData("0000", "00:00")]
    [InlineData("9", "09:00")]
    [InlineData("17.30", "17:30")]
    [InlineData(" 17 30 ", "17:30")]
    [InlineData("１７：３０", "17:30")]
    [InlineData("2400", null)]
    [InlineData("1760", null)]
    [InlineData("17:3", null)]
    [InlineData("12345", null)]
    [InlineData("-930", null)]
    [InlineData("", null)]
    public void TimesCanBeTypedShort(string text, string? expected) =>
        Assert.Equal(expected, MomentInput.TryReadTime(text, out TimeOnly time) ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : null);

    [Theory]
    [InlineData("ja-JP", "1231", "2026-12-31")]
    [InlineData("ja-JP", "0103", "2027-01-03")]
    [InlineData("ja-JP", "103", "2027-01-03")]
    [InlineData("ja-JP", "0104", "2026-01-04")]
    [InlineData("ja-JP", "12/31", "2026-12-31")]
    [InlineData("ja-JP", "１２３１", "2026-12-31")]
    [InlineData("ja-JP", "20261231", "2026-12-31")]
    [InlineData("ja-JP", "2026/12/31", "2026-12-31")]
    [InlineData("ja-JP", "2026年12月31日", "2026-12-31")]
    [InlineData("ja-JP", "0229", "2024-02-29")]
    [InlineData("en-US", "12312026", "2026-12-31")]
    [InlineData("en-GB", "3112", "2026-12-31")]
    [InlineData("en-GB", "31/12", "2026-12-31")]
    [InlineData("en-GB", "31122026", "2026-12-31")]
    [InlineData("en-GB", "131", null)]
    [InlineData("ja-JP", "1331", null)]
    [InlineData("ja-JP", "0230", null)]
    [InlineData("ja-JP", "5", null)]
    [InlineData("ja-JP", "99999999", null)]
    [InlineData("ja-JP", "", null)]
    public void DatesWithoutAYearAreTheLatestPastOnes(string culture, string text, string? expected) =>
        Assert.Equal(expected, MomentInput.TryReadDate(text, Today, CultureInfo.GetCultureInfo(culture), out DateTime date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null);

    [Fact]
    public void TheDraftShowsWhatWasUnderstood()
    {
        var profile = new KeyboardProfile();
        var draft = new SwitchChangeDraft(new PhysicalKey(0x1E), KeyboardLayouts.Presets[4], profile, [profile], () => Today);
        CultureInfo japanese = CultureInfo.GetCultureInfo("ja-JP");

        Assert.False(draft.TryTypeDate("2027年1月3日", japanese)); // The picker's own text is not new input.
        Assert.True(draft.TryTypeDate("1231", japanese));
        Assert.Equal(new DateTime(2026, 12, 31), draft.Date);
        draft.Time = "555";
        draft.TidyTime();
        Assert.Equal("05:55", draft.Time);
        draft.Time = "99";
        draft.TidyTime();
        Assert.Equal("99", draft.Time);
    }
}
