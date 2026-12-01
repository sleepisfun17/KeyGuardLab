using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;

namespace KeyGuard.Core.Windows;

/// <summary>Observes focus changes on the Windows message-loop thread that owns this instance.</summary>
public sealed class ForegroundProcessWatcher : IDisposable
{
    private readonly WINEVENTPROC _callback;
    private HWINEVENTHOOK _hook;

    public ForegroundProcessWatcher() => _callback = OnForegroundChanged;

    public event Action? Changed;

    public static nint CurrentWindow => PInvoke.GetForegroundWindow();

    public void Start()
    {
        if (_hook != default)
        {
            return;
        }

        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND,
            default(HMODULE), _callback, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        if (_hook == default)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not watch the foreground window.");
        }
    }

    public static unsafe string? ResolveExecutable(nint window)
    {
        if (window == 0)
        {
            return null;
        }

        var hwnd = (HWND)window;
        uint pid;
        if (PInvoke.GetWindowThreadProcessId(hwnd, &pid) == 0)
        {
            return null;
        }

        // Query the image path using the least-privileged process handle.
        HANDLE process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == default)
        {
            return null;
        }

        try
        {
            Span<char> shortPath = stackalloc char[512];
            string? path = QueryPath(process, shortPath);
            if (path is null && Marshal.GetLastPInvokeError() == 122)
            {
                path = QueryPath(process, new char[32768]);
            }

            uint currentPid;
            return PInvoke.GetWindowThreadProcessId(hwnd, &currentPid) != 0 && currentPid == pid ? path : null;
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }

    private static unsafe string? QueryPath(HANDLE process, Span<char> buffer)
    {
        uint length = (uint)buffer.Length;
        fixed (char* path = buffer)
        {
            return PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, path, &length)
                ? new string(buffer[..(int)length])
                : null;
        }
    }

    private void OnForegroundChanged(HWINEVENTHOOK handle, uint type, HWND window, int objectId, int childId,
        uint thread, uint timestamp) => Changed?.Invoke();

    public void Dispose()
    {
        if (_hook != default)
        {
            PInvoke.UnhookWinEvent(_hook);
            _hook = default;
        }
    }
}
