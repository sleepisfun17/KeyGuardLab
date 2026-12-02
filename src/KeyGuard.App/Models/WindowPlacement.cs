using KeyGuard.Core.Windows;

namespace KeyGuard.App.Models;

internal sealed record WindowPlacement(string Monitor, int OffsetX, int OffsetY, int Width, int Height, bool Maximized)
{
    public static WindowPlacement Capture(DesktopMonitor monitor, DesktopBounds bounds) =>
        new(monitor.Name, bounds.Left - monitor.WorkArea.Left, bounds.Top - monitor.WorkArea.Top,
            bounds.Width, bounds.Height, Maximized: false);

    public (DesktopMonitor Monitor, DesktopBounds Bounds) FitTo(IReadOnlyList<DesktopMonitor> monitors)
    {
        DesktopMonitor target = monitors.FirstOrDefault(display =>
            string.Equals(display.Name, Monitor, StringComparison.OrdinalIgnoreCase));
        bool originalMonitor = target.Name is not null;
        if (!originalMonitor)
        {
            target = monitors.FirstOrDefault(display => display.IsPrimary);
            if (target.Name is null)
            {
                target = monitors[0];
            }
        }

        DesktopBounds area = target.WorkArea;
        int width = Math.Min(Width, area.Width);
        int height = Math.Min(Height, area.Height);
        int x = originalMonitor ? Math.Clamp(OffsetX, 0, area.Width - width) : (area.Width - width) / 2;
        int y = originalMonitor ? Math.Clamp(OffsetY, 0, area.Height - height) : (area.Height - height) / 2;
        return (target, new DesktopBounds(area.Left + x, area.Top + y, width, height));
    }
}
