using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShiftBridge.Core.Config;
using ShiftBridge.Core.Controllers;
using ShiftBridge.Core.Gears;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Mapping;
using ShiftBridge.Core.Obc;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform;
using ShiftBridge.Platform.Ble;
using ShiftBridge.Platform.Controllers;
using ShiftBridge.Platform.Input;
using ShiftBridge.Platform.Obc;
using ShiftBridge.Platform.Sensors;
using ShiftBridge.Platform.Trainer;

namespace ShiftBridge.Presentation;

public sealed partial class MainViewModel
{
    // ---------- Connexion aux applis ----------

    partial void OnEnableBleChanged(bool value) { if (!_loading) { _config.EnableBle = value; _ = ApplyTransportsAsync(); } }
    partial void OnEnableNetworkChanged(bool value) { if (!_loading) { _config.EnableNetwork = value; _ = ApplyTransportsAsync(); } }
    partial void OnEnableDirConChanged(bool value) { if (!_loading) { _config.EnableDirCon = value; _ = ApplyTransportsAsync(); } }

    // Lancé sans attente à chaque case cochée : deux appels ne doivent pas se croiser (deux serveurs du même type, état incohérent).
    private readonly SemaphoreSlim _transportsGate = new(1, 1);

    private async Task ApplyTransportsAsync()
    {
        await _transportsGate.WaitAsync();
        try { await ApplyTransportsCoreAsync(); }
        catch (Exception ex) { ReportError(Loc.Fmt(Strings.Log_TransportsFailed, ex.Message)); }
        finally { _transportsGate.Release(); }
    }

    private async Task ApplyTransportsCoreAsync()
    {
        if (EnableNetwork && _tcp is null)
        {
            _tcp = new ObcTcpServer(mdns: _mdns?.CreateAdvertiser());
            await _bridge.AddTransportAsync(_tcp);
            if (!_bridge.Transports.Contains(_tcp)) _tcp = null; // échec de démarrage
        }
        else if (!EnableNetwork && _tcp is not null)
        {
            await _bridge.RemoveTransportAsync(_tcp);
            _tcp = null;
        }

        if (EnableDirCon && _dircon is null)
        {
            _dircon = new DirConServer(_mdns?.CreateAdvertiser());
            await _bridge.AddTransportAsync(_dircon);
            if (!_bridge.Transports.Contains(_dircon)) _dircon = null;
        }
        else if (!EnableDirCon && _dircon is not null)
        {
            await _bridge.RemoveTransportAsync(_dircon);
            _dircon = null;
        }

        if (EnableBle && _ble is null)
        {
            // Pas de « return » : les réglages réseau/DirCon ci-dessus doivent quand même être sauvegardés.
            if (!_host.IsBluetoothOn)
                _bleUnavailableText = Strings.Ble_WaitingBluetooth; // relancée par OnBluetoothTurnedOn, et non « non disponible » pour de bon
            else if (!await _bridge.Platform.IsPeripheralSupportedAsync())
                _bleUnavailableText = Strings.Ble_Unavailable;
            else
            {
                _bleUnavailableText = null;
                _ble = _bridge.Platform.CreateObcPeripheral();
                await _bridge.AddTransportAsync(_ble);
                if (!_bridge.Transports.Contains(_ble)) _ble = null;
            }
        }
        else if (!EnableBle && _ble is not null)
        {
            await _bridge.RemoveTransportAsync(_ble);
            _ble = null;
        }

        RefreshTransportStatus();
        SaveConfig();
    }

    /// <summary>
    /// « Choisissez “DESKTOP-AB12” » quand l'OBC Bluetooth est actif : Windows et Android annoncent le nom Bluetooth de l'appareil,
    /// pas « ShiftBridge », et l'utilisateur ne le retrouverait pas dans la liste de son appli.
    /// </summary>
    private string? BleNameHint() =>
        _ble?.AdvertisedName is { Length: > 0 } name ? Loc.Fmt(Strings.App_ChooseBleName, name) : null;

    /// <summary>
    /// Sortie Bluetooth voulue mais absente : adaptateur incapable d'être périphérique (« non disponible »), ou Bluetooth éteint
    /// (« en attente »). Ce statut ne doit pas être écrasé par le statut ordinaire.
    /// </summary>
    private string? _bleUnavailableText;

    /// <summary>
    /// Recrée la sortie Bluetooth vers l'appli. Après une coupure du Bluetooth, une mise en veille ou un lancement Bluetooth
    /// éteint, l'annonce de l'ancienne sortie est perdue pour de bon : l'appli ne voyait plus ShiftBridge (chaque appui finissait
    /// en « Notification BLE échouée ») jusqu'à décocher puis recocher l'option.
    /// </summary>
    private async Task RestartBleTransportAsync()
    {
        if (!EnableBle) return;
        await _transportsGate.WaitAsync();
        try
        {
            if (_ble is { } old)
            {
                _ble = null;
                await _bridge.RemoveTransportAsync(old);
            }
            await ApplyTransportsCoreAsync();
            if (_ble is not null) OnUi(() => AppendLog("Sortie Bluetooth vers l'appli relancée."));
        }
        catch (Exception ex) { ReportError(Loc.Fmt(Strings.Log_TransportsFailed, ex.Message)); }
        finally { _transportsGate.Release(); }
    }

    private void RefreshTransportStatus()
    {
        string Describe(IObcTransport? t, string off, string waiting)
        {
            if (t is null) return off;
            if (!t.HasClient) return waiting;
            return t.CurrentAppInfo is { } i ? Loc.Fmt(Strings.Status_ConnectedTo, $"{i.AppId} {i.AppVersion}".Trim()).Trim() : Strings.App_Connected;
        }

        if (EnableBle && _ble is null && _bleUnavailableText is { } unavailable) BleStatus = unavailable;
        else
        {
            _bleUnavailableText = null;
            BleStatus = Describe(_ble, Strings.Status_Off,
                BleNameHint() is { } hint ? $"{Strings.Status_WaitingApp} {hint}" : Strings.Status_WaitingApp);
        }
        NetworkStatus = _tcp is null
            ? Strings.Status_Off
            : Describe(_tcp, "", Loc.Fmt(Strings.Status_WaitingPort, _tcp.Port));
        DirConStatus = _dircon is null
            ? Strings.Status_Off
            : Describe(_dircon, "", Loc.Fmt(Strings.Status_WaitingPort, _dircon.Port));
        LocalAddressText = LocalNetwork.Describe(LocalNetwork.GetIPv4Addresses(),
            (Strings.Net_ObcNetwork, _tcp?.Port ?? 0), ("DirCon", _dircon?.Port ?? 0));
        OnPropertyChanged(nameof(OnboardingAppText)); // le nom Bluetooth annoncé peut avoir changé
        RefreshSummaries();
    }

    /// <summary>Adresses et ports à saisir dans l'appli d'entraînement si elle ne trouve pas ShiftBridge toute seule.</summary>
    [ObservableProperty] private string _localAddressText = "";

    // Boutons de test : le même chemin qu'une vraie touche (proxy trainer compris : avec lui, c'est la résistance du trainer qui
    // change, pas l'appli qui reçoit +/−). Grisés tant qu'aucune appli n'est connectée : ils ne faisaient alors rien, sans le dire.
    private bool CanTestShift() => AppState == UiState.Ok;

    [RelayCommand(CanExecute = nameof(CanTestShift))]
    private void TestShiftUp() => _bridge.Shift(ObcButtonId.ShiftUp);

    [RelayCommand(CanExecute = nameof(CanTestShift))]
    private void TestShiftDown() => _bridge.Shift(ObcButtonId.ShiftDown);

    partial void OnAppStateChanged(UiState value)
    {
        TestShiftUpCommand.NotifyCanExecuteChanged();
        TestShiftDownCommand.NotifyCanExecuteChanged();
    }
}
