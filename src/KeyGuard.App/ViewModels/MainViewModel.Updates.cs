using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.App.Updates;

using KeyGuard.App.Diagnostics;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    private readonly UpdateService _updateService = new();
    private CancellationTokenSource? _updateLoopCts;
    private CancellationTokenSource? _downloadCts;

    internal Func<UpdateReleaseInfo, Task<bool>>? ConfirmInstallUpdate { get; set; }
    internal Action? RequestApplicationExit { get; set; }

    [ObservableProperty]
    private bool _checkForUpdatesAutomatically = true;

    [ObservableProperty]
    private bool _includePrereleaseUpdates = true;

    internal static readonly TimeSpan MinimumCheckFeedback = TimeSpan.FromMilliseconds(400);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCheckForUpdates))]
    [NotifyPropertyChangedFor(nameof(CheckForUpdatesButtonText))]
    private bool _isCheckingForUpdates;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstallUpdate))]
    [NotifyPropertyChangedFor(nameof(CanCheckForUpdates))]
    [NotifyPropertyChangedFor(nameof(InstallUpdateButtonText))]
    private bool _isInstallingUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallUpdateButtonText))]
    [NotifyPropertyChangedFor(nameof(UpdateStage))]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private int _downloadPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateStage))]
    private string _updateStatusMessage = "";

    /// <summary>The update status without the download percentage, so a screen reader reads each step once.</summary>
    public string UpdateStage => IsDownloadingUpdate ? "Downloading" : UpdateStatusMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAvailableUpdate))]
    [NotifyPropertyChangedFor(nameof(CanInstallUpdate))]
    [NotifyPropertyChangedFor(nameof(CanInstallHere))]
    [NotifyPropertyChangedFor(nameof(InstallUpdateButtonText))]
    private UpdateReleaseInfo? _availableUpdate;

    public bool HasAvailableUpdate => AvailableUpdate is not null;

    public bool CanInstallUpdate => AvailableUpdate is not null && !IsInstallingUpdate;

    /// <summary>False for a portable copy, where the main button already opens the release page.</summary>
    public bool CanInstallHere => UpdateService.IsInstalledCopy() && AvailableUpdate?.InstallerDownloadUrl is not null;

    public bool CanCheckForUpdates => !IsCheckingForUpdates && !IsInstallingUpdate;

    public string CheckForUpdatesButtonText => IsCheckingForUpdates ? "Checking…" : "Check for updates";

    public string InstallUpdateButtonText =>
        IsDownloadingUpdate ? "Downloading…" :
        IsInstallingUpdate ? "Installing…" :
        CanInstallHere ? "Install" : "View release";

    /// <summary>How much longer a manual check must stay visibly busy so the click is never silent.</summary>
    internal static TimeSpan RemainingCheckFeedback(TimeSpan elapsed) =>
        elapsed >= MinimumCheckFeedback ? TimeSpan.Zero : MinimumCheckFeedback - elapsed;

    public string CurrentVersionText => $"v{UpdateService.GetCurrentVersion()}";

    private void InitializeUpdateOptions()
    {
        CheckForUpdatesAutomatically = _settings.CheckForUpdatesAutomatically;
        IncludePrereleaseUpdates = _settings.IncludePrereleaseUpdates;
    }

    private void StartUpdateCheckLoop()
    {
        if (!CheckForUpdatesAutomatically || _updateLoopCts is not null)
        {
            return;
        }

        _updateLoopCts = new CancellationTokenSource();
        _ = RunUpdateCheckLoopAsync(_updateLoopCts.Token);
    }

    private void StopUpdateCheckLoop()
    {
        _updateLoopCts?.Cancel();
        _updateLoopCts?.Dispose();
        _updateLoopCts = null;
    }

    private async Task RunUpdateCheckLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            while (!cancellationToken.IsCancellationRequested)
            {
                if (CheckForUpdatesAutomatically)
                {
                    await CheckForUpdatesInternalAsync(includeSkipped: false, reportUpToDate: false, cancellationToken);
                }

                await Task.Delay(TimeSpan.FromHours(24), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    partial void OnCheckForUpdatesAutomaticallyChanged(bool value)
    {
        if (!_loadingOptions)
        {
            _settings.CheckForUpdatesAutomatically = value;
            ScheduleSave();
            if (value)
            {
                StartUpdateCheckLoop();
            }
            else
            {
                StopUpdateCheckLoop();
            }
        }
    }

    partial void OnIncludePrereleaseUpdatesChanged(bool value)
    {
        if (!_loadingOptions)
        {
            _settings.IncludePrereleaseUpdates = value;
            ScheduleSave();
        }
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        await CheckForUpdatesInternalAsync(includeSkipped: true, reportUpToDate: true, CancellationToken.None);
    }

    private async Task CheckForUpdatesInternalAsync(bool includeSkipped, bool reportUpToDate, CancellationToken cancellationToken)
    {
        if (IsCheckingForUpdates || _closing)
        {
            return;
        }

        long started = Stopwatch.GetTimestamp();
        IsCheckingForUpdates = true;
        if (reportUpToDate)
        {
            UpdateStatusMessage = "Checking for updates...";
        }

        try
        {
            UpdateReleaseInfo? update = await _updateService.CheckForUpdateAsync(
                UpdateService.GetCurrentVersion(),
                IncludePrereleaseUpdates,
                includeSkipped ? null : _settings.SkippedUpdateVersion,
                cancellationToken);

            if (update is not null)
            {
                AvailableUpdate = update;
                UpdateStatusMessage = $"Update available: {update.TagName}";
            }
            else if (reportUpToDate)
            {
                AvailableUpdate = null;
                UpdateStatusMessage = $"You are up to date ({CurrentVersionText}).";
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            AppLog.Error("UpdateCheck", error);
            if (reportUpToDate)
            {
                UpdateStatusMessage = "Could not check for updates right now.";
            }
        }
        finally
        {
            if (reportUpToDate && !cancellationToken.IsCancellationRequested)
            {
                TimeSpan remaining = RemainingCheckFeedback(Stopwatch.GetElapsedTime(started));
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, CancellationToken.None);
                }
            }

            IsCheckingForUpdates = false;
        }
    }

    [RelayCommand]
    private async Task InstallAvailableUpdateAsync()
    {
        if (AvailableUpdate is not { } release || IsInstallingUpdate)
        {
            return;
        }

        if (!UpdateService.IsInstalledCopy() || string.IsNullOrWhiteSpace(release.InstallerDownloadUrl))
        {
            OpenReleasePage(release.ReleaseUrl);
            return;
        }

        if (ConfirmInstallUpdate is not null && !await ConfirmInstallUpdate(release))
        {
            return;
        }

        IsInstallingUpdate = true;
        using var cancellation = new CancellationTokenSource();
        _downloadCts = cancellation;
        DownloadPercent = 0;
        IsDownloadingUpdate = true;
        UpdateStatusMessage = $"Downloading {release.TagName}...";
        var progress = new Progress<int>(percent =>
        {
            // Reports are posted to the UI thread, so one can arrive after the download ended.
            if (_downloadCts == cancellation && IsDownloadingUpdate)
            {
                DownloadPercent = percent;
                UpdateStatusMessage = $"Downloading {release.TagName}... {percent}%";
            }
        });
        try
        {
            string installerPath = await _updateService.DownloadInstallerAsync(release, progress, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            IsDownloadingUpdate = false;
            UpdateStatusMessage = "Launching installer...";
            UpdateService.LaunchSilentInstaller(installerPath);
            RequestApplicationExit?.Invoke();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            UpdateStatusMessage = "Download cancelled.";
            IsInstallingUpdate = false;
        }
        catch (Exception error)
        {
            AppLog.Error("UpdateInstall", error);
            UpdateStatusMessage = $"Update failed: {error.Message}";
            IsInstallingUpdate = false;
        }
        finally
        {
            IsDownloadingUpdate = false;
            _downloadCts = null;
        }
    }

    [RelayCommand]
    private void CancelUpdateDownload() => _downloadCts?.Cancel();

    [RelayCommand]
    private void ViewAvailableUpdate()
    {
        if (AvailableUpdate is { } release)
        {
            OpenReleasePage(release.ReleaseUrl);
        }
    }

    [RelayCommand]
    private void SkipAvailableUpdate()
    {
        if (AvailableUpdate is null)
        {
            return;
        }

        _settings.SkippedUpdateVersion = AvailableUpdate.TagName;
        ScheduleSave();
        AvailableUpdate = null;
        UpdateStatusMessage = "";
    }

    private static void OpenReleasePage(string url)
    {
        if (!UpdateService.IsTrustedDownloadUrl(url))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
