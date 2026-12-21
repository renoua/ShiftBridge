using ShiftBridge.Core;
using ShiftBridge.Core.Localization;
using System.Net;
using System.Net.Sockets;
using ShiftBridge.Core.DirCon;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Core.Zwift;
using ShiftBridge.Platform.Obc;
using ShiftBridge.Platform.Sensors;

namespace ShiftBridge.Platform.Trainer;

/// <summary>
/// Proxy de trainer « virtual shifting » : se présente à l'appli d'entraînement comme un trainer DirCon, relaie tout vers
/// le vrai trainer (quel que soit son transport : voir <see cref="ITrainerLink"/>) et ne réécrit que (1) la pente des
/// commandes de simulation FTMS et (2) la vitesse des mesures, selon le rapport virtuel courant. C'est le principe de
/// BikeControl (« BikeControl sets a slope »).
///
/// Le Control Point passe par un <see cref="ControlPointArbiter"/> (une commande en vol, réponse routée à son émetteur)
/// et l'état demandé par l'appli est suivi par un <see cref="FtmsControlTracker"/> (pas de ré-application hors simulation,
/// rejeu après reconnexion).
/// </summary>
public sealed class DirConTrainerProxy : IAsyncDisposable
{
    public const int PreferredPort = 36880;

    private readonly ITrainerLink _upstream;
    private readonly VirtualShiftingModel _model;
    private readonly IReadOnlyDictionary<string, string>? _txtTemplate;
    private readonly string _name;
    private readonly GattRelayPolicy _policy;
    private readonly IMdnsAdvertiser _mdns;
    private readonly List<Client> _clients = [];
    private readonly object _lock = new();
    private readonly object _state = new(); // protège _lastSpeedMs, _appSim, _speedWarned, _readCache
    private readonly Dictionary<Guid, List<(Guid Uuid, byte Props)>> _tree = [];
    private readonly Dictionary<Guid, byte[]> _readCache = [];
    private readonly FtmsControlTracker _tracker = new();
    private ControlPointArbiter? _arbiter;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    private RealRatioDetector? _detector; // non nul pendant une mesure du braquet réel
    private SimulationParams? _appSim; // dernière simulation DEMANDÉE PAR L'APPLI (avant réécriture)
    private double _lastSpeedMs;
    private bool _noSpeedWarned;
    private long _lastLogTick;

    private readonly string _trainerLabel;
    private readonly string _transportLabel;
    private volatile bool _firstSampleLogged;

    // ---------- FE-C (Tacx sans FTMS) ----------
    // Protégés par _state. La dernière page 0x33 de l'appli (avant réécriture) est réappliquée à chaque changement de rapport.
    private byte[]? _fecAppTrack;
    private byte _fecLastTarget;            // dernière page de mode (0x30, 0x31 ou 0x33) envoyée par l'appli
    private byte[]? _fecUserConfig;         // page 0x37 : rejouée après une reconnexion
    private byte[]? _fecModeMessage;        // dernier message de mode : rejoué après une reconnexion
    private double _fecCw = FecCodec.DefaultCw;
    private int? _fecCadence;
    private long _lastSpeedTick;
    private readonly SemaphoreSlim _fecWriteGate = new(1, 1); // une écriture FE-C à la fois (appli et proxy)

    /// <summary>Protocole de pilotage du trainer, connu après <see cref="StartAsync"/>.</summary>
    public TrainerControl Control { get; private set; } = TrainerControl.Ftms;

    public DirConTrainerProxy(ITrainerLink upstream, VirtualShiftingModel model,
        IReadOnlyDictionary<string, string>? txtTemplate = null, string name = "ShiftBridge Trainer",
        GattRelayPolicy? policy = null, string trainerLabel = "Trainer", string transportLabel = "?", IMdnsAdvertiser? mdns = null)
    {
        _mdns = mdns ?? new MdnsAdvertiser();
        _upstream = upstream;
        _model = model;
        _txtTemplate = txtTemplate;
        _name = name;
        _policy = policy ?? new GattRelayPolicy(full: true); // DirCon : relais complet, comportement validé sur KICKR
        _trainerLabel = trainerLabel;
        _transportLabel = transportLabel;
    }

    /// <summary>Faux : relais pur, sans aucune modification (utile pour comparer avec/sans virtual shifting).</summary>
    public bool Enabled { get => _enabled; set => _enabled = value; }

    /// <summary>Rapport de compatibilité du trainer (services, capacités, pilotage), établi au démarrage : repris par le rapport de diagnostic.</summary>
    public string? CompatibilityReport { get; private set; }
    /// <summary>Services du trainer non présentés à l'appli (UUID courts).</summary>
    public IReadOnlyList<string> SkippedServices { get; private set; } = [];
    /// <summary>Le trainer expose le service de virtual shifting de Zwift (qu'il soit utilisé ou non).</summary>
    public bool OffersZwiftShifting { get; private set; }
    private volatile bool _enabled = true; // lu sur les fils des notifications et de l'appli, écrit par l'interface

    /// <summary>
    /// Mode natif Zwift : si le trainer expose le service Zwift et répond au handshake, c'est LUI qui applique le rapport
    /// (commandes natives) ; sinon, ou en cas d'échec, repli sur la mise à l'échelle FTMS.
    /// </summary>
    public bool NativeZwiftMode { get => _nativeZwiftMode; set => _nativeZwiftMode = value; }
    private volatile bool _nativeZwiftMode = true;
    public double RiderWeightKg { get; set; } = 75;
    public double BikeWeightKg { get; set; } = 9;
    public bool NativeActive => _native is { IsActive: true };

    /// <summary>Nouveaux poids : retenus pour la prochaine ouverture du canal natif et, s'il est actif, envoyés aussitôt au trainer.</summary>
    public async Task ApplyWeightsAsync(double riderKg, double bikeKg)
    {
        RiderWeightKg = riderKg;
        BikeWeightKg = bikeKg;
        if (_native is { IsActive: true } native) await native.SendWeightsAsync(riderKg, bikeKg);
    }
    public event Action? NativeStateChanged;

    private volatile ZwiftTrainerChannel? _native;
    /// <summary>
    /// Une transition du canal natif à la fois (activation, désactivation, réouverture après reconnexion, arrêt du proxy) :
    /// sans cela, une réouverture pouvait rattacher à la liaison un canal en cours de libération.
    /// </summary>
    private readonly SemaphoreSlim _nativeGate = new(1, 1);
    private bool _nonSimTargetActive;   // la dernière cible de l'appli n'est pas une simulation (ERG…)
    private long _lastNativeLogTick;
    private double _lastLoggedGrade = double.NaN, _lastLoggedRatio;
    private const long NativeLogReminderMs = 5 * 60_000;
    /// <summary>Une pente a été envoyée hors canal natif pendant que celui-ci attendait d'être rouvert : à neutraliser.</summary>
    private volatile bool _slopeWhileNativeDown;
    public int Port { get; private set; }
    public bool HasClient { get { lock (_lock) return _clients.Count > 0; } }
    public double LastSpeedMs { get { lock (_state) return _lastSpeedMs; } }
    private int? _lastPowerW;
    private double? _lastCadenceRpm;
    private long _lastPowerTick, _lastCadenceTick;
    private int _packetsWithoutSpeed;
    private bool _cadenceFromFragment;
    /// <summary>Durée pendant laquelle une mesure absente des notifications suivantes reste valable (trames « More Data »).</summary>
    private const long FieldFreshMs = 3000;
    /// <summary>Paquets d'affilée sans vitesse avant d'avertir (un trainer qui fragmente ses mesures en envoie un sur deux).</summary>
    private const int PacketsBeforeNoSpeedWarning = 10;
    /// <summary>Dernière puissance (W) et cadence (tr/min) mesurées par le trainer (null si absentes depuis 3 s) : affichées dans la superposition.</summary>
    public int? LastPowerW { get { lock (_state) return Environment.TickCount64 - _lastPowerTick <= FieldFreshMs ? _lastPowerW : null; } }
    public double? LastCadenceRpm { get { lock (_state) return Environment.TickCount64 - _lastCadenceTick <= FieldFreshMs ? _lastCadenceRpm : null; } }
    public FtmsFeatures? Features { get; private set; }

    /// <summary>
    /// Capteur cardio externe à republier à l'appli (service 0x180D synthétique) ; à fixer avant <see cref="StartAsync"/>.
    /// Il remplace le service cardio éventuel du trainer. Son cycle de vie reste à l'appelant.
    /// </summary>
    public HeartRateSource? HeartRate { get; set; }
    private bool _hrInjected;
    public int? LastHeartRateBpm => HeartRate?.LastBpm;

    public event Action<string>? Log;
    public event Action? ClientsChanged;
    /// <summary>Réponse du trainer à une commande qu'aucun de nos clients n'a émise : un autre client écrit sur le trainer.</summary>
    public event Action? ForeignControlDetected;

    public async Task StartAsync(CancellationToken ct = default)
    {
        // 1) Copie (filtrée) de l'arbre de services du vrai trainer et abonnement à ses notifications.
        // Sans FTMS, le canal FE-C (Tacx) est le seul moyen de piloter la résistance : il est alors relayé, et réécrit.
        var upstreamServices = await _upstream.DiscoverServicesAsync();
        bool hasFtms = upstreamServices.Contains(FtmsCodec.FitnessMachineService);
        List<Guid> skipped = [];
        foreach (var svc in upstreamServices)
        {
            bool fecFallback = !hasFtms && svc == FecCodec.Service;
            if (!fecFallback && !_policy.ShouldRelayService(svc)) { skipped.Add(svc); continue; }
            var chars = (await _upstream.DiscoverCharacteristicsAsync(svc))
                .Where(c => fecFallback || _policy.ShouldRelayCharacteristic(svc, c.Uuid)).ToList();
            if (chars.Count > 0) _tree[svc] = chars;
        }
        Control = TrainerReport.DetectControl(_tree);

        // Cardio externe : le service du capteur remplace celui du trainer (rien n'est lu ni abonné côté trainer).
        if (HeartRate is { } hr)
        {
            _tree.Remove(HeartRateCodec.Service);
            _tree[HeartRateCodec.Service] =
            [
                (HeartRateCodec.Measurement, DirConProps.Notify),
                (HeartRateCodec.SensorLocation, DirConProps.Read),
            ];
            _hrInjected = true;
            hr.Measurement += OnHeartRateMeasurement;
            Log?.Invoke($"Cardio : capteur « {hr.Name} » republié à l'appli (service 0x180D).");
        }

        _upstream.Notification += OnUpstreamNotification;
        foreach (var (uuid, props) in _tree.Where(kv => kv.Key != HeartRateCodec.Service || !_hrInjected).SelectMany(kv => kv.Value))
            if ((props & (DirConProps.Notify | DirConProps.Indicate)) != 0)
            {
                try { await _upstream.EnableNotificationsAsync(uuid); }
                catch (Exception ex) { Log?.Invoke($"Abonnement trainer {uuid} impossible : {ex.Message}"); }
            }
        Log?.Invoke($"Trainer relayé : {_tree.Count} service(s), {_tree.Values.Sum(c => c.Count)} caractéristique(s)");

        // 2) Capacités du trainer : avertir si la simulation n'est pas déclarée (le virtual shifting en dépend).
        await ReadFeaturesAsync();
        SkippedServices = [.. skipped.Select(s => TrainerReport.ShortUuid(s))];
        OffersZwiftShifting = upstreamServices.Any(ZwiftTrainerCodec.IsZwiftService);
        CompatibilityReport = TrainerReport.Build(_trainerLabel, _transportLabel, _tree, Features, skipped, Control);
        Log?.Invoke(CompatibilityReport);
        if (SynthFtms)
        {
            await ReadProbeAsync();
            AddSyntheticFtms();
        }
        // L'arbre ne change plus à partir d'ici : l'appli interroge ces caractéristiques plusieurs fois par seconde.
        _known = [.. _tree.Values.SelectMany(c => c).Select(c => c.Uuid)];
        if (Control == TrainerControl.None)
            Log?.Invoke("ATTENTION : ce trainer n'expose ni FTMS ni FE-C : ShiftBridge ne peut pas régler sa résistance. " +
                        "Le virtual shifting est inopérant ; les vitesses sont laissées à l'appli. Connectez l'appli directement au trainer.");

        // 3) Arbitre du Control Point.
        // Écriture abandonnée (son échec restant observé) à l'arrêt : la boucle de l'arbitre se termine sans attendre la liaison.
        _arbiter = new ControlPointArbiter((cp, ct) => _upstream.WriteAsync(FtmsCodec.ControlPoint, cp).WaitObservedAsync(ct));
        _arbiter.ResponseForApp += ForwardControlResponse;
        _arbiter.ForeignResponse += _ => { Log?.Invoke("Réponse du trainer à une commande inconnue : une autre appli pilote-t-elle ce trainer ?"); ForeignControlDetected?.Invoke(); };
        _arbiter.Timeout += op => Log?.Invoke($"Le trainer n'a pas répondu à la commande 0x{op:X2}");
        _arbiter.Log += m => Log?.Invoke(m);
        _arbiter.ResponseLatency += ms => Latency.Add("FTMS", ms);

        if (_upstream is IReconnectingLink rl)
        {
            rl.Dropped += OnUpstreamDropped;
            rl.Reconnected += OnUpstreamReconnected;
        }

        // Mode natif Zwift : tenté avant d'ouvrir le serveur ; en cas d'échec, rien n'a été modifié côté résistance.
        await TryStartNativeAsync();

        // 4) Serveur DirCon pour l'appli d'entraînement.
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        for (int port = PreferredPort; port < PreferredPort + 20; port++)
        {
            try { _listener = TcpAccept.Listen(port); Port = port; break; }
            catch (SocketException) { _listener = null; }
        }
        if (_listener is null) throw new IOException(Strings.Err_NoFreePortProxy);

        var (mac, serial) = DirConServer.NicIdentity(variant: 1);
        var txt = new Dictionary<string, string>(_txtTemplate ?? new Dictionary<string, string>());
        txt["mac-address"] = mac;
        txt["serial-number"] = serial;
        txt["ble-service-uuids"] = AdvertisedServiceList(txt.GetValueOrDefault("ble-service-uuids"), _tree.Keys);
        try { _mdns.Advertise($"{_name} {serial[^4..]}", "_wahoo-fitness-tnp._tcp", (ushort)Port, txt, m => Log?.Invoke(m)); }
        catch (Exception ex) { Log?.Invoke($"mDNS indisponible : {ex.Message}"); }

        Log?.Invoke($"Proxy trainer en écoute sur le port {Port}");
        _ = AcceptLoopAsync(_cts.Token);
        _ = LatencyReportLoopAsync(_cts.Token);
    }

    /// <summary>
    /// Trainer sans FTMS piloté en FE-C : l'appli reçoit en plus un service FTMS de synthèse, traduit dans les deux sens
    /// (voir <see cref="FecFtmsBridge"/>). Le canal FE-C reste relayé.
    /// </summary>
    private bool SynthFtms => Control == TrainerControl.FeC;

    private void AddSyntheticFtms()
    {
        // En tête de liste : c'est le service que l'appli cherche.
        var relayed = _tree.Where(kv => kv.Key != FtmsCodec.FitnessMachineService).ToList();
        _tree.Clear();
        _tree[FtmsCodec.FitnessMachineService] = FecFtmsBridge.Characteristics();
        foreach (var (svc, chars) in relayed) _tree[svc] = chars;
        Features = FtmsFeatures.TryParse(FecFtmsBridge.ReadValue(FtmsCodec.FitnessMachineFeature), out var f) ? f : null;
        Log?.Invoke("FTMS de synthèse présenté à l'appli (traduit en FE-C).");
    }

    /// <summary>Mesures de latence (natif : envoi → confirmation ; FTMS : commande → réponse), résumées dans le journal.</summary>
    public LatencyTracker Latency { get; } = new();
    /// <summary>Journalise en hexadécimal les requêtes de l'appli et les réponses du proxy (option « trames détaillées »).</summary>
    public bool LogWire { get; set; }
    /// <summary>Flux de mesures (watts, vitesse, cadence) relayé à l'appli : nombre, plus long silence, dernière puissance.</summary>
    public BikeDataMonitor BikeData { get; } = new();
    public TimeSpan LatencyReportInterval { get; set; } = TimeSpan.FromSeconds(30);

    private async Task LatencyReportLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(LatencyReportInterval, ct);
                if (Latency.TakeSummary() is { } line) Log?.Invoke(line);
                // Liaison coupée : elle le journalise elle-même, inutile de répéter qu'aucune mesure n'arrive.
                if (_upstream.IsConnected && BikeData.TakeSummary(Environment.TickCount64, verbose: LogWire) is { } flow) Log?.Invoke(flow);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Trainer FE-C : aucune lecture n'a lieu au démarrage, le chien de garde de la liaison n'aurait donc rien à sonder quand le
    /// trainer se tait (veille) et couperait la liaison toutes les 12 s. On lit une fois une caractéristique (fabricant de
    /// préférence).
    /// </summary>
    private async Task ReadProbeAsync()
    {
        var manufacturer = FtmsCodec.BaseUuid(0x2A29);
        var readable = _tree.Values.SelectMany(c => c)
            .Where(c => (c.Props & DirConProps.Read) != 0 && !IsInjected(c.Uuid))
            .Select(c => c.Uuid)
            .OrderByDescending(u => u == manufacturer)
            .Take(3);
        foreach (var uuid in readable)
        {
            try
            {
                var data = await _upstream.ReadAsync(uuid);
                lock (_state) _readCache[uuid] = data;
                return;
            }
            catch (Exception ex) { Log?.Invoke($"Lecture de {uuid} impossible : {ex.Message}"); }
        }
    }

    private async Task ReadFeaturesAsync()
    {
        if (!_tree.Values.Any(c => c.Any(x => x.Uuid == FtmsCodec.FitnessMachineFeature))) return;
        try
        {
            var data = await _upstream.ReadAsync(FtmsCodec.FitnessMachineFeature);
            lock (_state) _readCache[FtmsCodec.FitnessMachineFeature] = data;
            if (FtmsFeatures.TryParse(data, out var f))
            {
                Features = f;
                Log?.Invoke($"Fonctions du trainer (FTMS) : {f.Describe()}");
                if (!f.SupportsIndoorBikeSimulation)
                    Log?.Invoke("ATTENTION : ce trainer ne déclare pas la simulation de vélo d'intérieur (0x11) : le virtual shifting risque de ne pas fonctionner.");
            }
        }
        catch (Exception ex) { Log?.Invoke($"Lecture des fonctions FTMS impossible : {ex.Message}"); }
    }

    /// <summary>
    /// Valeur TXT « ble-service-uuids » annoncée à l'appli. Avec le modèle du vrai trainer (DirCon), on garde sa liste et sa
    /// présentation, mais sans les services que le proxy ne relaie pas (le service Zwift, toujours retiré) : l'appli n'en
    /// cherchera pas un que la découverte ne renvoie pas. Le service cardio republié est ajouté s'il manque. Sans modèle, la
    /// liste est construite d'après l'arbre relayé, en se limitant aux UUID courts si elle dépasserait une chaîne TXT (255 octets).
    /// </summary>
    internal static string AdvertisedServiceList(string? template, IEnumerable<Guid> relayed)
    {
        var services = relayed.ToHashSet();
        if (!string.IsNullOrWhiteSpace(template))
        {
            var kept = template.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(item => TrainerReport.TryParseUuid(item) is not { } g || services.Contains(g)).ToList();
            if (services.Contains(HeartRateCodec.Service) && !kept.Any(i => TrainerReport.TryParseUuid(i) == HeartRateCodec.Service))
                kept.Add("0x180D");
            if (services.Contains(FtmsCodec.FitnessMachineService) && !kept.Any(i => TrainerReport.TryParseUuid(i) == FtmsCodec.FitnessMachineService))
                kept.Insert(0, "0x1826"); // FTMS de synthèse
            return string.Join(",", kept);
        }
        var all = string.Join(",", services.Select(g => TrainerReport.ShortUuid(g, upper: false)));
        return all.Length <= 250 ? all
            : string.Join(",", services.Select(g => TrainerReport.ShortUuid(g, upper: false)).Where(s => s.StartsWith("0x", StringComparison.Ordinal)));
    }

    /// <summary>Caractéristique de contrôle propriétaire Wahoo (service 0x1818 des KICKR) : simulation, ERG, pente.</summary>
    internal static readonly Guid WahooTrainerControl = new("a026e005-0a7d-4ab3-97fa-f1500f9feb8b");
    private int _bypassWarned;

    /// <summary>
    /// L'appli pilote le trainer par un canal que le proxy relaie sans le réécrire (Wahoo propriétaire) : le virtual shifting
    /// est contourné. Signalé une fois, pour expliquer « les vitesses ne changent rien ».
    /// </summary>
    private void WarnIfBypassingShifting(Guid ch)
    {
        if (!Enabled || NativeActive) return;
        if (ch != WahooTrainerControl || Interlocked.Exchange(ref _bypassWarned, 1) != 0) return;
        Log?.Invoke("ATTENTION : l'appli pilote le trainer par le canal Wahoo propriétaire, " +
                    "que ShiftBridge relaie sans le modifier : le virtual shifting est sans effet. Dans l'appli, choisissez le " +
                    "contrôle FTMS du trainer, ou désactivez le relais complet (page Trainer, options avancées).");
    }

    private void OnUpstreamDropped() => Log?.Invoke("Trainer déconnecté, reconnexion en cours…");

    // ---------- Mesure du braquet réel ----------

    /// <summary>Circonférence de roue (m) supposée par la mesure du rapport réel.</summary>
    public double WheelCircumferenceM { get; set; } = 2.105;

    /// <summary>
    /// Mesure le rapport réel (plateau ÷ pignon) d'après la vitesse et la cadence que le trainer rapporte. L'utilisateur doit
    /// pédaler à cadence régulière (60–110 tr/min) sur le braquet réel. Retourne dès que la mesure est stable, ou au délai.
    /// </summary>
    public async Task<RatioMeasurement> MeasureRealRatioAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var detector = new RealRatioDetector(WheelCircumferenceM);
        lock (_state) _detector = detector;
        try
        {
            long end = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
            while (Environment.TickCount64 < end)
            {
                await Task.Delay(200, ct);
                if (detector.TryGetResult(out var ratio, out var samples, out var spread))
                    return RatioMeasurement.Ok(ratio, samples, spread);
            }
            return RatioMeasurement.Failure(ExplainFailure(detector));
        }
        finally
        {
            lock (_state) { if (ReferenceEquals(_detector, detector)) _detector = null; }
        }
    }

    private static string ExplainFailure(RealRatioDetector d)
    {
        if (d.TotalSamples == 0) return Strings.Measure_NoData;
        if (!d.SawCadence) return Strings.Measure_NoCadence;
        if (d.AcceptedSamples == 0)
            return Loc.Fmt(Strings.Measure_OutOfRange, RealRatioDetector.MinRpm, RealRatioDetector.MaxRpm, d.LastRpm);
        if (d.AcceptedSamples < RealRatioDetector.MinAccepted) return Strings.Measure_TooShort;
        return Loc.Fmt(Strings.Measure_Irregular, d.CurrentSpread);
    }

    // ---------- Gear changes ----------

    /// <summary>
    /// À appeler après un changement de rapport. Ne touche au trainer QUE si la dernière cible de l'appli est une simulation
    /// (en ERG, le rapport est sans effet). Les ré-applications sont fusionnées et espacées par l'arbitre.
    /// </summary>
    public Task ReapplyAsync()
    {
        // Liaison coupée : rien à envoyer, la reconnexion rejoue la simulation avec le rapport du moment.
        if (!Enabled || !_upstream.IsConnected) return Task.CompletedTask;

        // Mode natif : le trainer applique le rapport. On lui envoie le nouveau rapport de la table, même sans simulation en cours
        // (il le retient pour la suite) ; la résistance suit sans toucher à la commande FTMS de l'appli.
        if (_native is { IsActive: true } native)
        {
            _ = native.SendGearAsync(CurrentRatio());
            return Task.CompletedTask;
        }

        if (AppDrivesFec) return ReapplyFecAsync();
        if (_arbiter is null || !_tracker.CanReapplySimulation) return Task.CompletedTask;
        var sim = _tracker.LastTarget;
        if (sim is not null) _arbiter.SubmitFromProxy(Adjust(sim));
        return Task.CompletedTask;
    }

    // ---------- FE-C ----------

    /// <summary>La résistance est demandée en FE-C : trainer sans FTMS, ou appli qui écrit des pages FE-C à un trainer FTMS.</summary>
    private bool AppDrivesFec
    {
        get
        {
            if (Control == TrainerControl.FeC) return true;
            lock (_state) return _fecLastTarget != 0;
        }
    }

    /// <summary>Page 0x33 à envoyer au trainer pour le rapport courant (pente seule : la norme FE-C met la traînée ailleurs).</summary>
    private byte[] AdjustFec(byte[] track)
    {
        if (_native is not null) _slopeWhileNativeDown = true;
        if (!TryBuildFecSimulation(track, out var sim)) return track;
        short grade = sim.GradeRaw;
        double speed;
        lock (_state) { speed = _lastSpeedMs; _speedAtLastAdjust = speed; _lastAdjustTick = Environment.TickCount64; }
        short adjusted = _model.AdjustGrade(sim, speed);
        if (adjusted == grade) return track;

        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastLogTick) > 1000)
        {
            Interlocked.Exchange(ref _lastLogTick, now);
            Log?.Invoke($"Virtual shifting (FE-C) : rapport {_model.Gear} (×{_model.Factor:0.00}) pente {grade * 0.01:0.0} % → {adjusted * 0.01:0.0} %");
        }
        return FecCodec.WithGrade(track, adjusted);
    }

    /// <summary>Simulation demandée par une page 0x33 (la traînée vient de la dernière page 0x32).</summary>
    private bool TryBuildFecSimulation(byte[] track, out SimulationParams sim)
    {
        sim = default;
        if (!FecCodec.TryParseTrack(track, out short grade, out double crr)) return false;
        double cw; lock (_state) cw = _fecCw;
        sim = new SimulationParams(0, grade,
            (byte)Math.Clamp(Math.Round(crr / 0.0001), 0, 255), (byte)Math.Clamp(Math.Round(cw / 0.01), 0, 255));
        return true;
    }

    private async Task WriteFecAsync(byte[] value)
    {
        await _fecWriteGate.WaitAsync();
        try { await _upstream.WriteAsync(FecCodec.Tx, value); }
        finally { _fecWriteGate.Release(); }
    }

    private int _fecReapplyQueued;

    /// <summary>
    /// Changement de rapport : la dernière simulation de l'appli, réajustée. Rien en ERG ou en résistance fixe. Une rafale de
    /// changements ne met en file qu'une seule écriture, calculée au moment de l'envoi avec le DERNIER rapport.
    /// </summary>
    private async Task ReapplyFecAsync()
    {
        if (Interlocked.Exchange(ref _fecReapplyQueued, 1) == 1) return; // une ré-application attend déjà : elle prendra ce rapport
        await _fecWriteGate.WaitAsync();
        try
        {
            Interlocked.Exchange(ref _fecReapplyQueued, 0);
            byte[]? track; byte target;
            lock (_state) { track = _fecAppTrack; target = _fecLastTarget; }
            if (track is null || target != FecCodec.PageTrackResistance || !_upstream.IsConnected) return;
            await _upstream.WriteAsync(FecCodec.Tx, AdjustFec(track));
        }
        catch (Exception ex) { Log?.Invoke($"Virtual shifting (FE-C) : envoi au trainer impossible ({ex.Message})"); }
        finally { _fecWriteGate.Release(); }
    }

    private int _fecNativeLogged;

    /// <summary>
    /// Écriture de l'appli sur FEC3 : mémorise l'état demandé et relaie. Hors natif, la pente des pages 0x33 est réécrite ;
    /// en natif, elle passe par le canal Zwift (écrite en FE-C, elle piloterait le trainer sans le rapport).
    /// </summary>
    private async Task<DirConPacket> HandleFecWriteAsync(DirConPacket p, Guid ch, byte[] value)
    {
        byte[] toTrainer = value;
        if (FecCodec.TrySplit(value, out var messages))
        {
            var output = new List<byte>(value.Length);
            foreach (var m in messages)
            {
                byte page = FecCodec.Page(m);
                if (LogWire) Log?.Invoke($"Appli → trainer : {FecCodec.Describe(m)}");
                byte previousTarget; lock (_state) previousTarget = _fecLastTarget;
                RecordAppFec(m);
                SimulationParams sim = default;
                bool isTrack = page == FecCodec.PageTrackResistance && TryBuildFecSimulation(m, out sim);
                if (isTrack) lock (_state) _appSim = sim; // rejouée par le canal natif, même reçue pendant une coupure

                if (Enabled && _native is { IsActive: true } native && _upstream.IsConnected)
                {
                    if (isTrack)
                    {
                        bool leavingErg = previousTarget is FecCodec.PageBasicResistance or FecCodec.PageTargetPower;
                        try
                        {
                            // Sortie d'ERG : une pente neutre fait quitter le mode puissance cible.
                            if (leavingErg) await WriteFecAsync(FecCodec.WithGrade(m, 0));
                        }
                        catch (Exception) { return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.WriteFailed); }
                        if (await native.SendSimulationAsync(sim))
                        {
                            if (Interlocked.Exchange(ref _fecNativeLogged, 1) == 0)
                                Log?.Invoke("L'appli envoie la pente en FE-C : transmise au trainer par le canal natif Zwift.");
                            LogNativeSimulation(sim);
                            continue;
                        }
                        // Canal natif en échec : la pente part en FE-C, réécrite ci-dessous.
                    }
                    else if (FecCodec.IsTargetPage(page)) native.SetSimulationActive(false); // ERG : plus de maintien
                }
                output.AddRange(Enabled && !NativeActive && page == FecCodec.PageTrackResistance ? AdjustFec(m) : m);
            }
            if (output.Count == 0) return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch);
            toTrainer = [.. output];
        }

        if (!_upstream.IsConnected) return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch); // rejoué à la reconnexion
        try { await WriteFecAsync(toTrainer); }
        catch (Exception) { return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.WriteFailed); }
        return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch);
    }

    /// <summary>État demandé par l'appli (avant réécriture) : sert à la ré-application et au rejeu.</summary>
    private void RecordAppFec(byte[] m)
    {
        byte page = FecCodec.Page(m);
        lock (_state)
        {
            if (FecCodec.IsTargetPage(page)) { _fecLastTarget = page; _fecModeMessage = m; }
            if (page == FecCodec.PageTrackResistance) _fecAppTrack = m;
            else if (page == FecCodec.PageUserConfiguration)
            {
                _fecUserConfig = m;
                // La masse que l'appli simule (cycliste + vélo) fait foi pour la correction de pente.
                if (FecCodec.TryParseUserConfig(m, out var riderKg, out var bikeKg) && riderKg is { } r)
                    _model.TotalMassKg = Math.Clamp(r + (bikeKg ?? BikeWeightKg), 30, 250);
            }
            else if (page == FecCodec.PageWindResistance && FecCodec.TryParseWindCw(m, out var cw)) _fecCw = cw;
        }
    }

    /// <summary>
    /// Commande FTMS de l'appli quand le service est de synthèse : traduite en FE-C (le trainer n'a pas de Control Point,
    /// l'arbitre n'intervient pas). En mode natif, la simulation passe par le canal Zwift, comme avec un trainer FTMS.
    /// </summary>
    private async Task<DirConPacket> HandleSyntheticControlPointAsync(Client client, DirConPacket p, Guid ch, byte[] value)
    {
        _tracker.OnAppCommand(value);
        bool isSim = FtmsCodec.TryParseSimulation(value, out var appSim);
        bool wasNonSimTarget;
        lock (_state)
        {
            if (isSim) _appSim = appSim;
            wasNonSimTarget = _nonSimTargetActive;
            if (FtmsCodec.IsTargetCommand(value[0])) _nonSimTargetActive = !isSim;
        }
        if (LogWire) Log?.Invoke($"Appli → proxy (FTMS) : {Convert.ToHexString(value)}");

        client.BeginAck(); // l'indication ne doit pas dépasser notre acquittement
        var (messages, result) = FecFtmsBridge.TranslateControlPoint(value);
        foreach (var m in messages) RecordAppFec(m);

        if (messages.Count > 0 && _upstream.IsConnected) // sinon rejoué à la reconnexion
        {
            try { await SendTranslatedAsync(messages, isSim, appSim, wasNonSimTarget); }
            catch (Exception ex)
            {
                Log?.Invoke($"FE-C : commande de l'appli non transmise au trainer ({ex.Message})");
                return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.WriteFailed);
            }
        }

        ForwardControlResponse([FtmsCodec.OpResponse, value[0], result]);
        return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch);
    }

    private async Task SendTranslatedAsync(List<byte[]> messages, bool isSim, SimulationParams appSim, bool wasNonSimTarget)
    {
        if (_native is { IsActive: true } native)
        {
            if (isSim && Enabled)
            {
                // Sortie d'ERG : une simulation neutre fait quitter le mode puissance cible.
                if (wasNonSimTarget) await WriteFecAsync(FecCodec.WithGrade(messages[^1], 0));
                if (await native.SendSimulationAsync(appSim)) { LogNativeSimulation(appSim); return; }
                // Canal natif en échec : on retombe sur le FE-C ci-dessous.
            }
            else if (!isSim) native.SetSimulationActive(false); // ERG : plus de maintien
        }

        foreach (var m in messages)
            await WriteFecAsync(Enabled && !NativeActive && FecCodec.Page(m) == FecCodec.PageTrackResistance ? AdjustFec(m) : m);
    }

    /// <summary>Indoor Bike Data de synthèse, d'après les dernières mesures FE-C encore fraîches.</summary>
    private void SendSyntheticBikeData(List<Client> targets)
    {
        double speed; double? cadence; int? power;
        long now = Environment.TickCount64;
        lock (_state)
        {
            speed = now - _lastSpeedTick <= FieldFreshMs ? _lastSpeedMs : 0;
            cadence = now - _lastCadenceTick <= FieldFreshMs ? _lastCadenceRpm : null;
            power = now - _lastPowerTick <= FieldFreshMs ? _lastPowerW : null;
        }
        if (Enabled && !NativeActive) speed *= _model.Factor; // vitesse virtuelle
        var data = FecFtmsBridge.BuildIndoorBikeData(speed, cadence, power);
        var packet = DirConPacket.NotificationPacket(FtmsCodec.IndoorBikeData, data).Encode();
        foreach (var c in targets) _ = c.SendAsync(packet);
    }

    /// <summary>Notification FEC2 : mesures (vitesse, cadence, puissance) lues, vitesse remplacée par la vitesse virtuelle.</summary>
    private byte[] OnFecNotification(byte[] value, bool relayed)
    {
        if (!FecCodec.TrySplit(value, out var messages)) return value;
        bool changed = false;
        for (int i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            if (FecCodec.TryGetTrainerData(m, out var cadence, out var power))
            {
                long tick = Environment.TickCount64;
                BikeData.Add(tick, power, relayed);
                lock (_state)
                {
                    _lastPowerW = power; _lastCadenceRpm = cadence; _fecCadence = cadence;
                    _lastPowerTick = _lastCadenceTick = tick;
                }
            }
            else if (FecCodec.TryGetSpeedMs(m, out var v))
            {
                if (!_firstSampleLogged) { _firstSampleLogged = true; Log?.Invoke($"Premier échantillon FE-C : {Convert.ToHexString(m)} (vitesse {v * 3.6:0.0} km/h)"); }
                RealRatioDetector? detector; int? rpm;
                lock (_state) { _lastSpeedMs = v; _lastSpeedTick = Environment.TickCount64; detector = _detector; rpm = _fecCadence; }
                detector?.AddSample(v, rpm ?? 0);
                RefreshForSpeedChange(v, Environment.TickCount64);
                if (Enabled && !NativeActive && Math.Abs(_model.Factor - 1.0) > 1e-9) { messages[i] = FecCodec.ScaleSpeed(m, _model.Factor); changed = true; }
            }
        }
        return changed ? [.. messages.SelectMany(m => m)] : value;
    }

    private byte[] Adjust(byte[] cp)
    {
        if (!FtmsCodec.TryParseSimulation(cp, out var sim)) return cp;
        if (_native is not null) _slopeWhileNativeDown = true;
        double speed;
        lock (_state) { speed = _lastSpeedMs; _speedAtLastAdjust = speed; _lastAdjustTick = Environment.TickCount64; }
        var adjusted = _model.AdjustSimulation(sim, speed);
        if (adjusted == sim) return cp;

        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastLogTick) > 1000)
        {
            Interlocked.Exchange(ref _lastLogTick, now);
            Log?.Invoke($"Virtual shifting : rapport {_model.Gear} (×{_model.Factor:0.00}) pente {sim.GradePercent:0.0} % → {adjusted.GradePercent:0.0} %, " +
                        $"roulement {sim.Crr:0.0000} → {adjusted.Crr:0.0000}, traînée {sim.Cw:0.00} → {adjusted.Cw:0.00}");
        }
        return FtmsCodec.WithSimulation(cp, adjusted);
    }

    private double _speedAtLastAdjust;
    private long _lastAdjustTick;
    /// <summary>Écart de vitesse (relatif) au-delà duquel la correction de traînée calculée est périmée.</summary>
    private const double SpeedRefreshShare = 0.10;
    /// <summary>Intervalle minimal entre deux ré-applications dues à la vitesse (le trainer n'est pas inondé de commandes).</summary>
    private const long SpeedRefreshMinMs = 3000;

    /// <summary>
    /// La pente réécrite dépend de la vitesse (terme de traînée) : une appli qui n'envoie la pente que lorsqu'elle change (long
    /// plat) laisserait une correction calculée à une autre vitesse. On ré-applique la simulation quand la vitesse a varié de
    /// plus de 10 %, au plus toutes les 3 s. Sans effet en natif (le trainer calcule lui-même) et hors simulation (ERG).
    /// </summary>
    private void RefreshForSpeedChange(double speedMs, long now)
    {
        if (!Enabled || NativeActive) return;
        bool refresh;
        lock (_state)
        {
            refresh = _lastAdjustTick != 0 && now - _lastAdjustTick >= SpeedRefreshMinMs
                      && Math.Abs(speedMs - _speedAtLastAdjust) > SpeedRefreshShare * Math.Max(_speedAtLastAdjust, 1.0);
            if (refresh) _lastAdjustTick = now; // évite une rafale pendant que la ré-application part
        }
        if (refresh) _ = ReapplyAsync();
    }

    // ---------- Mode natif Zwift ----------

    private double CurrentRatio() => _model.NativeRatioFor(_model.Gear, NativeGearOffset);

    /// <summary>Correction du rapport envoyé en mode natif (en vitesses, 0 = aucune). Voir <see cref="VirtualShiftingModel.NativeRatioFor"/>.</summary>
    public int NativeGearOffset
    {
        get => _nativeGearOffset;
        set => _nativeGearOffset = Math.Clamp(value, -VirtualShiftingModel.MaxNativeGearOffset, VirtualShiftingModel.MaxNativeGearOffset);
    }
    private volatile int _nativeGearOffset;

    private async Task TryStartNativeAsync()
    {
        if (!Enabled) return; // l'appli gère les vitesses : le trainer ne doit recevoir aucun rapport de ShiftBridge
        if (!NativeZwiftMode) { Log?.Invoke("Mode natif Zwift désactivé : mise à l'échelle FTMS."); return; }

        SimulationParams? current; lock (_state) current = _appSim;
        var channel = await ZwiftTrainerChannel.TryOpenAsync(_upstream, CurrentRatio(), RiderWeightKg, BikeWeightKg, current,
            m => Log?.Invoke($"[Natif] {m}"));
        if (channel is null)
        {
            Log?.Invoke("Mode natif indisponible : repli sur la mise à l'échelle FTMS.");
            NativeStateChanged?.Invoke();
            return;
        }
        channel.Failed += OnNativeFailed;
        channel.Latency = Latency;
        _native = channel;
        Log?.Invoke("Mode natif Zwift actif : le trainer applique lui-même le rapport.");
        NativeStateChanged?.Invoke();
    }

    private void OnNativeFailed()
    {
        NativeStateChanged?.Invoke();
        // Liaison coupée : ce n'est pas le canal qui est en cause ; il sera rouvert à la reconnexion.
        if (!_upstream.IsConnected) return;
        Log?.Invoke("Canal natif Zwift perdu : repli sur la mise à l'échelle FTMS.");
        // Au mieux : si la liaison vit encore (écriture simplement en retard), le trainer doit lâcher son rapport natif, sinon
        // il l'appliquerait en plus de la pente mise à l'échelle par FTMS.
        if (_native is { } n) _ = n.ReleaseAsync();
        _ = ReapplyAsync(); // la résistance repasse aussitôt par la commande FTMS ajustée
    }

    private async Task DisposeNativeAsync(bool release)
    {
        var n = _native;
        _native = null;
        if (n is null) return;
        n.Failed -= OnNativeFailed;
        if (release) await n.ReleaseAsync();
        await n.DisposeAsync();
    }

    /// <summary>Active ou désactive le mode natif à chaud (case de l'interface).</summary>
    public async Task SetNativeModeAsync(bool enabled)
    {
        await _nativeGate.WaitAsync();
        try { await SetNativeModeCoreAsync(enabled); }
        finally { _nativeGate.Release(); }
    }

    private async Task SetNativeModeCoreAsync(bool enabled)
    {
        NativeZwiftMode = enabled;
        if (enabled && !NativeActive)
        {
            await DisposeNativeAsync(release: false);
            await TryStartNativeAsync();
            if (AppDrivesFec) { await HandOverFecToNativeAsync(); }
            else if (NativeActive && _arbiter is not null && _tracker.CanReapplySimulation && _tracker.LastTarget is { } sim)
            {
                // Le trainer garde la dernière commande FTMS ajustée : on la neutralise (pente 0) avant que le natif ne reprenne.
                _arbiter.SubmitProxySequence([FtmsCodec.WithGrade(sim, 0)]);
                if (_native is { } n && FtmsCodec.TryParseSimulation(sim, out var raw)) await n.SendSimulationAsync(raw);
            }
        }
        else if (!enabled && _native is not null)
        {
            await DisposeNativeAsync(release: true);
            NativeStateChanged?.Invoke();
            await ReapplyAsync();
        }
    }

    /// <summary>Le trainer FE-C garde la dernière pente réécrite : neutralisée avant que le natif ne reprenne.</summary>
    private async Task HandOverFecToNativeAsync()
    {
        byte[]? track; byte target;
        lock (_state) { track = _fecAppTrack; target = _fecLastTarget; }
        if (_native is not { } n || track is null || target != FecCodec.PageTrackResistance || !_upstream.IsConnected) return;
        if (!TryBuildFecSimulation(track, out var sim)) return;
        try { await WriteFecAsync(FecCodec.WithGrade(track, 0)); }
        catch (Exception ex) { Log?.Invoke($"FE-C : pente non neutralisée ({ex.Message})"); }
        await n.SendSimulationAsync(sim);
    }

    /// <summary>
    /// Active ou coupe le virtual shifting à chaud. Coupé, le proxy devient un relais pur : l'appli gère elle-même ses vitesses
    /// et le trainer retrouve aussitôt la simulation demandée par l'appli, sans réécriture. <paramref name="native"/> : mode
    /// natif à reprendre au réarmement.
    /// </summary>
    public async Task SetShiftingEnabledAsync(bool enabled, bool native)
    {
        await _nativeGate.WaitAsync();
        try { await SetShiftingEnabledCoreAsync(enabled, native); }
        finally { _nativeGate.Release(); }
    }

    private async Task SetShiftingEnabledCoreAsync(bool enabled, bool native)
    {
        if (Enabled == enabled) return;
        if (!enabled)
        {
            Enabled = false;
            await DisposeNativeAsync(release: true);
            NativeStateChanged?.Invoke();
            if (AppDrivesFec)
            {
                byte[]? track; byte target;
                lock (_state) { track = _fecAppTrack; target = _fecLastTarget; }
                if (track is not null && target == FecCodec.PageTrackResistance && _upstream.IsConnected)
                {
                    try { await WriteFecAsync(track); } catch (Exception ex) { Log?.Invoke($"FE-C : pente de l'appli non rétablie ({ex.Message})"); }
                }
                return;
            }
            // Le trainer garde la dernière simulation ajustée : on lui renvoie celle de l'appli telle quelle.
            if (_arbiter is not null && _tracker.CanReapplySimulation && _tracker.LastTarget is { } sim) _arbiter.SubmitFromProxy(sim);
            return;
        }
        Enabled = true;
        NativeZwiftMode = native;
        if (native) await SetNativeModeCoreAsync(true);
        await ReapplyAsync();
    }

    /// <summary>Après une reconnexion : nouvelle session native, puis le rapport et la simulation en cours.</summary>
    private async Task ReopenNativeAsync()
    {
        await _nativeGate.WaitAsync();
        try { await ReopenNativeCoreAsync(); }
        catch (Exception ex) { Log?.Invoke($"Réouverture du canal natif interrompue : {ex.Message}"); }
        finally { _nativeGate.Release(); }
    }

    private async Task ReopenNativeCoreAsync()
    {
        var n = _native;
        if (n is null || _cts is { IsCancellationRequested: true }) return;
        // Deux essais (au lieu de trois) : le canal et les réglages qui attendent _nativeGate ne restent pas bloqués 12 s.
        if (!await n.ReopenAsync(attempts: 2))
        {
            Log?.Invoke("Canal natif Zwift non rétabli après la reconnexion : repli sur la mise à l'échelle FTMS.");
            await DisposeNativeAsync(release: false);
            NativeStateChanged?.Invoke();
            await ReapplyAsync();
            return;
        }
        NativeStateChanged?.Invoke();
        await NeutraliseSlopeAsync();
        await n.SendGearAsync(CurrentRatio());
        SimulationParams? sim; byte fecTarget; lock (_state) { sim = _appSim; fecTarget = _fecLastTarget; }
        bool simulating = fecTarget != 0 ? fecTarget == FecCodec.PageTrackResistance : _tracker.CanReapplySimulation;
        if (simulating && sim is { } s) await n.SendSimulationAsync(s);
    }

    /// <summary>
    /// L'appli a envoyé une pente pendant que le canal natif se rouvrait : le trainer la garde (réécrite pour le rapport) et
    /// appliquerait le rapport une seconde fois en natif. On la remet à zéro, comme à l'activation du mode natif.
    /// </summary>
    private async Task NeutraliseSlopeAsync()
    {
        if (!_slopeWhileNativeDown) return;
        _slopeWhileNativeDown = false;
        if (AppDrivesFec)
        {
            byte[]? track; byte target;
            lock (_state) { track = _fecAppTrack; target = _fecLastTarget; }
            if (track is null || target != FecCodec.PageTrackResistance) return;
            try { await WriteFecAsync(FecCodec.WithGrade(track, 0)); }
            catch (Exception ex) { Log?.Invoke($"FE-C : pente non neutralisée ({ex.Message})"); }
        }
        else if (_arbiter is not null && _tracker.CanReapplySimulation && _tracker.LastTarget is { } sim)
            _arbiter.SubmitProxySequence([FtmsCodec.WithGrade(sim, 0)]);
    }

    /// <summary>Après une reconnexion le contrôle FTMS est perdu : on rejoue ce que l'appli avait demandé.</summary>
    private void OnUpstreamReconnected()
    {
        BikeData.RestartSilence(Environment.TickCount64);
        if (AppDrivesFec) { _slopeWhileNativeDown = false; _ = ReplayFecThenNativeAsync(); return; }
        if (_arbiter is null) return;
        var sequence = _tracker.ReplaySequence(cp => Enabled ? Adjust(cp) : cp);
        _slopeWhileNativeDown = false; // la simulation adaptée ci-dessus n'est pas envoyée en natif (retirée juste après)
        if (_native is not null)
        {
            // En natif la simulation ne passe pas par FTMS : on ne rejoue que le contrôle, le démarrage et les autres cibles (ERG…).
            sequence = sequence.Where(s => s[0] != FtmsCodec.OpSetSimulation).ToList();
            _ = ReopenNativeAsync();
        }
        if (sequence.Count == 0) return;
        Log?.Invoke($"Trainer reconnecté : rejeu de {sequence.Count} commande(s) de contrôle");
        _arbiter.SubmitProxySequence(sequence);
    }

    private async Task ReplayFecThenNativeAsync()
    {
        await ReplayFecAsync();
        if (_native is not null) await ReopenNativeAsync();
    }

    /// <summary>Après une reconnexion FE-C : configuration du cycliste, puis le dernier mode demandé par l'appli.</summary>
    private async Task ReplayFecAsync()
    {
        byte[]? config, mode;
        lock (_state) { config = _fecUserConfig; mode = _fecModeMessage; }
        // En natif, la simulation est rejouée par le canal Zwift.
        if (mode is not null && _native is not null && FecCodec.Page(mode) == FecCodec.PageTrackResistance) mode = null;
        try
        {
            if (config is not null) await WriteFecAsync(config);
            if (mode is not null)
                await WriteFecAsync(Enabled && FecCodec.Page(mode) == FecCodec.PageTrackResistance ? AdjustFec(mode) : mode);
            if (config is not null || mode is not null) Log?.Invoke("Trainer reconnecté : configuration et mode FE-C rejoués");
        }
        catch (Exception ex) { Log?.Invoke($"Rejeu FE-C impossible : {ex.Message}"); }
    }

    // ---------- Trainer → appli ----------

    /// <summary>Mesure du capteur cardio externe : envoyée aux clients abonnés (comme une notification du trainer).</summary>
    private void OnHeartRateMeasurement(byte[] value)
    {
        if (SubscribersOf(HeartRateCodec.Measurement) is not { } targets) return; // aucune appli abonnée : rien à encoder
        var packet = DirConPacket.NotificationPacket(HeartRateCodec.Measurement, value).Encode();
        foreach (var c in targets) _ = c.SendAsync(packet);
    }

    /// <summary>Clients abonnés à <paramref name="ch"/> ; null s'il n'y en a aucun (cas courant avant que l'appli se connecte).</summary>
    private List<Client>? SubscribersOf(Guid ch)
    {
        List<Client>? targets = null;
        lock (_lock)
            foreach (var c in _clients)
                if (c.IsSubscribed(ch)) (targets ??= []).Add(c);
        return targets;
    }

    private void OnUpstreamNotification(Guid ch, byte[] value)
    {
        if (_hrInjected && ch == HeartRateCodec.Measurement) return; // le capteur externe fait foi
        if (SynthFtms && IsSynthetic(ch)) return;                    // le service de synthèse aussi

        if (ch == FtmsCodec.ControlPoint)
        {
            _arbiter?.OnResponse(value); // routé par l'arbitre (propriétaire de la commande en vol)
            return;
        }

        // Abonnés relevés d'abord : le suivi du flux sait ce qui est réellement relayé, et rien n'est encodé sans destinataire.
        var targets = SubscribersOf(ch);

        if (ch == FtmsCodec.IndoorBikeData)
        {
            if (!_firstSampleLogged) { _firstSampleLogged = true; Log?.Invoke(TrainerReport.DescribeBikeData(value)); }
            long now = Environment.TickCount64;
            bool hasPower = FtmsCodec.TryGetPowerW(value, out int watts);
            BikeData.Add(now, hasPower ? watts : null, relayed: targets is not null);
            bool hasCadence = FtmsCodec.TryGetCadenceRpm(value, out double cadence);
            // Un trainer peut répartir ses mesures sur plusieurs notifications (bit « More Data ») : chaque champ n'est mis
            // à jour que s'il est présent, et garde sa dernière valeur sinon (voir LastPowerW, LastCadenceRpm).
            bool hasSpeed = FtmsCodec.TryGetSpeedMs(value, out var v);
            RealRatioDetector? detector = null;
            double cadenceForDetector = 0;
            bool warn = false;
            lock (_state)
            {
                if (hasPower) { _lastPowerW = watts; _lastPowerTick = now; }
                if (hasCadence)
                {
                    _lastCadenceRpm = cadence; _lastCadenceTick = now;
                    _cadenceFromFragment = (value[0] & 0x01) != 0; // paquet « More Data » : la vitesse suit dans un autre
                }
                if (hasSpeed)
                {
                    _lastSpeedMs = v;
                    _packetsWithoutSpeed = 0;
                    detector = _detector;
                    // La cadence du même paquet, sinon celle du fragment qui vient de précéder (mesures réparties) ; jamais celle
                    // d'un paquet complet plus ancien : un trainer qui n'envoie pas de cadence doit être reconnu comme tel.
                    cadenceForDetector = hasCadence ? cadence
                        : _cadenceFromFragment && now - _lastCadenceTick <= FieldFreshMs ? _lastCadenceRpm ?? 0 : 0;
                }
                else if (++_packetsWithoutSpeed == PacketsBeforeNoSpeedWarning && !_noSpeedWarned) { _noSpeedWarned = true; warn = true; }
            }
            // Mesure du braquet réel en cours : vitesse BRUTE du trainer (avant mise à l'échelle) et dernière cadence connue.
            detector?.AddSample(v, cadenceForDetector);
            if (warn) Log?.Invoke("Ce trainer n'envoie pas de vitesse instantanée : la pente sera calculée sans terme de traînée.");
            if (hasSpeed) RefreshForSpeedChange(v, now);
            // Mode natif : le trainer possède le rapport, sa vitesse est laissée telle quelle (à valider sur matériel).
            if (Enabled && !NativeActive && Math.Abs(_model.Factor - 1.0) > 1e-9) value = FtmsCodec.ScaleSpeed(value, _model.Factor);
        }
        else if (ch == FecCodec.Rx && Control == TrainerControl.FeC)
        {
            var bikeDataTargets = SubscribersOf(FtmsCodec.IndoorBikeData);
            bool measured = FecCodec.TrySplit(value, out var received)
                && received.Any(m => FecCodec.Page(m) is FecCodec.PageGeneral or FecCodec.PageTrainerData);
            value = OnFecNotification(value, relayed: targets is not null || bikeDataTargets is not null);
            if (measured && bikeDataTargets is not null) SendSyntheticBikeData(bikeDataTargets);
        }
        else if (ch == FtmsCodec.FitnessMachineStatus && Enabled && !NativeActive && value.Length > 0 && value[0] == FtmsCodec.StatusSimulationChanged)
        {
            // Le statut renverrait à l'appli la simulation RÉÉCRITE : on lui rend celle qu'elle a demandée (tous les champs).
            SimulationParams? app; lock (_state) app = _appSim;
            if (app is { } a) value = FtmsCodec.RewriteStatusSimulation(value, a);
        }

        if (targets is null) return;
        var packet = DirConPacket.NotificationPacket(ch, value).Encode();
        foreach (var c in targets) _ = c.SendAsync(packet);
    }

    /// <summary>Réponse du Control Point : envoyée à tous les clients (même sans abonnement), APRÈS l'acquittement d'écriture.</summary>
    private void ForwardControlResponse(byte[] indication)
    {
        var packet = DirConPacket.NotificationPacket(FtmsCodec.ControlPoint, indication).Encode();
        List<Client> targets;
        lock (_lock) targets = [.. _clients];
        foreach (var c in targets) _ = SendAfterAckAsync(c, packet);
    }

    private static async Task SendAfterAckAsync(Client c, byte[] packet)
    {
        await c.AckGate;
        await c.SendAsync(packet);
    }

    // ---------- Appli → trainer ----------

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        var listener = _listener;
        while (!ct.IsCancellationRequested && listener is not null)
        {
            if (await TcpAccept.NextAsync(listener, ct, m => Log?.Invoke(m)) is not { } tcp) break;
            bool full; lock (_lock) full = _clients.Count >= TcpAccept.MaxClients;
            if (full) { TcpAccept.Refuse(tcp, m => Log?.Invoke(m)); continue; }
            tcp.NoDelay = true;
            var client = new Client(tcp);
            lock (_lock) _clients.Add(client);
            Log?.Invoke($"Appli connectée au proxy trainer : {TcpAccept.Who(tcp)}");
            ClientsChanged?.Invoke();
            _ = ReadLoopAsync(client, ct);
        }
    }

    private async Task ReadLoopAsync(Client client, CancellationToken ct)
    {
        var parser = new DirConStreamParser();
        var buf = new byte[2048];
        try
        {
            while (!ct.IsCancellationRequested)
            {
                int n = await client.Stream.ReadAsync(buf, ct);
                if (n == 0) break;
                foreach (var p in parser.Feed(buf.AsSpan(0, n)))
                {
                    try
                    {
                        if (LogWire) Log?.Invoke($"Proxy < {Convert.ToHexString(p.Encode())}");
                        var response = await HandleAsync(client, p);
                        if (response is not null)
                        {
                            var bytes = response.Encode();
                            if (LogWire) Log?.Invoke($"Proxy > {Convert.ToHexString(bytes)}");
                            await client.SendAsync(bytes);
                        }
                    }
                    finally { client.EndAck(); } // les indications retenues peuvent partir
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        finally
        {
            lock (_lock) _clients.Remove(client);
            client.Dispose();
            Log?.Invoke("Appli déconnectée du proxy trainer");
            ClientsChanged?.Invoke();
        }
    }

    private async Task<DirConPacket?> HandleAsync(Client client, DirConPacket p)
    {
        if (p.ResponseCode != DirConResponse.Success) return null;

        switch ((DirConId)p.Id)
        {
            case DirConId.DiscoverServices:
                return DirConPacket.ServicesResponse(p.Sequence, _tree.Keys);

            case DirConId.DiscoverCharacteristics:
            {
                if (p.Payload.Length < 16) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.UnexpectedError);
                var svc = DirConPacket.ReadUuid(p.Payload);
                return _tree.TryGetValue(svc, out var chars)
                    ? DirConPacket.CharacteristicsResponse(p.Sequence, svc, chars)
                    : DirConPacket.Error(p.Id, p.Sequence, DirConResponse.ServiceNotFound);
            }

            case DirConId.ReadCharacteristic:
            {
                if (p.Payload.Length < 16) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.UnexpectedError);
                var ch = DirConPacket.ReadUuid(p.Payload);
                if (!IsKnown(ch)) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.CharacteristicNotFound);
                if (SynthFtms && IsSynthetic(ch))
                {
                    return FecFtmsBridge.ReadValue(ch) is { } local
                        ? DirConPacket.ReadResponse(p.Sequence, ch, local)
                        : DirConPacket.Error(p.Id, p.Sequence, DirConResponse.OperationNotSupported);
                }
                if (IsInjected(ch))
                {
                    // Cardio externe : valeur locale (position du capteur).
                    return ch == HeartRateCodec.SensorLocation && HeartRate is { } src
                        ? DirConPacket.ReadResponse(p.Sequence, ch, src.SensorLocation)
                        : DirConPacket.Error(p.Id, p.Sequence, DirConResponse.OperationNotSupported);
                }
                try
                {
                    var data = await _upstream.ReadAsync(ch);
                    lock (_state) _readCache[ch] = data;
                    return DirConPacket.ReadResponse(p.Sequence, ch, data);
                }
                catch (Exception)
                {
                    // Pendant une coupure, on sert la dernière valeur connue plutôt qu'une erreur.
                    byte[]? cached; lock (_state) _readCache.TryGetValue(ch, out cached);
                    return cached is not null
                        ? DirConPacket.ReadResponse(p.Sequence, ch, cached)
                        : DirConPacket.Error(p.Id, p.Sequence, DirConResponse.OperationNotSupported);
                }
            }

            case DirConId.WriteCharacteristic:
            {
                if (p.Payload.Length <= 16) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.UnexpectedError);
                var ch = DirConPacket.ReadUuid(p.Payload);
                if (!IsKnown(ch)) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.CharacteristicNotFound);
                byte[] value = p.Payload[16..];

                if (IsInjected(ch)) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.OperationNotSupported);
                if (ch == FtmsCodec.ControlPoint)
                    return SynthFtms ? await HandleSyntheticControlPointAsync(client, p, ch, value)
                        : await HandleControlPointWriteAsync(client, p, ch, value);
                if (SynthFtms && IsSynthetic(ch)) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.OperationNotSupported);
                // Virtual shifting actif : les pages FE-C de l'appli passent par la réécriture, même vers un trainer FTMS.
                if (ch == FecCodec.Tx && (Control == TrainerControl.FeC || NativeActive || Enabled)) return await HandleFecWriteAsync(p, ch, value);
                WarnIfBypassingShifting(ch);

                try { await _upstream.WriteAsync(ch, value); }
                catch (Exception) { return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.WriteFailed); }
                return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch);
            }

            case DirConId.EnableNotifications:
            {
                if (p.Payload.Length < 16) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.UnexpectedError);
                var ch = DirConPacket.ReadUuid(p.Payload);
                if (!IsKnown(ch)) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.CharacteristicNotFound);
                bool enable = p.Payload.Length < 17 || p.Payload[16] != 0; // TPV envoie l'UUID seul
                client.SetSubscribed(ch, enable);
                return DirConPacket.AckResponse(DirConId.EnableNotifications, p.Sequence, ch);
            }

            default:
                return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.UnknownMessageType);
        }
    }

    private async Task<DirConPacket> HandleControlPointWriteAsync(Client client, DirConPacket p, Guid ch, byte[] value)
    {
        // État demandé par l'appli (avant toute réécriture) : sert à ne pas ré-appliquer hors simulation, et au rejeu.
        _tracker.OnAppCommand(value);
        bool isSim = FtmsCodec.TryParseSimulation(value, out var appSim);
        if (isSim) lock (_state) _appSim = appSim;

        bool wasNonSimTarget;
        lock (_state)
        {
            wasNonSimTarget = _nonSimTargetActive;
            if (value.Length > 0 && FtmsCodec.IsTargetCommand(value[0]))
            {
                _nonSimTargetActive = !isSim;
                _fecLastTarget = 0; _fecModeMessage = null; // l'appli est repassée en FTMS : ses pages FE-C sont périmées
            }
        }

        client.BeginAck(); // la réponse du trainer ne doit pas dépasser notre acquittement
        if (_arbiter is null) return DirConPacket.Error(p.Id, p.Sequence, DirConResponse.WriteFailed);

        // Mode natif : la simulation de l'appli ne va PAS au trainer en FTMS (le rapport est appliqué par le trainer via le
        // canal Zwift) ; on la transmet en natif avec ses valeurs brutes et on répond « succès » à l'appli.
        if (_native is { IsActive: true } native && _upstream.IsConnected)
        {
            if (isSim && Enabled)
            {
                // Sortie d'ERG : une simulation FTMS neutre fait quitter le mode puissance cible (comme serpentine).
                if (wasNonSimTarget) _arbiter.SubmitProxySequence([FtmsCodec.WithGrade(value, 0)]);
                if (await native.SendSimulationAsync(appSim))
                {
                    LogNativeSimulation(appSim);
                    ForwardControlResponse([FtmsCodec.OpResponse, FtmsCodec.OpSetSimulation, 0x01]);
                    return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch);
                }
                // Canal natif en échec : on retombe sur le chemin FTMS ci-dessous.
            }
            else if (!isSim && value.Length > 0 && FtmsCodec.IsTargetCommand(value[0])) native.SetSimulationActive(false); // ERG : plus de maintien
        }

        bool adjust = Enabled && isSim && !NativeActive;

        if (!_upstream.IsConnected)
        {
            // Coupure en cours : on acquitte, on répond « succès » à l'appli, et l'état sera rejoué à la reconnexion.
            ForwardControlResponse([FtmsCodec.OpResponse, value[0], 0x01]);
            return DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch);
        }

        // La pente est réécrite au moment de l'envoi : un changement de rapport pendant l'attente n'est plus perdu.
        bool sent = await _arbiter.SubmitFromAppAsync(value, adjust ? Adjust : null);
        return sent
            ? DirConPacket.AckResponse(DirConId.WriteCharacteristic, p.Sequence, ch)
            : DirConPacket.Error(p.Id, p.Sequence, DirConResponse.WriteFailed);
    }

    private HashSet<Guid> _known = [];
    private bool IsKnown(Guid ch) => _known.Contains(ch);

    private static readonly HashSet<Guid> SyntheticCharacteristics = [.. FecFtmsBridge.Characteristics().Select(c => c.Uuid)];
    private static bool IsSynthetic(Guid ch) => SyntheticCharacteristics.Contains(ch);

    /// <summary>Caractéristique servie localement (cardio externe) et non relayée au trainer.</summary>
    private bool IsInjected(Guid ch) => _hrInjected && (ch == HeartRateCodec.Measurement || ch == HeartRateCodec.SensorLocation);

    private void LogNativeSimulation(SimulationParams sim)
    {
        // L'appli renvoie la même pente toutes les quelques secondes : seules les nouveautés sont journalisées.
        long now = Environment.TickCount64;
        double ratio = CurrentRatio();
        lock (_state)
        {
            long since = now - _lastNativeLogTick;
            bool changed = Math.Abs(sim.GradePercent - _lastLoggedGrade) >= 0.1 - 1e-9 || Math.Abs(ratio - _lastLoggedRatio) > 1e-9
                           || double.IsNaN(_lastLoggedGrade);
            if (_lastNativeLogTick != 0 && (since < 2000 || !changed && since < NativeLogReminderMs)) return;
            _lastNativeLogTick = now; _lastLoggedGrade = sim.GradePercent; _lastLoggedRatio = ratio;
        }
        Log?.Invoke($"Mode natif : simulation de l'appli transmise au trainer (pente {sim.GradePercent:0.0} %), rapport {ratio:0.00}");
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        // Attend la fin d'une transition native en cours (borné : l'arrêt de l'appli ne doit pas en dépendre).
        bool gated = await _nativeGate.WaitAsync(TimeSpan.FromSeconds(2));
        try { await DisposeNativeAsync(release: true); } // rend au trainer son virtual shifting (rapport 0)
        finally { if (gated) _nativeGate.Release(); }
        _upstream.Notification -= OnUpstreamNotification;
        // La liaison peut survivre au proxy (republication pour un nouveau capteur cardio) : plus aucun événement ne doit
        // atteindre ce proxy libéré.
        if (_upstream is IReconnectingLink rl)
        {
            rl.Dropped -= OnUpstreamDropped;
            rl.Reconnected -= OnUpstreamReconnected;
        }
        if (HeartRate is { } hr) hr.Measurement -= OnHeartRateMeasurement;
        if (_arbiter is { } arbiter) await arbiter.DisposeAsync();
        _mdns.Dispose();
        _listener?.Stop();
        lock (_lock) { foreach (var c in _clients) c.Dispose(); _clients.Clear(); }
        await Task.CompletedTask;
    }

    private sealed class Client(TcpClient tcp) : IDisposable
    {
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private volatile TaskCompletionSource? _ack;
        public NetworkStream Stream { get; } = tcp.GetStream();
        private readonly HashSet<Guid> _subscribed = [];

        // Lu par le thread des notifications du trainer, modifié par la boucle de lecture TCP : accès sous verrou.
        public bool IsSubscribed(Guid ch) { lock (_subscribed) return _subscribed.Contains(ch); }
        public void SetSubscribed(Guid ch, bool on) { lock (_subscribed) { if (on) _subscribed.Add(ch); else _subscribed.Remove(ch); } }

        /// <summary>Complété quand l'acquittement de l'écriture en cours a été envoyé à ce client.</summary>
        public Task AckGate => _ack?.Task ?? Task.CompletedTask;
        public void BeginAck() => _ack = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        public void EndAck() => _ack?.TrySetResult();

        public async Task SendAsync(byte[] data)
        {
            await _writeLock.WaitAsync();
            try { await TcpSend.WriteAsync(Stream, data, Dispose); } // client bloqué : coupé, la boucle de lecture nettoie
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException) { }
            finally { _writeLock.Release(); }
        }

        public void Dispose() { try { tcp.Dispose(); } catch { } }
    }
}
