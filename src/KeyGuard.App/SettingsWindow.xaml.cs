using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using KeyGuard.App.Animation;
using KeyGuard.App.ViewModels;
using Wpf.Ui.Controls;

namespace KeyGuard.App;

public partial class SettingsWindow : FluentWindow
{
    private const int GameBypassTab = 4;

    public SettingsWindow()
    {
        InitializeComponent();
        // Entrance only; closing stays instant so Esc and Done never wait on an animation.
        Loaded += (_, _) => Motion.PlayEnter(SettingsScroll, 0, 8);
    }

    /// <summary>Set when the app is exiting: a list that cannot be saved must not keep the window open.</summary>
    internal bool IsAppExiting { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || DataContext is not MainViewModel { HasUnsavedBypassList: true } viewModel ||
            viewModel.TrySaveBypassList() || IsAppExiting)
        {
            return;
        }

        // The message in the footer names the entry to fix.
        e.Cancel = true;
        SettingsTabs.SelectedIndex = GameBypassTab;
        BypassListBox.Focus();
    }

    private void OnSettingsTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GeneralSection is null)
        {
            return;
        }

        int tab = SettingsTabs.SelectedIndex;
        GeneralSection.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        ProfilesSection.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        OverlaySection.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        UpdatesSection.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        GameBypassSection.Visibility = tab == GameBypassTab ? Visibility.Visible : Visibility.Collapsed;
        SettingsScroll.ScrollToTop();
        if (IsLoaded)
        {
            Motion.Pulse(SettingsScroll, 0.55, Motion.PressDecayMs);
        }
    }
}
