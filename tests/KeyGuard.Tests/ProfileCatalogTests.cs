using System.Diagnostics;
using System.Text.Json;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using Xunit;

namespace KeyGuard.Tests;

public sealed class ProfileCatalogTests
{
    [Fact]
    public void SwitchingProfilesSelectsTheCorrectPerKeyFilterWithoutLeakingState()
    {
        var key = new PhysicalKey(0x1e);
        var profiles = new ProfileCatalog();
        profiles.Activate("default").KeyThresholdsMs[KeyAddress.Format(key)] = 40;
        ChatterFilterEngine typing = profiles.Activate("default").CreateEngine();
        Assert.True(ReplayBounce(typing, key));

        ChatterFilterEngine gaming = profiles.Activate("gaming").CreateEngine();
        Assert.Equal("gaming", profiles.ActiveProfileId);
        Assert.False(ReplayBounce(gaming, key));

        ChatterFilterEngine resumedTyping = profiles.Activate("default").CreateEngine();
        Assert.False(resumedTyping.Process(key, isDown: true, timestamp: Ticks(12)).Suppress);
        Assert.Equal("default", profiles.ActiveProfileId);
    }

    [Fact]
    public void ActiveProfileAndItsOverridesSurviveJsonRoundTrip()
    {
        var profiles = new ProfileCatalog();
        var key = new PhysicalKey(0x1e);
        profiles.Activate("gaming").KeyThresholdsMs[KeyAddress.Format(key)] = 27;

        string json = JsonSerializer.Serialize(profiles);
        ProfileCatalog reloaded = Assert.IsType<ProfileCatalog>(JsonSerializer.Deserialize<ProfileCatalog>(json));
        Assert.Equal("gaming", reloaded.ActiveProfileId);
        Assert.Equal(27, reloaded.Activate(reloaded.ActiveProfileId).GetThreshold(key));
        Assert.Equal(0, reloaded.Activate("default").GetThreshold(key));
    }

    [Fact]
    public void AnUnknownSavedIdFallsBackToTheFirstProfile()
    {
        var profiles = new ProfileCatalog();

        Assert.Equal("Typing", profiles.Activate("missing").Name);
        Assert.Equal("default", profiles.ActiveProfileId);
    }

    private static bool ReplayBounce(ChatterFilterEngine engine, PhysicalKey key)
    {
        Assert.False(engine.Process(key, isDown: true, timestamp: 0).Suppress);
        Assert.False(engine.Process(key, isDown: false, timestamp: Ticks(5)).Suppress);
        return engine.Process(key, isDown: true, timestamp: Ticks(12)).Suppress;
    }

    private static long Ticks(int milliseconds) => Stopwatch.Frequency * milliseconds / 1000;
}
