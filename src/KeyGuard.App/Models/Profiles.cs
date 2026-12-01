using System.Globalization;
using KeyGuard.Core.Filtering;

namespace KeyGuard.App.Models;

internal sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string ActiveProfileId { get; set; } = "default";
    public List<KeyboardProfile> Profiles { get; set; } = [new() { Id = "default", Name = "Default" }];
}

public sealed class KeyboardProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Default";
    public string Layout { get; set; } = "TKL";
    public int DefaultThresholdMs { get; set; }
    public Dictionary<string, int> KeyThresholdsMs { get; set; } = [];

    internal int GetThreshold(PhysicalKey key) =>
        KeyThresholdsMs.GetValueOrDefault(KeyAddress.Format(key), DefaultThresholdMs);

    internal ChatterFilterEngine CreateEngine()
    {
        var thresholds = new Dictionary<PhysicalKey, int>();
        foreach (var (address, threshold) in KeyThresholdsMs)
        {
            if (KeyAddress.TryParse(address, out PhysicalKey key))
            {
                thresholds[key] = threshold;
            }
        }

        return new ChatterFilterEngine(thresholds, DefaultThresholdMs);
    }
}

internal static class KeyAddress
{
    internal static int Encode(PhysicalKey key) => key.ScanCode | (key.IsExtended ? 0x100 : 0);
    internal static PhysicalKey Decode(int id) => new((ushort)(id & 0xff), (id & 0x100) != 0);
    internal static string Format(PhysicalKey key) => $"{key.ScanCode:X4}:{(key.IsExtended ? 1 : 0)}";

    internal static bool TryParse(string address, out PhysicalKey key)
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
