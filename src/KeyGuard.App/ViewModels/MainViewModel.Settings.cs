using System.IO;
using System.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.App.Persistence;
using KeyGuard.Core.Profiles;
using KeyGuard.Core.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    private bool _loadingOptions;

    [ObservableProperty]
    private bool _minimizeToTray = true;

    [ObservableProperty]
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _gameBypassEnabled = true;

    [ObservableProperty]
    private string _bypassListText = "";

    [ObservableProperty]
    private string _newProfileName = "";

    [ObservableProperty]
    private string _settingsMessage = "";

    [ObservableProperty]
    private string _reportStatus = "";

    private void InitializeOptions()
    {
        _loadingOptions = true;
        MinimizeToTray = _settings.MinimizeToTray;
        GameBypassEnabled = _settings.GameBypassEnabled;
        BypassListText = string.Join(Environment.NewLine, _settings.BypassExecutables);
        _bypassRules = new ForegroundBypassRules(_settings.BypassExecutables);
        try
        {
            StartWithWindows = StartupRegistration.IsEnabled();
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            SettingsMessage = $"Windows startup could not be read. {error.Message}";
        }
        finally
        {
            _loadingOptions = false;
        }

        _foreground.Changed += ForegroundChanged;
        ConfigureForegroundWatch();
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

    [RelayCommand]
    private void SaveBypassList()
    {
        string[] entries = BypassListText.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (entries.FirstOrDefault(entry => !ForegroundBypassRules.IsValidEntry(entry)) is { } invalid)
        {
            SettingsMessage = $"Enter an executable name or an absolute .exe path. Check: {invalid}";
            return;
        }
        _settings.BypassExecutables = [.. entries];
        _bypassRules = new ForegroundBypassRules(entries);
        BypassListText = string.Join(Environment.NewLine, entries);
        SettingsMessage = $"Saved {entries.Length} bypass entries.";
        ScheduleSave();
        ConfigureForegroundWatch();
    }

    [RelayCommand]
    private void RestoreDefaultBypassList()
    {
        BypassListText = string.Join(Environment.NewLine, ForegroundBypassRules.DefaultExecutables);
        SaveBypassList();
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
        string path = dialog.FileName;
        bool csv = dialog.FilterIndex == 2;
        try
        {
            await Task.Run(() =>
            {
                var totals = _store.ReadTotals(profileId, since);
                var report = SwitchHealthReport.Create(name, range, since, totals, overrides, defaultThreshold);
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
