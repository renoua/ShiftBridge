using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Makaretu.Dns;

namespace ShiftBridge.Platform.Obc;

/// <summary>Annonce un service TCP sur le réseau local via mDNS (_openbikecontrol._tcp, _wahoo-fitness-tnp._tcp).</summary>
public sealed class MdnsAdvertiser : IMdnsAdvertiser
{
    private readonly object _gate = new();
    private MulticastService? _mdns;
    private ServiceDiscovery? _discovery;
    private ServiceProfile? _profile;
    // Dernière annonce demandée, rejouée quand le réseau change (nouvelle adresse DHCP, autre Wi-Fi, sortie de veille) : avant,
    // l'ancienne adresse restait annoncée et l'appli ne retrouvait plus ShiftBridge.
    private (string Instance, string Type, ushort Port, Dictionary<string, string> Txt, Action<string>? Log)? _last;
    private string _lastAddresses = "";
    private Timer? _networkDebounce;
    private bool _watching;

    /// <summary>
    /// Carte réseau principale : active, Ethernet ou Wi-Fi, de préférence celle qui a une passerelle IPv4 (donc celle réellement
    /// utilisée, pas une carte virtuelle Hyper-V / VPN), sinon une adresse IPv4. Android 10+ masque l'adresse MAC (vide ou
    /// 02:00:00:00:00:00) : elle n'est plus exigée, sans quoi le service était annoncé sur TOUTES les interfaces (données
    /// mobiles, IPv6 compris).
    /// </summary>
    internal static NetworkInterface? PrimaryNic()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && (n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
                                || n.Name.StartsWith("wlan", StringComparison.OrdinalIgnoreCase)))
                .ToList();
            return candidates.FirstOrDefault(n => HasIpv4(n) && HasIpv4Gateway(n))
                   ?? candidates.FirstOrDefault(HasIpv4)
                   ?? candidates.FirstOrDefault();
        }
        catch (Exception ex) when (IsUnavailable(ex)) { return null; }
    }

    private static bool HasIpv4(NetworkInterface n)
    {
        try { return n.GetIPProperties().UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork); }
        catch (Exception ex) when (IsUnavailable(ex)) { return false; }
    }

    // Android refuse la lecture des passerelles (PlatformNotSupportedException) : sans ce filet, le proxy trainer ne démarrait pas.
    private static bool HasIpv4Gateway(NetworkInterface n)
    {
        try
        {
            return n.GetIPProperties().GatewayAddresses
                .Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
        }
        catch (Exception ex) when (IsUnavailable(ex)) { return false; }
    }

    private static bool IsUnavailable(Exception ex) =>
        ex is PlatformNotSupportedException or NetworkInformationException or UnauthorizedAccessException;

    /// <param name="log">Diagnostic : sur quelle carte et quelles adresses le service est annoncé.</param>
    public void Advertise(string instanceName, string serviceType, ushort port, IDictionary<string, string> txt, Action<string>? log = null)
    {
        lock (_gate)
        {
            _last = (instanceName, serviceType, port, new Dictionary<string, string>(txt), log);
            AdvertiseCore(instanceName, serviceType, port, txt, log);
            if (!_watching)
            {
                _watching = true;
                try { NetworkChange.NetworkAddressChanged += OnNetworkChanged; }
                catch { _watching = false; /* non pris en charge sur cette plateforme : pas de réannonce automatique */ }
            }
        }
    }

    /// <summary>Le réseau a changé : on réannonce (après 3 s de calme) si l'adresse annoncée n'est plus la bonne.</summary>
    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            if (_last is null) return;
            _networkDebounce?.Dispose();
            _networkDebounce = new Timer(_ => ReadvertiseIfNeeded(), null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
        }
    }

    private void ReadvertiseIfNeeded()
    {
        try
        {
            lock (_gate)
            {
                if (_last is not { } a) return;
                if (CurrentAddresses() == _lastAddresses) return; // rien d'utile n'a changé
                a.Log?.Invoke("mDNS : le réseau a changé, nouvelle annonce.");
                AdvertiseCore(a.Instance, a.Type, a.Port, a.Txt, a.Log);
            }
        }
        catch { /* réseau en cours de bascule : la prochaine notification réessaiera */ }
    }

    private static string CurrentAddresses()
    {
        var nic = PrimaryNic();
        return nic is null ? "" : nic.Id + "|" + string.Join(",", nic.GetIPProperties().UnicastAddresses
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => u.Address.ToString()));
    }

    private void AdvertiseCore(string instanceName, string serviceType, ushort port, IDictionary<string, string> txt, Action<string>? log)
    {
        StopCore();
        _lastAddresses = CurrentAddresses();

        // Une seule carte et uniquement de l'IPv4 : annoncer toutes les cartes et toutes les adresses fait apparaître
        // plusieurs fois le même appareil dans les applis qui listent une entrée par adresse résolue.
        var nic = PrimaryNic();
        var addresses = nic?.GetIPProperties().UnicastAddresses
            .Select(u => u.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .ToList();

        _mdns = nic is null
            ? new MulticastService()
            : new MulticastService(all => all.Where(n => n.Id == nic.Id));
        if (nic is not null) _mdns.UseIpv6 = false;

        _profile = addresses is { Count: > 0 }
            ? new ServiceProfile(instanceName, serviceType, port, addresses)
            : new ServiceProfile(instanceName, serviceType, port);
        foreach (var (k, v) in txt) _profile.AddProperty(k, v);
        _discovery = new ServiceDiscovery(_mdns);
        _discovery.Advertise(_profile);
        _mdns.Start();
        _discovery.Announce(_profile);

        log?.Invoke($"mDNS : « {instanceName} » annoncé sur {nic?.Name ?? "toutes les cartes"}"
                    + (addresses is { Count: > 0 } ? $" ({string.Join(", ", addresses)})" : ""));
    }

    public void Stop()
    {
        lock (_gate)
        {
            _last = null;
            _networkDebounce?.Dispose();
            _networkDebounce = null;
            if (_watching) { NetworkChange.NetworkAddressChanged -= OnNetworkChanged; _watching = false; }
            StopCore();
        }
    }

    private void StopCore()
    {
        if (_discovery is not null && _profile is not null)
        {
            try { _discovery.Unadvertise(_profile); } catch { /* arrêt best-effort */ }
        }
        _discovery?.Dispose();
        _mdns?.Stop();
        _mdns?.Dispose();
        _discovery = null;
        _mdns = null;
        _profile = null;
    }

    public void Dispose() => Stop();
}
