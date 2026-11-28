using ShiftBridge.Core.Config;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Obc;
using ShiftBridge.Platform;

namespace ShiftBridge.Core.Tests;

/// <summary>Testeur de la page Touches (E2) : en mode test, les appuis sont signalés mais rien ne part vers l'appli.</summary>
public class ButtonTesterTests
{
    private static async Task Until(Func<bool> cond, int ms = 3000)
    {
        var end = Environment.TickCount64 + ms;
        while (!cond()) { if (Environment.TickCount64 > end) throw new TimeoutException(); await Task.Delay(10); }
    }

    private static bool IsPress(byte[] msg) => msg.Length == 3 && msg[2] == 1;

    [Fact]
    public async Task In_test_mode_a_press_is_reported_but_neither_sent_nor_applied()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);
        var triggered = new List<(ButtonKey Key, IReadOnlyList<ObcButtonId> Actions)>();
        bridge.ActionsTriggered += (k, a) => { lock (triggered) triggered.Add((k, a)); };
        int gear = bridge.Gear.Gear;

        bridge.TestMode = true;
        bridge.InjectEvents([new ButtonEvent(PhysicalButton.ClickPlus, true)]);
        bridge.InjectEvents([new ButtonEvent(PhysicalButton.ClickPlus, false)]);
        bridge.InjectEvents([new ButtonEvent(PhysicalButton.RightB, true)]);
        bridge.InjectEvents([new ButtonEvent(PhysicalButton.RightB, false)]);
        await Task.Delay(200);

        Assert.DoesNotContain(app.Sent, IsPress);
        Assert.Equal(gear, bridge.Gear.Gear);
        lock (triggered)
        {
            Assert.Equal(2, triggered.Count);
            Assert.Equal([ObcButtonId.ShiftUp], triggered[0].Actions);
            Assert.Equal([ObcButtonId.Back], triggered[1].Actions);
        }
    }

    [Fact]
    public async Task A_button_held_before_test_mode_is_still_released_at_the_app()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);

        bridge.InjectEvents([new ButtonEvent(PhysicalButton.RightB, true)]);
        await Until(() => app.Sent.Count == 1);
        bridge.TestMode = true;
        bridge.InjectEvents([new ButtonEvent(PhysicalButton.RightB, false)]);

        await Until(() => app.Sent.Count == 2);
        Assert.Equal(new byte[] { 0x01, (byte)ObcButtonId.Back, 0 }, app.Sent.ToArray()[1]);
    }

    [Fact]
    public async Task An_unassigned_button_is_reported_with_no_action()
    {
        await using var bridge = new BridgeService(new AppConfig());
        bridge.Profile.Bindings.Remove(PhysicalButton.RightB);
        IReadOnlyList<ObcButtonId>? actions = null;
        bridge.ActionsTriggered += (_, a) => actions = a;
        bridge.TestMode = true;

        bridge.InjectEvents([new ButtonEvent(PhysicalButton.RightB, true)]);

        Assert.NotNull(actions);
        Assert.Empty(actions);
    }

    [Fact]
    public async Task Leaving_test_mode_sends_presses_again()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);
        bridge.TestMode = true;
        bridge.TestMode = false;

        bridge.InjectEvents([new ButtonEvent(PhysicalButton.RightB, true)]);

        await Until(() => app.Sent.Any(IsPress));
    }
}
