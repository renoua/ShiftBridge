namespace ShiftBridge.Core;

/// <summary>Résumé de la séance. La puissance moyenne ne compte que les mesures prises en pédalant.</summary>
public sealed record SessionSnapshot(TimeSpan Duration, int Shifts, int Reconnections, int? AveragePowerW);

/// <summary>
/// Compteurs de la séance en cours. Elle commence au premier changement de vitesse ou au premier coup de pédale, s'arrête au
/// dernier ; après <see cref="IdleGap"/> sans rien, l'activité suivante en ouvre une nouvelle (appli restée ouverte, service
/// Android qui vit plusieurs jours).
/// </summary>
public sealed class SessionStats
{
    public static readonly TimeSpan IdleGap = TimeSpan.FromMinutes(30);

    private readonly object _lock = new();
    private readonly HashSet<string> _batteryAlerted = [];
    private DateTime? _start;
    private DateTime _last;
    private int _shifts, _reconnections, _powerSamples;
    private long _powerSum;

    public void AddShift(DateTime now)
    {
        lock (_lock) { Touch(now); _shifts++; }
    }

    /// <summary>Un échantillon par seconde ; l'arrêt (0 W) ne prolonge pas la séance.</summary>
    public void AddPower(int watts, DateTime now)
    {
        if (watts <= 0) return;
        lock (_lock) { Touch(now); _powerSum += watts; _powerSamples++; }
    }

    /// <summary>Une reconnexion du trainer : comptée pendant une séance, mais n'est pas une activité.</summary>
    public void AddReconnection()
    {
        lock (_lock) if (_start is not null) _reconnections++;
    }

    /// <summary>Vrai la première fois qu'un appareil est signalé en batterie faible pendant la séance.</summary>
    public bool TryAlertBattery(string device)
    {
        lock (_lock) return _batteryAlerted.Add(device);
    }

    public SessionSnapshot? Snapshot()
    {
        lock (_lock)
            return _start is { } start
                ? new SessionSnapshot(_last - start, _shifts, _reconnections,
                    _powerSamples > 0 ? (int)Math.Round((double)_powerSum / _powerSamples) : null)
                : null;
    }

    private void Touch(DateTime now)
    {
        if (_start is not null && now - _last > IdleGap)
        {
            _start = null;
            _shifts = _reconnections = _powerSamples = 0;
            _powerSum = 0;
            _batteryAlerted.Clear();
        }
        _start ??= now;
        _last = now;
    }
}
