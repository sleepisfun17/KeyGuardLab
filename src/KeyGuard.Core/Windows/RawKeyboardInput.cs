using KeyGuard.Core.Filtering;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input;

namespace KeyGuard.Core.Windows;

/// <summary>Reads the local keyboard's raw input for a visible overlay window.</summary>
public static class RawKeyboardInput
{
    public const int Message = (int)PInvoke.WM_INPUT;
    public const int DeviceChangedMessage = (int)PInvoke.WM_INPUT_DEVICE_CHANGE;

    public static bool Register(nint window) =>
        SetRegistration(window, RAWINPUTDEVICE_FLAGS.RIDEV_INPUTSINK | RAWINPUTDEVICE_FLAGS.RIDEV_DEVNOTIFY);

    public static void Unregister() => SetRegistration(0, RAWINPUTDEVICE_FLAGS.RIDEV_REMOVE);

    private static unsafe bool SetRegistration(nint window, RAWINPUTDEVICE_FLAGS flags)
    {
        var device = new RAWINPUTDEVICE
        {
            usUsagePage = 0x01, // Generic desktop controls
            usUsage = 0x06, // Keyboard
            dwFlags = flags,
            hwndTarget = (HWND)window
        };
        return PInvoke.RegisterRawInputDevices(&device, 1, (uint)sizeof(RAWINPUTDEVICE));
    }

    public static unsafe bool TryRead(nint inputHandle, out PhysicalKey key, out bool isDown)
    {
        key = default;
        isDown = false;
        RAWINPUT input;
        uint size = (uint)sizeof(RAWINPUT);
        uint bytes = PInvoke.GetRawInputData((HRAWINPUT)inputHandle, RAW_INPUT_DATA_COMMAND_FLAGS.RID_INPUT,
            &input, &size, (uint)sizeof(RAWINPUTHEADER));
        if (bytes == uint.MaxValue || bytes < sizeof(RAWINPUTHEADER) + sizeof(RAWKEYBOARD) ||
            input.header.dwType != (uint)RID_DEVICE_INFO_TYPE.RIM_TYPEKEYBOARD || input.header.hDevice == default)
        {
            return false;
        }

        RAWKEYBOARD keyboard = input.data.keyboard;
        return TryDecode(keyboard.MakeCode, keyboard.Flags, keyboard.VKey, out key, out isDown);
    }

    internal static bool TryDecode(ushort scanCode, ushort flags, ushort virtualKey, out PhysicalKey key, out bool isDown)
    {
        isDown = (flags & PInvoke.RI_KEY_BREAK) == 0;
        key = default;
        if (scanCode is 0 or > byte.MaxValue || virtualKey == byte.MaxValue || (flags & PInvoke.RI_KEY_E1) != 0)
        {
            return false;
        }

        key = PhysicalKey.FromWindowsScanCode(scanCode, (flags & PInvoke.RI_KEY_E0) != 0);
        return true;
    }
}
