using ShiftBridge.Core.Controllers;
using ShiftBridge.Core.Controllers.Decoders;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Mapping;
using ShiftBridge.Core.Obc;
using ShiftBridge.Platform.Ble;
using ShiftBridge.Platform.Controllers;
using ShiftBridge.Platform.Obc;

namespace ShiftBridge.Core.Tests;

public class ObcDeviceTests
{
    private static byte[] Hex(string h) => Convert.FromHexString(h);
    private static DecodedFrame Decode(ObcDeviceDecoder d, string hex) => d.Decode(ObcGattUuids.ButtonState, Hex(hex))!;

    [Fact]
    public void Changes_are_accumulated_into_the_held_set()
    {
        var d = new ObcDeviceDecoder();
        Assert.Equal(["ShiftUp"], Decode(d, "010101").Held!);
        Assert.Equal(["Left", "ShiftUp"], Decode(d, "011280").Held!.Order());     // axe analogique : enfoncé dès 1
        Assert.Equal(["Left", "ShiftDown"], Decode(d, "0101000201").Held!.Order()); // deux changements dans un message
        Assert.Empty(Decode(d, "0102001200").Held!);
    }

    [Fact]
    public void Unknown_ids_are_ignored_and_reported_once()
    {
        var d = new ObcDeviceDecoder();
        var first = Decode(d, "01EE010101");
        Assert.Equal(["ShiftUp"], first.Held!);
        Assert.Contains("0xEE", first.Detail);
        Assert.Null(Decode(d, "01EE00").Detail);
        Assert.Empty(Decode(new ObcDeviceDecoder(), "01F001").Held!); // action interne : jamais depuis un appareil
    }

    [Fact]
    public void Status_gives_the_battery_and_other_frames_are_unrecognised()
    {
        var d = new ObcDeviceDecoder();
        Assert.Equal(80, Decode(d, "025001").BatteryPercent);
        Assert.Null(Decode(d, "02FF01").BatteryPercent);
        Assert.Null(d.Decode(ObcGattUuids.ButtonState, Hex("0101")));
        Assert.Null(d.Decode(ObcGattUuids.ButtonState, Hex("070000")));
        Assert.Null(d.Decode(ObcGattUuids.ButtonState, []));
    }

    [Fact]
    public void Decodes_what_our_own_encoder_produces()
    {
        var changes = ObcDeviceDecoder.Buttons.Select(id => (id, (byte)1));
        var d = new ObcDeviceDecoder();
        DecodedFrame? last = null;
        foreach (var message in ObcMessages.EncodeButtonState(changes)) last = d.Decode(ObcGattUuids.ButtonState, message);
        Assert.Equal(ObcDeviceDecoder.Buttons.Count, last!.Held!.Count);
    }

    [Fact]
    public void Presents_itself_with_all_buttons()
    {
        var d = new ObcDeviceDecoder();
        Assert.True(ObcMessages.TryDecodeAppInfo(Assert.Single(d.InitFrames), out var info));
        Assert.Equal("shiftbridge", info!.AppId);
        Assert.Empty(info.ButtonIds);
        Assert.Empty(d.PollFrames);
    }

    [Fact]
    public void Defaults_send_each_button_as_the_same_action()
    {
        var defaults = Profile.ControllerDefaults(ControllerKind.ObcDevice);
        Assert.Equal(ObcDeviceDecoder.Buttons.Count, defaults.Count);
        Assert.All(defaults, d => Assert.Equal(d.Name, d.Action.ToString()));
    }

    [Fact]
    public void The_service_wins_over_the_name()
    {
        var obc = FakeBleScanner.Adv(0x40, "Stages Bike 1234", services: [ObcGattUuids.Service]);
        Assert.Equal(ControllerKind.ObcDevice, ControllerCatalog.Identify(obc));
        Assert.Equal(ControllerKind.StagesSb20, ControllerCatalog.Identify(FakeBleScanner.Adv(0x40, "Stages Bike 1234")));
        Assert.StartsWith("OpenBikeControl ", ControllerCatalog.Detect(FakeBleScanner.Adv(0x41, null, services: [ObcGattUuids.Service]))!.Name);
    }

    [Fact]
    public void Our_own_advertisement_is_never_a_controller() =>
        Assert.Null(ControllerCatalog.Identify(FakeBleScanner.Adv(0x44, "ShiftBridge", services: [ObcGattUuids.Service])));

    [Fact]
    public async Task Another_ShiftBridge_under_any_name_is_refused_after_connecting()
    {
        var conn = new FakeBleConnection(new BleServiceInfo(ObcGattUuids.Service,
            [new(ObcGattUuids.ButtonState, 0x10), new(ObcGattUuids.AppInfo, 0x08), new(ObcGattUuids.ShiftBridgeMarker, 0x02)]));
        await using var c = new BleButtonController(new FakeBleCentral { Connection = conn },
            new DiscoveredController(0x45, "DESKTOP-1234", ControllerKind.ObcDevice, -50), ControllerSpec.For(ControllerKind.ObcDevice)!);
        int refused = 0;
        c.Refused += () => Interlocked.Increment(ref refused);
        c.Start();
        var until = Environment.TickCount64 + 4000;
        while (Volatile.Read(ref refused) == 0 && Environment.TickCount64 < until) await Task.Delay(10);

        Assert.Equal(1, refused);
        Assert.False(c.IsRunning);           // malgré la reconnexion automatique
        Assert.NotNull(c.Problem);
        Assert.Empty(conn.Writes);           // rien ne lui a été envoyé
    }

    [Fact]
    public async Task A_Stages_bike_that_speaks_OpenBikeControl_is_reported_as_such()
    {
        var conn = new FakeBleConnection(new BleServiceInfo(ObcGattUuids.Service, [new(ObcGattUuids.ButtonState, 0x10)]));
        await using var c = new BleButtonController(new FakeBleCentral { Connection = conn },
            new DiscoveredController(0x46, "Stages Bike 1234", ControllerKind.StagesSb20, -50), ControllerSpec.For(ControllerKind.StagesSb20)!);
        int found = 0;
        c.AlternativeServiceFound += () => Interlocked.Increment(ref found);
        c.Start();
        var until = Environment.TickCount64 + 4000;
        while (Volatile.Read(ref found) == 0 && Environment.TickCount64 < until) await Task.Delay(10);

        Assert.Equal(1, found);
        Assert.False(c.IsRunning);
    }

    [Fact]
    public void Scanner_keeps_the_model_when_name_and_service_come_in_separate_packets()
    {
        var radio = new FakeBleScanner();
        using var hub = new BleAdvertisementHub(radio);
        using var scanner = new ControllerScanner(hub);
        var seen = new List<DiscoveredController>();
        scanner.DeviceSeen += seen.Add;
        scanner.Start();
        radio.Emit(FakeBleScanner.Adv(0x42, null, services: [ObcGattUuids.Service]));
        radio.Emit(FakeBleScanner.Adv(0x42, "Stages Bike 1234"));
        Assert.Equal(ControllerKind.ObcDevice, seen[^1].Kind);
        Assert.Equal("Stages Bike 1234", seen[^1].Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // App Info est facultative : sans elle, les boutons restent lus
    public async Task Connects_subscribes_and_reports_press_and_release(bool withAppInfo)
    {
        List<BleCharacteristicInfo> chars = [new(ObcGattUuids.ButtonState, 0x10)];
        if (withAppInfo) chars.Add(new(ObcGattUuids.AppInfo, 0x08));
        var conn = new FakeBleConnection(new BleServiceInfo(ObcGattUuids.Service, [.. chars]));
        await using var c = new BleButtonController(new FakeBleCentral { Connection = conn },
            new DiscoveredController(0x43, "Test", ControllerKind.ObcDevice, -50),
            ControllerSpec.For(ControllerKind.ObcDevice)!, autoReconnect: false);
        var events = new List<ButtonEvent>();
        c.ButtonEvents += e => { lock (events) events.AddRange(e); };
        c.Start();
        var until = Environment.TickCount64 + 4000;
        while (c.State != ControllerState.Connected && Environment.TickCount64 < until) await Task.Delay(10);
        Assert.Equal(ControllerState.Connected, c.State);

        if (withAppInfo) Assert.True(Assert.Single(conn.Writes).WithResponse);
        else Assert.Empty(conn.Writes);

        conn.Emit(ObcGattUuids.Service, ObcGattUuids.ButtonState, Hex("010101"));
        conn.Emit(ObcGattUuids.Service, ObcGattUuids.ButtonState, Hex("010100"));
        var key = ButtonKey.Controller(ControllerKind.ObcDevice, "ShiftUp");
        lock (events) Assert.Equal([new ButtonEvent(key, true), new ButtonEvent(key, false)], events);
    }
}
