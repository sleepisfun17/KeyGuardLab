using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KeyGuard.Core.Profiles;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace KeyGuard.App.ViewModels;

internal sealed partial class MainViewModel
{
    [ObservableProperty]
    private string _renameProfileName = "";

    [RelayCommand(CanExecute = nameof(CanChangeProfile))]
    private void RenameProfile()
    {
        if (!CanChangeProfile || SelectedProfile is not { } profile)
        {
            return;
        }

        string name = RenameProfileName.Trim();
        if (ProfileNameError(Profiles, name, profile) is { } error)
        {
            SettingsMessage = error;
            return;
        }

        RenameProfileName = name;
        if (profile.Name == name)
        {
            return;
        }

        profile.Name = name;
        UpdateCaptureStatus();
        ScheduleSave();
        SettingsMessage = $"Renamed the profile to {name}.";
    }

    [RelayCommand(CanExecute = nameof(CanChangeProfile))]
    private async Task DeleteProfileAsync()
    {
        if (!CanChangeProfile || SelectedProfile is not { } profile)
        {
            return;
        }

        if (!CanDeleteProfile(Profiles.Count))
        {
            SettingsMessage = "Keep at least one profile. Create another one before deleting this one.";
            return;
        }

        var confirmation = new MessageBox
        {
            Title = "Delete profile",
            Content = new System.Windows.Controls.TextBlock
            {
                Text = $"Delete \"{profile.Name}\" and its debounce settings? Its saved history can be kept on this PC " +
                    "or deleted too. This cannot be undone.",
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = "Delete profile",
            SecondaryButtonText = "Delete profile and its history",
            CloseButtonText = "Cancel",
            MinWidth = 720,
            MaxWidth = 720,
            Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        MessageBoxResult choice = await confirmation.ShowDialogAsync();
        // The tray can change things while the question is open.
        if (choice == MessageBoxResult.None || !CanChangeProfile || !Profiles.Contains(profile) ||
            !CanDeleteProfile(Profiles.Count))
        {
            return;
        }

        // Select the replacement first, so the picker never loses its selected item.
        if (SelectedProfile == profile)
        {
            SelectedProfile = ProfileAfterDelete(Profiles, profile);
        }
        _settings.Profiles.Remove(profile);
        Profiles.Remove(profile);
        ScheduleSave();
        SaveSettings();
        SettingsMessage = $"Deleted {profile.Name}.";

        if (choice == MessageBoxResult.Secondary)
        {
            await DeleteHistoryAsync(profile);
        }
    }

    private async Task DeleteHistoryAsync(KeyboardProfile profile)
    {
        await _captureGate.WaitAsync();
        try
        {
            // A stopping session still saves its last input, so let it finish before deleting.
            if (_hook is { } hook && _hookProfileId == profile.Id)
            {
                hook.Stop();
                await (_capture ?? hook.Stopped);
            }

            await Task.Run(() =>
            {
                lock (_ingestGate)
                {
                    // A batch left in the queue would bring the history back later.
                    if (WritePending() is { } failure)
                    {
                        throw new IOException(failure);
                    }
                    _store.DeleteProfileHistory(profile.Id);
                }
            });
            SettingsMessage = $"Deleted {profile.Name} and its history.";
        }
        catch (Exception error) when (IsStorageError(error))
        {
            StorageStatus = $"History for {profile.Name} could not be deleted. {error.Message}";
            SettingsMessage = StorageStatus;
        }
        finally
        {
            _captureGate.Release();
        }
    }

    /// <summary>Why a trimmed name cannot be used, or null when it can.</summary>
    internal static string? ProfileNameError(IEnumerable<KeyboardProfile> profiles, string name,
        KeyboardProfile? renaming = null) =>
        name.Length == 0 ? "Enter a profile name."
        : profiles.Any(other => other != renaming && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase))
            ? "Choose a profile name that is not already used."
            : null;

    internal static bool CanDeleteProfile(int profileCount) => profileCount > 1;

    /// <summary>The profile that takes the deleted one's place: the next one, or the previous one at the end.</summary>
    internal static KeyboardProfile ProfileAfterDelete(IList<KeyboardProfile> profiles, KeyboardProfile deleted)
    {
        int index = profiles.IndexOf(deleted);
        return profiles[index == profiles.Count - 1 ? index - 1 : index + 1];
    }
}
