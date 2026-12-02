using KeyGuard.App.ViewModels;
using Xunit;

namespace KeyGuard.Tests;

public sealed class RemoteDesktopRearmTests
{
    [Theory]
    [InlineData(@"C:\Windows\System32\mstsc.exe")]
    [InlineData(@"C:\Windows\SysWOW64\MSTSC.EXE")]
    public void EnabledRearmRecognizesClassicRemoteDesktopConnection(string path) =>
        Assert.True(MainViewModel.ShouldRearmForForeground(enabled: true, path, bypassedExecutable: null));

    [Theory]
    [InlineData(false, @"C:\Windows\System32\mstsc.exe", null)]
    [InlineData(true, @"C:\Windows\System32\mstsc.exe", "mstsc.exe")]
    [InlineData(true, @"C:\Windows\System32\notepad.exe", null)]
    [InlineData(true, @"C:\Apps\custom-mstsc.exe", null)]
    [InlineData(true, null, null)]
    public void RearmSkipsDisabledBypassedAndOtherForegroundApps(bool enabled, string? path, string? bypassed) =>
        Assert.False(MainViewModel.ShouldRearmForForeground(enabled, path, bypassed));
}
