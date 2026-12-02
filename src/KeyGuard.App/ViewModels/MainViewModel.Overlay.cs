using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    public IReadOnlyList<string> OverlayCorners { get; } = ["Bottom right", "Bottom left", "Top right", "Top left"];
    public bool OverlayOpacityAvailable => !OverlayRecordingMode;

    [ObservableProperty]
    private bool _keyboardOverlayEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverlayOpacityAvailable))]
    private bool _overlayRecordingMode;

    [ObservableProperty]
    private int _overlayOpacity = 80;

    [ObservableProperty]
    private int _overlayWidth = 620;

    [ObservableProperty]
    private string _overlayCorner = "Bottom right";

    private void LoadOverlayOptions()
    {
        OverlayCorner = OverlayCorners.Contains(_settings.OverlayCorner) ? _settings.OverlayCorner : OverlayCorners[0];
        OverlayWidth = Math.Clamp(_settings.OverlayWidth, 300, 1000);
        OverlayOpacity = Math.Clamp(_settings.OverlayOpacity, 15, 100);
        OverlayRecordingMode = _settings.OverlayRecordingMode;
        KeyboardOverlayEnabled = _settings.KeyboardOverlayEnabled;
    }

    partial void OnKeyboardOverlayEnabledChanged(bool value)
    {
        UpdateHighlightTracking();
        SaveOverlayOptions();
    }
    partial void OnOverlayRecordingModeChanged(bool value) => SaveOverlayOptions();
    partial void OnOverlayOpacityChanged(int value) => SaveOverlayOptions();
    partial void OnOverlayWidthChanged(int value) => SaveOverlayOptions();
    partial void OnOverlayCornerChanged(string value) => SaveOverlayOptions();

    private void SaveOverlayOptions()
    {
        if (_loadingOptions)
        {
            return;
        }

        _settings.KeyboardOverlayEnabled = KeyboardOverlayEnabled;
        _settings.OverlayRecordingMode = OverlayRecordingMode;
        _settings.OverlayOpacity = OverlayOpacity;
        _settings.OverlayWidth = OverlayWidth;
        _settings.OverlayCorner = OverlayCorner;
        ScheduleSave();
    }

    [RelayCommand]
    private void ToggleKeyboardOverlay() => KeyboardOverlayEnabled = !KeyboardOverlayEnabled;
}
