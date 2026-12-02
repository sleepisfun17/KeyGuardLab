using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;

namespace KeyGuard.App.Models;

internal sealed class AppSettings : ProfileCatalog
{
    public int SchemaVersion { get; set; } = 1;
    public bool MinimizeToTray { get; set; } = true;
    public bool GameBypassEnabled { get; set; } = true;
    public bool RearmForRemoteDesktop { get; set; } = true;
    public List<string> BypassExecutables { get; set; } = [.. ForegroundBypassRules.DefaultExecutables];
}
