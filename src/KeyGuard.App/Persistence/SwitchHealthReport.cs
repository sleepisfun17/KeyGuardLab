using System.IO;
using System.Text;
using System.Text.Json;
using KeyGuard.App.Models;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;

namespace KeyGuard.App.Persistence;

internal sealed record SwitchHealthRow(string KeyId, string Key, long Presses, long Blocked, double BounceRatePercent, int DebounceMs,
    int Rank, long GetsThrough, int? SuggestedDebounceMs);

internal sealed record SwitchHealthReport(
    DateTimeOffset GeneratedUtc,
    string Profile,
    string Range,
    DateTimeOffset? FromUtc,
    IReadOnlyList<SwitchHealthRow> Keys)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static SwitchHealthReport Create(string profile, string range, DateTimeOffset? since,
        IReadOnlyList<RankedKey> ranking)
    {
        SwitchHealthRow[] rows = ranking.Select(row => new SwitchHealthRow(
            KeyAddress.Format(row.Key), KeyboardLayouts.LabelFor(row.Key), row.Presses, row.Blocked,
            row.Presses == 0 ? 0 : Math.Round(row.Blocked * 100d / row.Presses, 2), row.DebounceMs,
            row.Rank, row.GetsThrough, row.SuggestedMs)).ToArray();
        return new SwitchHealthReport(DateTimeOffset.UtcNow, profile, range, since?.ToUniversalTime(), rows);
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
                    output.WriteLine("Profile,Range,Generated UTC,From UTC,Key ID,Key,Presses,Blocked,Bounce rate %,Debounce ms,Rank,Gets through,Suggested debounce ms");
                    foreach (SwitchHealthRow row in Keys)
                    {
                        string metadata = $"{Csv(Profile)},{Csv(Range)},{GeneratedUtc:O},{FromUtc:O},{Csv(row.KeyId)},{Csv(row.Key)}";
                        output.WriteLine(FormattableString.Invariant(
                            $"{metadata},{row.Presses},{row.Blocked},{row.BounceRatePercent:0.00},{row.DebounceMs},{row.Rank},{row.GetsThrough},{row.SuggestedDebounceMs}"));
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
