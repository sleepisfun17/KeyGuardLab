using System.IO;
using System.Text.Json;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;

namespace KeyGuard.App.Persistence;

internal sealed class ProfileStore(string directory)
{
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

        settings.BypassExecutables = settings.BypassExecutables is null
            ? [.. ForegroundBypassRules.DefaultExecutables]
            : settings.BypassExecutables.Where(entry => entry is not null && ForegroundBypassRules.IsValidEntry(entry)).ToList();
        return settings;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, $"settings-{Guid.NewGuid():N}.tmp");
        try
        {
            using (FileStream output = File.Create(temp))
            {
                JsonSerializer.Serialize(output, settings, Json);
                output.Flush(flushToDisk: true);
            }

            File.Move(temp, _path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static bool ValidThreshold(int value) => value is >= 0 and <= ChatterFilterEngine.MaximumThresholdMilliseconds;
}
