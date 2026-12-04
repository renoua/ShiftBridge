using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.OS;
using ShiftBridge.Platform.Ble;

namespace ShiftBridge.Platform.Android;

/// <summary>
/// Scan BLE Android. L'enregistrement de scan (annonce + réponse de scan, octets bruts) est décodé par
/// <see cref="BleAdvertisementParser"/>, ce qui évite de manipuler les SparseArray du SDK.
/// Android limite à 5 démarrages de scan par 30 s : le hub ne démarre le scan qu'au premier abonné.
/// Mode « équilibré » : la découverte d'une manette allumée prend environ une seconde de plus qu'en « faible latence », mais le
/// scan continu (manette éteinte pendant des heures) consomme nettement moins et gêne moins les liaisons déjà ouvertes.
/// <para>
/// Trois limites d'Android sont contournées ici :
///  - écran éteint (Android 8.1+), un scan SANS filtre ne rend plus rien : on bascule alors sur un scan filtré par les adresses
///    des appareils connus (<see cref="SetKnownDevices"/>) et l'identifiant constructeur Zwift ;
///  - un scan sans filtre est rétrogradé en « opportuniste » (il ne reçoit plus que ce que les autres applis demandent) au bout
///    de 30 min (Android 7+) : il est relancé toutes les 25 min ;
///  - le Bluetooth coupé arrête le scan SANS rappel : un récepteur d'état le signale (<see cref="Stopped"/>), pour que le hub le
///    relance quand le Bluetooth revient.
/// </para>
/// </summary>
internal sealed class AndroidBleScanner : IBleScanner, IKnownDevicesScanner
{
    private const int ZwiftManufacturerId = ShiftBridge.Core.Zwift.ZwiftConstants.ManufacturerId;
    private static readonly TimeSpan UnfilteredRestart = TimeSpan.FromMinutes(25);
    /// <summary>
    /// Écart minimal entre deux relances : au-delà de 5 démarrages en 30 s, Android ne rend plus rien, sans aucune erreur.
    /// Écran allumé puis éteint en rafale, ou appareils connus modifiés, suffisaient à atteindre la limite.
    /// </summary>
    private const long MinRestartGapMs = 6500;
    private long _lastStartTick = long.MinValue / 2;
    private Timer? _delayedRestart;

    private readonly Context _context;
    private readonly object _lock = new();
    private ScanHandler? _handler;
    private bool _filtered;
    private string[] _known = [];
    private bool _screenOn = true;
    private Timer? _restartTimer;
    private StateReceiver? _receiver;

    public AndroidBleScanner(Context context)
    {
        _context = context.ApplicationContext ?? context;
        try { _screenOn = (_context.GetSystemService(Context.PowerService) as PowerManager)?.IsInteractive ?? true; } catch { }
    }

    public event Action<BleAdvertisement>? Received;
    public event Action<string>? Stopped;

    public bool IsRunning { get { lock (_lock) return _handler is not null; } }

    public void SetKnownDevices(IReadOnlyCollection<string> addresses)
    {
        var list = new List<string>();
        foreach (var a in addresses)
        {
            ulong mac;
            if (BleAddress.TryParse(a, out mac) || (ulong.TryParse(a, out mac) && mac != 0))
            {
                string text = BleAddress.ToText(mac);
                if (BluetoothAdapter.CheckBluetoothAddress(text) && !list.Contains(text)) list.Add(text);
            }
        }
        bool restart;
        lock (_lock)
        {
            if (list.SequenceEqual(_known)) return;
            _known = [.. list];
            restart = _handler is not null && _filtered; // les filtres en cours ne couvrent plus les bons appareils
        }
        if (restart) Restart("appareils connus modifiés");
    }

    public void Start()
    {
        EnsureReceiver();
        string? failure;
        lock (_lock)
        {
            if (_handler is not null) return;
            failure = StartLocked();
        }
        // Hors du verrou du scanner : le hub prend le sien dans Stopped (ordre hub → scanner partout ailleurs).
        if (failure is not null) Stopped?.Invoke(failure);
    }

    /// <summary>
    /// Démarre le scan (verrou tenu) : filtré écran éteint s'il y a des appareils connus, sinon sans filtre.
    /// Rend la raison d'un échec, à signaler par <see cref="Stopped"/> une fois le verrou relâché.
    /// </summary>
    private string? StartLocked()
    {
        try
        {
            var scanner = AndroidBle.Adapter(_context)?.BluetoothLeScanner;
            if (scanner is null) return "Bluetooth off or unavailable";

            var settings = new ScanSettings.Builder()!.SetScanMode(global::Android.Bluetooth.LE.ScanMode.Balanced)!.Build()!;
            var filters = !_screenOn && _known.Length > 0 ? BuildFilters() : null;
            _handler = new ScanHandler(this);
            _filtered = filters is not null;
            _lastStartTick = System.Environment.TickCount64;
            scanner.StartScan(filters, settings, _handler);
            ScheduleRestart();
            return null;
        }
        catch (Java.Lang.SecurityException)
        {
            _handler = null;
            return "permission Bluetooth refusée (BLUETOOTH_SCAN)";
        }
        catch (Exception ex)
        {
            _handler = null;
            return ex.Message;
        }
    }

    private List<ScanFilter> BuildFilters()
    {
        var filters = new List<ScanFilter>();
        foreach (var address in _known)
            filters.Add(new ScanFilter.Builder()!.SetDeviceAddress(address)!.Build()!);
        // Manettes Zwift encore jamais connectées sur ce téléphone (seconde Play…) : reconnues par leur identifiant constructeur.
        filters.Add(new ScanFilter.Builder()!.SetManufacturerData(ZwiftManufacturerId, [])!.Build()!);
        return filters;
    }

    /// <summary>Scan sans filtre : relancé avant les 30 min au-delà desquelles Android le rend opportuniste.</summary>
    private void ScheduleRestart()
    {
        _restartTimer?.Dispose();
        _restartTimer = _filtered ? null : new Timer(_ => Restart("relance périodique"), null, UnfilteredRestart, Timeout.InfiniteTimeSpan);
    }

    private void Restart(string reason)
    {
        string? failure;
        lock (_lock)
        {
            if (_handler is null) return;
            long wait = _lastStartTick + MinRestartGapMs - System.Environment.TickCount64;
            if (wait > 0)
            {
                // Une seule relance en attente : elle prendra l'état de l'écran et les appareils connus du moment.
                _delayedRestart ??= new Timer(_ => Restart(reason), null, TimeSpan.FromMilliseconds(wait), Timeout.InfiniteTimeSpan);
                return;
            }
            StopLocked();
            failure = StartLocked();
        }
        if (failure is not null) Stopped?.Invoke($"{failure} ({reason})");
    }

    public void Stop()
    {
        lock (_lock) StopLocked();
    }

    private void StopLocked()
    {
        _delayedRestart?.Dispose();
        _delayedRestart = null;
        _restartTimer?.Dispose();
        _restartTimer = null;
        if (_handler is null) return;
        var h = _handler;
        _handler = null;
        try { AndroidBle.Adapter(_context)?.BluetoothLeScanner?.StopScan(h); }
        catch { /* Bluetooth coupé entre-temps : le scan est de toute façon arrêté */ }
    }

    public void Dispose()
    {
        Stop();
        lock (_lock)
        {
            if (_receiver is null) return;
            try { _context.UnregisterReceiver(_receiver); } catch { /* déjà désenregistré */ }
            _receiver = null;
        }
    }

    private void EnsureReceiver()
    {
        lock (_lock)
        {
            if (_receiver is not null) return;
            _receiver = new StateReceiver(this);
            var filter = new IntentFilter(BluetoothAdapter.ActionStateChanged);
            filter.AddAction(Intent.ActionScreenOn);
            filter.AddAction(Intent.ActionScreenOff);
            try
            {
                // Diffusions du système seulement : le récepteur n'est pas exposé aux autres applis.
                if (OperatingSystem.IsAndroidVersionAtLeast(33)) _context.RegisterReceiver(_receiver, filter, ReceiverFlags.NotExported);
                else _context.RegisterReceiver(_receiver, filter);
            }
            catch { _receiver = null; /* sans récepteur : comportement d'avant (pas de bascule écran éteint) */ }
        }
    }

    private void OnScreenChanged(bool on)
    {
        bool restart;
        lock (_lock)
        {
            if (_screenOn == on) return;
            _screenOn = on;
            // Écran éteint : bascule sur le scan filtré (seul à rendre quelque chose) ; rallumé : retour au scan complet.
            restart = _handler is not null && (on ? _filtered : _known.Length > 0);
        }
        if (restart) Restart(on ? "écran allumé" : "écran éteint");
    }

    private void OnBluetoothOff()
    {
        lock (_lock)
        {
            if (_handler is null) return;
            _restartTimer?.Dispose();
            _restartTimer = null;
            _delayedRestart?.Dispose();
            _delayedRestart = null;
            _handler = null; // Android a arrêté le scan sans rappel
        }
        Stopped?.Invoke("Bluetooth éteint");
    }

    private void OnResult(ScanResult result)
    {
        if (!BleAddress.TryParse(result.Device?.Address, out ulong address)) return;
        var record = result.ScanRecord;
        var parsed = BleAdvertisementParser.Parse(record?.GetBytes() ?? []);
        Received?.Invoke(new BleAdvertisement(
            address, parsed.LocalName ?? record?.DeviceName, (short)result.Rssi,
            parsed.ManufacturerData, parsed.ServiceUuids, parsed.ServiceData));
    }

    private void OnFailed(ScanFailure error)
    {
        lock (_lock) { _handler = null; _restartTimer?.Dispose(); _restartTimer = null; _delayedRestart?.Dispose(); _delayedRestart = null; }
        Stopped?.Invoke($"échec du scan Android ({error})");
    }

    private sealed class ScanHandler(AndroidBleScanner owner) : ScanCallback
    {
        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        {
            if (result is null) return;
            try { owner.OnResult(result); } catch { /* une annonce illisible ne doit pas arrêter le scan */ }
        }

        public override void OnBatchScanResults(IList<ScanResult>? results)
        {
            if (results is null) return;
            foreach (var r in results) OnScanResult(ScanCallbackType.AllMatches, r);
        }

        public override void OnScanFailed(ScanFailure errorCode)
        {
            try { owner.OnFailed(errorCode); } catch { /* fil Binder : aucune exception ne doit en sortir */ }
        }
    }

    private sealed class StateReceiver(AndroidBleScanner owner) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            try
            {
                switch (intent?.Action)
                {
                    case Intent.ActionScreenOn: owner.OnScreenChanged(true); break;
                    case Intent.ActionScreenOff: owner.OnScreenChanged(false); break;
                    case BluetoothAdapter.ActionStateChanged:
                        var state = (State)intent.GetIntExtra(BluetoothAdapter.ExtraState, -1);
                        if (state is State.TurningOff or State.Off) owner.OnBluetoothOff();
                        break;
                }
            }
            catch { /* récepteur système : aucune exception ne doit en sortir */ }
        }
    }
}
