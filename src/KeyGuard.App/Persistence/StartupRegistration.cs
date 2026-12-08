using System.Diagnostics.CodeAnalysis;
using System.IO;
using Microsoft.Win32;

namespace KeyGuard.App.Persistence;

internal enum StartupState { Off, ThisCopy, OtherCopy }

/// <summary>The Run entry as seen by this copy. <see cref="Target"/> is what Windows would start.</summary>
internal readonly record struct StartupStatus(StartupState State, string? Target = null);

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "KeyGuardLab";

    public static bool IsEnabled() => Read().State == StartupState.ThisCopy;

    public static StartupStatus Read() => Describe(ReadCommand(), Environment.ProcessPath);

    /// <summary>Points an entry whose executable is gone at this copy. A working entry is left alone.</summary>
    public static void RepairStale()
    {
        if (ShouldRepair(ReadCommand(), Environment.ProcessPath, File.Exists))
        {
            SetEnabled(true);
        }
    }

    internal static StartupStatus Describe(string? command, string? processPath)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return new(StartupState.Off);
        }

        string? target = ParseExecutable(command);
        return target is not null && processPath is not null &&
            string.Equals(Normalize(target), Normalize(processPath), StringComparison.OrdinalIgnoreCase)
            ? new(StartupState.ThisCopy, target)
            : new(StartupState.OtherCopy, target ?? command.Trim());
    }

    internal static bool ShouldRepair(string? command, string? processPath, Func<string, bool> exists) =>
        ParseExecutable(command) is { } target && Path.IsPathFullyQualified(target) && !exists(target) &&
        CanRegister(processPath);

    /// <summary>The executable path in a Run command, quoted or not.</summary>
    internal static string? ParseExecutable(string? command)
    {
        string text = command?.Trim() ?? "";
        if (text.StartsWith('"'))
        {
            int end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }

        // Without quotes the path can contain spaces, so it ends at the extension.
        for (int index = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); index >= 0;
             index = text.IndexOf(".exe", index + 4, StringComparison.OrdinalIgnoreCase))
        {
            if (index + 4 == text.Length || char.IsWhiteSpace(text[index + 4]))
            {
                return text[..(index + 4)];
            }
        }

        return null;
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
        if (!CanRegister(executable))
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

    private static string? ReadCommand()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(EntryName) as string;
    }

    private static bool CanRegister([NotNullWhen(true)] string? executable) =>
        !string.IsNullOrWhiteSpace(executable) &&
        !string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
