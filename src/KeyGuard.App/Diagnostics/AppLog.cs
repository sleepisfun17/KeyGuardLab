using System.IO;
using System.Text;

namespace KeyGuard.App.Diagnostics;

/// <summary>
/// Small local error log. Never call it from the keyboard hook thread: it does file I/O.
/// </summary>
internal static class AppLog
{
    internal const string FileName = "keyguard.log";
    internal const long MaxBytes = 256 * 1024;
    private static readonly object Gate = new();

    /// <summary>Set once at startup. While null nothing is written, so tests never touch real user data.</summary>
    internal static string? Directory { get; set; }

    internal static void Error(string area, Exception error)
    {
        if (Directory is not { } directory)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, FileName);
                // One previous file is kept, so the log cannot grow without limit.
                if (File.Exists(path) && new FileInfo(path).Length >= MaxBytes)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }

                string version = typeof(AppLog).Assembly.GetName().Version?.ToString(3) ?? "?";
                File.AppendAllText(path,
                    $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} v{version} [{area}] {error}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            // Logging must never cause a second failure.
        }
    }
}
