namespace ShiftBridge.Platform.Trainer;

/// <summary>Résultat de la recherche mDNS d'un trainer Wi-Fi qui refuse la connexion.</summary>
public enum RelocateOutcome
{
    /// <summary>Pas encore de recherche, ou trainer connecté.</summary>
    None,
    /// <summary>Retrouvé à une autre adresse.</summary>
    Moved,
    /// <summary>Aucune annonce : trainer éteint, en veille ou hors du réseau.</summary>
    NotFound,
    /// <summary>Annoncé à la même adresse mais refuse : un autre appareil occupe probablement le trainer.</summary>
    SameAddress,
    /// <summary>Plusieurs trainers possibles : aucun n'est choisi.</summary>
    Ambiguous,
}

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
    private readonly Dictionary<RelocateOutcome, long> _lastReport = [];
    /// <summary>Intervalle minimal entre deux lignes de journal pour un même résultat de recherche.</summary>
    private const long ReportIntervalMs = 5 * 60_000;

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
    public RelocateOutcome LastOutcome { get; private set; }

    /// <summary>Le trainer a été retrouvé à une autre adresse (nouvelle adresse déjà dans Host et Port).</summary>
    public event Action<string, int>? Moved;
    public event Action<string>? Log;

    public async Task<ITrainerLink> ConnectAsync(CancellationToken ct)
    {
        try { return Succeeded(await _connect(Host, Port, ct)); }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            if (!await RelocateAsync(ct)) throw;
            return Succeeded(await _connect(Host, Port, ct));
        }
    }

    private ITrainerLink Succeeded(ITrainerLink link)
    {
        LastOutcome = RelocateOutcome.None;
        _lastReport.Clear(); // la prochaine coupure sera de nouveau expliquée
        return link;
    }

    private async Task<bool> RelocateAsync(CancellationToken ct)
    {
        // La recherche dure quelques secondes et sollicite le réseau : pas à chaque essai.
        long now = Environment.TickCount64;
        if (_lastBrowseTick is { } last && now - last < _browseInterval.TotalMilliseconds) return false;
        _lastBrowseTick = now;

        List<DiscoveredTrainer> seen, candidates;
        try
        {
            seen = await _browse().WaitAsync(ct);
            candidates = Candidates(seen, _name, _txt);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log?.Invoke($"Recherche du trainer impossible : {ex.Message}");
            return false; // c'est l'erreur de connexion qui est remontée
        }
        if (candidates.Count == 0)
        {
            var names = seen.Where(t => !IsOurs(t)).Select(t => t.Name).ToList();
            Report(RelocateOutcome.NotFound, "Trainer introuvable sur le réseau (éteint, en veille ou sur un autre réseau ?)" +
                                             (names.Count > 0 ? $" ; trainers vus : {string.Join(", ", names)}." : "."));
            return false;
        }
        if (candidates.Count > 1)
        {
            Report(RelocateOutcome.Ambiguous, "Plusieurs trainers possibles sur le réseau, aucun n'est choisi : " +
                                              string.Join(", ", candidates.Select(t => $"{t.Name} ({t.Host}:{t.Port})")) + ".");
            return false;
        }
        var found = candidates[0];
        if (found.Host == Host && found.Port == Port)
        {
            Report(RelocateOutcome.SameAddress, $"Le trainer est annoncé à {Host}:{Port} mais refuse la connexion : un autre appareil " +
                                                "y est probablement connecté (application du fabricant ou appli d'entraînement en Bluetooth).");
            return false;
        }

        Log?.Invoke($"Trainer retrouvé à {found.Host}:{found.Port} (ancienne adresse {Host}:{Port})");
        LastOutcome = RelocateOutcome.Moved;
        Host = found.Host; Port = found.Port;
        Moved?.Invoke(Host, Port);
        return true;
    }

    private void Report(RelocateOutcome outcome, string message)
    {
        LastOutcome = outcome;
        long now = Environment.TickCount64;
        if (_lastReport.TryGetValue(outcome, out var last) && now - last < ReportIntervalMs) return;
        _lastReport[outcome] = now;
        Log?.Invoke(message);
    }

    private static bool IsOurs(DiscoveredTrainer t) => t.Name.StartsWith("ShiftBridge", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] IdentityKeys = ["mac-address", "serial-number"];

    /// <summary>
    /// Retrouve NOTRE trainer parmi les annonces : même adresse MAC ou numéro de série, sinon même nom ; sans aucune identité
    /// connue (adresse saisie à la main), le seul trainer visible. Dans le doute (plusieurs candidats), rien.
    /// </summary>
    public static DiscoveredTrainer? Find(IEnumerable<DiscoveredTrainer> found, string? name, IReadOnlyDictionary<string, string>? txt) =>
        Candidates(found, name, txt) is [var only] ? only : null;

    private static List<DiscoveredTrainer> Candidates(IEnumerable<DiscoveredTrainer> found, string? name, IReadOnlyDictionary<string, string>? txt)
    {
        // On écarte nos propres annonces (OBC et proxy).
        var others = found.Where(t => !IsOurs(t)).ToList();
        bool identified = !string.IsNullOrWhiteSpace(name);

        foreach (var key in IdentityKeys)
        {
            if (txt is null || !txt.TryGetValue(key, out var known) || string.IsNullOrWhiteSpace(known)) continue;
            identified = true;
            var same = others.Where(t => t.Txt.TryGetValue(key, out var v) && string.Equals(v, known, StringComparison.OrdinalIgnoreCase)).ToList();
            if (same.Count == 1) return same;
            // Un identifiant différent désigne un autre appareil, même s'il porte le même nom.
            others.RemoveAll(t => t.Txt.TryGetValue(key, out var v) && !string.Equals(v, known, StringComparison.OrdinalIgnoreCase));
        }

        if (identified)
            others = [.. others.Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))];
        return others;
    }
}
