using Clipwave.Core.Capture;
using Xunit;
using Clipwave.Core.Models;

namespace Clipwave.Tests;

public class HotkeyManagerTests
{
    [Theory]
    [InlineData("F8", 0u, 0x77u)]
    [InlineData("f8", 0u, 0x77u)]
    [InlineData("Ctrl+Shift+S", 0x0006u, 0x53u)]
    [InlineData("ctrl+shift+s", 0x0006u, 0x53u)]
    [InlineData("Alt+F4", 0x0001u, 0x73u)]
    [InlineData("Win+Space", 0x0008u, 0x20u)]
    [InlineData("Ctrl+Alt+Shift+Win+F12", 0x000Fu, 0x7Bu)]
    public void Parses_valid_accelerators(string text, uint modifiers, uint key)
    {
        Assert.True(HotkeyManager.TryParse(text, out var parsedModifiers, out var parsedKey), text);
        Assert.Equal(modifiers, parsedModifiers);
        Assert.Equal(key, parsedKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl+")]
    [InlineData("Banana")]
    [InlineData("Ctrl+Nope")]
    [InlineData("Hyper+F8")]
    public void Rejects_invalid_accelerators(string text)
    {
        Assert.False(HotkeyManager.TryParse(text, out _, out _), text);
    }

    [Fact]
    public void Duplicate_registration_reports_a_conflict()
    {
        using var first = new HotkeyManager();
        using var second = new HotkeyManager();

        Assert.True(first.Register(HotkeyAction.SaveClip, "Ctrl+Alt+F13"));

        HotkeyConflict? conflict = null;
        second.Conflict += reported => conflict = reported;
        Assert.False(second.Register(HotkeyAction.SaveClip, "Ctrl+Alt+F13"));

        Assert.NotNull(conflict);
        Assert.Equal(HotkeyAction.SaveClip, conflict!.Action);
        Assert.Equal("Ctrl+Alt+F13", conflict.Accelerator);
    }
}
