using System.Net.Sockets;
using ShiftBridge.Core.Config;
using ShiftBridge.Core.Controllers;
using ShiftBridge.Core.Controllers.Decoders;
using ShiftBridge.Core.Gears;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform;
using ShiftBridge.Platform.Ble;
using ShiftBridge.Platform.Controllers;
using ShiftBridge.Platform.Obc;
using ShiftBridge.Platform.Trainer;
using ShiftBridge.Presentation;

namespace ShiftBridge.Core.Tests;

/// <summary>Liaison trainer en mémoire qui peut refuser certains abonnements, et dont la coupure peut laisser IsConnected à vrai (comme TcpClient).</summary>
internal sealed class PickyLink(Func<Guid, bool>? refuse = null, bool staysConnectedOnDrop = false, Action<PickyLink>? onSubscribe = null) : ITrainerLink
{
    public readonly List<Guid> Subscribed = [];
    private bool _connected = true;
    public bool Disposed;

    public bool IsConnected => (_connected || staysConnectedOnDrop) && !Disposed;
    public event Action<Guid, byte[]>? Notification;
    public event Action? Disconnected;
#pragma warning disable CS0067
    public event Action<string>? Log;
#pragma warning restore CS0067

    public Task<List<Guid>> DiscoverServicesAsync() => Task.FromResult(new List<Guid> { FtmsCodec.FitnessMachineService });
    public Task<List<(Guid Uuid, byte Props)>> DiscoverCharacteristicsAsync(Guid service) => Task.FromResult(new List<(Guid, byte)>());
    public Task<byte[]> ReadAsync(Guid ch) => Task.FromResult(new byte[] { 1 });
    public Task WriteAsync(Guid ch, byte[] value) => Task.CompletedTask;
    public Task EnableNotificationsAsync(Guid ch, bool enable = true)
    {
        if (refuse?.Invoke(ch) == true) throw new IOException("refusé par le trainer");
        lock (Subscribed) Subscribed.Add(ch);
        onSubscribe?.Invoke(this);
        return Task.CompletedTask;
    }
    public void Push(Guid ch, byte[] v) => Notification?.Invoke(ch, v);
    public void Drop() { _connected = false; Disconnected?.Invoke(); }
    public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
}

public class Audit027Tests
{
    private static async Task Until(Func<bool> cond, int ms = 5000)
    {
        var end = Environment.TickCount64 + ms;
        while (!cond()) { if (Environment.TickCount64 > end) throw new TimeoutException(); await Task.Delay(10); }
    }

    private static readonly Guid Good = FtmsCodec.IndoorBikeData;
    private static readonly Guid Vendor = Guid.Parse("a026e01d-0a7d-4ab3-97fa-f1500f9feb8b");

    // ---------- A1 : abonnement refusé ----------

    [Fact]
    public async Task A_refused_subscription_no_longer_prevents_reconnection()
    {
        var links = new List<PickyLink>();
        var link = new ReconnectingTrainerLink(_ =>
        {
            var l = new PickyLink(refuse: ch => ch == Vendor);
            lock (links) links.Add(l);
            return Task.FromResult<ITrainerLink>(l);
        }, initialDelay: TimeSpan.FromMilliseconds(10), maxDelay: TimeSpan.FromMilliseconds(40), silenceTimeout: TimeSpan.FromMinutes(5));
        await link.ConnectAsync();
        await link.EnableNotificationsAsync(Good);
        await Assert.ThrowsAsync<IOException>(() => link.EnableNotificationsAsync(Vendor));

        links[0].Drop();
        await Until(() => link.ReconnectCount == 1 && link.State == LinkState.Connected);
        lock (links) Assert.Equal([Good], links[^1].Subscribed);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task One_subscription_refused_after_a_reconnection_is_skipped_not_fatal()
    {
        int created = 0;
        var links = new List<PickyLink>();
        var link = new ReconnectingTrainerLink(_ =>
        {
            // Après la coupure, le trainer refuse la caractéristique constructeur (acceptée au départ).
            bool second = Interlocked.Increment(ref created) > 1;
            var l = new PickyLink(refuse: ch => second && ch == Vendor);
            lock (links) links.Add(l);
            return Task.FromResult<ITrainerLink>(l);
        }, initialDelay: TimeSpan.FromMilliseconds(10), maxDelay: TimeSpan.FromMilliseconds(40), silenceTimeout: TimeSpan.FromMinutes(5));
        await link.ConnectAsync();
        await link.EnableNotificationsAsync(Good);
        await link.EnableNotificationsAsync(Vendor);

        links[0].Drop();
        await Until(() => link.ReconnectCount == 1 && link.State == LinkState.Connected);
        lock (links) Assert.Equal([Good], links[^1].Subscribed);
        await link.DisposeAsync();
    }

    // ---------- A7 : coupure pendant la restauration ----------

    [Fact]
    public async Task A_drop_during_restoration_is_handled_even_if_IsConnected_stays_true()
    {
        int created = 0;
        var links = new List<PickyLink>();
        var link = new ReconnectingTrainerLink(_ =>
        {
            int n = Interlocked.Increment(ref created);
            // La 2e liaison tombe pendant la restauration des abonnements, sans que IsConnected ne repasse à faux (DirCon).
            var l = new PickyLink(staysConnectedOnDrop: true, onSubscribe: n == 2 ? self => self.Drop() : null);
            lock (links) links.Add(l);
            return Task.FromResult<ITrainerLink>(l);
        }, initialDelay: TimeSpan.FromMilliseconds(10), maxDelay: TimeSpan.FromMilliseconds(40), silenceTimeout: TimeSpan.FromMinutes(5));
        await link.ConnectAsync();
        await link.EnableNotificationsAsync(Good);

        // Première liaison coupée : la 2e tombe pendant sa restauration, une 3e doit suivre.
        links[0].Drop();
        await Until(() => Volatile.Read(ref created) >= 3 && link.State == LinkState.Connected && link.ReconnectCount >= 2);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task DirCon_client_is_not_connected_once_the_trainer_closes_the_socket()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var client = new DirConClient();
        var dropped = new TaskCompletionSource();
        client.Disconnected += () => dropped.TrySetResult();
        var accept = listener.AcceptTcpClientAsync();
        // Délai de connexion court : il ne doit PAS couper la boucle de lecture une fois écoulé.
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300)))
            await client.ConnectAsync("127.0.0.1", port, cts.Token);
        using var server = await accept;
        await Task.Delay(400); // le délai de connexion est écoulé
        Assert.True(client.IsConnected);
        Assert.False(dropped.Task.IsCompleted);

        server.Close(); // fermeture propre côté trainer
        await dropped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(client.IsConnected);
        await client.DisposeAsync();
        listener.Stop();
    }

    // ---------- A2 : manette arrêtée relancée ----------

    [Fact]
    public async Task A_controller_stopped_while_auto_reconnect_was_off_restarts_on_connect()
    {
        static FakeBleConnection NewConn() =>
            new(new BleServiceInfo(ThinkriderVs200Decoder.Service, [new BleCharacteristicInfo(ThinkriderVs200Decoder.Notify, 0x10)]));
        var central = new FakeBleCentral { Connection = NewConn() };
        var config = new AppConfig { AutoReconnect = false };
        await using var bridge = new BridgeService(config, new FakeBlePlatform(new FakeBleScanner(), central));
        var device = new DiscoveredController(0xAABB0000000A, "Think VS01-0001", ControllerKind.ThinkriderVs200, -50);

        bridge.Connect(device);
        var c = bridge.Controllers.Single();
        await Until(() => c.State == ControllerState.Connected);

        central.Connection!.Drop();
        await Until(() => !c.IsRunning);
        Assert.False(new DeviceRowViewModel(device, c).IsConnected); // la liste propose « Connecter »

        central.Connection = NewConn();
        bridge.Connect(device);
        await Until(() => c.State == ControllerState.Connected);
        Assert.Same(c, bridge.Controllers.Single());
        Assert.Equal(2, central.Requests.Count);
    }

    [Fact]
    public async Task Turning_auto_reconnect_back_on_restarts_a_stopped_controller()
    {
        static FakeBleConnection NewConn() =>
            new(new BleServiceInfo(ThinkriderVs200Decoder.Service, [new BleCharacteristicInfo(ThinkriderVs200Decoder.Notify, 0x10)]));
        var central = new FakeBleCentral { Connection = NewConn() };
        await using var bridge = new BridgeService(new AppConfig { AutoReconnect = false }, new FakeBlePlatform(new FakeBleScanner(), central));
        bridge.Connect(new DiscoveredController(0xAABB0000000B, "Think VS01-0002", ControllerKind.ThinkriderVs200, -50));
        var c = bridge.Controllers.Single();
        await Until(() => c.State == ControllerState.Connected);
        central.Connection!.Drop();
        await Until(() => !c.IsRunning);

        central.Connection = NewConn();
        bridge.SetAutoReconnect(true);
        await Until(() => c.State == ControllerState.Connected);
    }

    [Fact]
    public async Task Device_row_snapshots_what_it_shows_so_state_changes_replace_it()
    {
        var conn = new FakeBleConnection(new BleServiceInfo(ThinkriderVs200Decoder.Service, [new BleCharacteristicInfo(ThinkriderVs200Decoder.Notify, 0x10)]));
        var device = new DiscoveredController(0xAABB0000000C, "Think VS01-0003", ControllerKind.ThinkriderVs200, -50);
        await using var c = new BleButtonController(new FakeBleCentral { Connection = conn }, device, ControllerSpec.For(ControllerKind.ThinkriderVs200, "")!, autoReconnect: false);
        var before = new DeviceRowViewModel(device, c);
        c.Start();
        await Until(() => c.State == ControllerState.Connected);
        var after = new DeviceRowViewModel(device, c);

        Assert.False(before.ShowsSameAs(after)); // l'état a changé : la ligne affichée doit être remplacée
        Assert.Equal(UiState.Ok, after.State);
        Assert.NotEqual(UiState.Ok, before.State);
    }

    // ---------- A4, A8, A14 ----------

    [Fact]
    public void Start_gear_is_the_middle_gear_whatever_the_gear_count()
    {
        Assert.Equal(12, new VirtualGearState(24).Gear);
        Assert.Equal(4, new VirtualGearState(8).Gear);
        Assert.Equal(6, new VirtualGearState(11).Gear);
        Assert.Equal(5, new VirtualGearState(8, 5).Gear);
    }

    [Fact]
    public async Task A_fresh_bridge_with_eight_gears_starts_in_the_middle()
    {
        await using var bridge = new BridgeService(new AppConfig { GearCount = 8 });
        Assert.Equal(4, bridge.Gear.Gear);
    }

    [Fact]
    public async Task Displayed_speed_is_not_scaled_when_nothing_shifts()
    {
        await using var bridge = new BridgeService(new AppConfig());
        Assert.Equal(0, bridge.TrainerDisplaySpeedMs); // sans proxy : rien à mettre à l'échelle (et pas d'exception)
    }

    // ---------- A16 : configuration éditée à la main ----------

    [Fact]
    public void Hand_edited_config_with_nulls_keeps_everything_else()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sb-audit027-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "config.json");
        try
        {
            var config = new AppConfig { KnownDevices = ["AA:BB:CC:DD:EE:FF"], GearCount = 20 };
            ConfigStore.Save(config, path);
            string text = File.ReadAllText(path);
            text = text.Replace("\"AA:BB:CC:DD:EE:FF\"", "null, \"AA:BB:CC:DD:EE:FF\", \"\"");
            int i = text.IndexOf("\"Actions\": [", StringComparison.Ordinal);
            Assert.True(i > 0);
            text = text.Insert(i + "\"Actions\": [".Length, "null, ");
            File.WriteAllText(path, text);

            var loaded = ConfigStore.Load(path);
            Assert.Equal(["AA:BB:CC:DD:EE:FF"], loaded.KnownDevices);
            Assert.Equal(20, loaded.GearCount); // pas de remise à zéro de toute la configuration
            Assert.All(loaded.Profile.Bindings.Values, b => Assert.All(b.Actions, a => Assert.True(Enum.IsDefined(a))));
            Assert.Empty(Directory.GetFiles(dir, "*.bad-*"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ---------- FTMS ----------

    [Fact]
    public void Average_speed_is_scaled_with_the_instantaneous_speed()
    {
        // Drapeaux 0x0002 : vitesse instantanée + vitesse moyenne (100 et 50, en 0,01 km/h).
        byte[] data = [0x02, 0x00, 100, 0, 50, 0];
        var scaled = FtmsCodec.ScaleSpeed(data, 2.0);
        Assert.Equal(200, scaled[2] | (scaled[3] << 8));
        Assert.Equal(100, scaled[4] | (scaled[5] << 8));

        // « More Data » (pas de vitesse instantanée) mais vitesse moyenne présente.
        byte[] more = [0x03, 0x00, 40, 0];
        var scaledMore = FtmsCodec.ScaleSpeed(more, 2.0);
        Assert.Equal(80, scaledMore[2] | (scaledMore[3] << 8));
    }

    [Fact]
    public void Base_uuid_matches_the_bluetooth_base()
    {
        Assert.Equal(Guid.Parse("00001826-0000-1000-8000-00805f9b34fb"), FtmsCodec.BaseUuid(0x1826));
        Assert.Equal(Guid.Parse("0000ffff-0000-1000-8000-00805f9b34fb"), FtmsCodec.BaseUuid(0xFFFF));
    }

    // ---------- B11 : limite de clients ----------

    [Fact]
    public async Task Obc_tcp_server_refuses_clients_beyond_the_limit()
    {
        await using var server = new ObcTcpServer("CapTest");
        await server.StartAsync();
        var clients = new List<TcpClient>();
        try
        {
            for (int i = 0; i < TcpAccept.MaxClients; i++)
            {
                var c = new TcpClient();
                await c.ConnectAsync("127.0.0.1", server.Port);
                clients.Add(c);
            }
            await Until(() => server.HasClient);
            var extra = new TcpClient();
            clients.Add(extra);
            await extra.ConnectAsync("127.0.0.1", server.Port);
            var stream = extra.GetStream();
            var buf = new byte[64];
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int n;
            // Refusé : la connexion est fermée par le serveur (lecture à 0 octet ou réinitialisation).
            try { n = await stream.ReadAsync(buf, cts.Token); }
            catch (IOException) { n = 0; }
            Assert.Equal(0, n);
        }
        finally { foreach (var c in clients) c.Dispose(); }
    }
}
