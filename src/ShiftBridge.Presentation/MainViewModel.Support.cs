using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShiftBridge.Core.Localization;
using ShiftBridge.Platform;
using ShiftBridge.Platform.Controllers;
using ShiftBridge.Platform.Trainer;

namespace ShiftBridge.Presentation;

/// <summary>Un problème détecté, affiché sur l'Accueil avec ce qu'il faut faire (bouton d'action facultatif).</summary>
public sealed record ProblemItem(string Text, string? ActionText, IRelayCommand? Action, string? Parameter = null)
{
    public bool HasAction => Action is not null && !string.IsNullOrEmpty(ActionText);
}

public sealed partial class MainViewModel
{
    // ---------- Diagnostic complet : rapport copiable, journal enregistrable ----------

    [ObservableProperty] private string _reportStatus = "";

    /// <summary>Copie le rapport de diagnostic (état complet + fin du journal) : à coller dans une issue GitHub.</summary>
    [RelayCommand]
    private void CopyDiagnosticReport()
    {
        _host.CopyText(DiagnosticReport.Build(TakeSnapshot()));
        ReportStatus = Strings.Report_Copied;
    }

    /// <summary>Enregistre (ou partage, sous Android) le journal complet de la séance dans un fichier texte.</summary>
    [RelayCommand]
    private async Task SaveLogAsync()
    {
        try
        {
            string text = DiagnosticReport.Build(TakeSnapshot(allLines: true));
            bool saved = await _host.SaveTextFileAsync($"shiftbridge-{DateTime.Now:yyyyMMdd-HHmm}.txt", text);
            ReportStatus = saved ? Strings.Report_Saved : "";
        }
        catch (Exception ex) { ReportStatus = Loc.Fmt(Strings.Report_SaveFailed, ex.Message); }
    }

    private DiagnosticSnapshot TakeSnapshot(bool allLines = false)
    {
        var outputs = new List<string>
        {
            $"Bluetooth : {(EnableBle ? BleStatus : Strings.Status_Off)}",
            $"Réseau (OBC TCP) : {(EnableNetwork ? NetworkStatus : Strings.Status_Off)}",
            $"DirCon : {(EnableDirCon ? DirConStatus : Strings.Status_Off)}",
        };
        var controllers = _bridge.Controllers.Select(c => new DiagnosticDevice(
            _bridge.CustomName(c.Info.AddressText) ?? c.Info.Name,
            c.Info is DiscoveredZwiftDevice z ? $"Zwift {z.Type.Model} {z.Type.Side}" : c.Info.Kind.ToString(),
            c.State.ToString() + (c.IsRunning ? "" : " (arrêtée)"),
            c.BatteryPercent, c.FirmwareVersion, c.Info.Rssi)).ToList();
        // Entrées locales (clavier, télécommandes HID appairées dans Windows, manettes de jeu) : sans elles, un rapport où une
        // télécommande multimédia « n'est pas trouvée » ne disait pas si l'écoute du clavier était seulement activée.
        if (HasLocalInput)
            controllers.AddRange(_bridge.LocalInput.Devices.Select(d =>
                new DiagnosticDevice(d.Name, $"entrée locale ({d.Kind})", "active", null, null, 0)));

        string trainer = !_bridge.TrainerProxyActive
            ? $"Proxy arrêté ({(UseBluetooth ? "Bluetooth" : "Wi-Fi")}, trainer choisi : {(UseBluetooth ? SelectedBleTrainer?.Name : SelectedTrainer?.Name ?? TrainerHost) ?? "aucun"})"
            : $"Proxy actif : {TrainerStatus} · pilotage {_bridge.TrainerControlMode} · natif {(_bridge.TrainerNativeActive ? "oui" : "non")} · "
              + $"appli reliée au trainer : {(_bridge.TrainerProxyHasApp ? "oui" : "non")} · liaison {_bridge.TrainerLinkState}";
        string hr = HeartRateConnected ? $"{_bridge.HeartRateName} ({_bridge.HeartRateState})" : "aucun";

        var settings = new List<(string, string)>
        {
            ("Vitesse", $"{_bridge.Gear.Gear}/{_bridge.Gear.GearCount}, rapport {_bridge.GearRatio:0.00}, braquet {_bridge.Drivetrain}"),
            ("L'appli gère les vitesses", _bridge.AppHandlesShifting ? "oui" : "non"),
            ("Mode natif Zwift", _config.NativeZwiftMode ? "oui" : "non"),
            ("Correction du rapport natif", $"{_config.NativeGearOffset} vitesse(s)"),
            ("Pente seule", _config.SlopeOnlyMode ? "oui" : "non"),
            ("Rapport envoyé à l'appli", _config.ReportGearToApp ? "oui" : "non"),
            ("Profil actif", _bridge.ActiveProfileKey.Length > 0 ? _bridge.ActiveProfileKey : "par défaut"),
            ("Réglages trainer du profil", _bridge.TrainerSettingsProfileName ?? "non"),
            ("Reconnexion automatique", _config.AutoReconnect ? "oui" : "non"),
            ("Clavier et télécommandes HID", HasLocalInput ? (_config.KeyboardInputEnabled ? "oui" : "non") : "non disponible"),
            ("Manettes de jeu", HasLocalInput ? (_config.GamepadInputEnabled ? "oui" : "non") : "non disponible"),
            ("Mode Click v2", _config.ClickV2Mode.ToString()),
            ("Seuils palettes Play / Ride", $"{_config.PlayPaddleThreshold} % / {_config.RidePaddleThreshold} %"),
            ("SRAM AXS avancé", _config.SramAxsAdvanced ? "oui" : "non"),
            ("Langue / unités", $"{_config.Language ?? "auto"} / {_config.Units}"),
        };

        var lines = _logLines.ToList();
        var recent = allLines ? lines : lines.Skip(Math.Max(0, lines.Count - 80)).ToList();
        return new DiagnosticSnapshot(_host.AppVersion, $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})",
            _host.IsBluetoothOn, _host.IsWifiOn, outputs, _bridge.ConnectedAppId, controllers, trainer,
            _bridge.TrainerCompatibilityReport, hr, settings, recent, CrashLog.ReadTail());
    }

    // ---------- Dépannage guidé (Accueil) ----------
    // Problèmes déduits des états existants, chacun avec la marche à suivre : l'utilisateur n'a plus à lire le journal.

    public ObservableCollection<ProblemItem> Problems { get; } = [];
    [ObservableProperty] private bool _hasProblems;

    /// <summary>Instant (TickCount64) depuis lequel le proxy tourne sans appli reliée au trainer ; 0 = sans objet.</summary>
    private long _proxyWithoutAppSince;
    private const int ProxyWithoutAppDelayMs = 60_000;
    private bool _proxyCheckScheduled;

    /// <summary>Le proxy tourne depuis au moins 60 s sans qu'aucune appli n'utilise « ShiftBridge Trainer ».</summary>
    [ObservableProperty] private bool _showTrainerChecklist;

    private void RefreshProblems()
    {
        var list = new List<ProblemItem>();

        if (IsTrainerUnreachable)
            list.Add(new ProblemItem(_trainerOutageText, Strings.Trainer_Retry, RetryTrainerCommand));

        foreach (var c in _bridge.Controllers.Where(c => c.State == ControllerState.Error))
        {
            string text = Loc.Fmt(Strings.Problem_ControllerError, _bridge.CustomName(c.Info.AddressText) ?? c.Info.Name);
            if (c.Problem is { Length: > 0 } why) text += " " + why;
            list.Add(new ProblemItem(text, Strings.Problem_Reconnect, ReconnectControllerCommand, c.Info.AddressText));
        }

        if (_hrFailed && !HeartRateConnected && ConnectHeartRateCommand.CanExecute(null))
            list.Add(new ProblemItem(Strings.Problem_HeartRate, Strings.Problem_Retry, ConnectHeartRateCommand));

        foreach (var c in _bridge.Controllers.Where(c => c.State == ControllerState.Locked))
            list.Add(new ProblemItem(Loc.Fmt(Strings.Problem_Locked, _bridge.CustomName(c.Info.AddressText) ?? c.Info.Name),
                Strings.Problem_OpenDevices, NavigateCommand, Pages.Devices));

        foreach (var c in _bridge.Controllers.Where(c => c.State == ControllerState.Connected && c.BatteryPercent < BridgeService.LowBatteryPercent))
            list.Add(new ProblemItem(Loc.Fmt(Strings.Problem_LowBattery, _bridge.CustomName(c.Info.AddressText) ?? c.Info.Name, c.BatteryPercent ?? 0),
                Strings.Problem_OpenDevices, NavigateCommand, Pages.Devices));

        if (_bridge.TrainerProxyActive && _bridge.TrainerControlMode == ShiftBridge.Core.Trainer.TrainerControl.None)
            list.Add(new ProblemItem(Strings.Problem_NoControl, Strings.Problem_OpenTrainer, NavigateCommand, Pages.Trainer));

        // Proxy sans appli depuis une minute : l'appli a sans doute été appairée au trainer lui-même, ou garde son virtual shifting.
        if (_bridge.TrainerProxyActive && !_bridge.TrainerProxyHasApp)
        {
            long now = Environment.TickCount64;
            if (_proxyWithoutAppSince == 0) _proxyWithoutAppSince = now;
            long waited = now - _proxyWithoutAppSince;
            ShowTrainerChecklist = waited >= ProxyWithoutAppDelayMs;
            if (ShowTrainerChecklist)
                list.Add(new ProblemItem(Strings.Problem_NoTrainerApp, Strings.Problem_OpenTrainer, NavigateCommand, Pages.Trainer));
            else ScheduleProblemCheck(ProxyWithoutAppDelayMs - waited);
        }
        else { _proxyWithoutAppSince = 0; ShowTrainerChecklist = false; }

        if (EnableBle && _ble is null && _bleUnavailableText == Strings.Ble_Unavailable && _tcp is null && _dircon is null)
            list.Add(new ProblemItem(Strings.Problem_NoPeripheral, Strings.Problem_OpenApps, NavigateCommand, Pages.Apps));

        if ((EnableNetwork || EnableDirCon || (_bridge.TrainerProxyActive && !UseBluetooth)) && !_host.IsWifiOn)
            list.Add(new ProblemItem(Strings.Problem_NoNetwork, Strings.Problem_OpenWifi, RequestWifiOnCommand));

        ListMerge.Apply(Problems, list, p => p.Text, (a, b) => a == b);
        HasProblems = Problems.Count > 0;
    }

    /// <summary>Repasse sur la liste au bon moment (sans minuteur permanent) : quand l'attente de l'appli aura dépassé une minute.</summary>
    private void ScheduleProblemCheck(long delayMs)
    {
        if (_proxyCheckScheduled) return;
        _proxyCheckScheduled = true;
        _ = Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1000, delayMs + 200))).ContinueWith(_ => _ui.Post(() =>
        {
            _proxyCheckScheduled = false;
            RefreshProblems();
        }), TaskScheduler.Default);
    }

    [RelayCommand]
    private void RequestWifiOn() => _host.RequestWifiOn();
}
