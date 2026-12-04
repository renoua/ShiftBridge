using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform.Trainer;

namespace ShiftBridge.Presentation;

public sealed partial class MainViewModel
{
    // ---------- Trainer perdu ----------

    /// <summary>La liaison au trainer relayé est coupée (reconnexion en cours), quelle qu'en soit la durée.</summary>
    [ObservableProperty] private bool _isTrainerLost;
    /// <summary>Coupure de plus de 30 s : signalée sur l'Accueil, avec un conseil et un bouton « Relancer ».</summary>
    [ObservableProperty] private bool _isTrainerUnreachable;
    private string _trainerOutageText = "";
    private bool _outageCheckScheduled;

    private void RefreshTrainerOutage()
    {
        bool lost = _bridge.TrainerProxyActive && _bridge.TrainerLinkState == LinkState.Reconnecting;
        var outage = lost && _bridge.TrainerReconnectingSince is { } since ? DateTime.Now - since : TimeSpan.Zero;
        bool unreachable = lost && outage >= TrainerOutage.UnreachableAfter;
        _trainerOutageText = unreachable
            ? TrainerOutage.Describe(outage, _bridge.TrainerFailedAttempts, _bridge.TrainerSearchOutcome)
            : "";
        IsTrainerLost = lost;
        IsTrainerUnreachable = unreachable;

        // Un essai peut se terminer bien avant ou après les 30 s : on repasse au bon moment.
        if (!lost || unreachable || _outageCheckScheduled) return;
        _outageCheckScheduled = true;
        var wait = TrainerOutage.UnreachableAfter - outage + TimeSpan.FromMilliseconds(200);
        _ = Task.Delay(wait).ContinueWith(_ => _ui.Post(() =>
        {
            _outageCheckScheduled = false;
            RefreshTrainer();
        }), TaskScheduler.Default);
    }

    /// <summary>Essayer de reconnecter tout de suite, sans arrêter le virtual shifting.</summary>
    [RelayCommand]
    private void RetryTrainer() => _bridge.RetryTrainerNow();

    // ---------- Compatibilité du trainer ----------

    [ObservableProperty] private string _trainerCompatText = "";
    [ObservableProperty] private bool _hasTrainerCompat;
    [ObservableProperty] private bool _isTrainerCompatOpen;

    [RelayCommand]
    private void ToggleTrainerCompat() => IsTrainerCompatOpen = !IsTrainerCompatOpen;

    private void RefreshTrainerCompat()
    {
        TrainerCompatText = _bridge.TrainerCompatibility is { } c ? DescribeCompatibility(c) : "";
        HasTrainerCompat = TrainerCompatText.Length > 0;
    }

    public static string DescribeCompatibility(TrainerCompatibility c)
    {
        var lines = new List<string>
        {
            c.Control switch
            {
                TrainerControl.Ftms => Strings.Compat_ControlFtms,
                TrainerControl.FeC => Strings.Compat_ControlFec,
                _ => Strings.Compat_ControlNone,
            },
        };
        if (c.Control != TrainerControl.None)
            lines.Add(c.NativeActive ? Strings.Compat_NativeActive
                : c.OffersZwiftShifting ? Strings.Compat_NativeUnused : Strings.Compat_NativeAbsent);
        static string YesNo(bool value) => value ? Strings.Compat_Yes : Strings.Compat_No;
        lines.Add(c.Features is { } f
            ? Loc.Fmt(Strings.Compat_Features, YesNo(f.SupportsIndoorBikeSimulation), YesNo(f.SupportsPowerTarget), YesNo(f.HasCadence))
            : Strings.Compat_FeaturesUnknown);
        if (c.NotRelayed.Count > 0) lines.Add(Loc.Fmt(Strings.Compat_NotRelayed, string.Join(", ", c.NotRelayed)));
        return string.Join(Environment.NewLine, lines);
    }

    // ---------- Séance et batterie ----------

    [ObservableProperty] private string _sessionText = "";

    private void RefreshSession() => SessionText = Presentation.SessionText.Describe(_bridge.Session.Snapshot());

    /// <summary>Une manette passe sous le seuil de batterie (une fois par séance et par appareil) : à notifier par l'hôte.</summary>
    public event Action<string>? LowBatteryAlert;

    // ---------- Manette en échec ----------

    /// <summary>Relance la connexion d'une manette en erreur sans attendre le prochain essai.</summary>
    [RelayCommand]
    private async Task ReconnectControllerAsync(string? addressText)
    {
        if (_bridge.Controllers.FirstOrDefault(c => c.Info.AddressText == addressText) is not { } controller) return;
        var info = controller.Info;
        await _bridge.DisconnectAsync(info.Address);
        _bridge.Connect(info);
    }

    // ---------- Message des actions de diagnostic ----------

    private CancellationTokenSource? _reportStatusCts;

    /// <summary>« Diagnostic copié » disparaît au bout de 5 s : il restait affiché jusqu'à la fermeture.</summary>
    partial void OnReportStatusChanged(string value)
    {
        _reportStatusCts?.Cancel();
        _reportStatusCts = null;
        if (value.Length == 0) return;
        var cts = _reportStatusCts = new CancellationTokenSource();
        _ = Task.Delay(TimeSpan.FromSeconds(5), cts.Token).ContinueWith(
            _ => _ui.Post(() => { if (!cts.IsCancellationRequested) ReportStatus = ""; }),
            cts.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }
}
