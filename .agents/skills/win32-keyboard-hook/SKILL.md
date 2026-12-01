---
name: win32-keyboard-hook
description: Enforces safe Win32 WH_KEYBOARD_LL, SetWinEventHook, and CsWin32 P/Invoke patterns for KeyGuard Lab. Use whenever writing or editing native interop or keyboard hook code.
---

# Win32 Keyboard Hook Rules

## Required Implementation Pattern
1. Use `Microsoft.Windows.CsWin32` with `NativeMethods.txt` instead of hand-written `[DllImport]` structs.
2. Run `SetWindowsHookEx(WH_KEYBOARD_LL)` on a dedicated STA thread with its own Win32 `GetMessage`/`DispatchMessage` loop.
3. Keep the hook callback allocation-free and under 50 microseconds:
   - Use `Stopwatch.GetTimestamp()` only (never `DateTime.Now`).
   - Push telemetry via `Channel<T>.Writer.TryWrite()` (`BoundedChannelFullMode.DropOldest`).
   - Never invoke WPF `Dispatcher`, SQLite, file I/O, or logging inside the hook callback.
4. Ignore `LLKHF_INJECTED` flags and never block OS held-key auto-repeat.
5. Always wire an emergency unhook shortcut plus `AppDomain.CurrentDomain.UnhandledException` and `ProcessExit` cleanup.

## Verification Checklist
- `dotnet build` succeeds with zero CsWin32 / unsafe-marshaling warnings.
- Hot-path unit test confirms 0 managed heap allocations per processed keystroke (`GC.GetAllocatedBytesForCurrentThread()`).
