using ShiftBridge.Core.Config;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Obc;
using ShiftBridge.Core.Zwift;
using ShiftBridge.Platform;
using ShiftBridge.Platform.Ble;
using ShiftBridge.Platform.Controllers;

namespace ShiftBridge.Core.Tests;

public class ClickV2LockTests
{
    private static readonly Guid Svc = ZwiftConstants.RideCustomService;
    private static readonly byte[] Stopped = [0xFF, 0x05, 0x00, 0xEA, 0x05, 0x19, 0x0A];
    private const ulong LeftAddress = 0xAABBCCDDEE0B;
    private const string LeftText = "AA:BB:CC:DD:EE:0B";

    private static FakeBleConnection Connection() => new(new BleServiceInfo(Svc,
    [
        new(ZwiftConstants.AsyncCharacteristic, 0x10),
        new(ZwiftConstants.SyncTxCharacteristic, 0x20),
        new(ZwiftConstants.SyncRxCharacteristic, 0x04),
    ]));

    private static DiscoveredZwiftDevice Left() =>
        new(LeftAddress, "Zwift ClickV2", new ZwiftDeviceType(ZwiftModel.ClickV2, ZwiftSide.Left, 0x0B), -50, [0x0B]);

    private static ZwiftController Controller(FakeBleConnection conn, bool restart) =>
        new(new FakeBleCentral { Connection = conn }, Left(), autoReconnect: false)
        {
            RestartBeforeLock = restart,
            ReconnectOnLock = false,
            StoppedFrameGrace = TimeSpan.FromMilliseconds(200),
        };

    private static async Task WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        var until = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > until) throw new TimeoutException("condition non atteinte");
            await Task.Delay(10);
        }
    }

    private static bool SentReset(FakeBleConnection conn) => conn.Writes.ToArray().Any(w => w.Value.SequenceEqual(ZwiftConstants.ResetCommand));

    [Theory]
    [InlineData(new byte[] { 0xFF, 0x05, 0x00, 0xEA, 0x05 }, true)]
    [InlineData(new byte[] { 0xFF, 0x05, 0x00, 0xFA, 0x05, 0x18 }, true)]
    [InlineData(new byte[] { 0x23, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F }, false)]
    [InlineData(new byte[] { 0xFF, 0x05, 0x00, 0xEA }, false)]
    public void Stopped_frame_is_recognised(byte[] data, bool expected) =>
        Assert.Equal(expected, ZwiftConstants.IsClickV2StoppedFrame(data));

    [Fact]
    public async Task Left_puck_is_restarted_before_the_lock_then_reconnected()
    {
        var conn = Connection();
        await using var c = Controller(conn, restart: true);
        c.RestartAfter = TimeSpan.FromMilliseconds(100);
        var logs = new List<string>();
        c.Log += m => { lock (logs) logs.Add(m); };
        c.Start();

        // Reconnexion même sans reconnexion automatique : le redémarrage vient de ShiftBridge.
        await WaitFor(() => { lock (logs) return logs.Any(l => l.Contains("de retour")); });
        Assert.True(SentReset(conn));
    }

    [Fact]
    public async Task Late_stopped_frame_restarts_the_left_puck()
    {
        var conn = Connection();
        await using var c = Controller(conn, restart: true);
        c.Start();
        await WaitFor(() => c.State == ControllerState.Connected);

        await Task.Delay(400);
        conn.Emit(Svc, ZwiftConstants.SyncTxCharacteristic, Stopped);
        await WaitFor(() => SentReset(conn));
    }

    [Fact]
    public async Task Late_stopped_frame_means_locked_without_restart()
    {
        var conn = Connection();
        await using var c = Controller(conn, restart: false);
        var states = new List<ControllerState>();
        c.StateChanged += states.Add;
        c.Start();
        await WaitFor(() => c.State == ControllerState.Connected);

        await Task.Delay(400);
        conn.Emit(Svc, ZwiftConstants.SyncTxCharacteristic, Stopped);
        await WaitFor(() => states.Contains(ControllerState.Locked));
        Assert.False(SentReset(conn));
    }

    [Fact]
    public async Task Early_stopped_frame_is_only_a_status_frame()
    {
        var conn = Connection();
        await using var c = Controller(conn, restart: true);
        c.StoppedFrameGrace = TimeSpan.FromSeconds(30);
        c.Start();
        await WaitFor(() => c.State == ControllerState.Connected);

        conn.Emit(Svc, ZwiftConstants.SyncTxCharacteristic, Stopped);
        await Task.Delay(600);
        Assert.Equal(ControllerState.Connected, c.State);
        Assert.False(SentReset(conn));
    }

    [Fact]
    public async Task Left_puck_ignores_the_buttons_it_relays_from_the_right()
    {
        var conn = Connection();
        await using var c = Controller(conn, restart: false);
        var events = new List<ButtonEvent>();
        c.ButtonEvents += events.AddRange;
        c.Start();
        await WaitFor(() => c.State == ControllerState.Connected);

        // Trames réelles du rapport : A (droite) puis croix bas (gauche).
        conn.Emit(Svc, ZwiftConstants.AsyncCharacteristic, [0x23, 0x08, 0xEF, 0xFF, 0xFF, 0xFF, 0x0F]);
        Assert.Empty(events);
        conn.Emit(Svc, ZwiftConstants.AsyncCharacteristic, [0x23, 0x08, 0xF7, 0xFF, 0xFF, 0xFF, 0x0F]);
        Assert.Equal([new ButtonEvent(PhysicalButton.LeftDown, true)], events);
    }

    [Fact]
    public async Task Right_only_mode_drops_the_left_puck_and_moves_shift_down_to_b()
    {
        var scanner = new FakeBleScanner();
        var central = new FakeBleCentral { Connection = Connection() };
        var config = new AppConfig { KnownDevices = [LeftText] };
        await using var bridge = new BridgeService(config, new FakeBlePlatform(scanner, central))
        {
            ScanSettleDelay = TimeSpan.FromMilliseconds(50),
        };
        bridge.AutoConnectKnown();
        bridge.StartScan();
        var adv = FakeBleScanner.Adv(LeftAddress, "Zwift ClickV2", manufacturer: [(ZwiftConstants.ManufacturerId, [0x0B])]);
        scanner.Emit(adv);
        await WaitFor(() => bridge.Controllers.Any(c => c.State == ControllerState.Connected));

        await bridge.SetClickV2ModeAsync(ClickV2Mode.RightOnly);
        Assert.Empty(bridge.Controllers);
        Assert.Contains(LeftText, config.KnownDevices); // arrêtée, pas oubliée
        Assert.Equal([ObcButtonId.ShiftDown], config.Profile.Bindings[PhysicalButton.RightB].Actions);
        scanner.Emit(adv);
        Assert.Empty(bridge.Controllers);

        await bridge.SetClickV2ModeAsync(ClickV2Mode.RestartLeft);
        Assert.Equal([ObcButtonId.Back], config.Profile.Bindings[PhysicalButton.RightB].Actions);
        scanner.Emit(adv);
        await WaitFor(() => bridge.Controllers.Any(c => c.State == ControllerState.Connected));
    }
}
