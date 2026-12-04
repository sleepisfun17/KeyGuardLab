using KeyGuard.Core.Filtering;
using KeyGuard.Core.Windows;
using Xunit;

namespace KeyGuard.Tests;

public sealed class RawKeyboardInputTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    public void RightShiftUsesOnePhysicalKeyWithOrWithoutExtendedFlag(ushort flags, bool isDown)
    {
        Assert.True(RawKeyboardInput.TryDecode(0x36, flags, 0xA1, out var key, out bool down));
        Assert.Equal(new PhysicalKey(0x36), key);
        Assert.Equal(isDown, down);
    }

    [Theory]
    [InlineData(0x1F, 0, 0x53, false, true)]
    [InlineData(0x1F, 1, 0x53, false, false)]
    [InlineData(0x1D, 2, 0x11, true, true)]
    [InlineData(0x1D, 3, 0x11, true, false)]
    public void DecodePreservesPhysicalKeyAndPressDirection(ushort scanCode, ushort flags, ushort virtualKey,
        bool extended, bool isDown)
    {
        Assert.True(RawKeyboardInput.TryDecode(scanCode, flags, virtualKey, out var key, out bool down));
        Assert.Equal(new PhysicalKey(scanCode, extended), key);
        Assert.Equal(isDown, down);
    }

    [Theory]
    [InlineData(0, 0, 0x53)]
    [InlineData(0x100, 0, 0x53)]
    [InlineData(0x1D, 4, 0x13)]
    [InlineData(0x1F, 0, 0xFF)]
    public void DecodeRejectsUnmappedAndUnsupportedPackets(ushort scanCode, ushort flags, ushort virtualKey) =>
        Assert.False(RawKeyboardInput.TryDecode(scanCode, flags, virtualKey, out _, out _));
}
