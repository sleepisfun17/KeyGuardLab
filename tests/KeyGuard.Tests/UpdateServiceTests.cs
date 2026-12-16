using KeyGuard.App.Updates;
using Xunit;

namespace KeyGuard.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("v0.1.2-alpha.1", 0, 1, 2, "alpha.1")]
    [InlineData("0.1.10", 0, 1, 10, null)]
    [InlineData("V1.2.3-beta.2+build123", 1, 2, 3, "beta.2")]
    [InlineData("1.0", 1, 0, 0, null)]
    public void TryParse_ValidVersions_Succeeds(string raw, int major, int minor, int patch, string? prerelease)
    {
        bool parsed = AppVersion.TryParse(raw, out AppVersion version);

        Assert.True(parsed);
        Assert.Equal(major, version.Major);
        Assert.Equal(minor, version.Minor);
        Assert.Equal(patch, version.Patch);
        Assert.Equal(prerelease, version.Prerelease);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-version")]
    [InlineData("1.2.3-")]
    public void TryParse_InvalidVersions_ReturnsFalse(string? raw)
    {
        Assert.False(AppVersion.TryParse(raw, out _));
    }

    [Theory]
    [InlineData("0.1.10", "0.1.9")]
    [InlineData("0.1.2", "0.1.2-alpha.1")]
    [InlineData("0.1.2-beta.1", "0.1.2-alpha.2")]
    [InlineData("0.1.2-alpha.10", "0.1.2-alpha.2")]
    public void CompareTo_HigherVersionIsGreater(string higherRaw, string lowerRaw)
    {
        Assert.True(AppVersion.TryParse(higherRaw, out AppVersion higher));
        Assert.True(AppVersion.TryParse(lowerRaw, out AppVersion lower));

        Assert.True(higher.CompareTo(lower) > 0);
        Assert.True(lower.CompareTo(higher) < 0);
    }

    [Fact]
    public void SelectLatestRelease_PicksNewestMatchingReleaseAndInstallerAsset()
    {
        var current = new AppVersion(0, 1, 2, "alpha.1");
        GitHubReleaseDto[] releases =
        [
            new()
            {
                TagName = "v0.1.2-alpha.1",
                Prerelease = true,
                Assets = [new() { Name = "KeyGuardLab-0.1.2-alpha.1-win-x64-setup.exe", BrowserDownloadUrl = "https://example.com/old.exe", Size = 100 }]
            },
            new()
            {
                TagName = "v0.1.3-alpha.1",
                Prerelease = true,
                HtmlUrl = "https://github.com/sleepisfun17/KeyGuardLab/releases/tag/v0.1.3-alpha.1",
                Assets = [new() { Name = "KeyGuardLab-0.1.3-alpha.1-win-x64-setup.exe", BrowserDownloadUrl = "https://example.com/new.exe", Size = 200 }]
            },
            new()
            {
                TagName = "v0.1.4-alpha.1",
                Draft = true,
                Prerelease = true
            }
        ];

        UpdateReleaseInfo? selected = UpdateService.SelectLatestRelease(releases, current, includePrereleases: true, skippedVersion: null);

        Assert.NotNull(selected);
        Assert.Equal("v0.1.3-alpha.1", selected.TagName);
        Assert.Equal("KeyGuardLab-0.1.3-alpha.1-win-x64-setup.exe", selected.InstallerAssetName);
        Assert.Equal("https://example.com/new.exe", selected.InstallerDownloadUrl);
        Assert.Equal(200, selected.InstallerSizeBytes);
    }

    [Fact]
    public void SelectLatestRelease_RespectsPrereleaseAndSkippedVersion()
    {
        var current = new AppVersion(0, 1, 2, "alpha.1");
        GitHubReleaseDto[] releases =
        [
            new() { TagName = "v0.1.3-alpha.1", Prerelease = true },
            new() { TagName = "v0.1.3", Prerelease = false }
        ];

        Assert.Null(UpdateService.SelectLatestRelease(releases, current, includePrereleases: false, skippedVersion: "v0.1.3"));
        UpdateReleaseInfo? pre = UpdateService.SelectLatestRelease(releases, current, includePrereleases: true, skippedVersion: "v0.1.3");
        Assert.NotNull(pre);
        Assert.Equal("v0.1.3-alpha.1", pre.TagName);
    }

    [Theory]
    [InlineData("https://github.com/sleepisfun17/KeyGuardLab/releases/download/v0.1.2-alpha.1/setup.exe", true)]
    [InlineData("https://objects.githubusercontent.com/github-production-release-asset-123/setup.exe", true)]
    [InlineData("http://github.com/sleepisfun17/KeyGuardLab/releases", false)]
    [InlineData("https://evil.example.com/setup.exe", false)]
    [InlineData(null, false)]
    public void IsTrustedDownloadUrl_ValidatesHostAndScheme(string? url, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsTrustedDownloadUrl(url));
    }

    [Theory]
    [InlineData("https://github.com/sleepisfun17/KeyGuardLab/releases/download/v0.1.3/KeyGuardLab-0.1.3-win-x64-setup.exe", true)]
    [InlineData("https://github.com/someone-else/KeyGuardLab/releases/download/v0.1.3/setup.exe", false)]
    [InlineData("https://github.com/sleepisfun17/KeyGuardLab/archive/main.zip", false)]
    [InlineData("https://objects.githubusercontent.com/github-production-release-asset-123/setup.exe", false)]
    [InlineData(null, false)]
    public void IsRepositoryInstallerUrl_PinsTheReleaseDownloadPath(string? url, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsRepositoryInstallerUrl(url));
    }

    [Theory]
    [InlineData("sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("sha256:abc", null)]
    [InlineData("sha1:0123456789abcdef0123456789abcdef01234567", null)]
    [InlineData("sha256:zzzz456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", null)]
    [InlineData(null, null)]
    public void ParseSha256_AcceptsOnlyWellFormedDigests(string? digest, string? expected)
    {
        Assert.Equal(expected, UpdateService.ParseSha256(digest));
    }

    [Fact]
    public void SelectLatestRelease_IgnoresInstallerAssetsWithoutTheExactVersionedName()
    {
        GitHubReleaseDto[] releases =
        [
            new()
            {
                TagName = "v0.1.3",
                Assets = [new() { Name = "KeyGuardLab-0.1.2-win-x64-setup.exe", BrowserDownloadUrl = "https://github.com/x", Size = 1 }]
            }
        ];

        UpdateReleaseInfo? selected = UpdateService.SelectLatestRelease(releases, new AppVersion(0, 1, 2, null), true, null);

        Assert.NotNull(selected);
        Assert.Null(selected.InstallerDownloadUrl);
    }

    [Fact]
    public async Task CopyWithProgress_CopiesEverythingAndReportsEachPercentOnce()
    {
        byte[] data = new byte[250_000];
        Random.Shared.NextBytes(data);
        using var destination = new MemoryStream();
        var progress = new PercentLog();

        await UpdateService.CopyWithProgressAsync(
            new MemoryStream(data), destination, data.Length, progress, TestContext.Current.CancellationToken);

        Assert.Equal(data, destination.ToArray());
        Assert.Equal(progress.Percents.Distinct().Order(), progress.Percents);
        Assert.Equal(100, progress.Percents[^1]);
    }

    [Fact]
    public async Task CopyWithProgress_StopsWhenCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var progress = new PercentLog { OnReport = cancellation.Cancel };
        using var destination = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateService.CopyWithProgressAsync(
            new MemoryStream(new byte[250_000]), destination, 250_000, progress, cancellation.Token));

        Assert.True(destination.Length < 250_000);
    }

    private sealed class PercentLog : IProgress<int>
    {
        public List<int> Percents { get; } = [];

        public Action? OnReport { get; init; }

        public void Report(int value)
        {
            Percents.Add(value);
            OnReport?.Invoke();
        }
    }

    [Fact]
    public void IsInstalledCopy_DetectsLocalAppDataInstallDirectory()
    {
        string installedExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "KeyGuard Lab",
            "KeyGuard.App.exe");

        Assert.True(UpdateService.IsInstalledCopy(installedExe));
        Assert.False(UpdateService.IsInstalledCopy(@"D:\Portable\KeyGuard.App.exe"));
    }
}
