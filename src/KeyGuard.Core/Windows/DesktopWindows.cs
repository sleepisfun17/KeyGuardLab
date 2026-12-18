using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace KeyGuard.Core.Windows;

public readonly record struct DesktopBounds(int Left, int Top, int Width, int Height);

public readonly record struct DesktopMonitor(string Name, DesktopBounds WorkArea, bool IsPrimary);

public static class DesktopWindows
{
    public static unsafe IReadOnlyList<DesktopMonitor> GetMonitors()
    {
        var monitors = new List<DesktopMonitor>();
        PInvoke.EnumDisplayMonitors(default, null, (monitor, _, _, _) =>
        {
            if (GetMonitor(monitor) is { } display)
            {
                monitors.Add(display);
            }

            return true;
        }, default);
        return monitors;
    }

    public static DesktopMonitor? GetWindowMonitor(nint window) =>
        GetMonitor(PInvoke.MonitorFromWindow((HWND)window, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST));

    public static DesktopBounds? GetBounds(nint window) =>
        PInvoke.GetWindowRect((HWND)window, out RECT bounds) ? ToBounds(bounds) : null;

    public static bool IsMinimized(nint window) => PInvoke.IsIconic((HWND)window);

    public static bool IsMaximized(nint window) => PInvoke.IsZoomed((HWND)window);

    public static void RestoreWindow(nint window) => PInvoke.ShowWindow((HWND)window, SHOW_WINDOW_CMD.SW_RESTORE);

    public static void MakeClickThrough(nint window)
    {
        var handle = (HWND)window;
        nint style = PInvoke.GetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
            style | (nint)(WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_NOACTIVATE));
    }

    public static void MoveWindow(nint window, DesktopBounds bounds) =>
        PInvoke.SetWindowPos((HWND)window, default, bounds.Left, bounds.Top, bounds.Width, bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);

    public static int RegisterWindowMessage(string name) =>
        unchecked((int)PInvoke.RegisterWindowMessage(name));

    private static unsafe DesktopMonitor? GetMonitor(HMONITOR handle)
    {
        var info = new MONITORINFOEXW();
        MONITORINFO* monitorInfo = (MONITORINFO*)&info;
        monitorInfo->cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(handle, monitorInfo))
        {
            return null;
        }

        DesktopBounds workArea = ToBounds(monitorInfo->rcWork);
        return workArea.Width > 0 && workArea.Height > 0
            ? new DesktopMonitor(info.szDevice.ToString(), workArea, (monitorInfo->dwFlags & PInvoke.MONITORINFOF_PRIMARY) != 0)
            : null;
    }

    private static DesktopBounds ToBounds(RECT rect) =>
        new(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
}
