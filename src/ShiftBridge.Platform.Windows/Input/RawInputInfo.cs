using System.Runtime.InteropServices;
using ShiftBridge.Platform.Input;
using Windows.Devices.Enumeration;

namespace ShiftBridge.Platform.Windows.Input;

/// <summary>Lecture des informations d'un périphérique Raw Input : chemin, nom de produit, type et collection HID.</summary>
internal static class RawInputInfo
{
    public static string ReadDeviceName(nint handle)
    {
        uint chars = 0;
        Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICENAME, 0, ref chars);
        if (chars == 0) return "";
        nint buf = Marshal.AllocHGlobal((int)chars * 2);
        try
        {
            return Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICENAME, buf, ref chars) == uint.MaxValue
                ? "" : Marshal.PtrToStringUni(buf) ?? "";
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    public static string ReadProductName(string path)
    {
        nint h = Native.CreateFileW(path, 0, 3 /* lecture+écriture partagées */, 0, 3 /* OPEN_EXISTING */, 0, 0);
        if (h == Native.INVALID_HANDLE_VALUE || h == 0) return "";
        try
        {
            var buf = new char[126];
            return Native.HidD_GetProductString(h, buf, (uint)buf.Length * 2) ? new string(buf).TrimEnd('\0').Trim() : "";
        }
        finally { Native.CloseHandle(h); }
    }

    /// <summary>Conteneur « cet ordinateur » : ses appareils intégrés portent le nom du PC, pas le leur.</summary>
    private static readonly Guid ThisComputer = new("00000000-0000-0000-ffff-ffffffffffff");
    private const string ContainerIdProperty = "System.Devices.ContainerId";

    /// <summary>
    /// Nom que Windows affiche pour l'appareil (son conteneur : « QXS-001 », « Logitech R400 »), null s'il est introuvable.
    /// Ne lève jamais ; abandonne après 2 s.
    /// </summary>
    public static async Task<string?> ReadFriendlyNameAsync(string path)
    {
        if (path.Length == 0) return null;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var iface = await DeviceInformation.CreateFromIdAsync(path, [ContainerIdProperty], DeviceInformationKind.DeviceInterface)
                .AsTask(cts.Token).ConfigureAwait(false);
            if (!iface.Properties.TryGetValue(ContainerIdProperty, out var v) || v is not Guid id || id == Guid.Empty || id == ThisComputer)
                return null;
            var container = await DeviceInformation.CreateFromIdAsync(id.ToString("B"), [], DeviceInformationKind.DeviceContainer)
                .AsTask(cts.Token).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(container.Name) ? null : container.Name.Trim();
        }
        catch { return null; }
    }

    /// <summary>Type Raw Input (0 souris, 1 clavier, 2 HID) et, pour un HID, la collection de premier niveau.</summary>
    public static (uint Type, ushort UsagePage, ushort Usage)? ReadInfo(nint handle)
    {
        // RID_DEVICE_INFO : cbSize, dwType, puis l'union (24 octets au plus). HID : VID (8), PID (12), version (16),
        // page (20), usage (22).
        const int size = 32;
        nint buf = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(buf, 0, size);
            uint len = size;
            if (Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICEINFO, buf, ref len) == uint.MaxValue) return null;
            uint type = (uint)Marshal.ReadInt32(buf, 4);
            return type == Native.RIM_TYPEHID
                ? (type, (ushort)Marshal.ReadInt16(buf, 20), (ushort)Marshal.ReadInt16(buf, 22))
                : (type, (ushort)0, (ushort)0);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    /// <summary>
    /// Une ligne par entrée vue par Windows (« 1915:1025 « BT Remote » télécommande (0x0C/0x01) »), pour diagnostiquer à distance
    /// un appareil qui ne réagit pas : on y voit s'il existe, et sous quelle forme (clavier, souris, télécommande, autre HID).
    /// </summary>
    public static async Task<List<string>> InventoryAsync()
    {
        var lines = new List<string>();
        uint count = 0, size = (uint)Marshal.SizeOf<Native.RAWINPUTDEVICELIST>();
        if (Native.GetRawInputDeviceList(null, ref count, size) != 0 || count == 0) return lines;
        var list = new Native.RAWINPUTDEVICELIST[count];
        if (Native.GetRawInputDeviceList(list, ref count, size) == uint.MaxValue) return lines;
        foreach (var item in list.Take((int)count))
        {
            string path = ReadDeviceName(item.Device);
            var (vid, pid) = HidIds.Parse(path);
            var info = ReadInfo(item.Device);
            string kind = info switch
            {
                { Type: 0 } => "souris",
                { Type: 1 } => "clavier",
                { UsagePage: 0x0C, Usage: 0x01 } => "télécommande / touches média (0x0C/0x01)",
                { UsagePage: 0x01, Usage: 0x80 } => "touches système (0x01/0x80)",
                { UsagePage: 0x01, Usage: 0x0D } => "boutons d'appareil portable (0x01/0x0D)",
                { UsagePage: 0x0B } i => $"téléphonie / mains libres (0x0B/0x{i.Usage:X2})",
                { UsagePage: 0x01, Usage: 0x04 or 0x05 or 0x08 } i => $"manette / joystick (0x01/0x{i.Usage:X2})",
                { } i => $"HID 0x{i.UsagePage:X2}/0x{i.Usage:X2}",
                null => "inconnu",
            };
            string name = info is { Type: Native.RIM_TYPEHID } ? ReadProductName(path) : "";
            // Le nom Windows (conteneur) en plus quand il diffère : c'est celui que l'utilisateur reconnaît.
            string? friendly = await ReadFriendlyNameAsync(path).ConfigureAwait(false);
            if (friendly is not null && !friendly.Equals(name, StringComparison.OrdinalIgnoreCase))
                name = name.Length > 0 ? $"{friendly} / {name}" : friendly;
            lines.Add($"{vid}:{pid}{(name.Length > 0 ? $" « {name} »" : "")} {kind}");
        }
        return lines;
    }
}
