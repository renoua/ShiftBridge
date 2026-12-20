using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Core.Zwift;
using ShiftBridge.Core.Zwift.Parsers;
using ShiftBridge.Platform.Ble;

namespace ShiftBridge.Platform.Controllers;

/// <summary>
/// Connexion à une manette Zwift : abonnements Async/SyncTx, handshake « RideOn » (non chiffré),
/// reconnexion automatique, batterie et vibration. Une seule instance par manette physique.
/// L'accès GATT passe par <see cref="IBleConnection"/> (WinRT sous Windows, Android.Bluetooth sous Android).
/// </summary>
public sealed class ZwiftController : IController
{
    private static readonly Guid BatteryService = FtmsCodec.BaseUuid(0x180F);
    private static readonly Guid BatteryLevel = FtmsCodec.BaseUuid(0x2A19);
    private static readonly Guid DeviceInfoService = FtmsCodec.BaseUuid(0x180A);
    private static readonly Guid FirmwareRevision = FtmsCodec.BaseUuid(0x2A26);

    private readonly IBleCentral _central;
    private readonly ButtonStateTracker _tracker = new();
    private readonly object _trackerLock = new();
    private readonly AnalogPaddleGate _paddles;
    /// <summary>Dernière valeur signalée par palette (gauche, droite), sous <see cref="_trackerLock"/>.</summary>
    private readonly (int Value, bool Pressed)[] _paddleState = new (int, bool)[2];
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private IBleConnection? _connection;
    private Guid _service;
    private long _lastFrameTick;
    private bool _statusFrameLogged;
    private TaskCompletionSource? _disconnected;

    public ZwiftController(IBleCentral central, DiscoveredZwiftDevice info, bool autoReconnect = true)
    {
        _central = central;
        Info = info;
        AutoReconnect = autoReconnect;
        _paddles = new AnalogPaddleGate(info.Type.Model == ZwiftModel.Play
            ? ZwiftConstants.PlayAnalogThreshold : ZwiftConstants.AnalogPaddleThreshold);
    }

    /// <summary>Seuil d'appui (en %) des palettes analogiques.</summary>
    public int PaddleThreshold
    {
        get => _paddles.Threshold;
        set
        {
            _paddles.Threshold = value;
            _lastButtonFrame = null; // la même trame peut désormais donner un autre résultat
        }
    }

    /// <summary>Palette analogique : position (0 à 100 %) et appui retenu, signalés à chaque changement.</summary>
    public event Action<PhysicalButton, int, bool>? PaddleChanged;

    public DiscoveredZwiftDevice Info { get; }
    DiscoveredController IController.Info => Info;
    public bool AutoReconnect { get; set; }

    /// <summary>Si vrai, une manette qui se verrouille (Click v2 gauche) est reconnectée aussitôt.</summary>
    public bool ReconnectOnLock { get; set; } = true;

    /// <summary>Click v2 gauche : la redémarrer avant que le verrou Zwift ne tombe (<see cref="ClickV2Mode.RestartLeft"/>).</summary>
    public bool RestartBeforeLock { get; set; }

    /// <summary>Redémarrage préventif en cours : la manette revient d'ici quelques secondes.</summary>
    public bool IsRestarting { get; private set; }

    // Délais du redémarrage préventif (raccourcis par les tests).
    internal TimeSpan RestartAfter { get; set; } = TimeSpan.FromSeconds(50);
    /// <summary>Une touche tenue retarde le redémarrage, jusqu'à cette limite.</summary>
    internal TimeSpan RestartLatest { get; set; } = TimeSpan.FromSeconds(58);
    /// <summary>Après le handshake, la trame « stopped » est une simple trame d'état.</summary>
    internal TimeSpan StoppedFrameGrace { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Verrous tombés malgré le redémarrage avant d'abandonner (évite une boucle de redémarrages inutiles).</summary>
    private const int MaxEarlyLocks = 3;
    private static readonly TimeSpan RestartTimeout = TimeSpan.FromSeconds(10);

    // Chien de garde du Play (raccourci par les tests).
    internal TimeSpan SilenceTimeout { get; set; } = TimeSpan.FromSeconds(6);

    /// <summary>Connexions muettes d'affilée avant d'expliquer le problème dans le journal.</summary>
    private const int SilentConnectionsBeforeHint = 2;

    /// <summary>La connexion en cours a reçu au moins une notification.</summary>
    private volatile bool _frameReceived;
    /// <summary>Connexions d'affilée coupées sans avoir reçu une seule notification.</summary>
    private int _silentConnections;
    private bool _bondAttempted;
    private string? _loggedDetails;
    private string? _loggedFirmware;

    private long _rideOnTick;
    private long _restartTick;
    private int _restartCount;
    private int _earlyLocks;
    private volatile bool _lockSeen;

    private bool IsLeftClickV2 => Info.Type is { Model: ZwiftModel.ClickV2, Side: ZwiftSide.Left };

    /// <summary>Journalise toutes les trames de boutons, même au repos (capture détaillée).</summary>
    public bool VerboseFrames { get; set; }

    private long _lastVibrationTick = long.MinValue / 2;
    private long _lastStatTick;
    private long _buttonFrameCount;
    private long _countAtLastStat;

    public ControllerState State { get; private set; } = ControllerState.Disconnected;
    public int? BatteryPercent { get; private set; }
    public string? FirmwareVersion { get; private set; }
    public bool CanVibrate => Info.Type.Model is ZwiftModel.Play or ZwiftModel.Ride;

    public event Action<ControllerState>? StateChanged;
    public event Action<IReadOnlyList<ButtonEvent>>? ButtonEvents;
    public event Action<int>? BatteryChanged;
    /// <summary>Une information affichée (version du micrologiciel) vient d'être lue.</summary>
    public event Action? InfoChanged;
    /// <summary>Trame brute (hexadécimale) pour l'onglet Diagnostic et la capture.</summary>
    public event Action<string>? Frame;
    public event Action<string>? Log;

    public bool IsRunning => _runTask is { IsCompleted: false };

    public void Start()
    {
        if (_runTask is { IsCompleted: false }) return;
        _cts?.Dispose(); // boucle précédente terminée : son jeton ne sert plus
        _cts = new CancellationTokenSource();
        _runTask = RunAsync(_cts.Token);
        // Fin de la boucle (coupure sans reconnexion automatique) : la liste des appareils doit proposer « Connecter ».
        _ = _runTask.ContinueWith(_ => { try { InfoChanged?.Invoke(); } catch { } }, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        if (_runTask is not null) { try { await _runTask; } catch { /* annulé */ } }
        await CleanupAsync();
        // L'annulation sort de la boucle AVANT son ReleaseAllButtons : sans cet appel, une touche tenue pendant « Déconnecter »
        // resterait appuyée côté appli (action jamais relâchée).
        ReleaseAllButtons();
        SetState(ControllerState.Disconnected);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        int delayMs = 1000;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                SetState(ControllerState.Connecting);
                bool ok = await ConnectOnceAsync(ct);
                if (ok)
                {
                    // Manette verrouillée (Click v2) : on ne rejoue pas la connexion toutes les 3 s indéfiniment, l'attente
                    // continue de croître (jusqu'à 15 s). Une vraie connexion remet l'attente à 1 s.
                    // Même chose pour un Play qui n'a rien envoyé : reconnecter en boucle sature la pile Bluetooth du téléphone.
                    delayMs = State == ControllerState.Locked || _silentConnections > 0 ? Math.Min(delayMs, 15000) : 1000;
                    // Attend la perte de connexion ou le verrouillage. Chien de garde réservé au Play, qui émet des trames en
                    // continu : six secondes de silence = notifications mortes => on se reconnecte. Click / Click v2 / Ride
                    // n'émettent rien au repos : ils s'appuient sur l'événement BLE de déconnexion.
                    bool watchdog = Info.Type.Model == ZwiftModel.Play;
                    int poll = IsLeftClickV2 ? 250 : (int)Math.Min(2000, SilenceTimeout.TotalMilliseconds / 3);
                    while (!_disconnected!.Task.IsCompleted)
                    {
                        await Task.WhenAny(_disconnected.Task, Task.Delay(poll, ct));
                        ct.ThrowIfCancellationRequested();
                        if (IsLeftClickV2 && State == ControllerState.Connected && await HandleLockAsync(ct)) break;
                        if (watchdog && State == ControllerState.Connected && Environment.TickCount64 - _lastFrameTick > SilenceTimeout.TotalMilliseconds)
                        {
                            Log?.Invoke($"{Info.Name} : aucune notification depuis {SilenceTimeout.TotalSeconds:0} s, reconnexion");
                            if (!_frameReceived && await HandleSilenceAsync(ct)) delayMs = 1000;
                            break;
                        }
                    }
                    // La manette a parlé : une coupure ultérieure se rattrape vite.
                    if (_frameReceived) delayMs = 1000;
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Log?.Invoke($"{Info.Name} : {ex.Message}");
                // Pendant un redémarrage, les premiers essais échouent normalement : ni erreur affichée ni attente croissante.
                if (!IsRestarting) SetState(ControllerState.Error);
            }

            if (IsRestarting && Environment.TickCount64 - _restartTick > RestartTimeout.TotalMilliseconds)
            {
                IsRestarting = false;
                Log?.Invoke($"{Info.Name} : pas revenue {RestartTimeout.TotalSeconds:0} s après le redémarrage");
                SetState(ControllerState.Disconnected);
            }

            // Liaison fermée D'ABORD : une trame arrivée entre les deux ne peut plus remettre une touche enfoncée.
            await CleanupAsync();
            ReleaseAllButtons();
            // Un redémarrage demandé par ShiftBridge reconnecte même sans reconnexion automatique.
            if (!AutoReconnect && !IsRestarting || ct.IsCancellationRequested) break;
            if (State != ControllerState.Locked && !IsRestarting) SetState(ControllerState.Disconnected);

            if (IsRestarting) delayMs = 500;
            // Décalage aléatoire : deux manettes muettes ne se reconnectent pas au même instant.
            int jitter = _silentConnections > 0 ? Random.Shared.Next(1000) : 0;
            try { await Task.Delay(delayMs + jitter, ct); } catch (OperationCanceledException) { break; }
            delayMs = Math.Min(delayMs * 2, 15000); // 1 s, 2 s, 4 s … 15 s
        }
        IsRestarting = false;
        SetState(ControllerState.Disconnected);
    }

    /// <summary>
    /// Play connecté et abonné, mais qui n'a rien envoyé du tout. Le firmware 2.0.1 annonce un Bluetooth appairé : on tente
    /// l'appairage une fois. Vrai s'il vient d'aboutir (reconnecter sans attendre).
    /// </summary>
    private async Task<bool> HandleSilenceAsync(CancellationToken ct)
    {
        _silentConnections++;
        if (!_bondAttempted && _connection is { } connection)
        {
            _bondAttempted = true;
            try
            {
                if (await connection.EnsureBondedAsync(ct))
                {
                    Log?.Invoke($"{Info.Name} : appairée avec le téléphone, reconnexion");
                    _silentConnections = 0;
                    return true;
                }
            }
            catch (IOException ex) { Log?.Invoke($"{Info.Name} : appairage impossible ({ex.Message})"); }
        }
        if (_silentConnections == SilentConnectionsBeforeHint)
            Log?.Invoke($"{Info.Name} : la manette accepte la connexion mais n'envoie rien. Fermez Zwift et Zwift Companion, "
                        + "vérifiez son micrologiciel dans Companion, appairez-la (ou oubliez-la) dans les réglages Bluetooth, puis rallumez-la.");
        return false;
    }

    /// <summary>
    /// Click v2 gauche connectée : redémarre-t-elle (verrou proche ou déjà tombé), ou faut-il la signaler verrouillée ?
    /// Vrai quand la liaison doit être refermée.
    /// </summary>
    private async Task<bool> HandleLockAsync(CancellationToken ct)
    {
        bool locked = _lockSeen;
        bool restart = RestartBeforeLock && _earlyLocks < MaxEarlyLocks;
        if (restart)
        {
            long elapsed = Environment.TickCount64 - _rideOnTick;
            bool held;
            lock (_trackerLock) held = _tracker.Current.Count > 0;
            bool due = elapsed >= RestartLatest.TotalMilliseconds || elapsed >= RestartAfter.TotalMilliseconds && !held;
            if (!locked && !due) return false;
            // Verrou tombé avant l'échéance : le redémarrage précédent n'a pas servi.
            _earlyLocks = locked ? _earlyLocks + 1 : 0;
            if (_earlyLocks < MaxEarlyLocks)
            {
                await RestartAsync(locked, ct);
                return true;
            }
            Log?.Invoke($"{Info.Name} : le redémarrage n'empêche pas le verrou, abandon. Déverrouillez-la avec Zwift ou choisissez « droite seule ».");
            locked = true;
        }
        if (!locked) return false;

        Log?.Invoke($"{Info.Name} : la manette n'envoie plus ses boutons, verrouillée");
        SetState(ControllerState.Locked);
        if (ReconnectOnLock) await Task.Delay(2000, ct);
        return true;
    }

    private async Task RestartAsync(bool locked, CancellationToken ct)
    {
        _restartTick = Environment.TickCount64;
        IsRestarting = true;
        _restartCount++;
        Log?.Invoke($"{Info.Name} : redémarrage {(locked ? "(verrou tombé)" : "préventif")} n° {_restartCount} (verrou Zwift)");
        var disconnected = _disconnected!.Task;
        try { await WriteAsync(ZwiftConstants.ResetCommand, withResponse: false); }
        catch (Exception ex) { Log?.Invoke($"{Info.Name} : ordre de redémarrage non envoyé ({ex.Message})"); }
        SetState(ControllerState.Connecting);
        if (await Task.WhenAny(disconnected, Task.Delay(1000, ct)) != disconnected)
            Log?.Invoke($"{Info.Name} : la liaison est restée ouverte après l'ordre de redémarrage, reconnexion");
        ct.ThrowIfCancellationRequested();
    }

    private async Task<bool> ConnectOnceAsync(CancellationToken ct)
    {
        _disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _lockSeen = false;
        _frameReceived = false;

        try { _connection = await _central.ConnectAsync(Info.Address, new BleConnectOptions(), ct); }
        catch (BleDeviceNotFoundException) { throw new IOException(Strings.Err_ControllerNotFound); }
        _connection.Disconnected += OnDisconnected;
        _connection.ValueChanged += OnValueChanged;
        _connection.Log += m => Log?.Invoke(m);
        // Journalisé seulement quand cela change : la boucle de reconnexion le répéterait sans fin.
        string details = $"{Info.Type.Model} (code 0x{Info.ManufacturerData.FirstOrDefault():X2})"
                         + (_connection.Details is { } d ? $", {d}" : "");
        if (details != _loggedDetails) Log?.Invoke($"{Info.Name} : {_loggedDetails = details}");

        var services = await _connection.DiscoverAsync(
            uuid => uuid == ZwiftConstants.RideCustomService || uuid == ZwiftConstants.CustomService, strict: true, ct: ct);

        var service = services.FirstOrDefault(s => s.Uuid == ZwiftConstants.RideCustomService)
                      ?? services.FirstOrDefault(s => s.Uuid == ZwiftConstants.CustomService);
        if (service is null)
        {
            // Click v2 / Ride v2 non déverrouillés : le service Zwift n'est pas exposé.
            Log?.Invoke($"{Info.Name} : service Zwift absent, manette verrouillée");
            IsRestarting = false;
            SetState(ControllerState.Locked);
            // Capturé : si la liaison tombe avant les 2 s, une nouvelle connexion a déjà son propre _disconnected, que ce
            // minuteur ne doit pas compléter (il coupait aussitôt la connexion suivante).
            var disconnected = _disconnected;
            if (ReconnectOnLock) _ = Task.Delay(2000, ct).ContinueWith(_ => disconnected.TrySetResult(), TaskScheduler.Default);
            else disconnected.TrySetResult();
            return true;
        }

        var chars = service.Characteristics;
        bool hasAsync = chars.Any(c => c.Uuid == ZwiftConstants.AsyncCharacteristic);
        bool hasSyncTx = chars.Any(c => c.Uuid == ZwiftConstants.SyncTxCharacteristic);
        bool hasSyncRx = chars.Any(c => c.Uuid == ZwiftConstants.SyncRxCharacteristic);
        if (!hasAsync || !hasSyncTx || !hasSyncRx)
            throw new IOException(Strings.Err_ZwiftCharsMissing);

        _service = service.Uuid;
        _lastFrameTick = Environment.TickCount64;
        _statusFrameLogged = false;

        // Le gestionnaire ValueChanged est posé AVANT d'activer les notifications pour ne perdre aucune trame.
        await _connection.SetNotifyAsync(_service, ZwiftConstants.AsyncCharacteristic, BleNotifyMode.Notify);
        await _connection.SetNotifyAsync(_service, ZwiftConstants.SyncTxCharacteristic, BleNotifyMode.Indicate);

        Interlocked.Exchange(ref _rideOnReplied, 0);
        _rideOnTick = Environment.TickCount64;
        await WriteAsync(ZwiftConstants.RideOn, withResponse: false);
        Log?.Invoke($"{Info.Name} : handshake RideOn envoyé");
        _ = ReportRideOnReplyAsync(ct);

        _ = ReadBatteryAsync(); // best-effort
        if (IsRestarting)
        {
            IsRestarting = false;
            Log?.Invoke($"{Info.Name} : de retour après {(Environment.TickCount64 - _restartTick) / 1000.0:0.0} s");
        }
        SetState(ControllerState.Connected);
        return true;
    }

    private int _rideOnReplied;

    /// <summary>
    /// Diagnostic seulement (l'état ne change pas) : la manette répond-elle au handshake ? Sert à valider le protocole sur
    /// du matériel réel, quand une manette se connecte mais n'envoie aucun bouton.
    /// </summary>
    private async Task ReportRideOnReplyAsync(CancellationToken ct)
    {
        try { await Task.Delay(2000, ct); } catch (OperationCanceledException) { return; }
        if (Volatile.Read(ref _rideOnReplied) == 0 && State == ControllerState.Connected)
            Log?.Invoke($"{Info.Name} : aucune réponse au handshake RideOn en 2 s (les boutons peuvent tout de même fonctionner).");
    }

    /// <summary>Batterie (0x180F) et version du micrologiciel (0x180A), lues une fois par connexion, au mieux.</summary>
    private async Task ReadBatteryAsync()
    {
        try
        {
            var connection = _connection;
            if (connection is null) return;
            var found = await connection.DiscoverAsync(uuid => uuid == BatteryService || uuid == DeviceInfoService);
            if (found.Any(s => s.Uuid == BatteryService))
            {
                try
                {
                    byte[] b = await connection.ReadAsync(BatteryService, BatteryLevel);
                    if (b.Length > 0) SetBattery(b[0]);
                }
                catch { /* la batterie n'est pas critique */ }
            }
            if (found.Any(s => s.Uuid == DeviceInfoService))
            {
                try
                {
                    byte[] v = await connection.ReadAsync(DeviceInfoService, FirmwareRevision);
                    string text = System.Text.Encoding.UTF8.GetString(v).Trim('\0', ' ');
                    if (text.Length > 0 && text.All(ch => !char.IsControl(ch)))
                    {
                        FirmwareVersion = text;
                        if (text != _loggedFirmware) Log?.Invoke($"{Info.Name} : micrologiciel {_loggedFirmware = text}");
                        InfoChanged?.Invoke();
                    }
                }
                catch { /* la version n'est pas critique */ }
            }
        }
        catch { /* ni l'une ni l'autre n'est critique */ }
    }

    private void OnValueChanged(Guid service, Guid characteristic, byte[] data)
    {
        _lastFrameTick = Environment.TickCount64;
        _frameReceived = true;
        _silentConnections = 0;
        // Chaîne hexadécimale construite seulement quand elle est journalisée (les trames arrivent à ~30 Hz même au repos).
        string Hex() => Convert.ToHexString(data);

        if (ZwiftTrainerCodec.IsRideOnReply(data))
        {
            if (Interlocked.Exchange(ref _rideOnReplied, 1) == 0) Log?.Invoke($"{Info.Name} : réponse au handshake reçue ({Hex()})");
            return;
        }

        // Trame « FF 05 00 EA|FA 05 … » : juste après le handshake, simple trame d'état (journal réel : elle suit chaque RideOn,
        // la manette continue d'envoyer ses boutons). Plus tard, sur la Click v2 gauche, elle annonce le verrou Zwift.
        if (ZwiftConstants.IsClickV2StoppedFrame(data))
        {
            Frame?.Invoke($"{Info.Name} < {Hex()}");
            if (IsLeftClickV2 && Environment.TickCount64 - _rideOnTick > StoppedFrameGrace.TotalMilliseconds) _lockSeen = true;
            else if (!_statusFrameLogged)
            {
                _statusFrameLogged = true;
                Log?.Invoke($"{Info.Name} : trame d'état Click v2 reçue (ignorée)");
            }
            return;
        }

        // Trame de boutons identique à la précédente (la Play en envoie ~30 par seconde au repos) : rien ne peut changer, on
        // s'épargne l'analyse protobuf et ses allocations. Le journal détaillé, lui, veut voir chaque trame.
        if (!VerboseFrames && _lastButtonFrame is { } previous && data.AsSpan().SequenceEqual(previous))
        {
            _buttonFrameCount++;
            LogStatsIfDue();
            return;
        }

        var frame = ZwiftFrameParser.Parse(Info.Type, data);
        // La Click v2 gauche relaie aussi les touches de la droite : chaque manette ne compte que les siennes.
        if (Info.Type.Model == ZwiftModel.ClickV2 && frame?.Pressed is { } relayed)
            frame = frame with { Pressed = relayed.Where(b => b.IsOnSide(Info.Type.Side)).ToHashSet() };
        List<ButtonEvent>? events = null;
        List<(PhysicalButton, int, bool)>? paddles = null;
        if (frame?.Pressed is not null)
            lock (_trackerLock)
            {
                _paddles.Apply(frame.Pressed, frame.Analog);
                events = _tracker.Update(frame.Pressed);
                if (frame.Analog is { } analog)
                    foreach (var (paddle, value) in analog)
                        UpdatePaddle(ref paddles, paddle, Math.Min(Math.Abs(value), 100), frame.Pressed.Contains(paddle));
            }
        // Seule une trame de boutons pure sert de référence (une trame batterie doit toujours être lue).
        if (frame?.Pressed is not null && frame.BatteryPercent is null)
        {
            if (_lastButtonFrame is null || !data.AsSpan().SequenceEqual(_lastButtonFrame)) _lastButtonFrame = (byte[])data.Clone();
        }
        else _lastButtonFrame = null;

        // Les trames de boutons arrivent à ~30 Hz même au repos : on ne journalise que les changements
        // (ou tout, si le journal détaillé est activé). Les trames inconnues sont toujours loguées ; le message vide (0x15,
        // ~1/s chez la Play) et la batterie inchangée (~toutes les 5 s) ne le sont qu'en journal détaillé.
        bool isButtonFrame = frame?.Pressed is not null;
        bool firstButtonFrame = isButtonFrame && _buttonFrameCount == 0;
        if (isButtonFrame) _buttonFrameCount++;
        bool routine = data.Length > 0 && data[0] == ZwiftConstants.MsgEmpty
                       || frame?.BatteryPercent is { } b && b == BatteryPercent;
        if (VerboseFrames || firstButtonFrame || events is { Count: > 0 } || (!isButtonFrame && !routine))
            Frame?.Invoke($"{Info.Name} < {Hex()}");

        LogStatsIfDue();

        if (frame is null) return;
        if (frame.BatteryPercent is { } pct) SetBattery(pct);
        RaisePaddles(paddles);
        if (events is { Count: > 0 }) ButtonEvents?.Invoke(events);
    }

    /// <summary>Dernière trame de boutons analysée : une trame identique ne peut rien changer (voir OnValueChanged).</summary>
    private volatile byte[]? _lastButtonFrame;

    /// <summary>
    /// Preuve de vie : un résumé toutes les 15 s, déclenché par les trames elles-mêmes (pas de timer). Rien quand aucune trame
    /// de boutons n'est arrivée (manette au repos) : la ligne « 0 trame(s) » envahissait le journal sans rien apprendre.
    /// </summary>
    private void LogStatsIfDue()
    {
        long now = Environment.TickCount64;
        if (now - _lastStatTick < 15000) return;
        long count = _buttonFrameCount - _countAtLastStat;
        if (_lastStatTick != 0 && (count > 0 || VerboseFrames))
            Log?.Invoke($"{Info.Name} : {count} trame(s) de boutons reçue(s) ces 15 s");
        _lastStatTick = now;
        _countAtLastStat = _buttonFrameCount;
    }

    private void OnDisconnected()
    {
        Log?.Invoke($"{Info.Name} : déconnectée");
        _disconnected?.TrySetResult();
    }

    /// <summary>Fait vibrer la manette (Play et Ride). Silencieux si non supporté.</summary>
    public async Task VibrateAsync(byte pattern = 0x20)
    {
        if (!CanVibrate || State != ControllerState.Connected) return;
        // Garde-fou : jamais plus d'une vibration toutes les 120 ms (évite de saturer la manette si une boucle s'emballe).
        // Atomique : deux appels concurrents (appui + écho de l'appli) ne passent pas tous les deux.
        long now = Environment.TickCount64;
        long last = Interlocked.Read(ref _lastVibrationTick);
        if (now - last < 120 || Interlocked.CompareExchange(ref _lastVibrationTick, now, last) != last) return;
        try { await WriteAsync(ZwiftConstants.VibrationCommand(pattern), withResponse: false); }
        catch (Exception ex) { Log?.Invoke($"Vibration impossible : {ex.Message}"); }
    }

    private async Task WriteAsync(byte[] data, bool withResponse)
    {
        var connection = _connection;
        if (connection is null) return;
        await _writeLock.WaitAsync();
        try
        {
            await connection.WriteAsync(_service, ZwiftConstants.SyncRxCharacteristic, data, withResponse);
            if (VerboseFrames) Frame?.Invoke($"{Info.Name} > {Convert.ToHexString(data)}"); // une ligne par vibration sinon
        }
        finally { _writeLock.Release(); }
    }

    private void UpdatePaddle(ref List<(PhysicalButton, int, bool)>? changes, PhysicalButton paddle, int value, bool pressed)
    {
        ref var state = ref _paddleState[paddle == PhysicalButton.LeftPaddle ? 0 : 1];
        if (state == (value, pressed)) return;
        state = (value, pressed);
        (changes ??= []).Add((paddle, value, pressed));
    }

    private void RaisePaddles(List<(PhysicalButton, int, bool)>? changes)
    {
        if (changes is null) return;
        foreach (var (paddle, value, pressed) in changes) PaddleChanged?.Invoke(paddle, value, pressed);
    }

    private void ReleaseAllButtons()
    {
        _lastButtonFrame = null; // après une coupure, la première trame doit de nouveau être analysée (touche encore tenue)
        List<ButtonEvent> events;
        List<(PhysicalButton, int, bool)>? paddles = null;
        lock (_trackerLock)
        {
            events = _tracker.Reset(); // le thread BLE peut mettre à jour le suivi en même temps
            _paddles.Reset();
            UpdatePaddle(ref paddles, PhysicalButton.LeftPaddle, 0, false);
            UpdatePaddle(ref paddles, PhysicalButton.RightPaddle, 0, false);
        }
        RaisePaddles(paddles);
        if (events.Count > 0) ButtonEvents?.Invoke(events); // évite une touche « bloquée » après une coupure
    }

    private void SetBattery(int pct)
    {
        if (pct is < 0 or > 100) return; // 0xFF = inconnu chez certains firmwares : ignoré, comme par les sorties OBC
        if (BatteryPercent == pct) return; // répétée toutes les ~5 s : ni rafraîchissement ni notification Bluetooth inutiles
        BatteryPercent = pct;
        BatteryChanged?.Invoke(pct);
    }

    private void SetState(ControllerState s)
    {
        if (State == s) return;
        State = s;
        StateChanged?.Invoke(s);
    }

    private async Task CleanupAsync()
    {
        var c = _connection;
        _connection = null;
        if (c is null) return;
        c.Disconnected -= OnDisconnected;
        c.ValueChanged -= OnValueChanged;
        try { await c.DisposeAsync(); } catch { /* déjà fermée */ }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
