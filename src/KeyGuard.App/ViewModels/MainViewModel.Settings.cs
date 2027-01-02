using System.IO;
using System.Security;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.App.Models;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    private const string ProfileFileFilter = "KeyGuard filter profile (*.json)|*.json";
    private bool _loadingOptions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartupModeText))]
    private bool _minimizeToTray = true;

    public string StartupModeText => MinimizeToTray
        ? "KeyGuard Lab starts hidden in the tray with filtering on."
        : "KeyGuard Lab starts minimized on the taskbar with filtering on.";

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStartupNote))]
    private string _startupNote = "";

    public bool HasStartupNote => StartupNote.Length > 0;

    [ObservableProperty]
    private bool _gameBypassEnabled = true;

    [ObservableProperty]
    private bool _rearmForRemoteDesktop = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnsavedBypassList))]
    [NotifyCanExecuteChangedFor(nameof(SaveBypassListCommand))]
    private string _bypassListText = "";

    public bool HasUnsavedBypassList => !SameEntries(ParseBypassList(BypassListText), _settings.BypassExecutables);

    /// <summary>Asks before the default games replace a list the user changed.</summary>
    internal Func<Task<bool>>? ConfirmRestoreBypassDefaults { get; set; }

    [ObservableProperty]
    private string _newProfileName = "";

    [ObservableProperty]
    private string _settingsMessage = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReportStatus))]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string _reportStatus = "";

    public bool HasReportStatus => ReportStatus.Length > 0;
    public bool HasStorageStatus => StorageStatus.Length > 0;
    public bool HasNotice => HasStorageStatus || HasReportStatus;

    /// <summary>Hides the message bar. A problem that is still there shows again the next time it happens.</summary>
    [RelayCommand]
    private void DismissNotice()
    {
        StorageStatus = "";
        ReportStatus = "";
    }

    public WindowPlacement? SavedWindowPlacement =>
        _settings.MainWindowPlacement is { Width: > 0, Height: > 0 } placement ? placement : null;

    public void RememberWindowPlacement(WindowPlacement placement)
    {
        if (_settings.MainWindowPlacement != placement)
        {
            _settings.MainWindowPlacement = placement;
            ScheduleSave();
        }
    }

    private void InitializeOptions()
    {
        _loadingOptions = true;
        MinimizeToTray = _settings.MinimizeToTray;
        HighlightPressedKeys = _settings.HighlightPressedKeys;
        InspectorWidth = Math.Clamp(_settings.InspectorWidth, MainWindowLayout.MinimumInspectorWidth, MainWindowLayout.MaximumInspectorWidth);
        LoadOverlayOptions();
        GameBypassEnabled = _settings.GameBypassEnabled;
        RearmForRemoteDesktop = _settings.RearmForRemoteDesktop;
        InitializeUpdateOptions();
        BypassListText = string.Join(Environment.NewLine, _settings.BypassExecutables);
        _bypassRules = new ForegroundBypassRules(_settings.BypassExecutables);
        try
        {
            StartupRegistration.RepairStale();
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            SettingsMessage = $"Windows startup could not be updated. {error.Message}";
        }
        _loadingOptions = false;
        RefreshStartupState();

        _foreground.Changed += ForegroundChanged;
        ConfigureForegroundWatch();
    }

    /// <summary>Reads the Run entry again; another copy of the app can change it at any time.</summary>
    public void RefreshStartupState()
    {
        bool loading = _loadingOptions;
        _loadingOptions = true;
        try
        {
            StartupStatus status = StartupRegistration.Read();
            StartWithWindows = status.State == StartupState.ThisCopy;
            StartupNote = status.State == StartupState.OtherCopy ? $"Starts another copy: {status.Target}" : "";
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            SettingsMessage = $"Windows startup could not be read. {error.Message}";
        }
        finally
        {
            _loadingOptions = loading;
        }
    }

    /// <summary>Shows the "still running" hint the first time the window goes to the tray.</summary>
    internal void ShowTrayHintOnce(Func<bool> show)
    {
        if (!_settings.TrayHintShown && show())
        {
            _settings.TrayHintShown = true;
            ScheduleSave();
        }
    }

    /// <summary>The Key Inspector width the user chose. A small window can show it narrower.</summary>
    [ObservableProperty]
    private int _inspectorWidth = MainWindowLayout.DefaultInspectorWidth;

    partial void OnInspectorWidthChanged(int value)
    {
        if (!_loadingOptions)
        {
            _settings.InspectorWidth = value;
            ScheduleSave();
        }
    }

    partial void OnMinimizeToTrayChanged(bool value)
    {
        if (!_loadingOptions)
        {
            _settings.MinimizeToTray = value;
            ScheduleSave();
        }
    }

    partial void OnStartWithWindowsChanged(bool oldValue, bool newValue)
    {
        if (_loadingOptions)
        {
            return;
        }

        try
        {
            StartupRegistration.SetEnabled(newValue);
            StartupNote = "";
            SettingsMessage = newValue ? "Windows startup enabled." : "Windows startup disabled.";
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            _loadingOptions = true;
            StartWithWindows = oldValue;
            _loadingOptions = false;
            SettingsMessage = $"Windows startup could not be changed. {error.Message}";
        }
    }

    partial void OnGameBypassEnabledChanged(bool value)
    {
        if (!_loadingOptions)
        {
            _settings.GameBypassEnabled = value;
            ScheduleSave();
            ConfigureForegroundWatch();
        }
    }

    partial void OnRearmForRemoteDesktopChanged(bool value)
    {
        if (!_loadingOptions)
        {
            _settings.RearmForRemoteDesktop = value;
            ScheduleSave();
            ConfigureForegroundWatch();
        }
    }

    internal static string[] ParseBypassList(string text) =>
        text.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static bool SameEntries(IEnumerable<string> left, IEnumerable<string> right) =>
        left.SequenceEqual(right, StringComparer.OrdinalIgnoreCase);

    /// <summary>Shows the list in effect, without edits that were never saved.</summary>
    internal void ReloadBypassList() =>
        BypassListText = string.Join(Environment.NewLine, _settings.BypassExecutables);

    [RelayCommand(CanExecute = nameof(HasUnsavedBypassList))]
    private void SaveBypassList() => TrySaveBypassList();

    /// <summary>Saves the list, or says which entry is not valid and returns false.</summary>
    internal bool TrySaveBypassList()
    {
        string[] entries = ParseBypassList(BypassListText);
        if (entries.FirstOrDefault(entry => !ForegroundBypassRules.IsValidEntry(entry)) is { } invalid)
        {
            SettingsMessage = $"Not saved. Enter an executable name or an absolute .exe path. Check: {invalid}";
            return false;
        }
        _settings.BypassExecutables = [.. entries];
        _bypassRules = new ForegroundBypassRules(entries);
        BypassListText = string.Join(Environment.NewLine, entries);
        OnPropertyChanged(nameof(HasUnsavedBypassList));
        SaveBypassListCommand.NotifyCanExecuteChanged();
        SettingsMessage = entries.Length == 1 ? "Saved 1 bypass entry." : $"Saved {entries.Length} bypass entries.";
        ScheduleSave();
        ConfigureForegroundWatch();
        return true;
    }

    [RelayCommand]
    private async Task RestoreDefaultBypassListAsync()
    {
        bool changed = !SameEntries(ParseBypassList(BypassListText), ForegroundBypassRules.DefaultExecutables);
        if (changed && ConfirmRestoreBypassDefaults is not null && !await ConfirmRestoreBypassDefaults())
        {
            return;
        }

        BypassListText = string.Join(Environment.NewLine, ForegroundBypassRules.DefaultExecutables);
        TrySaveBypassList();
    }

    [RelayCommand]
    private async Task ExportProfileAsync()
    {
        if (!CanChangeProfile || SelectedProfile is not { } profile)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export active filter profile",
            FileName = "KeyGuard-filter-profile.json",
            Filter = ProfileFileFilter,
            DefaultExt = ".json",
            AddExtension = true
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await ProfileStore.ExportProfileAsync(dialog.FileName, profile);
            SettingsMessage = $"Exported profile \"{profile.Name}\".";
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            SettingsMessage = $"Profile export failed. {error.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportProfileAsync()
    {
        if (!CanChangeProfile)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Import a filter profile",
            Filter = ProfileFileFilter
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            KeyboardProfile profile = await Task.Run(() => ProfileStore.ImportProfile(dialog.FileName));
            if (!CanChangeProfile)
            {
                return;
            }

            string importedName = profile.Name;
            var names = Profiles.Select(existing => existing.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (int suffix = 2; names.Contains(profile.Name); suffix++)
            {
                profile.Name = $"{importedName} ({suffix})";
            }

            AddAndSelectProfile(profile);
            SaveSettings();
            SettingsMessage = _settingsDirty ? StorageStatus : $"Imported and selected \"{profile.Name}\".";
        }
        catch (Exception error) when (IsSettingsError(error) || error is JsonException or InvalidDataException)
        {
            SettingsMessage = $"Profile import failed. {error.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportReportAsync()
    {
        if (!_ready || SelectedProfile is not KeyboardProfile profile)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export Switch Health Report",
            FileName = "KeyGuard-switch-health",
            Filter = "JSON report (*.json)|*.json|CSV report (*.csv)|*.csv",
            DefaultExt = ".json",
            AddExtension = true
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        string profileId = profile.Id;
        string name = profile.Name;
        string range = SelectedRange.Label;
        DateTimeOffset? since = SelectedRange.Start();
        var overrides = new Dictionary<string, int>(profile.KeyThresholdsMs);
        int defaultThreshold = profile.DefaultThresholdMs;
        int ThresholdOf(PhysicalKey key) => overrides.GetValueOrDefault(KeyAddress.Format(key), defaultThreshold);
        string path = dialog.FileName;
        bool csv = dialog.FilterIndex == 2;
        try
        {
            await Task.Run(() =>
            {
                var ranking = ChatterRanking.Build(_store.ReadTotals(profileId, since),
                    since is { } start ? _store.ReadPassedRepeats(profileId, start) : null,
                    _store.ReadChatterAnalysis(profileId), ThresholdOf);
                var report = SwitchHealthReport.Create(name, range, since, ranking, _store.ReadCurrentSwitches());
                report.Save(path, csv);
            });
            ReportStatus = $"Exported {Path.GetFileName(path)}.";
        }
        catch (Exception error) when (IsSettingsError(error) || error is SqliteException)
        {
            ReportStatus = $"Export failed. {error.Message}";
        }
    }

    private static bool IsSettingsError(Exception error) =>
        error is SecurityException or UnauthorizedAccessException or IOException or InvalidOperationException;
}
