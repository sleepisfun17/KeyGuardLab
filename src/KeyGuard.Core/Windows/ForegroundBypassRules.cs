namespace KeyGuard.Core.Windows;

public sealed class ForegroundBypassRules
{
    public static IReadOnlyList<string> DefaultExecutables { get; } = Array.AsReadOnly(new[]
    {
        "VALORANT-Win64-Shipping.exe", "r5apex.exe", "cs2.exe", "League of Legends.exe", "dota2.exe"
    });

    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    public ForegroundBypassRules(IEnumerable<string> entries)
    {
        foreach (string entry in entries)
        {
            string value = entry.Trim().Replace('/', '\\');
            if (Path.IsPathFullyQualified(value))
            {
                _paths.Add(Path.GetFullPath(value));
            }
            else if (value.Length > 0)
            {
                _names.Add(value);
            }
        }
    }

    public bool Matches(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        string path = executablePath.Replace('/', '\\');
        return _names.Contains(Path.GetFileName(path)) ||
            (Path.IsPathFullyQualified(path) && _paths.Contains(Path.GetFullPath(path)));
    }

    public static bool IsValidEntry(string entry)
    {
        string value = entry.Trim().Replace('/', '\\');
        if (!value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(value).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return false;
        }

        if (!Path.IsPathFullyQualified(value))
        {
            return Path.GetFileName(value) == value;
        }

        try
        {
            _ = Path.GetFullPath(value);
            return true;
        }
        catch (Exception mismatch) when (mismatch is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
