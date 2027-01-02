using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;

namespace KeyGuard.App.Models;

internal sealed class AppSettings : ProfileCatalog
{
    public int SchemaVersion { get; set; } = 1;
    public WindowPlacement? MainWindowPlacement { get; set; }
    public int InspectorWidth { get; set; } = MainWindowLayout.DefaultInspectorWidth;
    public bool MinimizeToTray { get; set; } = true;
    public bool TrayHintShown { get; set; }
    public bool HighlightPressedKeys { get; set; } = true;
    public bool KeyboardOverlayEnabled { get; set; }
    public bool OverlayRecordingMode { get; set; }
    public int OverlayOpacity { get; set; } = 80;
    public int OverlayWidth { get; set; } = 620;
    public string OverlayCorner { get; set; } = "Bottom right";
    public bool GameBypassEnabled { get; set; } = true;
    public bool RearmForRemoteDesktop { get; set; } = true;
    public bool CheckForUpdatesAutomatically { get; set; } = true;
    public bool IncludePrereleaseUpdates { get; set; } = true;
    public string? SkippedUpdateVersion { get; set; }
    public List<string> BypassExecutables { get; set; } = [.. ForegroundBypassRules.DefaultExecutables];
}
