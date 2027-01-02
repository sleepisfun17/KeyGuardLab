using System.ComponentModel;
using System.Globalization;
using KeyGuard.Core.Filtering;

namespace KeyGuard.Core.Profiles;

public class ProfileCatalog
{
    public string ActiveProfileId { get; set; } = "default";
    public List<KeyboardProfile> Profiles { get; set; } =
    [
        new() { Id = "default", Name = "Typing" },
        new() { Id = "gaming", Name = "Gaming" }
    ];

    public KeyboardProfile Activate(string? id)
    {
        KeyboardProfile profile = Profiles.FirstOrDefault(candidate => candidate.Id == id) ?? Profiles[0];
        ActiveProfileId = profile.Id;
        return profile;
    }
}

public sealed class KeyboardProfile : INotifyPropertyChanged
{
    private string _name = "Typing";

    public override string ToString() => Name;

    /// <summary>Lets pickers update when a profile is renamed.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name
    {
        get => _name;
        set
        {
            if (_name != value)
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }
    }

    public string Layout { get; set; } = "TKL";
    public int DefaultThresholdMs { get; set; }
    public Dictionary<string, int> KeyThresholdsMs { get; set; } = [];

    public int GetThreshold(PhysicalKey key) =>
        KeyThresholdsMs.GetValueOrDefault(KeyAddress.Format(key), DefaultThresholdMs);

    public ChatterFilterEngine CreateEngine() => new(ParseOverrides(), DefaultThresholdMs);

    public void ApplyThresholds(ChatterFilterEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        engine.ApplyThresholds(DefaultThresholdMs, ParseOverrides());
    }

    private Dictionary<PhysicalKey, int> ParseOverrides()
    {
        var thresholds = new Dictionary<PhysicalKey, int>();
        foreach (var (address, threshold) in KeyThresholdsMs)
        {
            if (KeyAddress.TryParse(address, out PhysicalKey key))
            {
                thresholds[key] = threshold;
            }
        }

        return thresholds;
    }
}

public static class KeyAddress
{
    public static int Encode(PhysicalKey key) => key.ScanCode | (key.IsExtended ? 0x100 : 0);
    public static PhysicalKey Decode(int id) => new((ushort)(id & 0xff), (id & 0x100) != 0);
    public static string Format(PhysicalKey key) => $"{key.ScanCode:X4}:{(key.IsExtended ? 1 : 0)}";

    public static bool TryParse(string address, out PhysicalKey key)
    {
        key = default;
        if (address.Length != 6 || address[4] != ':' || address[5] is not ('0' or '1') ||
            !byte.TryParse(address.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte scan) ||
            scan == 0)
        {
            return false;
        }

        key = new PhysicalKey(scan, address[5] == '1');
        return true;
    }
}
