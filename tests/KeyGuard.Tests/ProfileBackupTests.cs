using KeyGuard.App.Persistence;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ProfileBackupTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("KeyGuard-Tests-");

    [Fact]
    public void InvalidSettingsAreCopiedWithTheirOriginalBytes()
    {
        byte[] original = "{ not json"u8.ToArray();
        File.WriteAllBytes(Path.Combine(_directory.FullName, "settings.json"), original);
        var store = new ProfileStore(_directory.FullName);
        Assert.ThrowsAny<Exception>(() => store.Load());

        string? name = store.BackupInvalid();

        Assert.Matches(@"^settings\.invalid-\d{8}-\d{6}\.json$", name);
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(_directory.FullName, name!)));
    }

    [Fact]
    public void MissingSettingsProduceNoBackup() =>
        Assert.Null(new ProfileStore(_directory.FullName).BackupInvalid());

    public void Dispose() => _directory.Delete(recursive: true);
}
