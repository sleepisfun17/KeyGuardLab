using KeyGuard.App.Persistence;
using Xunit;

namespace KeyGuard.Tests;

public sealed class StartupRegistrationTests
{
    private const string Current = @"C:\Apps\KeyGuard Lab\KeyGuard.App.exe";
    private const string Other = @"D:\Build\publish\KeyGuard.App.exe";

    [Theory]
    [InlineData("\"C:\\Program Files\\KG\\app.exe\" --minimized", @"C:\Program Files\KG\app.exe")]
    [InlineData(@"C:\Program Files\KG\app.exe --minimized", @"C:\Program Files\KG\app.exe")]
    [InlineData(@"C:\my.exe.backup\app.EXE", @"C:\my.exe.backup\app.EXE")]
    [InlineData("\"C:\\unterminated.exe", null)]
    [InlineData("not a program", null)]
    [InlineData("", null)]
    public void TheExecutableIsReadFromTheRunCommand(string command, string? expected) =>
        Assert.Equal(expected, StartupRegistration.ParseExecutable(command));

    [Fact]
    public void OnlyThisCopyCountsAsEnabled()
    {
        Assert.Equal(StartupState.Off, StartupRegistration.Describe(null, Current).State);
        Assert.Equal(StartupState.ThisCopy, StartupRegistration.Describe(
            "\"c:\\apps\\other\\..\\keyguard lab\\KEYGUARD.APP.EXE\" --minimized", Current).State);
        Assert.Equal(new StartupStatus(StartupState.OtherCopy, Other),
            StartupRegistration.Describe($"\"{Other}\" --minimized", Current));
    }

    [Fact]
    public void OnlyAMissingTargetIsRepaired()
    {
        string command = $"\"{Other}\" --minimized";

        Assert.True(StartupRegistration.ShouldRepair(command, Current, _ => false));
        Assert.False(StartupRegistration.ShouldRepair(command, Current, _ => true));
        Assert.False(StartupRegistration.ShouldRepair(command, @"C:\Program Files\dotnet\dotnet.exe", _ => false));
        Assert.False(StartupRegistration.ShouldRepair(null, Current, _ => false));
        Assert.False(StartupRegistration.ShouldRepair("app.exe --minimized", Current, _ => false));
    }
}
