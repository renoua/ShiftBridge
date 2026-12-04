using System.Collections.Concurrent;
using ShiftBridge.Core.Controllers;
using ShiftBridge.Platform.Ble;

namespace ShiftBridge.Platform.Controllers;

/// <summary>Cherche toutes les manettes BLE prises en charge (Zwift et autres) via le hub d'annonces partagé.</summary>
public sealed class ControllerScanner(BleAdvertisementHub hub) : IDisposable
{
    // Start/Stop arrivent de plusieurs fils (événements des manettes, arrêt différé, interface) : sans verrou, deux Start
    // simultanés créaient deux abonnements dont un, perdu, maintenait la recherche active pour toujours.
    private readonly object _gate = new();
    private IDisposable? _subscription;
    // Appareils OpenBikeControl : l'UUID et le nom peuvent arriver dans deux paquets (annonce, réponse de scan).
    private readonly ConcurrentDictionary<BleDeviceId, bool> _obc = new();
    private readonly ConcurrentDictionary<BleDeviceId, string> _names = new();

    public bool IsScanning => Volatile.Read(ref _subscription) is not null;

    /// <summary>Levé à chaque annonce d'une manette reconnue (l'appelant déduplique par adresse).</summary>
    public event Action<DiscoveredController>? DeviceSeen;
    public event Action<string>? Log;

    public void Start()
    {
        lock (_gate)
        {
            if (_subscription is not null) return;
            _subscription = hub.Subscribe(OnReceived);
        }
        Log?.Invoke("Recherche des manettes démarrée");
    }

    public void Stop()
    {
        IDisposable? s;
        lock (_gate) { s = _subscription; _subscription = null; }
        s?.Dispose();
    }

    private void OnReceived(BleAdvertisement adv)
    {
        foreach (var z in ZwiftScanner.Detect(adv)) DeviceSeen?.Invoke(z);
        if (Detect(adv) is { } other) DeviceSeen?.Invoke(other);
    }

    /// <summary>Comme <see cref="ControllerCatalog.Detect"/>, en cumulant ce que les paquets précédents ont appris.</summary>
    private DiscoveredController? Detect(BleAdvertisement adv)
    {
        if (!string.IsNullOrWhiteSpace(adv.LocalName))
        {
            if (_names.Count > 500) _names.Clear(); // adresses tournantes des appareils voisins : sans borne, la table grossit sans fin
            _names[adv.Address] = adv.LocalName.Trim();
        }
        var found = ControllerCatalog.Detect(adv);
        if (found?.Kind == ControllerKind.ObcDevice)
        {
            if (_obc.Count > 500) _obc.Clear();
            _obc[adv.Address] = true;
        }
        if (!_obc.ContainsKey(adv.Address)) return found;
        string name = _names.TryGetValue(adv.Address, out var n) ? n : $"OpenBikeControl {adv.Address.NameSuffix}";
        if (ControllerCatalog.IsOurName(name)) return null;
        return new DiscoveredController(adv.Address, name, ControllerKind.ObcDevice, adv.Rssi);
    }

    public void Dispose() => Stop();
}
