using ShiftBridge.Core.DirCon;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Core.Zwift;
using ShiftBridge.Platform.Trainer;
using Xunit;

namespace ShiftBridge.Core.Tests;

/// <summary>Tacx NEO Smart (T2800) tel que relevé : pas de FTMS, FE-C sur Bluetooth, puissance et vitesse/cadence.</summary>
internal sealed class FakeTacxLink(bool withFec = true, bool withZwift = false, bool withFtms = false) : ITrainerLink
{
    public static readonly Guid TacxVendor = new("669aa501-0c08-969e-e211-86ad5062675f");
    private static Guid S(ushort u) => FtmsCodec.BaseUuid(u);

    public readonly List<(Guid Ch, byte[] Value)> Writes = [];
    public bool IsConnected => true;
    public bool FailZwiftWrites;
    public event Action<Guid, byte[]>? Notification;
#pragma warning disable CS0067
    public event Action? Disconnected;
    public event Action<string>? Log;
#pragma warning restore CS0067

    public Task<List<Guid>> DiscoverServicesAsync()
    {
        List<Guid> services = [S(0x180A), S(0x1816), S(0x1818), TacxVendor];
        if (withFec) services.Insert(0, FecCodec.Service);
        if (withZwift) services.Add(ZwiftConstants.CustomService);
        if (withFtms) services.Add(FtmsCodec.FitnessMachineService);
        return Task.FromResult(services);
    }

    public Task<List<(Guid Uuid, byte Props)>> DiscoverCharacteristicsAsync(Guid service) => Task.FromResult(
        service == FecCodec.Service ? new List<(Guid, byte)> { (FecCodec.Rx, DirConProps.Notify), (FecCodec.Tx, DirConProps.Write) }
        : service == FtmsCodec.FitnessMachineService ? [(FtmsCodec.ControlPoint, (byte)(DirConProps.Write | DirConProps.Indicate))]
        : service == ZwiftConstants.CustomService ?
            [(ZwiftConstants.AsyncCharacteristic, DirConProps.Notify), (ZwiftConstants.SyncRxCharacteristic, DirConProps.Write),
             (ZwiftConstants.SyncTxCharacteristic, DirConProps.Notify)]
        : service == S(0x1818) ? [(S(0x2A63), DirConProps.Notify), (S(0x2A65), DirConProps.Read)]
        : service == S(0x1816) ? [(S(0x2A5B), DirConProps.Notify)]
        : service == TacxVendor ? [(new Guid("669aac01-0c08-969e-e211-86ad5062675f"), (byte)(DirConProps.Read | DirConProps.Write))]
        : [(S(0x2A29), DirConProps.Read)]);

    public Task<byte[]> ReadAsync(Guid ch) => Task.FromResult(new byte[] { 0x54 });
    public Task WriteAsync(Guid ch, byte[] value)
    {
        if (FailZwiftWrites && ch == ZwiftConstants.SyncRxCharacteristic) throw new IOException("canal Zwift coupé");
        lock (Writes) Writes.Add((ch, value));
        if (ch == ZwiftConstants.SyncRxCharacteristic && value.AsSpan().SequenceEqual(ZwiftTrainerCodec.RideOnTrainer))
            Push(ZwiftConstants.SyncTxCharacteristic, [.. "RideOn"u8, 0x02, 0x02]);
        return Task.CompletedTask;
    }
    public Task EnableNotificationsAsync(Guid ch, bool enable = true) => Task.CompletedTask;
    public void Push(Guid ch, byte[] v) => Notification?.Invoke(ch, v);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public List<string> NativeWritesHex() { lock (Writes) return [.. Writes.Where(w => w.Ch == ZwiftConstants.SyncRxCharacteristic).Select(w => Convert.ToHexString(w.Value))]; }

    public List<byte[]> FecWrites() { lock (Writes) return [.. Writes.Where(w => w.Ch == FecCodec.Tx).Select(w => w.Value)]; }
}

public class FecTests
{
    private static byte[] H(string hex) => Convert.FromHexString(hex);

    /// <summary>Message FE-C acquitté (4F) sur le canal 5, somme calculée.</summary>
    private static byte[] Msg(params byte[] page)
    {
        var m = new byte[13];
        m[0] = 0xA4; m[1] = 0x09; m[2] = 0x4F; m[3] = 0x05;
        page.CopyTo(m, 4);
        FecCodec.Seal(m);
        return m;
    }

    /// <summary>Page 0x33 : pente en %, roulement (unité 5e-5).</summary>
    private static byte[] Track(double gradePercent, byte crr = 80)
    {
        int raw = (int)Math.Round((gradePercent + 200) * 100);
        return Msg(0x33, 0xFF, 0xFF, 0xFF, 0xFF, (byte)(raw & 0xFF), (byte)(raw >> 8), crr);
    }

    private static async Task Until(Func<bool> cond, int ms = 3000)
    {
        var end = Environment.TickCount64 + ms;
        while (!cond()) { if (Environment.TickCount64 > end) throw new TimeoutException(); await Task.Delay(10); }
    }

    // ---------- Codec, sur les trames réelles du NEO ----------

    [Theory]
    [InlineData("A4094E05190400CE5200402007")] // page 0x19 trainer à l'arrêt
    [InlineData("A4094E05101937DA0000FF24D9")] // page 0x10 générale
    [InlineData("A4094E0550FFFF015900F00A14")] // page 0x50 : Tacx, modèle 2800
    [InlineData("A4094E0551FF0007BAB7000042")] // page 0x51 : n° de série 47034
    public void Captured_neo_frames_have_valid_checksums(string hex)
    {
        Assert.True(FecCodec.TrySplit(H(hex), out var messages));
        Assert.Single(messages);
    }

    [Fact]
    public void Several_messages_in_one_value_are_split_and_a_bad_checksum_rejects_the_value()
    {
        Assert.True(FecCodec.TrySplit(H("A4094E05190400CE5200402007" + "A4094E05101937DA0000FF24D9"), out var two));
        Assert.Equal(2, two.Count);
        Assert.False(FecCodec.TrySplit(H("A4094E05190400CE5200402008"), out _));
        Assert.False(FecCodec.TrySplit(H("A4094E0519"), out _));
    }

    [Fact]
    public void Captured_trainer_data_and_speed_are_read()
    {
        Assert.True(FecCodec.TryGetTrainerData(H("A4094E05190400CE5200402007"), out var cadence, out var power));
        Assert.Equal(0, cadence);
        Assert.Equal(0, power);
        Assert.True(FecCodec.TryGetSpeedMs(H("A4094E05101937DA0000FF24D9"), out var v));
        Assert.Equal(0, v);
    }

    [Fact]
    public void Trainer_data_reads_cadence_and_12_bit_power()
    {
        // cadence 90, puissance 0x12C = 300 W (octet de poids fort dans le quartet bas, statut 4 dans le quartet haut)
        Assert.True(FecCodec.TryGetTrainerData(Msg(0x19, 0x01, 90, 0x00, 0x00, 0x2C, 0x41, 0x20), out var cadence, out var power));
        Assert.Equal(90, cadence);
        Assert.Equal(300, power);
    }

    [Fact]
    public void Track_resistance_grade_uses_the_minus_200_percent_offset()
    {
        Assert.True(FecCodec.TryParseTrack(Track(5.0), out short grade, out double crr));
        Assert.Equal(500, grade);
        Assert.Equal(0.004, crr, 6);

        Assert.True(FecCodec.TryParseTrack(Track(-3.5), out grade, out _));
        Assert.Equal(-350, grade);
    }

    [Fact]
    public void Rewritten_grade_keeps_the_other_bytes_and_a_valid_checksum()
    {
        var original = Track(2.0);
        var rewritten = FecCodec.WithGrade(original, 750);
        Assert.True(FecCodec.TrySplit(rewritten, out _));
        Assert.True(FecCodec.TryParseTrack(rewritten, out short grade, out _));
        Assert.Equal(750, grade);
        Assert.Equal(original[..9], rewritten[..9]);
        Assert.Equal(original[11], rewritten[11]);
    }

    [Fact]
    public void Speed_is_scaled_with_a_valid_checksum()
    {
        var page = Msg(0x10, 0x19, 0x00, 0x00, 0x10, 0x27, 0xFF, 0x24); // 10 000 mm/s = 10 m/s
        var scaled = FecCodec.ScaleSpeed(page, 1.5);
        Assert.True(FecCodec.TrySplit(scaled, out _));
        Assert.True(FecCodec.TryGetSpeedMs(scaled, out var v));
        Assert.Equal(15.0, v, 3);
    }

    // ---------- Proxy ----------

    private static async Task<(FakeTacxLink trainer, VirtualShiftingModel model, DirConTrainerProxy proxy, DirConClient app)> StartAsync(bool withFec = true)
    {
        var trainer = new FakeTacxLink(withFec);
        var model = new VirtualShiftingModel();
        // Liste d'autorisation, comme pour un trainer Bluetooth : le FE-C n'y figure pas, il doit être ajouté faute de FTMS.
        var proxy = new DirConTrainerProxy(trainer, model, name: "FecTest", policy: new GattRelayPolicy(full: false));
        await proxy.StartAsync();
        var app = new DirConClient();
        await app.ConnectAsync("127.0.0.1", proxy.Port);
        return (trainer, model, proxy, app);
    }

    [Fact]
    public async Task Fec_service_is_relayed_when_the_trainer_has_no_ftms_but_the_vendor_service_is_not()
    {
        var (_, _, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;

        Assert.Equal(TrainerControl.FeC, proxy.Control);
        var services = await app.DiscoverServicesAsync();
        Assert.Contains(FecCodec.Service, services);
        Assert.DoesNotContain(FakeTacxLink.TacxVendor, services);
    }

    [Fact]
    public async Task Trainer_without_ftms_or_fec_cannot_be_controlled()
    {
        var (_, _, proxy, app) = await StartAsync(withFec: false);
        await using var _1 = proxy; await using var _2 = app;
        Assert.Equal(TrainerControl.None, proxy.Control);
    }

    [Fact]
    public async Task Fec_pages_sent_to_an_ftms_trainer_follow_the_gears_without_native_mode()
    {
        var trainer = new FakeTacxLink(withFec: true, withFtms: true);
        var model = new VirtualShiftingModel { Gear = 20 };
        await using var proxy = new DirConTrainerProxy(trainer, model, name: "FecOnFtms");
        await proxy.StartAsync();
        await using var app = new DirConClient();
        await app.ConnectAsync("127.0.0.1", proxy.Port);
        Assert.Equal(TrainerControl.Ftms, proxy.Control);

        await app.WriteAsync(FecCodec.Tx, Track(3.0));
        await Until(() => trainer.FecWrites().Count == 1);
        Assert.True(FecCodec.TryParseTrack(trainer.FecWrites()[0], out short first, out _));
        Assert.True(first > 300, $"pente envoyée {first}");

        model.Gear = 22;
        await proxy.ReapplyAsync();
        await Until(() => trainer.FecWrites().Count == 2);
        Assert.True(FecCodec.TryParseTrack(trainer.FecWrites()[1], out short second, out _));
        Assert.True(second > first, $"pente envoyée {second}");
    }

    [Fact]
    public async Task Simulation_is_left_alone_at_the_reference_gear_and_rewritten_otherwise()
    {
        var (trainer, model, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;

        var track = Track(3.0);
        await app.WriteAsync(FecCodec.Tx, track);
        await Until(() => trainer.FecWrites().Count == 1);
        Assert.Equal(track, trainer.FecWrites()[0]); // rapport de référence : rien à changer

        model.Gear = 20; // plus dur
        await app.WriteAsync(FecCodec.Tx, track);
        await Until(() => trainer.FecWrites().Count == 2);
        var sent = trainer.FecWrites()[1];
        Assert.True(FecCodec.TrySplit(sent, out _));
        Assert.True(FecCodec.TryParseTrack(sent, out short grade, out _));
        Assert.True(grade > 300, $"pente envoyée {grade}");
    }

    [Fact]
    public async Task Gear_change_reapplies_the_last_simulation_but_not_in_erg()
    {
        var (trainer, model, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;

        await app.WriteAsync(FecCodec.Tx, Track(1.0));
        await Until(() => trainer.FecWrites().Count == 1);

        model.Gear = 5; // plus facile
        await proxy.ReapplyAsync();
        await Until(() => trainer.FecWrites().Count == 2);
        Assert.True(FecCodec.TryParseTrack(trainer.FecWrites()[1], out short easier, out _));
        Assert.True(easier < 100, $"pente envoyée {easier}");

        await app.WriteAsync(FecCodec.Tx, Msg(0x31, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x20, 0x03)); // ERG 200 W
        await Until(() => trainer.FecWrites().Count == 3);
        model.Gear = 8;
        await proxy.ReapplyAsync();
        await Task.Delay(150);
        Assert.Equal(3, trainer.FecWrites().Count);
    }

    [Fact]
    public async Task Speed_sent_to_the_app_is_the_virtual_speed_and_measurements_are_read()
    {
        var (trainer, model, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;

        var received = new List<byte[]>();
        app.Notification += (ch, v) => { if (ch == FecCodec.Rx) lock (received) received.Add(v); };
        await app.EnableNotificationsAsync(FecCodec.Rx);

        model.Gear = 20;
        trainer.Push(FecCodec.Rx, Msg(0x19, 0x01, 85, 0x00, 0x00, 0xFA, 0x40, 0x20)); // 85 tr/min, 250 W
        trainer.Push(FecCodec.Rx, Msg(0x10, 0x19, 0x00, 0x00, 0x10, 0x27, 0xFF, 0x24)); // 10 m/s
        await Until(() => { lock (received) return received.Count == 2; });

        Assert.Equal(250, proxy.LastPowerW);
        Assert.Equal(85.0, proxy.LastCadenceRpm);
        Assert.Equal(10.0, proxy.LastSpeedMs, 3);
        Assert.True(FecCodec.TryGetSpeedMs(received[1], out var virtualSpeed));
        Assert.Equal(10.0 * model.Factor, virtualSpeed, 2);
    }

    // ---------- FTMS de synthèse ----------

    private static readonly byte[] SimClimb = [0x11, 0x00, 0x00, 0x2C, 0x01, 40, 51]; // +3 %

    [Fact]
    public void Built_commands_are_valid_fec_messages()
    {
        var track = FecCodec.TrackResistance(300, 0.004);
        Assert.Equal(Track(3.0), track);
        Assert.Equal(Msg(0x31, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x20, 0x03), FecCodec.TargetPower(200));
        Assert.Equal(Msg(0x30, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 100), FecCodec.BasicResistance(50));
        var wind = FecCodec.WindResistance(0.51, 0);
        Assert.True(FecCodec.TrySplit(wind, out _));
        Assert.True(FecCodec.TryParseWindCw(wind, out var cw));
        Assert.Equal(0.51, cw, 6);
        Assert.Equal(127, wind[10]);
    }

    [Theory]
    [InlineData("00", 0x01, 0)]
    [InlineData("01", 0x01, 0)]
    [InlineData("07", 0x01, 0)]
    [InlineData("0801", 0x01, 0)]
    [InlineData("05C800", 0x01, 1)]
    [InlineData("0464", 0x01, 1)]
    [InlineData("1100002C012833", 0x01, 2)]
    [InlineData("110000", 0x03, 0)]
    [InlineData("13", 0x02, 0)]
    public void Control_point_commands_are_translated(string cp, byte result, int messages)
    {
        var (sent, code) = FecFtmsBridge.TranslateControlPoint(H(cp));
        Assert.Equal(result, code);
        Assert.Equal(messages, sent.Count);
    }

    [Fact]
    public void Indoor_bike_data_carries_only_the_known_measurements()
    {
        var full = FecFtmsBridge.BuildIndoorBikeData(10, 85, 250);
        Assert.True(FtmsCodec.TryGetSpeedMs(full, out var v));
        Assert.Equal(10, v, 2);
        Assert.True(FtmsCodec.TryGetCadenceRpm(full, out var rpm));
        Assert.Equal(85, rpm);
        Assert.True(FtmsCodec.TryGetPowerW(full, out var watts));
        Assert.Equal(250, watts);

        var speedOnly = FecFtmsBridge.BuildIndoorBikeData(0, null, null);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, speedOnly);
    }

    [Fact]
    public async Task Fec_trainer_is_presented_to_the_app_as_an_ftms_trainer()
    {
        var (_, _, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;

        var services = await app.DiscoverServicesAsync();
        Assert.Equal(FtmsCodec.FitnessMachineService, services[0]);
        Assert.Contains(FecCodec.Service, services);
        Assert.True(FtmsFeatures.TryParse(await app.ReadAsync(FtmsCodec.FitnessMachineFeature), out var features));
        Assert.True(features.SupportsIndoorBikeSimulation && features.SupportsPowerTarget && features.HasPowerMeasurement);
        Assert.Contains("0x1826", DirConTrainerProxy.AdvertisedServiceList(null, services));
        Assert.StartsWith("0x1826,", DirConTrainerProxy.AdvertisedServiceList("0x1818", services));
    }

    [Fact]
    public async Task Apps_ftms_commands_become_fec_pages_and_are_answered()
    {
        var (trainer, model, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;
        var responses = new List<byte[]>();
        app.Notification += (ch, v) => { if (ch == FtmsCodec.ControlPoint) lock (responses) responses.Add(v); };

        model.Gear = 20;
        await app.WriteAsync(FtmsCodec.ControlPoint, SimClimb);
        await Until(() => trainer.FecWrites().Count == 2);
        await Until(() => { lock (responses) return responses.Count == 1; });
        Assert.Equal(new byte[] { 0x80, 0x11, 0x01 }, responses[0]);
        Assert.Equal(0x32, trainer.FecWrites()[0][4]);
        Assert.True(FecCodec.TryParseTrack(trainer.FecWrites()[1], out short grade, out _));
        Assert.True(grade > 300, $"pente envoyée {grade}");

        model.Gear = 5;
        await proxy.ReapplyAsync();
        await Until(() => trainer.FecWrites().Count == 3);
        Assert.True(FecCodec.TryParseTrack(trainer.FecWrites()[2], out short easier, out _));
        Assert.True(easier < 300, $"pente envoyée {easier}");

        await app.WriteAsync(FtmsCodec.ControlPoint, [0x05, 0xC8, 0x00]); // ERG 200 W
        await Until(() => trainer.FecWrites().Count == 4);
        Assert.Equal(FecCodec.TargetPower(200), trainer.FecWrites()[3]);
        await proxy.ReapplyAsync();
        await Task.Delay(150);
        Assert.Equal(4, trainer.FecWrites().Count);
    }

    [Fact]
    public async Task Fec_measurements_reach_the_app_as_indoor_bike_data()
    {
        var (trainer, model, proxy, app) = await StartAsync();
        await using var _1 = proxy; await using var _2 = app;
        var received = new List<byte[]>();
        app.Notification += (ch, v) => { if (ch == FtmsCodec.IndoorBikeData) lock (received) received.Add(v); };
        await app.EnableNotificationsAsync(FtmsCodec.IndoorBikeData);

        model.Gear = 20;
        trainer.Push(FecCodec.Rx, Msg(0x19, 0x01, 85, 0x00, 0x00, 0xFA, 0x40, 0x20));
        trainer.Push(FecCodec.Rx, Msg(0x10, 0x19, 0x00, 0x00, 0x10, 0x27, 0xFF, 0x24));
        await Until(() => { lock (received) return received.Count == 2; });

        Assert.True(FtmsCodec.TryGetPowerW(received[1], out var watts));
        Assert.Equal(250, watts);
        Assert.True(FtmsCodec.TryGetCadenceRpm(received[1], out var rpm));
        Assert.Equal(85, rpm);
        Assert.True(FtmsCodec.TryGetSpeedMs(received[1], out var speed));
        Assert.Equal(10.0 * model.Factor, speed, 1);
    }

    [Fact]
    public async Task In_native_mode_the_ratio_is_not_applied_a_second_time_over_fec()
    {
        var trainer = new FakeTacxLink(withZwift: true);
        var model = new VirtualShiftingModel();
        await using var proxy = new DirConTrainerProxy(trainer, model, name: "FecNative", policy: new GattRelayPolicy(full: false));
        await proxy.StartAsync();
        await using var app = new DirConClient();
        await app.ConnectAsync("127.0.0.1", proxy.Port);
        Assert.True(proxy.NativeActive);

        model.Gear = 20;
        await app.WriteAsync(FtmsCodec.ControlPoint, SimClimb);
        string native = Convert.ToHexString(ZwiftTrainerCodec.EncodeSimulation(new SimulationParams(0, 300, 40, 51), full: false));
        await Until(() => trainer.NativeWritesHex().Contains(native));
        await proxy.ReapplyAsync();
        await Task.Delay(150);
        Assert.Empty(trainer.FecWrites());

        // Appli qui écrit directement en FE-C : la pente passe par le canal Zwift, rien n'est écrit sur FEC3.
        int before = trainer.NativeWritesHex().Count;
        await app.WriteAsync(FecCodec.Tx, Track(5.0));
        await Until(() => trainer.NativeWritesHex().Count > before);
        Assert.Empty(trainer.FecWrites());
    }

    private static async Task<(FakeTacxLink trainer, VirtualShiftingModel model, DirConTrainerProxy proxy, DirConClient app)> StartNativeAsync()
    {
        var trainer = new FakeTacxLink(withZwift: true);
        var model = new VirtualShiftingModel();
        var proxy = new DirConTrainerProxy(trainer, model, name: "FecNative", policy: new GattRelayPolicy(full: false));
        await proxy.StartAsync();
        var app = new DirConClient();
        await app.ConnectAsync("127.0.0.1", proxy.Port);
        Assert.True(proxy.NativeActive);
        return (trainer, model, proxy, app);
    }

    [Fact]
    public async Task In_native_mode_a_fec_slope_after_erg_first_neutralises_the_trainer()
    {
        var (trainer, _, proxy, app) = await StartNativeAsync();
        await using var _1 = proxy; await using var _2 = app;

        var erg = Msg(0x31, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x20, 0x03); // 200 W
        await app.WriteAsync(FecCodec.Tx, erg);
        await Until(() => trainer.FecWrites().Count == 1);
        Assert.Equal(erg, trainer.FecWrites()[0]);

        int before = trainer.NativeWritesHex().Count;
        await app.WriteAsync(FecCodec.Tx, Track(3.0));
        await Until(() => trainer.NativeWritesHex().Count > before);
        Assert.Equal(2, trainer.FecWrites().Count);
        Assert.Equal(Track(0), trainer.FecWrites()[1]);
    }

    [Fact]
    public async Task A_fec_slope_is_rewritten_over_fec_when_the_native_channel_fails()
    {
        var (trainer, model, proxy, app) = await StartNativeAsync();
        await using var _1 = proxy; await using var _2 = app;

        model.Gear = 20;
        trainer.FailZwiftWrites = true;
        await app.WriteAsync(FecCodec.Tx, Track(3.0));
        await Until(() => trainer.FecWrites().Count > 0);
        Assert.True(FecCodec.TryParseTrack(trainer.FecWrites()[^1], out short grade, out _));
        Assert.True(grade > 300);
    }

    [Fact]
    public void Report_names_the_control_protocol_and_the_services_not_relayed()
    {
        var tree = new Dictionary<Guid, List<(Guid Uuid, byte Props)>>
        {
            [FecCodec.Service] = [(FecCodec.Rx, DirConProps.Notify), (FecCodec.Tx, DirConProps.Write)],
        };
        Assert.Equal(TrainerControl.FeC, TrainerReport.DetectControl(tree));
        var text = TrainerReport.Build("Tacx Neo", "Bluetooth", tree, null, [FakeTacxLink.TacxVendor], TrainerControl.FeC);
        Assert.Contains("669aa501", text);
        Assert.Contains("FE-C", text);
        Assert.Equal(TrainerControl.None, TrainerReport.DetectControl(new Dictionary<Guid, List<(Guid Uuid, byte Props)>>()));
    }
}
