using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace KeyGuard.Core.Windows;

public static class TrayNotification
{
    /// <summary>Shows a Windows notification from a tray icon that is already registered.</summary>
    /// <returns>False when Windows does not know the icon.</returns>
    public static unsafe bool Show(nint iconWindow, int iconId, string title, string text)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = (HWND)iconWindow,
            uID = (uint)iconId,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_INFO,
            dwInfoFlags = NOTIFY_ICON_INFOTIP_FLAGS.NIIF_USER,
            szInfoTitle = title,
            szInfo = text
        };
        return PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data);
    }
}
