using System.IO;
using System.Text;
using System.Text.Json;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.Persistence;

internal sealed record SwitchHealthRow(string KeyId, string Key, long Presses, long Blocked, double BounceRatePercent, int DebounceMs);

internal sealed record SwitchHealthReport(
    DateTimeOffset GeneratedUtc,
    string Profile,
    string Range,
    DateTimeOffset? FromUtc,
    IReadOnlyList<SwitchHealthRow> Keys)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static SwitchHealthReport Create(string profile, string range, DateTimeOffset? since,
        IReadOnlyDictionary<PhysicalKey, KeyTotals> totals, IReadOnlyDictionary<string, int> overrides, int defaultThreshold)
    {
        var rows = new List<SwitchHealthRow>(totals.Count);
        foreach (var (key, count) in totals)
        {
            string address = KeyAddress.Format(key);
            double rate = count.Presses == 0 ? 0 : Math.Round(count.Blocked * 100d / count.Presses, 2);
            rows.Add(new SwitchHealthRow(address, KeyboardLayouts.LabelFor(key), count.Presses, count.Blocked, rate,
                overrides.GetValueOrDefault(address, defaultThreshold)));
        }

        return new SwitchHealthReport(DateTimeOffset.UtcNow, profile, range, since?.ToUniversalTime(),
            rows.OrderByDescending(row => row.Blocked).ThenBy(row => row.KeyId, StringComparer.Ordinal).ToArray());
    }

    public void Save(string path, bool csv)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = File.Create(temp))
            {
                if (csv)
                {
                    using var output = new StreamWriter(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                    output.WriteLine("Profile,Range,Generated UTC,From UTC,Key ID,Key,Presses,Blocked,Bounce rate %,Debounce ms");
                    foreach (SwitchHealthRow row in Keys)
                    {
                        string metadata = $"{Csv(Profile)},{Csv(Range)},{GeneratedUtc:O},{FromUtc:O},{Csv(row.KeyId)},{Csv(row.Key)}";
                        output.WriteLine(FormattableString.Invariant(
                            $"{metadata},{row.Presses},{row.Blocked},{row.BounceRatePercent:0.00},{row.DebounceMs}"));
                    }
                }
                else
                {
                    JsonSerializer.Serialize(file, this, Json);
                }
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static string Csv(string value)
    {
        if (value.TrimStart().AsSpan() is ['=' or '+' or '-' or '@', ..])
        {
            value = "'" + value;
        }
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
