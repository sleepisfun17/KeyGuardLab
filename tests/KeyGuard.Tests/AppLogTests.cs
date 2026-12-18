using KeyGuard.App.Diagnostics;
using Xunit;

namespace KeyGuard.Tests;

// AppLog.Directory is shared by the whole process, so nothing else may run while these tests set it.
[CollectionDefinition(nameof(AppLogTests), DisableParallelization = true)]
[Collection(nameof(AppLogTests))]
public sealed class AppLogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"keyguard-log-{Guid.NewGuid():N}");

    private string LogPath => Path.Combine(_directory, AppLog.FileName);

    [Fact]
    public void ErrorAppendsAreaAndExceptionThenRotates()
    {
        try
        {
            AppLog.Directory = _directory;
            AppLog.Error("First", new InvalidOperationException("boom"));
            string text = File.ReadAllText(LogPath);
            Assert.Contains("[First]", text);
            Assert.Contains("InvalidOperationException: boom", text);

            File.WriteAllText(LogPath, new string('x', (int)AppLog.MaxBytes));
            AppLog.Error("Second", new InvalidOperationException("again"));
            Assert.True(File.Exists(LogPath + ".old"));
            Assert.DoesNotContain("xxx", File.ReadAllText(LogPath));
        }
        finally
        {
            AppLog.Directory = null;
        }
    }

    [Fact]
    public void ErrorNeverThrowsWhenTheFolderCannotBeCreated()
    {
        Directory.CreateDirectory(_directory);
        string blocked = Path.Combine(_directory, "file");
        File.WriteAllText(blocked, "");
        try
        {
            AppLog.Directory = blocked;
            AppLog.Error("Blocked", new InvalidOperationException());
        }
        finally
        {
            AppLog.Directory = null;
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
