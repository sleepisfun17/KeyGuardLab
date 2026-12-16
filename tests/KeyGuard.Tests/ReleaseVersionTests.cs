using KeyGuard.App.Updates;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ReleaseVersionTests
{
    [Fact]
    public void ChangelogHasASectionForTheCurrentVersion()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KeyGuardLab.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        string[] lines = File.ReadAllLines(Path.Combine(directory.FullName, "CHANGELOG.md"));

        Assert.Contains($"## [{UpdateService.GetCurrentVersion()}]", lines);
    }
}
