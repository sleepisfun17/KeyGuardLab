using System.Text.Json;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ProfileTransferTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    [Fact]
    public async Task RoundTripPreservesThresholdsAndGivesImportedProfileItsOwnIdentity()
    {
        var source = new KeyboardProfile
        {
            Name = "Typing",
            Layout = "75%",
            DefaultThresholdMs = 5,
            KeyThresholdsMs = new Dictionary<string, int>
            {
                ["001F:0"] = 24,
                ["0012:0"] = 0,
                ["001C:1"] = 120
            }
        };

        await ProfileStore.ExportProfileAsync(_path, source);
        KeyboardProfile imported = ProfileStore.ImportProfile(_path);

        Assert.NotEqual(source.Id, imported.Id);
        Assert.Equal("Typing", imported.Name);
        Assert.Equal("75%", imported.Layout);
        Assert.Equal(5, imported.GetThreshold(new PhysicalKey(0x20)));
        Assert.Equal(24, imported.GetThreshold(new PhysicalKey(0x1F)));
        Assert.Equal(0, imported.GetThreshold(new PhysicalKey(0x12)));
        Assert.Equal(120, imported.GetThreshold(new PhysicalKey(0x1C, IsExtended: true)));
        Assert.Equal(3, imported.KeyThresholdsMs.Count);
        Assert.DoesNotContain(source.Id, File.ReadAllText(_path));
    }

    [Theory]
    [InlineData(null, 24)]
    [InlineData(30, 30)]
    public async Task ImportPreservesLegacyRightShiftOverride(int? canonicalOverride, int expected)
    {
        var source = new KeyboardProfile { KeyThresholdsMs = new() { ["0036:1"] = 24, ["002A:0"] = 10 } };
        if (canonicalOverride is { } threshold)
        {
            source.KeyThresholdsMs["0036:0"] = threshold;
        }

        await ProfileStore.ExportProfileAsync(_path, source);
        KeyboardProfile imported = ProfileStore.ImportProfile(_path);

        Assert.Equal(expected, imported.GetThreshold(new PhysicalKey(0x36)));
        Assert.Equal(10, imported.GetThreshold(new PhysicalKey(0x2A)));
        Assert.DoesNotContain("0036:1", imported.KeyThresholdsMs.Keys);
    }

    [Theory]
    [InlineData(2, 0, "001F:0", 24)]
    [InlineData(1, -1, "001F:0", 24)]
    [InlineData(1, 0, "0000:0", 24)]
    [InlineData(1, 0, "001F:0", 121)]
    public void ImportRejectsUnsupportedVersionsAndInvalidThresholds(int version, int defaultMs, string key, int keyMs)
    {
        File.WriteAllText(_path, JsonSerializer.Serialize(new
        {
            schemaVersion = version,
            name = "Typing",
            layout = "TKL",
            defaultThresholdMs = defaultMs,
            keyThresholdsMs = new Dictionary<string, int> { [key] = keyMs }
        }));

        Assert.Throws<InvalidDataException>(() => ProfileStore.ImportProfile(_path));
    }

    [Fact]
    public void SwitchHealthReportCannotBeImportedAsAFilterProfile()
    {
        File.WriteAllText(_path, """{"profile":"Typing","range":"All Time","keys":[]}""");

        Assert.Throws<JsonException>(() => ProfileStore.ImportProfile(_path));
    }

    public void Dispose() => File.Delete(_path);
}
