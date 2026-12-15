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
}
