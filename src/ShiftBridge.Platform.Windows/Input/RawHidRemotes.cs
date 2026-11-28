using System.Runtime.InteropServices;
using ShiftBridge.Core.Input;
using ShiftBridge.Platform.Input;

namespace ShiftBridge.Platform.Windows.Input;

/// <summary>
/// Télécommandes HID (multimédia, présentation, kits mains libres) via Raw Input : collections Consumer Control (0x0C/0x01),
/// System Control (0x01/0x80) et Téléphonie (0x0B/0x01, 0x0B/0x05). Windows ne traduit qu'une partie de ces touches en touches
/// virtuelles ; les autres n'atteignaient jamais le hook clavier, et « Ajouter une touche » restait sans réponse.
/// Ces entrées ne peuvent pas être avalées : Windows applique quand même le volume, la lecture… À utiliser depuis le thread de
/// la fenêtre de messages uniquement.
/// </summary>
internal sealed class RawHidRemotes : IDisposable
{
    private static readonly (ushort Page, ushort Usage)[] Collections =
    [
        (ConsumerUsageNames.PageConsumer, 0x01),
        (ConsumerUsageNames.PageGenericDesktop, 0x80),
        (ConsumerUsageNames.PageTelephony, 0x01),
        (ConsumerUsageNames.PageTelephony, 0x05),
        (ConsumerUsageNames.PageTelephony, 0x06),       // pavé téléphonique
        (ConsumerUsageNames.PageTelephony, 0x07),       // boutons programmables
        (ConsumerUsageNames.PageGenericDesktop, 0x0D),  // boutons d'appareil portable
    ];
    private static readonly ushort[] Pages =
        [ConsumerUsageNames.PageConsumer, ConsumerUsageNames.PageTelephony, ConsumerUsageNames.PageGenericDesktop,
         ConsumerUsageNames.PageButton];

    private sealed class Device
    {
        public nint Handle; public string Id = ""; public string Name = ""; public string Path = ""; public nint Preparsed;
        public bool HasProductName;
        /// <summary>Pages de boutons que décrit le descripteur, avec la taille maximale de leur liste d'usages.</summary>
        public (ushort Page, ushort[] Buffer)[] Pages = [];
        /// <summary>Dernier état lu par page : un rapport qui ne porte pas une page la laisse telle quelle.</summary>
        public readonly Dictionary<ushort, HashSet<ButtonKey>> Last = [];
        public readonly Dictionary<(ushort, ushort), ButtonKey> Keys = [];
        /// <summary>Volume relatif (Consumer 0xE0, −1 / +1 par cran) : plage logique et taille du champ, null s'il n'y en a pas.</summary>
        public (int Min, int BitSize)? RelativeVolume;
        public bool FirstReportLogged;
        public byte[] Report = [];
        public string Source => "remote" + Handle;

        public ButtonKey Key(ushort page, ushort usage)
        {
            if (!Keys.TryGetValue((page, usage), out var k))
                // Bouton générique (page 0x09) : « bouton 3 » n'a pas de sens universel, la touche est liée à l'appareil.
                Keys[(page, usage)] = k = page == ConsumerUsageNames.PageButton
                    ? ButtonKey.Joystick(Id, "B" + usage)
                    : ButtonKey.Keyboard(ConsumerUsageNames.For(page, usage));
            return k;
        }
    }

    private readonly InputAggregator _aggregator;
    private readonly Action<List<ButtonEvent>> _enqueue;
    private readonly Action _devicesChanged;
    private readonly Action<string> _log;
    private readonly Func<bool> _capturing;
    private readonly Action<Action> _onWindowThread;
    private readonly Dictionary<nint, Device?> _devices = []; // null = périphérique examiné et ignoré
    private nint _hwnd;
    private nint _inputBuffer;
    private int _inputBufferSize;

    /// <param name="onWindowThread">Exécute une action sur le fil de la fenêtre de messages (retour d'une recherche asynchrone).</param>
    public RawHidRemotes(InputAggregator aggregator, Action<List<ButtonEvent>> enqueue, Action devicesChanged, Action<string> log,
        Func<bool> capturing, Action<Action> onWindowThread)
    {
        _aggregator = aggregator; _enqueue = enqueue; _devicesChanged = devicesChanged; _log = log; _capturing = capturing;
        _onWindowThread = onWindowThread;
    }

    private volatile LocalInputDevice[] _snapshot = [];
    public IReadOnlyList<LocalInputDevice> Devices => _snapshot;
    public bool IsRegistered => _hwnd != 0;

    // ---------- Cycle de vie ----------

    public void Register(nint hwnd)
    {
        _hwnd = hwnd;
        var regs = Collections.Select(c => new Native.RAWINPUTDEVICE
        {
            UsagePage = c.Page, Usage = c.Usage, Flags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, Target = hwnd,
        }).ToArray();
        if (!Native.RegisterRawInputDevices(regs, (uint)regs.Length, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>()))
            _log($"Raw Input : enregistrement des télécommandes impossible (erreur {Marshal.GetLastWin32Error()}).");
        Enumerate();
    }

    public void Unregister()
    {
        if (_hwnd == 0) return;
        var regs = Collections.Select(c => new Native.RAWINPUTDEVICE
        {
            UsagePage = c.Page, Usage = c.Usage, Flags = Native.RIDEV_REMOVE,
        }).ToArray();
        Native.RegisterRawInputDevices(regs, (uint)regs.Length, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
        _hwnd = 0;
        foreach (var d in _devices.Values.OfType<Device>().ToArray()) Remove(d.Handle, notify: false);
        _devices.Clear();
        PublishDevices();
    }

    public void Dispose()
    {
        Unregister();
        if (_inputBuffer != 0) { Marshal.FreeHGlobal(_inputBuffer); _inputBuffer = 0; _inputBufferSize = 0; }
    }

    private nint InputBuffer(int size)
    {
        if (size > _inputBufferSize)
        {
            if (_inputBuffer != 0) Marshal.FreeHGlobal(_inputBuffer);
            _inputBuffer = Marshal.AllocHGlobal(size);
            _inputBufferSize = size;
        }
        return _inputBuffer;
    }

    // ---------- Découverte ----------

    private void Enumerate()
    {
        uint count = 0, size = (uint)Marshal.SizeOf<Native.RAWINPUTDEVICELIST>();
        if (Native.GetRawInputDeviceList(null, ref count, size) != 0 || count == 0) return;
        var list = new Native.RAWINPUTDEVICELIST[count];
        if (Native.GetRawInputDeviceList(list, ref count, size) == uint.MaxValue) return;
        foreach (var item in list.Take((int)count))
            if (item.Type == Native.RIM_TYPEHID) GetDevice(item.Device);
        PublishDevices();
    }

    private Device? GetDevice(nint handle)
    {
        if (_devices.TryGetValue(handle, out var known)) return known;
        var device = TryCreate(handle);
        _devices[handle] = device;
        if (device is null) return null;
        _log($"Télécommande HID détectée : {device.Name} ({device.Id}), pages {string.Join(", ", device.Pages.Select(p => $"0x{p.Page:X2}"))}"
             + (device.RelativeVolume is not null ? ", volume relatif." : "."));
        if (!device.HasProductName) _ = LookUpFriendlyNameAsync(device);
        return device;
    }

    private static Device? TryCreate(nint handle)
    {
        string path = RawInputInfo.ReadDeviceName(handle);
        if (path.Length == 0) return null;

        uint size = 0;
        if (Native.GetRawInputDeviceInfoW(handle, Native.RIDI_PREPARSEDDATA, 0, ref size) != 0 || size == 0) return null;
        nint pre = Marshal.AllocHGlobal((int)size);
        bool keep = false;
        try
        {
            if (Native.GetRawInputDeviceInfoW(handle, Native.RIDI_PREPARSEDDATA, pre, ref size) == uint.MaxValue) return null;
            if (Native.HidP_GetCaps(pre, out var caps) != Native.HIDP_STATUS_SUCCESS) return null;
            if (!Collections.Contains((caps.UsagePage, caps.Usage))) return null;

            var pages = Pages
                .Select(p => (Page: p, Max: Native.HidP_MaxUsageListLength(Native.HidP_Input, p, pre)))
                .Where(p => p.Max > 0)
                .Select(p => (p.Page, new ushort[p.Max]))
                .ToArray();
            var volume = FindRelativeVolume(pre, caps.NumberInputValueCaps);
            if (pages.Length == 0 && volume is null) return null; // rien de lisible (autres valeurs seulement)

            var (vid, pid) = HidIds.Parse(path);
            var d = new Device { Handle = handle, Id = $"{vid}_{pid}", Path = path, Preparsed = pre, Pages = pages, RelativeVolume = volume };
            string product = RawInputInfo.ReadProductName(path);
            d.HasProductName = product.Length > 0;
            d.Name = d.HasProductName ? product : $"Télécommande {vid}:{pid}";
            keep = true;
            return d;
        }
        finally { if (!keep) Marshal.FreeHGlobal(pre); }
    }

    /// <summary>Volume en valeur relative (Consumer 0xE0, plage logique signée ou champ relatif) ; null sinon.</summary>
    private static (int Min, int BitSize)? FindRelativeVolume(nint pre, ushort valueCaps)
    {
        if (valueCaps == 0) return null;
        var vcaps = new Native.HIDP_VALUE_CAPS[valueCaps];
        ushort n = valueCaps;
        if (Native.HidP_GetValueCaps(Native.HidP_Input, vcaps, ref n, pre) != Native.HIDP_STATUS_SUCCESS) return null;
        foreach (var c in vcaps.Take(n))
        {
            if (c.UsagePage != ConsumerUsageNames.PageConsumer) continue;
            ushort last = c.IsRange != 0 ? c.UsageMax : c.UsageMin;
            if (ConsumerUsageNames.UsageVolume < c.UsageMin || ConsumerUsageNames.UsageVolume > last) continue;
            // Un niveau de volume absolu (0..100) ne dit pas dans quel sens on a tourné : seul le relatif est utilisable.
            if (c.IsAbsolute == 0 || c.LogicalMin < 0) return (c.LogicalMin, c.BitSize);
        }
        return null;
    }

    /// <summary>
    /// En Bluetooth, le nom de produit HID est souvent vide : on prend le nom que Windows affiche pour l'appareil (« QXS-001 »).
    /// La recherche est asynchrone ; le nom est mis à jour sur le fil de la fenêtre.
    /// </summary>
    private async Task LookUpFriendlyNameAsync(Device d)
    {
        var name = await RawInputInfo.ReadFriendlyNameAsync(d.Path).ConfigureAwait(false);
        if (string.IsNullOrEmpty(name)) return;
        _onWindowThread(() =>
        {
            if (!_devices.TryGetValue(d.Handle, out var current) || !ReferenceEquals(current, d)) return; // retirée entre-temps
            d.Name = name;
            _log($"Télécommande HID {d.Id} : nom Windows « {name} ».");
            PublishDevices();
        });
    }

    // ---------- Messages ----------

    /// <summary>WM_INPUT_DEVICE_CHANGE : branchement ou retrait à chaud.</summary>
    public void OnDeviceChange(nint wParam, nint lParam)
    {
        if (_hwnd == 0) return;
        if (wParam == 1) { Remove(lParam, notify: false); _devices.Remove(lParam); GetDevice(lParam); PublishDevices(); }
        else if (wParam == 2) Remove(lParam, notify: true);
    }

    private void Remove(nint handle, bool notify)
    {
        if (!_devices.Remove(handle, out var d) || d is null) return;
        var events = _aggregator.RemoveSource(d.Source);
        if (events.Count > 0) _enqueue(events);
        if (d.Preparsed != 0) Marshal.FreeHGlobal(d.Preparsed);
        if (notify) PublishDevices();
    }

    /// <summary>WM_INPUT : rapports d'une télécommande (les autres périphériques sont ignorés).</summary>
    public void OnInput(nint lParam)
    {
        if (_hwnd == 0) return;
        uint headerSize = (uint)Marshal.SizeOf<Native.RAWINPUTHEADER>();
        uint size = 0;
        if (Native.GetRawInputData(lParam, Native.RID_INPUT, 0, ref size, headerSize) != 0 || size == 0) return;
        nint buf = InputBuffer((int)size);
        if (Native.GetRawInputData(lParam, Native.RID_INPUT, buf, ref size, headerSize) == uint.MaxValue) return;
        var header = Marshal.PtrToStructure<Native.RAWINPUTHEADER>(buf);
        if (header.Type != Native.RIM_TYPEHID) return;
        if (GetDevice(header.Device) is not { } dev) return;

        int sizeHid = Marshal.ReadInt32(buf, (int)headerSize);
        int count = Marshal.ReadInt32(buf, (int)headerSize + 4);
        if (sizeHid <= 0 || count <= 0) return;
        if ((long)headerSize + 8 + (long)count * sizeHid > size) return;
        for (int i = 0; i < count; i++)
        {
            if (dev.Report.Length != sizeHid) dev.Report = new byte[sizeHid];
            Marshal.Copy(buf + (int)headerSize + 8 + i * sizeHid, dev.Report, 0, sizeHid);
            if (!dev.FirstReportLogged)
            {
                dev.FirstReportLogged = true;
                _log($"{dev.Name} : premier rapport de télécommande reçu ({Convert.ToHexString(dev.Report)}).");
            }
            var pressed = Decode(dev, dev.Report, out var newlyPressed, out var pulse);
            if (newlyPressed.Count > 0 && _capturing())
                _log($"{dev.Name} : {string.Join(", ", newlyPressed)}.");
            if (pulse is { } p)
            {
                // Cran de volume relatif : un appui puis un relâchement immédiats. Ces appareils n'envoient pas toujours de
                // retour à 0 : une touche « tenue » déclencherait la répétition des vitesses.
                var down = _aggregator.Replace(dev.Source, new HashSet<ButtonKey>(pressed) { p });
                if (down.Count > 0) _enqueue(down);
            }
            var events = _aggregator.Replace(dev.Source, pressed);
            if (events.Count > 0) _enqueue(events);
        }
    }

    private static HashSet<ButtonKey> Decode(Device d, byte[] report, out List<string> newlyPressed, out ButtonKey? pulse)
    {
        newlyPressed = [];
        pulse = null;
        if (d.RelativeVolume is { } vol
            && Native.HidP_GetUsageValue(Native.HidP_Input, ConsumerUsageNames.PageConsumer, 0, ConsumerUsageNames.UsageVolume,
                   out var raw, d.Preparsed, report, (uint)report.Length) == Native.HIDP_STATUS_SUCCESS)
        {
            long value = HidMapping.SignExtend(raw, vol.BitSize, vol.Min);
            if (ConsumerUsageNames.RelativeVolumeKey(value) is { } name)
            {
                pulse = ButtonKey.Keyboard(name);
                newlyPressed.Add($"valeur 0x0C/0x0E0 = {value:+#;-#;0} → {name}");
            }
        }
        var pressed = new HashSet<ButtonKey>();
        foreach (var (page, usages) in d.Pages)
        {
            uint len = (uint)usages.Length;
            if (Native.HidP_GetUsages(Native.HidP_Input, page, 0, usages, ref len, d.Preparsed, report, (uint)report.Length)
                == Native.HIDP_STATUS_SUCCESS)
            {
                var now = new HashSet<ButtonKey>();
                for (int i = 0; i < len; i++)
                {
                    if (usages[i] == 0) continue; // « aucune touche » dans un tableau d'usages
                    var key = d.Key(page, usages[i]);
                    now.Add(key);
                    if (!d.Last.TryGetValue(page, out var old) || !old.Contains(key))
                        newlyPressed.Add($"usage 0x{page:X2}/0x{usages[i]:X3} → {key.Id}");
                }
                d.Last[page] = now;
            }
            // Échec (rapport d'un autre identifiant, sans cette page) : l'état précédent reste valable.
            if (d.Last.TryGetValue(page, out var last)) pressed.UnionWith(last);
        }
        return pressed;
    }

    private void PublishDevices()
    {
        _snapshot = _devices.Values.OfType<Device>()
            .Select(d => new LocalInputDevice(d.Source, $"{d.Name} (télécommande / touches média)", LocalInputKind.Keyboard, false))
            .ToArray();
        _devicesChanged();
    }
}
