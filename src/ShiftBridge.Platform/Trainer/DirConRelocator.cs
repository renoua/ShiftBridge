namespace ShiftBridge.Platform.Trainer;

/// <summary>
/// Connexion à un trainer Wi-Fi dont l'adresse peut changer : après un redémarrage de son module Wi-Fi, il peut revenir sur une
/// autre IP ou un autre port (l'ancienne adresse refuse alors la connexion indéfiniment). Quand la connexion échoue, on le
/// recherche par mDNS et on réessaie à sa nouvelle adresse.
/// </summary>
public sealed class DirConRelocator
{
    private readonly Func<string, int, CancellationToken, Task<ITrainerLink>> _connect;
    private readonly Func<Task<List<DiscoveredTrainer>>> _browse;
    private readonly string? _name;
    private readonly IReadOnlyDictionary<string, string>? _txt;
    private readonly TimeSpan _browseInterval;
    private long? _lastBrowseTick;

    public DirConRelocator(string host, int port, string? name, IReadOnlyDictionary<string, string>? txt,
        Func<string, int, CancellationToken, Task<ITrainerLink>> connect, Func<Task<List<DiscoveredTrainer>>> browse,
        TimeSpan? browseInterval = null)
    {
        Host = host; Port = port;
        _name = name; _txt = txt;
        _connect = connect; _browse = browse;
        _browseInterval = browseInterval ?? TimeSpan.FromSeconds(30);
    }

    public string Host { get; private set; }
    public int Port { get; private set; }

    /// <summary>Le trainer a été retrouvé à une autre adresse (nouvelle adresse déjà dans Host et Port).</summary>
    public event Action<string, int>? Moved;
    public event Action<string>? Log;

    public async Task<ITrainerLink> ConnectAsync(CancellationToken ct)
    {
        try { return await _connect(Host, Port, ct); }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            if (!await RelocateAsync(ct)) throw;
            return await _connect(Host, Port, ct);
        }
    }

    private async Task<bool> RelocateAsync(CancellationToken ct)
    {
        // La recherche dure quelques secondes et sollicite le réseau : pas à chaque essai.
        long now = Environment.TickCount64;
        if (_lastBrowseTick is { } last && now - last < _browseInterval.TotalMilliseconds) return false;
        _lastBrowseTick = now;

        DiscoveredTrainer? found;
        try { found = Find(await _browse().WaitAsync(ct), _name, _txt); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log?.Invoke($"Recherche du trainer impossible : {ex.Message}");
            return false; // c'est l'erreur de connexion qui est remontée
        }
        if (found is null || (found.Host == Host && found.Port == Port)) return false;

        Log?.Invoke($"Trainer retrouvé à {found.Host}:{found.Port} (ancienne adresse {Host}:{Port})");
        Host = found.Host; Port = found.Port;
        Moved?.Invoke(Host, Port);
        return true;
    }

    private static readonly string[] IdentityKeys = ["mac-address", "serial-number"];

    /// <summary>
    /// Retrouve NOTRE trainer parmi les annonces : même adresse MAC ou numéro de série, sinon même nom ; sans aucune identité
    /// connue (adresse saisie à la main), le seul trainer visible. Dans le doute (plusieurs candidats), rien.
    /// </summary>
    public static DiscoveredTrainer? Find(IEnumerable<DiscoveredTrainer> found, string? name, IReadOnlyDictionary<string, string>? txt)
    {
        // On écarte nos propres annonces (OBC et proxy).
        var others = found.Where(t => !t.Name.StartsWith("ShiftBridge", StringComparison.OrdinalIgnoreCase)).ToList();
        bool identified = !string.IsNullOrWhiteSpace(name);

        foreach (var key in IdentityKeys)
        {
            if (txt is null || !txt.TryGetValue(key, out var known) || string.IsNullOrWhiteSpace(known)) continue;
            identified = true;
            var same = others.Where(t => t.Txt.TryGetValue(key, out var v) && string.Equals(v, known, StringComparison.OrdinalIgnoreCase)).ToList();
            if (same.Count == 1) return same[0];
            // Un identifiant différent désigne un autre appareil, même s'il porte le même nom.
            others.RemoveAll(t => t.Txt.TryGetValue(key, out var v) && !string.Equals(v, known, StringComparison.OrdinalIgnoreCase));
        }

        if (identified)
            others = [.. others.Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))];
        return others.Count == 1 ? others[0] : null;
    }
}
