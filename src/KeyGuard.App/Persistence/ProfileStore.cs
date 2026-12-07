using System.IO;
using System.Text.Json;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;

namespace KeyGuard.App.Persistence;

internal sealed class ProfileStore(string directory)
{
    private const int TransferVersion = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path = Path.Combine(directory, "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        using FileStream input = File.OpenRead(_path);
        AppSettings? settings = JsonSerializer.Deserialize<AppSettings>(input, Json);
        if (settings is not { SchemaVersion: 1, Profiles.Count: > 0 } ||
            settings.Profiles.Any(profile => profile is null || string.IsNullOrWhiteSpace(profile.Id) ||
                string.IsNullOrWhiteSpace(profile.Name) || !ValidThreshold(profile.DefaultThresholdMs) ||
                profile.KeyThresholdsMs is null || profile.KeyThresholdsMs.Any(entry =>
                    !KeyAddress.TryParse(entry.Key, out _) || !ValidThreshold(entry.Value))) ||
            settings.Profiles.Select(profile => profile.Id).Distinct(StringComparer.Ordinal).Count() != settings.Profiles.Count)
        {
            throw new InvalidDataException("The saved keyboard profiles are invalid.");
        }

        foreach (KeyboardProfile profile in settings.Profiles)
        {
            NormalizeRightShift(profile.KeyThresholdsMs);
        }

        settings.BypassExecutables = settings.BypassExecutables is null
            ? [.. ForegroundBypassRules.DefaultExecutables]
            : settings.BypassExecutables.Where(entry => entry is not null && ForegroundBypassRules.IsValidEntry(entry)).ToList();
        return settings;
    }

    /// <summary>Copies unreadable settings aside before defaults replace them. Returns the backup file name.</summary>
    public string? BackupInvalid()
    {
        string name = $"settings.invalid-{DateTime.Now:yyyyMMdd-HHmmss}.json";
        try
        {
            File.Copy(_path, Path.Combine(directory, name));
            return name;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(directory);
        SaveJson(_path, settings);
    }

    public static Task ExportProfileAsync(string path, KeyboardProfile profile)
    {
        var document = new ProfileTransfer
        {
            SchemaVersion = TransferVersion,
            Name = profile.Name,
            Layout = profile.Layout,
            DefaultThresholdMs = profile.DefaultThresholdMs,
            KeyThresholdsMs = new Dictionary<string, int>(profile.KeyThresholdsMs)
        };
        return Task.Run(() => SaveJson(path, document));
    }

    public static KeyboardProfile ImportProfile(string path)
    {
        using FileStream input = File.OpenRead(path);
        ProfileTransfer? document = JsonSerializer.Deserialize<ProfileTransfer>(input, Json);
        if (document is not { SchemaVersion: TransferVersion, KeyThresholdsMs: not null } ||
            string.IsNullOrWhiteSpace(document.Name) || !ValidThreshold(document.DefaultThresholdMs))
        {
            throw new InvalidDataException("Choose a supported KeyGuard filter profile.");
        }

        var overrides = new Dictionary<string, int>();
        foreach (var (address, threshold) in document.KeyThresholdsMs)
        {
            if (!KeyAddress.TryParse(address, out PhysicalKey key) || !ValidThreshold(threshold) ||
                !overrides.TryAdd(KeyAddress.Format(key), threshold))
            {
                throw new InvalidDataException("The profile contains an invalid or duplicate per-key debounce setting.");
            }
        }

        NormalizeRightShift(overrides);
        return new KeyboardProfile
        {
            Name = document.Name.Trim(),
            Layout = KeyboardLayouts.Presets.FirstOrDefault(layout => layout.Name == document.Layout)?.Name ?? "TKL",
            DefaultThresholdMs = document.DefaultThresholdMs,
            KeyThresholdsMs = overrides
        };
    }

    private static void NormalizeRightShift(Dictionary<string, int> overrides)
    {
        if (overrides.Remove("0036:1", out int threshold))
        {
            overrides.TryAdd("0036:0", threshold);
        }
    }

    private static void SaveJson<T>(string path, T document)
    {
        string temp = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (FileStream output = File.Create(temp))
            {
                JsonSerializer.Serialize(output, document, Json);
                output.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static bool ValidThreshold(int value) => value is >= 0 and <= ChatterFilterEngine.MaximumThresholdMilliseconds;

    private sealed class ProfileTransfer
    {
        public required int SchemaVersion { get; init; }
        public required string Name { get; init; }
        public required string Layout { get; init; }
        public required int DefaultThresholdMs { get; init; }
        public required Dictionary<string, int> KeyThresholdsMs { get; init; }
    }
}
