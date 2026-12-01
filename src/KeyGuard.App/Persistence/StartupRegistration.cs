using System.IO;
using Microsoft.Win32;

namespace KeyGuard.App.Persistence;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "KeyGuardLab";

    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(EntryName) is string { Length: > 0 };
    }

    public static void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(EntryName, throwOnMissingValue: false);
            return;
        }

        string? executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) ||
            string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Launch KeyGuard Lab from its executable to enable Windows startup.");
        }

        string command = $"\"{executable}\" --minimized";
        if (command.Length > 260)
        {
            throw new InvalidOperationException("Move the executable to a shorter path to enable Windows startup.");
        }

        using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey);
        run.SetValue(EntryName, command, RegistryValueKind.String);
    }
}
