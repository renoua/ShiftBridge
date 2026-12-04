using ShiftBridge.Core;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.Platform.Trainer;

public enum LinkState { Connecting, Connected, Reconnecting, Failed }

/// <summary>
/// Enveloppe une liaison trainer pour qu'elle survive aux coupures (fréquentes en Bluetooth) :
///  - reconnexion automatique avec attente croissante (1 s → 15 s, puis 60 s après 2 min d'échecs) ;
///  - arbre de services FIGÉ à la première découverte : après reconnexion l'appli voit exactement le même trainer ;
///  - abonnements aux notifications rétablis à chaque reconnexion ;
///  - chien de garde : si aucune notification n'arrive pendant <c>silenceTimeout</c> alors qu'on est abonné, la liaison est
///    considérée morte (une liaison Bluetooth peut se figer sans signaler de déconnexion).
/// Le contrôle FTMS est perdu à la coupure : c'est au proxy de le rejouer à la réception de <see cref="Reconnected"/>.
/// </summary>
public sealed class ReconnectingTrainerLink : IReconnectingLink
{
    private readonly Func<CancellationToken, Task<ITrainerLink>> _factory;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _maxDelay;
    private readonly TimeSpan _silenceTimeout;
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<Guid, List<(Guid Uuid, byte Props)>> _charsCache = [];
    private readonly HashSet<Guid> _subscribed = [];
    private List<Guid>? _servicesCache;
    private ITrainerLink? _inner;
    private bool _reconnecting;
    private long _lastNotificationTick;
    private volatile bool _disposed;
    private readonly TimeSpan _slowAfter;
    private readonly TimeSpan _slowDelay;
    private readonly TimeSpan _summaryInterval;
    private DateTime? _reconnectingSince;
    private int _failedAttempts;
    private CancellationTokenSource? _wait; // attente entre deux essais, interrompue par RetryNow

    public ReconnectingTrainerLink(Func<CancellationToken, Task<ITrainerLink>> factory,
        TimeSpan? initialDelay = null, TimeSpan? maxDelay = null, TimeSpan? silenceTimeout = null,
        TimeSpan? slowAfter = null, TimeSpan? slowDelay = null, TimeSpan? summaryInterval = null)
    {
        _slowAfter = slowAfter ?? TimeSpan.FromMinutes(2);
        _slowDelay = slowDelay ?? TimeSpan.FromSeconds(60);
        _summaryInterval = summaryInterval ?? TimeSpan.FromMinutes(5);
        _factory = factory;
        _initialDelay = initialDelay ?? TimeSpan.FromSeconds(1);
        _maxDelay = maxDelay ?? TimeSpan.FromSeconds(15);
        _silenceTimeout = silenceTimeout ?? TimeSpan.FromSeconds(12);
    }

    public LinkState State { get; private set; } = LinkState.Connecting;
    public int ReconnectCount { get; private set; }
    public bool IsConnected { get { lock (_lock) return State == LinkState.Connected && _inner?.IsConnected == true; } }
    /// <summary>Début de la coupure en cours ; null quand la liaison est établie.</summary>
    public DateTime? ReconnectingSince { get { lock (_lock) return _reconnectingSince; } }
    /// <summary>Essais de reconnexion infructueux depuis le début de la coupure en cours.</summary>
    public int FailedAttempts { get { lock (_lock) return _failedAttempts; } }
    /// <summary>Levé après chaque essai de reconnexion infructueux (l'interface met à jour la durée et le nombre d'essais).</summary>
    public event Action? ReconnectFailed;

    /// <summary>Coupure en cours : tente la reconnexion tout de suite, sans attendre l'essai suivant.</summary>
    public void RetryNow()
    {
        lock (_lock)
        {
            try { _wait?.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    public event Action<Guid, byte[]>? Notification;
    public event Action? Disconnected;
    public event Action? Reconnected;
    public event Action? Dropped;
    public event Action<LinkState>? StateChanged;
    public event Action<string>? Log;

    /// <summary>Première connexion : doit réussir (l'erreur est remontée à l'utilisateur) ; les suivantes sont automatiques.</summary>
    public async Task ConnectAsync(CancellationToken ct = default)
    {
        SetState(LinkState.Connecting);
        ITrainerLink link;
        try { link = await _factory(ct); }
        catch { SetState(LinkState.Failed); throw; }
        lock (_lock) { _inner = link; Attach(link); _lastNotificationTick = Environment.TickCount64; }
        SetState(LinkState.Connected);
        _ = WatchdogAsync();
    }

    // ---------- ITrainerLink ----------

    public async Task<List<Guid>> DiscoverServicesAsync()
    {
        lock (_lock) if (_servicesCache is not null) return [.. _servicesCache];
        var result = await Current().DiscoverServicesAsync();
        lock (_lock) _servicesCache = [.. result];
        return result;
    }

    public async Task<List<(Guid Uuid, byte Props)>> DiscoverCharacteristicsAsync(Guid service)
    {
        lock (_lock) if (_charsCache.TryGetValue(service, out var cached)) return [.. cached];
        var result = await Current().DiscoverCharacteristicsAsync(service);
        lock (_lock) _charsCache[service] = [.. result];
        return result;
    }

    public async Task<byte[]> ReadAsync(Guid characteristic)
    {
        var value = await Current().ReadAsync(characteristic);
        _probe ??= characteristic; // une caractéristique lisible : sert à vérifier qu'un trainer silencieux est encore là
        return value;
    }

    private Guid? _probe;
    public Task WriteAsync(Guid characteristic, byte[] value) => Current().WriteAsync(characteristic, value);

    public async Task EnableNotificationsAsync(Guid characteristic, bool enable = true)
    {
        ITrainerLink? inner; bool up;
        lock (_lock)
        {
            inner = _inner; up = State == LinkState.Connected && inner is not null;
            if (!enable) _subscribed.Remove(characteristic);
            // Pendant une coupure on se contente de mémoriser : l'abonnement est rétabli à la reconnexion.
            else if (!up) _subscribed.Add(characteristic);
        }
        if (!up) return;
        await inner!.EnableNotificationsAsync(characteristic, enable);
        // Mémorisé seulement une fois accepté : une caractéristique que le trainer refuse ne doit pas faire échouer chaque
        // reconnexion ultérieure (le trainer ne revenait jamais).
        if (enable) lock (_lock) _subscribed.Add(characteristic);
    }

    private ITrainerLink Current()
    {
        lock (_lock)
        {
            if (State != LinkState.Connected || _inner is null) throw new IOException(Strings.Err_TrainerNotConnected);
            return _inner;
        }
    }

    // ---------- Surveillance et reconnexion ----------

    private void Attach(ITrainerLink l)
    {
        l.Notification += OnInnerNotification;
        l.Disconnected += OnInnerDisconnected;
        l.Log += OnInnerLog;
    }

    private void Detach(ITrainerLink l)
    {
        l.Notification -= OnInnerNotification;
        l.Disconnected -= OnInnerDisconnected;
        l.Log -= OnInnerLog;
    }

    private void OnInnerNotification(Guid ch, byte[] value)
    {
        Interlocked.Exchange(ref _lastNotificationTick, Environment.TickCount64);
        Notification?.Invoke(ch, value);
    }

    private void OnInnerLog(string m) => Log?.Invoke(m);

    // Un gestionnaire qui lève ne doit jamais arrêter la reconnexion (la liaison ne reviendrait plus).
    private void Say(string message) { try { Log?.Invoke(message); } catch { } }

    private void Raise(Action? handlers, string what)
    {
        try { handlers?.Invoke(); }
        catch (Exception ex) { Say($"Trainer : erreur après {what} ({ex.Message})"); }
    }

    private void OnInnerDisconnected()
    {
        if (_disposed) return;
        BeginReconnect("liaison fermée par le trainer");
    }

    private async Task WatchdogAsync()
    {
        var period = TimeSpan.FromMilliseconds(Math.Max(50, _silenceTimeout.TotalMilliseconds / 4));
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await Task.Delay(period, _cts.Token);
                bool watch; ITrainerLink? inner;
                lock (_lock) { watch = State == LinkState.Connected && _subscribed.Count > 0; inner = _inner; }
                if (!watch || Environment.TickCount64 - Interlocked.Read(ref _lastNotificationTick) <= _silenceTimeout.TotalMilliseconds)
                    continue;
                // Silence : un trainer à l'arrêt ou en veille peut cesser d'envoyer sans être perdu. Une lecture qui répond
                // prouve que la liaison vit : on ne la coupe pas (ce qui ferait perdre le contrôle FTMS à l'appli).
                if (_probe is { } probe && inner is not null && await ProbeAsync(inner, probe))
                {
                    Interlocked.Exchange(ref _lastNotificationTick, Environment.TickCount64);
                    continue;
                }
                BeginReconnect($"aucune notification depuis {_silenceTimeout.TotalSeconds:0} s");
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task<bool> ProbeAsync(ITrainerLink inner, Guid characteristic)
    {
        try
        {
            await inner.ReadAsync(characteristic).WaitObservedAsync(TimeSpan.FromMilliseconds(Math.Max(500, _silenceTimeout.TotalMilliseconds / 4)), _cts.Token);
            return true;
        }
        catch { return false; }
    }

    private void BeginReconnect(string reason)
    {
        lock (_lock)
        {
            if (_reconnecting || _disposed) return;
            _reconnecting = true;
            _reconnectingSince = DateTime.Now;
            _failedAttempts = 0;
        }
        Say($"Liaison trainer perdue ({reason}) : reconnexion…");
        SetState(LinkState.Reconnecting);
        Raise(Dropped, "la coupure");
        _ = ReconnectLoopAsync();
    }

    private async Task ReconnectLoopAsync()
    {
        ITrainerLink? old;
        lock (_lock) { old = _inner; _inner = null; }
        if (old is not null) { Detach(old); try { await old.DisposeAsync(); } catch { } }

        var delay = _initialDelay;
        var ct = _cts.Token;
        long start = Environment.TickCount64, lastReport = start;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await WaitBeforeRetryAsync(delay, ct);
                var next = await _factory(ct);
                if (_disposed) { try { await next.DisposeAsync(); } catch { } return; } // arrêt pendant la connexion : ne pas laisser fuir la liaison
                // Coupure de la NOUVELLE liaison pendant la restauration : son signal passe par OnInnerDisconnected, ignoré
                // tant que _reconnecting est vrai ; on la retient ici pour la traiter une fois la reconnexion publiée.
                var dropped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnDropped() => dropped.TrySetResult();
                next.Disconnected += OnDropped;
                Attach(next);
                try { await RestoreSubscriptionsAsync(next); }
                catch { next.Disconnected -= OnDropped; Detach(next); try { await next.DisposeAsync(); } catch { } throw; }

                bool closed;
                lock (_lock)
                {
                    closed = _disposed;
                    if (!closed) { _inner = next; _reconnecting = false; _reconnectingSince = null; _failedAttempts = 0; ReconnectCount++; }
                }
                next.Disconnected -= OnDropped;
                if (closed) { Detach(next); try { await next.DisposeAsync(); } catch { } return; }
                Interlocked.Exchange(ref _lastNotificationTick, Environment.TickCount64);
                SetState(LinkState.Connected);
                Say($"Trainer reconnecté (reconnexion n°{ReconnectCount})");
                Raise(Reconnected, "la reconnexion");
                // Coupure survenue pendant que _reconnecting était encore vrai : son signal a été ignoré, on la traite ici.
                if (dropped.Task.IsCompleted || !next.IsConnected) BeginReconnect("liaison perdue juste après la reconnexion");
                return;
            }
            // Arrêt demandé uniquement : un délai de connexion dépassé lève aussi OperationCanceledException et doit être réessayé.
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                int attempts;
                lock (_lock) attempts = ++_failedAttempts;
                long now = Environment.TickCount64;
                // Trainer absent depuis longtemps : essais espacés.
                var slow = _slowDelay > _maxDelay ? _slowDelay : _maxDelay;
                bool slowDown = now - start >= _slowAfter.TotalMilliseconds && delay < slow;
                delay = now - start >= _slowAfter.TotalMilliseconds
                    ? slow
                    : TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, _maxDelay.TotalMilliseconds));
                // Une ligne au premier échec, puis un résumé de temps en temps : pas des centaines de fois la même chose.
                if (attempts == 1)
                    Say($"Reconnexion au trainer impossible : {ex.Message} (nouvel essai dans {delay.TotalSeconds:0.#} s)");
                else if (slowDown || now - lastReport >= _summaryInterval.TotalMilliseconds)
                {
                    lastReport = now;
                    Say($"Trainer toujours injoignable : {attempts} essais depuis {ReconnectingSince:HH:mm}, dernière erreur : {ex.Message} " +
                        $"(essai toutes les {delay.TotalSeconds:0.#} s)");
                }
                Raise(ReconnectFailed, "un essai de reconnexion");
            }
        }
    }

    private async Task WaitBeforeRetryAsync(TimeSpan delay, CancellationToken ct)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_lock) _wait = wait;
        try { await Task.Delay(delay, wait.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { } // RetryNow
        finally { lock (_lock) _wait = null; }
    }

    /// <summary>
    /// Rétablit les abonnements un par un : un refus isolé (caractéristique propre à un constructeur, appairage exigé…) est
    /// journalisé sans faire échouer la reconnexion. Échec seulement si la liaison est retombée ou si AUCUN abonnement n'a pu
    /// être rétabli (trainer inutilisable : on réessaie plus tard).
    /// </summary>
    private async Task RestoreSubscriptionsAsync(ITrainerLink next)
    {
        Guid[] toRestore; lock (_lock) toRestore = [.. _subscribed];
        int restored = 0;
        Exception? last = null;
        foreach (var ch in toRestore)
        {
            try { await next.EnableNotificationsAsync(ch); restored++; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                last = ex;
                Log?.Invoke($"Reconnexion : abonnement à {ch} refusé ({ex.Message})");
                if (!next.IsConnected) throw;
            }
        }
        if (toRestore.Length > 0 && restored == 0) throw last ?? new IOException(Strings.Err_TrainerNotConnected);
    }

    private void SetState(LinkState s)
    {
        lock (_lock) { if (State == s) return; State = s; }
        try { StateChanged?.Invoke(s); }
        catch (Exception ex) { Say($"Trainer : erreur au changement d'état ({ex.Message})"); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        ITrainerLink? inner;
        lock (_lock) { inner = _inner; _inner = null; }
        if (inner is not null) { Detach(inner); try { await inner.DisposeAsync(); } catch { } }
        Disconnected?.Invoke();
    }
}
