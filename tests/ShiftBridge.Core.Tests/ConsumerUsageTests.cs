using ShiftBridge.Core.Input;
using ShiftBridge.Platform.Input;

namespace ShiftBridge.Core.Tests;

public class ConsumerUsageTests
{
    [Theory]
    [InlineData(0x0C, 0xE9, 0xAF)] // Volume +
    [InlineData(0x0C, 0xEA, 0xAE)] // Volume −
    [InlineData(0x0C, 0xE2, 0xAD)] // Muet
    [InlineData(0x0C, 0xCD, 0xB3)] // Lecture / pause
    [InlineData(0x0C, 0xB5, 0xB0)] // Piste suivante
    [InlineData(0x0C, 0xB6, 0xB1)] // Piste précédente
    [InlineData(0x0C, 0xB7, 0xB2)] // Stop
    [InlineData(0x0C, 0x224, 0xA6)] // Navigateur : précédent
    public void Keys_that_windows_also_translates_get_the_same_name_as_the_keyboard_hook(int page, int usage, int vk)
    {
        Assert.Equal(KeyboardKeyNames.NameFor(vk), ConsumerUsageNames.For((ushort)page, (ushort)usage));
    }

    [Fact]
    public void Other_usages_get_a_stable_name()
    {
        Assert.Equal("Menu", ConsumerUsageNames.For(0x0C, 0x40));
        Assert.Equal("Consumer1A2", ConsumerUsageNames.For(0x0C, 0x1A2));
        Assert.Equal("PhoneHook", ConsumerUsageNames.For(0x0B, 0x20));
        Assert.Equal("Phone2A", ConsumerUsageNames.For(0x0B, 0x2A));
        Assert.Equal("System81", ConsumerUsageNames.For(0x01, 0x81));
    }

    [Fact]
    public void Same_key_from_the_hook_and_raw_input_gives_one_press_and_one_release()
    {
        var agg = new InputAggregator();
        var vol = ButtonKey.Keyboard(ConsumerUsageNames.For(0x0C, 0xE9));
        var events = new List<ButtonEvent>();
        events.AddRange(agg.Set("kbd", ButtonKey.Keyboard(KeyboardKeyNames.NameFor(0xAF)), true));
        events.AddRange(agg.Replace("remote1", new HashSet<ButtonKey> { vol }));
        events.AddRange(agg.Set("kbd", ButtonKey.Keyboard(KeyboardKeyNames.NameFor(0xAF)), false));
        events.AddRange(agg.Replace("remote1", new HashSet<ButtonKey>()));

        Assert.Equal([new ButtonEvent(vol, true), new ButtonEvent(vol, false)], events);
    }
}
