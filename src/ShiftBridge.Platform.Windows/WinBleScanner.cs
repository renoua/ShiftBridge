using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform.Ble;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Security.Cryptography;

namespace ShiftBridge.Platform.Windows;

/// <summary>
/// Scan BLE actif WinRT (les noms de plusieurs manettes n'arrivent que dans la réponse au scan). Le watcher est recréé à chaque
/// démarrage. Aucune annonce n'est filtrée ici : l'inspecteur et la reconnaissance par le nom les veulent toutes.
/// </summary>
internal sealed class WinBleScanner : IBleScanner
{
    private readonly object _lock = new();
    private BluetoothLEAdvertisementWatcher? _watcher;
    private static readonly IReadOnlyDictionary<Guid, byte[]> NoServiceData = new Dictionary<Guid, byte[]>();

    public event Action<BleAdvertisement>? Received;
    public event Action<string>? Stopped;

    public bool IsRunning => _watcher?.Status == BluetoothLEAdvertisementWatcherStatus.Started;

    public void Start()
    {
        lock (_lock)
        {
            if (_watcher is { Status: BluetoothLEAdvertisementWatcherStatus.Started or BluetoothLEAdvertisementWatcherStatus.Created }) return;
            var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            w.Received += OnReceived;
            w.Stopped += OnStopped;
            _watcher = w;
            w.Start();
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (_watcher is null) return;
            _watcher.Received -= OnReceived;
            _watcher.Stopped -= OnStopped; // arrêt demandé : son événement (asynchrone) ne doit pas être pris pour une panne
            try { _watcher.Stop(); } catch { /* déjà arrêté */ }
            _watcher = null;
        }
    }

    /// <summary>
    /// Arrêt venu de Windows. L'événement d'un ANCIEN watcher (arrivé après qu'un nouveau a démarré) est ignoré : il faisait
    /// croire au hub que le scan en cours était arrêté.
    /// </summary>
    private void OnStopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs e)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(sender, _watcher)) return;
            sender.Received -= OnReceived;
            sender.Stopped -= OnStopped;
            _watcher = null; // le prochain Start recrée un watcher
        }
        Stopped?.Invoke(e.Error.ToString());
    }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        var adv = args.Advertisement;

        // Des dizaines d'annonces par seconde, la plupart sans données : rien n'est alloué pour ce qui est absent.
        var sections = adv.ManufacturerData;
        IReadOnlyList<(ushort, byte[])> manufacturer = [];
        if (sections.Count > 0)
        {
            var list = new (ushort, byte[])[sections.Count];
            for (int i = 0; i < list.Length; i++)
            {
                var md = sections[i];
                CryptographicBuffer.CopyToByteArray(md.Data, out byte[] data);
                list[i] = (md.CompanyId, data);
            }
            manufacturer = list;
        }

        // Données de service (types AD 0x16, 0x20 et 0x21 : UUID de 16, 32 ou 128 bits, puis les données), comme sur Android.
        Dictionary<Guid, byte[]>? serviceData = null;
        foreach (var section in adv.DataSections)
        {
            if (section.DataType is not (0x16 or 0x20 or 0x21)) continue;
            CryptographicBuffer.CopyToByteArray(section.Data, out byte[] bytes);
            BleAdvertisementParser.AddServiceData(section.DataType, bytes, serviceData ??= []);
        }

        Received?.Invoke(new BleAdvertisement(
            args.BluetoothAddress, adv.LocalName, args.RawSignalStrengthInDBm,
            manufacturer, adv.ServiceUuids.Count == 0 ? [] : [.. adv.ServiceUuids], serviceData ?? NoServiceData));
    }

    public void Dispose() => Stop();
}
