using KeyGuard.App;
using KeyGuard.Core.Windows;
using Microsoft.Win32;
using Xunit;

namespace KeyGuard.Tests;

public sealed class SessionRecoveryTests
{
    [Theory]
    [InlineData(SessionSwitchReason.SessionUnlock)]
    [InlineData(SessionSwitchReason.ConsoleConnect)]
    [InlineData(SessionSwitchReason.RemoteConnect)]
    public void SessionSwitchRecoveryTriggersOnUnlockAndReconnect(SessionSwitchReason reason) =>
        Assert.True(MainWindow.ShouldRecoverOnSessionSwitch(reason));

    [Theory]
    [InlineData(SessionSwitchReason.SessionLock)]
    [InlineData(SessionSwitchReason.ConsoleDisconnect)]
    [InlineData(SessionSwitchReason.RemoteDisconnect)]
    [InlineData(SessionSwitchReason.SessionLogoff)]
    public void SessionSwitchRecoveryIgnoresLockAndDisconnect(SessionSwitchReason reason) =>
        Assert.False(MainWindow.ShouldRecoverOnSessionSwitch(reason));

    [Fact]
    public void RegisterWindowMessageReturnsValidTaskbarCreatedId()
    {
        int messageId = DesktopWindows.RegisterWindowMessage("TaskbarCreated");
        Assert.InRange(messageId, 0xC000, 0xFFFF);
    }
}
