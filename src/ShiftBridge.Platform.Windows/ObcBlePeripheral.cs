using ShiftBridge.Core.Localization;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Security.Cryptography;
using ShiftBridge.Core.Controllers.Decoders;
using ShiftBridge.Core.Obc;
using ShiftBridge.Platform.Obc;

namespace ShiftBridge.Platform.Windows;

/// <summary>
/// OBC en BLE : le PC annonce le service d273f680-… (Button State, Haptic, App Info) et la batterie (180F).
/// Nécessite un adaptateur supportant le rôle périphérique : voir <see cref="IsSupportedAsync"/>.
/// </summary>
public sealed class ObcBlePeripheral : IObcTransport
{
    /// <summary>Après ce nombre de relances, on n'annonce plus le service batterie (voir <see cref="RecoverAsync"/>).</summary>
    private const int DropBatteryAfterAttempts = 2;
    private const int MaxRecoveryAttempts = 30;

    private GattServiceProvider? _obc;
    private GattServiceProvider? _battery;
    private GattLocalCharacteristic? _buttonState;
    private GattLocalCharacteristic? _batteryLevel;
    private byte[] _lastButtonState = [ObcMessages.TypeButtonState];
    private byte _batteryValue = 100;
    private bool _batterySet;
    private readonly ObcAppInfoReassembler _appInfo = new();
    /// <summary>Clients qui sont d'autres ShiftBridge (par session) : aucun appui ne leur est envoyé.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _mirrors = new();

    // Création, arrêt et relance des services se font l'un après l'autre : une relance en cours ne doit pas recréer les services
    // d'un transport qu'on vient d'arrêter.
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private volatile bool _running;
    private volatile bool _withBattery = true;
    private int _recoveryAttempts;
    private int _recoveryPending; // 1 : une relance est déjà programmée
    private long _lastStartedTick;

    public string Name => "OBC Bluetooth";
    public bool HasClient => _buttonState?.SubscribedClients.Count > 0;
    public ObcAppInfo? CurrentAppInfo { get; private set; }
    public string? AdvertisedName { get; private set; }

    private static string? LocalBluetoothName()
    {
        try { return System.Net.Dns.GetHostName(); }
        catch { return string.IsNullOrWhiteSpace(Environment.MachineName) ? null : Environment.MachineName; }
    }

    public event Action<ObcAppInfo>? AppInfoReceived;
    public event Action<ObcHaptic>? HapticReceived;
    public event Action? ClientsChanged;
    public event Action<string>? Log;

    /// <summary>Vrai si l'adaptateur peut être périphérique BLE (annoncer un service). Sinon, utiliser le mode réseau.</summary>
    public static async Task<bool> IsSupportedAsync()
    {
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            return adapter is { IsPeripheralRoleSupported: true };
        }
        catch { return false; }
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (!await IsSupportedAsync())
            throw new NotSupportedException(Strings.Err_NoPeripheralRole);

        await _lifecycle.WaitAsync(ct);
        try
        {
            TearDownServices();
            _withBattery = true;
            Interlocked.Exchange(ref _recoveryAttempts, 0);
            Interlocked.Exchange(ref _recoveryPending, 0);
            _running = true;
            try
            {
                await CreateServicesAsync();
                Advertise();
            }
            catch { _running = false; TearDownServices(); throw; }
        }
        finally { _lifecycle.Release(); }

        // GattServiceProvider ne permet pas de choisir le nom annoncé : c'est le nom Bluetooth du PC, c'est-à-dire son nom d'hôte.
        AdvertisedName = LocalBluetoothName();
        Log?.Invoke($"OBC BLE : annonce du service d273f680 démarrée, sous le nom « {AdvertisedName ?? "?"} »");
    }

    /// <summary>Crée le service OBC (et, si <see cref="_withBattery"/>, le service batterie), sans les annoncer.</summary>
    private async Task CreateServicesAsync()
    {
        var r = await GattServiceProvider.CreateAsync(ObcGattUuids.Service);
        if (r.Error != BluetoothError.Success) throw new IOException(Loc.Fmt(Strings.Err_ObcServiceRefused, r.Error));
        var obc = r.ServiceProvider;

        var buttonState = await CreateAsync(obc, ObcGattUuids.ButtonState,
            GattCharacteristicProperties.Read | GattCharacteristicProperties.Notify);
        var haptic = await CreateAsync(obc, ObcGattUuids.Haptic,
            GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse);
        var appInfo = await CreateAsync(obc, ObcGattUuids.AppInfo,
            GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse);
        await CreateAsync(obc, ObcGattUuids.ShiftBridgeMarker, GattCharacteristicProperties.Read);

        buttonState.ReadRequested += OnButtonStateRead;
        buttonState.SubscribedClientsChanged += (_, _) =>
        {
            if (!ReferenceEquals(_buttonState, buttonState)) return; // ancien service, arrêté ou remplacé : plus rien à signaler
            try { Log?.Invoke($"OBC BLE : {buttonState.SubscribedClients.Count} abonné(s)"); } catch { /* service arrêté */ }
            try { ClientsChanged?.Invoke(); } catch (Exception ex) { Log?.Invoke($"OBC BLE : {ex.Message}"); }
        };
        haptic.WriteRequested += OnHapticWrite;
        appInfo.WriteRequested += OnAppInfoWrite;

        // --- Service batterie (optionnel) ---
        GattServiceProvider? battery = null;
        GattLocalCharacteristic? batteryLevel = null;
        if (_withBattery)
        {
            try
            {
                var br = await GattServiceProvider.CreateAsync(GattServiceUuids.Battery);
                if (br.Error == BluetoothError.Success)
                {
                    batteryLevel = await CreateAsync(br.ServiceProvider, GattCharacteristicUuids.BatteryLevel,
                        GattCharacteristicProperties.Read | GattCharacteristicProperties.Notify);
                    batteryLevel.ReadRequested += OnBatteryRead;
                    battery = br.ServiceProvider;
                }
            }
            catch (Exception ex)
            {
                Log?.Invoke($"OBC BLE : service batterie indisponible ({ex.Message}).");
                battery = null; batteryLevel = null;
            }
        }

        obc.AdvertisementStatusChanged += OnAdvertisementStatusChanged;
        _obc = obc; _battery = battery; _buttonState = buttonState; _batteryLevel = batteryLevel;
    }

    private void Advertise()
    {
        var adv = new GattServiceProviderAdvertisingParameters { IsDiscoverable = true, IsConnectable = true };
        _obc!.StartAdvertising(adv);
        try { _battery?.StartAdvertising(adv); }
        catch (Exception ex) { Log?.Invoke($"OBC BLE : annonce du service batterie impossible ({ex.Message})."); }
    }

    /// <summary>Arrête l'annonce et oublie les services en cours, sans lever. À appeler sous <see cref="_lifecycle"/>.</summary>
    private void TearDownServices()
    {
        var obc = _obc;
        _obc = null; _buttonState = null; // d'abord : les événements de l'ancien service se reconnaissent ainsi comme périmés
        if (obc is not null)
        {
            obc.AdvertisementStatusChanged -= OnAdvertisementStatusChanged;
            try { obc.StopAdvertising(); } catch { }
        }
        try { _battery?.StopAdvertising(); } catch { }
        _battery = null; _batteryLevel = null;
    }

    private void OnAdvertisementStatusChanged(GattServiceProvider sp, GattServiceProviderAdvertisementStatusChangedEventArgs e)
    {
        // Cet événement peut arriver pendant StartAdvertising, avant que CreateServicesAsync ait rangé le service dans _obc :
        // seul un service remplacé ou un transport arrêté est ignoré.
        if (!_running || (_obc is not null && !ReferenceEquals(sp, _obc))) return;
        switch (e.Status)
        {
            case GattServiceProviderAdvertisementStatus.Started:
            case GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData:
                Interlocked.Exchange(ref _lastStartedTick, Environment.TickCount64);
                break;
            case GattServiceProviderAdvertisementStatus.Aborted:
                // Annonce restée en place une minute au moins : c'est une nouvelle panne (veille, radio coupée…), pas la suite
                // de la précédente. On repart de zéro, avec le service batterie.
                long started = Interlocked.Exchange(ref _lastStartedTick, 0);
                if (started != 0 && Environment.TickCount64 - started > 60_000)
                {
                    Interlocked.Exchange(ref _recoveryAttempts, 0);
                    _withBattery = true;
                }
                if (Volatile.Read(ref _recoveryAttempts) == 0)
                    Log?.Invoke($"OBC BLE : annonce interrompue par Windows ({e.Error}), relance en cours…");
                ScheduleRecovery();
                break;
        }
    }

    /// <summary>
    /// Annonce interrompue (sortie de veille, radio coupée puis rallumée, pile Bluetooth réinitialisée, conflit avec un autre
    /// service) : Windows ne la relance jamais seul, et l'appli ne voyait plus ShiftBridge. Relancer l'annonce sur le même
    /// service échoue (0x8000000E : le service reste « Aborted ») : on recrée donc les services à chaque essai, avec une attente
    /// croissante (2 s → 30 s).
    /// </summary>
    private void ScheduleRecovery()
    {
        if (Interlocked.Exchange(ref _recoveryPending, 1) == 1) return; // une relance est déjà programmée
        int attempt = Interlocked.Increment(ref _recoveryAttempts);
        if (attempt > MaxRecoveryAttempts)
        {
            Log?.Invoke("OBC BLE : annonce impossible à relancer, décochez puis recochez Bluetooth (ou redémarrez le Bluetooth de Windows).");
            return; // _recoveryPending reste à 1 : plus de relance jusqu'au prochain StartAsync
        }
        var delay = TimeSpan.FromSeconds(Math.Min(30, 2 * attempt));
        _ = Task.Run(async () =>
        {
            await Task.Delay(delay);
            Volatile.Write(ref _recoveryPending, 0);
            try { await RecoverAsync(attempt); }
            catch (Exception ex)
            {
                // Une ligne au premier échec, puis une tous les 10 essais : pas trente fois la même chose.
                if (attempt == 1 || attempt % 10 == 0)
                    Log?.Invoke($"OBC BLE : relance de l'annonce impossible (essai {attempt} : {ex.Message}), nouvel essai…");
                if (_running) ScheduleRecovery();
            }
        });
    }

    private async Task RecoverAsync(int attempt)
    {
        await _lifecycle.WaitAsync();
        try
        {
            if (!_running) return;
            // Le service batterie (0x180F) est souvent déjà exposé par Windows ou par un autre logiciel : c'est une cause connue
            // d'abandon immédiat de l'annonce. Après deux échecs, on s'en passe : l'appli n'en a pas besoin pour les boutons.
            if (attempt > DropBatteryAfterAttempts && _withBattery)
            {
                _withBattery = false;
                Log?.Invoke("OBC BLE : nouvel essai sans le service batterie (0x180F), qui peut entrer en conflit avec Windows ou un autre logiciel.");
            }
            TearDownServices();
            try { ClientsChanged?.Invoke(); } catch { } // les applis abonnées à l'ancien service l'ont perdu
            await CreateServicesAsync();
            Advertise();
        }
        finally { _lifecycle.Release(); }
        Log?.Invoke($"OBC BLE : services recréés et annonce relancée (essai {attempt}).");
    }

    private static async Task<GattLocalCharacteristic> CreateAsync(GattServiceProvider sp, Guid uuid, GattCharacteristicProperties props)
    {
        var res = await sp.Service.CreateCharacteristicAsync(uuid, new GattLocalCharacteristicParameters { CharacteristicProperties = props });
        if (res.Error != BluetoothError.Success) throw new IOException(Loc.Fmt(Strings.Err_CharRefused, uuid, res.Error));
        return res.Characteristic;
    }

    public async Task StopAsync()
    {
        _running = false;
        await _lifecycle.WaitAsync();
        try { TearDownServices(); }
        finally { _lifecycle.Release(); }
        _appInfo.Clear();
        _mirrors.Clear();
        CurrentAppInfo = null;
        AdvertisedName = null;
        ClientsChanged?.Invoke();
    }


    public async Task SendButtonStateAsync(byte[] message)
    {
        _lastButtonState = message;
        var buttonState = _buttonState; // une relance de l'annonce peut le remettre à null à tout moment
        if (buttonState is null) return;
        try
        {
            var clients = buttonState.SubscribedClients;
            if (clients.Count == 0) return;
            var value = CryptographicBuffer.CreateFromByteArray(message);
            if (_mirrors.IsEmpty) await buttonState.NotifyValueAsync(value);
            else
                foreach (var client in clients)
                    if (!_mirrors.ContainsKey(client.Session.DeviceId.Id)) await buttonState.NotifyValueAsync(value, client);
        }
        catch (Exception ex) { Log?.Invoke($"Notification BLE échouée : {ex.Message}"); }
    }

    public void SetBattery(int? percent)
    {
        if (percent is not (>= 0 and <= 100)) return;
        if (_batterySet && _batteryValue == percent.Value) return; // inchangée : aucune notification Bluetooth
        _batteryValue = (byte)percent.Value;
        _batterySet = true;
        if (_batteryLevel is { SubscribedClients.Count: > 0 })
            _ = _batteryLevel.NotifyValueAsync(CryptographicBuffer.CreateFromByteArray([_batteryValue]));
    }

    // Les quatre gestionnaires sont « async void » (imposé par WinRT) : aucune exception ne doit en sortir, sinon l'appli plante.
    // GetRequestAsync renvoie null quand Windows refuse l'accès au client : on ignore alors la requête.

    private async void OnButtonStateRead(GattLocalCharacteristic sender, GattReadRequestedEventArgs args)
    {
        var d = args.GetDeferral();
        try
        {
            var req = await args.GetRequestAsync();
            req?.RespondWithValue(CryptographicBuffer.CreateFromByteArray(_lastButtonState));
        }
        catch (Exception ex) { Log?.Invoke($"OBC BLE : lecture de l'état des boutons échouée ({ex.Message})"); }
        finally { d.Complete(); }
    }

    private async void OnBatteryRead(GattLocalCharacteristic sender, GattReadRequestedEventArgs args)
    {
        var d = args.GetDeferral();
        try
        {
            var req = await args.GetRequestAsync();
            req?.RespondWithValue(CryptographicBuffer.CreateFromByteArray([_batteryValue]));
        }
        catch (Exception ex) { Log?.Invoke($"OBC BLE : lecture de la batterie échouée ({ex.Message})"); }
        finally { d.Complete(); }
    }

    private async void OnHapticWrite(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        var d = args.GetDeferral();
        try
        {
            var req = await args.GetRequestAsync();
            if (req is null) return;
            CryptographicBuffer.CopyToByteArray(req.Value, out byte[] data);
            if (req.Option == GattWriteOption.WriteWithResponse) req.Respond();
            if (ObcMessages.TryDecodeHaptic(data, out var h)) HapticReceived?.Invoke(h);
        }
        catch (Exception ex) { Log?.Invoke($"OBC BLE : écriture Haptic échouée ({ex.Message})"); }
        finally { d.Complete(); }
    }

    private async void OnAppInfoWrite(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        var d = args.GetDeferral();
        try
        {
            var req = await args.GetRequestAsync();
            if (req is null) return;
            CryptographicBuffer.CopyToByteArray(req.Value, out byte[] data);
            if (req.Option == GattWriteOption.WriteWithResponse) req.Respond();

            // App Info dépasse souvent la MTU par défaut : on réassemble les écritures successives par session.
            foreach (var info in _appInfo.Feed(args.Session.DeviceId.Id, data ?? [], Environment.TickCount64))
            {
                if (info.AppId == ObcDeviceDecoder.OwnAppId)
                {
                    _mirrors[args.Session.DeviceId.Id] = true;
                    Log?.Invoke("OBC BLE : un autre ShiftBridge s'est connecté, aucun appui ne lui est envoyé.");
                    continue;
                }
                _mirrors.TryRemove(args.Session.DeviceId.Id, out _);
                CurrentAppInfo = info;
                Log?.Invoke($"App Info : {info.AppId} {info.AppVersion}");
                AppInfoReceived?.Invoke(info);
            }
        }
        catch (Exception ex) { Log?.Invoke($"OBC BLE : écriture App Info échouée ({ex.Message})"); }
        finally { d.Complete(); }
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}
