using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using KeyGuard.Core.Filtering;
using KeyGuard.Core.Telemetry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace KeyGuard.Core.Windows;

/// <summary>Owns one hook session with exclusive use of its filter engine.</summary>
public sealed class LowLevelKeyboardHook
{
    private const uint StopMessage = PInvoke.WM_APP + 1;
    private const uint RearmMessage = PInvoke.WM_APP + 2;
    private const uint RestoreIntervalMilliseconds = 10;

    private readonly ChatterFilterEngine _engine;
    private readonly KeyboardActivity? _activity;
    private readonly bool _guardForeground;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _threadIdGate = new();
    private readonly Thread _thread;
    private readonly HOOKPROC _callback;
    private readonly Func<PhysicalKey, bool, bool> _sendKey = SendKey;
    private nuint _restoreTimer;
    private uint _threadId;
    private int _started;
    private int _stopping;
    private bool _emergencyStopped;
    private Modifiers _modifiers;
    private Exception? _callbackFailure;
    private nint _approvedForeground;
    private nint _observedForeground;
    private bool _missedForegroundInput;

    public LowLevelKeyboardHook(ChatterFilterEngine engine, KeyboardActivity? activity = null, bool guardForeground = false)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        _activity = activity;
        _guardForeground = guardForeground;
        _callback = HandleKeyboard;
        _thread = new Thread(Run)
        {
            Name = "KeyGuard keyboard hook",
            IsBackground = true,
            Priority = ThreadPriority.Highest
        };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public Task Stopped => _stopped.Task;
    public bool IsStopping => Volatile.Read(ref _stopping) != 0;
    public bool EmergencyStopped => Volatile.Read(ref _emergencyStopped);

    public void ApproveForeground(nint window) => Volatile.Write(ref _approvedForeground, window);

    public void RearmForForeground(nint window)
    {
        lock (_threadIdGate)
        {
            if (_threadId != 0 && !IsStopping)
            {
                PInvoke.PostThreadMessage(_threadId, RearmMessage, default, (LPARAM)window);
            }
        }
    }

    /// <summary>Starts this session. Create a new session to re-arm after stopping.</summary>
    public Task StartAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            throw new InvalidOperationException("This hook session has already been started.");
        }

        try
        {
            _thread.Start();
        }
        catch (Exception error)
        {
            _activity?.Complete(error);
            _ready.TrySetException(error);
            _stopped.TrySetResult();
        }

        return _ready.Task;
    }

    public void Stop()
    {
        Volatile.Write(ref _stopping, 1);
        lock (_threadIdGate)
        {
            if (_threadId != 0)
            {
                PInvoke.PostThreadMessage(_threadId, StopMessage, default, default);
            }
        }
    }

    private void Run()
    {
        HHOOK hook = default;
        Exception? failure = null;
        AppDomain domain = AppDomain.CurrentDomain;
        domain.ProcessExit += OnProcessExit;
        domain.UnhandledException += OnUnhandledException;
        try
        {
            // Ensure PostThreadMessage can reach this thread before publishing its ID.
            PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
            lock (_threadIdGate)
            {
                _threadId = PInvoke.GetCurrentThreadId();
            }

            if (Volatile.Read(ref _stopping) != 0)
            {
                return;
            }

            _engine.Reset();
            _engine.HeldRestoreDelayTicks = ReadRepeatDelayTicks();
            HMODULE module = PInvoke.GetModuleHandle(default(PCWSTR));
            if (module == default)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not get the hook host module.");
            }

            hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _callback, (HINSTANCE)module, 0);
            if (hook == default)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not install the keyboard hook.");
            }

            _ready.TrySetResult();
            while (Volatile.Read(ref _stopping) == 0)
            {
                int result = PInvoke.GetMessage(out MSG message, default, 0, 0);
                if (result == -1)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "The keyboard hook message pump failed.");
                }

                if (result == 0 || message.message == StopMessage)
                {
                    break;
                }

                if (message.message == PInvoke.WM_TIMER && _restoreTimer != 0 && message.wParam.Value == _restoreTimer)
                {
                    RestoreHeldKeys();
                    continue;
                }

                if (message.message == RearmMessage)
                {
                    nint window = message.lParam.Value;
                    if (!IsStopping && window != 0 && window == Volatile.Read(ref _approvedForeground) &&
                        window == ForegroundProcessWatcher.CurrentWindow)
                    {
                        // Move to the front of the chain and keep the current debounce state.
                        if (!PInvoke.UnhookWindowsHookEx(hook))
                        {
                            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not release the keyboard hook before re-arming.");
                        }

                        hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _callback, (HINSTANCE)module, 0);
                        if (hook == default)
                        {
                            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not re-arm the keyboard hook.");
                        }
                    }

                    continue;
                }

                PInvoke.DispatchMessage(in message);
            }
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            Volatile.Write(ref _stopping, 1);
            failure ??= _callbackFailure;
            StopRestoreTimer();
            if (hook != default && !PInvoke.UnhookWindowsHookEx(hook))
            {
                failure ??= new Win32Exception(Marshal.GetLastPInvokeError(), "Could not release the keyboard hook.");
            }

            lock (_threadIdGate)
            {
                _threadId = 0;
            }

            domain.ProcessExit -= OnProcessExit;
            domain.UnhandledException -= OnUnhandledException;
            _activity?.Complete(failure);
            if (failure is null)
            {
                _ready.TrySetCanceled();
            }
            else
            {
                _ready.TrySetException(failure);
            }

            _stopped.TrySetResult();
        }
    }

    private unsafe LRESULT HandleKeyboard(int code, WPARAM message, LPARAM data)
    {
        try
        {
            if (code == PInvoke.HC_ACTION && data.Value != 0 && Volatile.Read(ref _stopping) == 0)
            {
                ref readonly KBDLLHOOKSTRUCT input = ref *(KBDLLHOOKSTRUCT*)data.Value;
                if ((input.flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) == 0 &&
                    CanFilterForeground() && ShouldSuppress(message, in input))
                {
                    return (LRESULT)1;
                }
            }
        }
        catch (Exception error)
        {
            _callbackFailure = error;
            DisarmOnHookThread();
        }

        return PInvoke.CallNextHookEx(default(HHOOK), code, message, data);
    }

    /// <summary>Presses blocked keys that are still held, so a bounce on press does not drop the hold.</summary>
    private void RestoreHeldKeys()
    {
        // Input missed in another window can include the release, so the held state is unknown there.
        nint current = _guardForeground ? ForegroundProcessWatcher.CurrentWindow : 0;
        bool stateIsCurrent = !_guardForeground ||
            (current != 0 && !_missedForegroundInput && current == _observedForeground &&
             current == Volatile.Read(ref _approvedForeground));
        if (IsStopping || !stateIsCurrent || !_engine.RestoreHeldKeys(Stopwatch.GetTimestamp(), _sendKey))
        {
            StopRestoreTimer();
        }
    }

    private void StopRestoreTimer()
    {
        if (_restoreTimer != 0)
        {
            PInvoke.KillTimer(default(HWND), _restoreTimer);
            _restoreTimer = 0;
        }
    }

    private static unsafe bool SendKey(PhysicalKey key, bool isDown)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        input.Anonymous.ki.wScan = key.ScanCode;
        input.Anonymous.ki.dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_SCANCODE |
            (key.IsExtended ? KEYBD_EVENT_FLAGS.KEYEVENTF_EXTENDEDKEY : 0) |
            (isDown ? 0 : KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP);
        return PInvoke.SendInput(1, &input, sizeof(INPUT)) == 1;
    }

    private static unsafe long ReadRepeatDelayTicks()
    {
        // 0 to 3, in steps of about 250 ms. Fall back to the Windows default of 1.
        int setting = 1;
        if (!PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETKEYBOARDDELAY, 0, &setting, 0))
        {
            setting = 1;
        }

        return Stopwatch.Frequency * (Math.Clamp(setting, 0, 3) + 1) / 4;
    }

    private bool CanFilterForeground()
    {
        if (!_guardForeground)
        {
            return true;
        }

        nint current = ForegroundProcessWatcher.CurrentWindow;
        if (current == 0 || current != Volatile.Read(ref _approvedForeground))
        {
            _missedForegroundInput = true;
            return false;
        }

        if (_missedForegroundInput || current != _observedForeground)
        {
            _engine.Reset();
            _activity?.ResetPressState();
            _modifiers = Modifiers.None;
            _observedForeground = current;
            _missedForegroundInput = false;
        }

        return true;
    }

    private bool ShouldSuppress(WPARAM message, in KBDLLHOOKSTRUCT input)
    {
        bool isDown = message.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
        if (!isDown && message.Value is not (PInvoke.WM_KEYUP or PInvoke.WM_SYSKEYUP))
        {
            return false;
        }

        if (CheckEmergencyChord((VIRTUAL_KEY)input.vkCode, isDown) || input.scanCode > byte.MaxValue)
        {
            return false;
        }

        PhysicalKey key = PhysicalKey.FromWindowsScanCode(
            (ushort)input.scanCode,
            (input.flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_EXTENDED) != 0);
        FilterDecision decision = _engine.Process(key, isDown);
        _activity?.Observe(key, isDown, decision.Chatter);
        if (isDown && decision.Suppress && _restoreTimer == 0)
        {
            _restoreTimer = PInvoke.SetTimer(default(HWND), 0, RestoreIntervalMilliseconds, null);
        }

        return decision.Suppress;
    }

    private bool CheckEmergencyChord(VIRTUAL_KEY key, bool isDown)
    {
        Modifiers modifier = key switch
        {
            VIRTUAL_KEY.VK_CONTROL or VIRTUAL_KEY.VK_LCONTROL => Modifiers.LeftControl,
            VIRTUAL_KEY.VK_RCONTROL => Modifiers.RightControl,
            VIRTUAL_KEY.VK_MENU or VIRTUAL_KEY.VK_LMENU => Modifiers.LeftAlt,
            VIRTUAL_KEY.VK_RMENU => Modifiers.RightAlt,
            VIRTUAL_KEY.VK_SHIFT or VIRTUAL_KEY.VK_LSHIFT => Modifiers.LeftShift,
            VIRTUAL_KEY.VK_RSHIFT => Modifiers.RightShift,
            _ => Modifiers.None
        };

        _modifiers = isDown ? _modifiers | modifier : _modifiers & ~modifier;
        if (key != VIRTUAL_KEY.VK_F10 || !isDown ||
            (_modifiers & Modifiers.Control) == 0 ||
            (_modifiers & Modifiers.Alt) == 0 ||
            (_modifiers & Modifiers.Shift) == 0)
        {
            return false;
        }

        Volatile.Write(ref _emergencyStopped, true);
        DisarmOnHookThread();
        return true;
    }

    private void DisarmOnHookThread()
    {
        Volatile.Write(ref _stopping, 1);
        PInvoke.PostQuitMessage(0);
    }

    private void OnProcessExit(object? sender, EventArgs args) => StopOnHostExit();

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args) => StopOnHostExit();

    private void StopOnHostExit()
    {
        Stop();
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join(TimeSpan.FromMilliseconds(250));
        }
    }

    [Flags]
    private enum Modifiers : byte
    {
        None = 0,
        LeftControl = 1 << 0,
        RightControl = 1 << 1,
        LeftAlt = 1 << 2,
        RightAlt = 1 << 3,
        LeftShift = 1 << 4,
        RightShift = 1 << 5,
        Control = LeftControl | RightControl,
        Alt = LeftAlt | RightAlt,
        Shift = LeftShift | RightShift
    }
}
