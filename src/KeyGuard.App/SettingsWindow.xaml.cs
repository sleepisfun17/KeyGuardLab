using System.Windows;
using System.Windows.Controls;
using KeyGuard.App.Animation;
using Wpf.Ui.Controls;

namespace KeyGuard.App;

public partial class SettingsWindow : FluentWindow
{
    public SettingsWindow()
    {
        InitializeComponent();
        // Entrance only; closing stays instant so Esc and Done never wait on an animation.
        Loaded += (_, _) => Motion.PlayEnter(SettingsScroll, 0, 8);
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
        GameBypassSection.Visibility = tab == 4 ? Visibility.Visible : Visibility.Collapsed;
        SettingsScroll.ScrollToTop();
        if (IsLoaded)
        {
            Motion.Pulse(SettingsScroll, 0.55, Motion.PressDecayMs);
        }
    }
}
