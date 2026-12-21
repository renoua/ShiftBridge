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
using ShiftBridge.Core.Zwift;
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
    // ---------- Touches ----------

    // Clés de ressources (groupe, libellé, info-bulle) : résolues à la construction, dans la langue courante.
    private static readonly (PhysicalButton B, string Group, string Label, string? Tip)[] ButtonLayout =
    [
        (PhysicalButton.ClickPlus, "BtnGroup_Click", "Btn_Plus", null),
        (PhysicalButton.ClickMinus, "BtnGroup_Click", "Btn_Minus", null),
        (PhysicalButton.RightShiftUp, "BtnGroup_Right", "Btn_SideOrShiftUp", "Tip_RightShiftUp"),
        (PhysicalButton.RightShiftDown, "BtnGroup_Right", "Btn_ShiftDown", "Tip_RideOnly"),
        (PhysicalButton.RightPaddle, "BtnGroup_Right", "Btn_Paddle", null),
        (PhysicalButton.RightY, "BtnGroup_Right", "Btn_Y", null),
        (PhysicalButton.RightZ, "BtnGroup_Right", "Btn_Z", null),
        (PhysicalButton.RightA, "BtnGroup_Right", "Btn_A", null),
        (PhysicalButton.RightB, "BtnGroup_Right", "Btn_B", null),
        (PhysicalButton.RightPowerUp, "BtnGroup_Right", "Btn_PowerUp", null),
        (PhysicalButton.RightOnOff, "BtnGroup_Right", "Btn_OnOff", null),
        (PhysicalButton.LeftShiftUp, "BtnGroup_Left", "Btn_ShiftUp", "Tip_LeftShiftUp"),
        (PhysicalButton.LeftShiftDown, "BtnGroup_Left", "Btn_SideOrShiftDown", "Tip_LeftShiftDown"),
        (PhysicalButton.LeftPaddle, "BtnGroup_Left", "Btn_Paddle", null),
        (PhysicalButton.LeftUp, "BtnGroup_Left", "Pad_DPadUp", null),
        (PhysicalButton.LeftDown, "BtnGroup_Left", "Pad_DPadDown", null),
        (PhysicalButton.LeftLeft, "BtnGroup_Left", "Pad_DPadLeft", null),
        (PhysicalButton.LeftRight, "BtnGroup_Left", "Pad_DPadRight", null),
        (PhysicalButton.LeftPowerUp, "BtnGroup_Left", "Btn_PowerUp", null),
        (PhysicalButton.LeftOnOff, "BtnGroup_Left", "Btn_OnOff", null),
    ];

    private static string LocalInputGroup => Strings.Btn_GroupLocal;

    private void BuildButtonRows()
    {
        SyncZwiftRows(rebuild: false);
        // Touches clavier / manette / joystick déjà assignées dans le profil.
        if (HasLocalInput)
            foreach (var key in _editProfile.Bindings.Keys.Where(k => k.IsLocalInput).OrderBy(k => k.Id, StringComparer.Ordinal))
                AddLocalRow(key, rebuild: false);
        AddControllerRows(); // appelle RebuildButtonGroups si besoin
        RebuildButtonGroups();
    }

    // ---- Manettes Zwift : seules les touches des modèles déjà vus sont proposées ----
    // Un propriétaire de Click ou de télécommande voyait une vingtaine de lignes Play / Ride qui ne réagissent jamais. Tant
    // qu'aucun modèle Zwift n'a été vu (première utilisation, ancienne configuration), toutes restent proposées.

    private readonly HashSet<PhysicalButton> _shownZwift = [];

    /// <summary>La touche existe sur au moins un des modèles Zwift déjà connectés (tous, si aucun ne l'a encore été).</summary>
    public static bool ZwiftButtonApplies(PhysicalButton b, IReadOnlyCollection<ZwiftModel> seen)
    {
        if (seen.Count == 0) return true;
        bool play = seen.Contains(ZwiftModel.Play), ride = seen.Contains(ZwiftModel.Ride), clickV2 = seen.Contains(ZwiftModel.ClickV2);
        return b switch
        {
            PhysicalButton.ClickPlus or PhysicalButton.ClickMinus => seen.Contains(ZwiftModel.Click),
            // La Click v2 a la croix à gauche, A / B / Y / Z à droite et une gâchette de chaque côté.
            PhysicalButton.RightShiftUp
                or PhysicalButton.RightA or PhysicalButton.RightB or PhysicalButton.RightY or PhysicalButton.RightZ
                or PhysicalButton.LeftUp or PhysicalButton.LeftDown or PhysicalButton.LeftLeft or PhysicalButton.LeftRight
                => play || ride || clickV2,
            PhysicalButton.LeftShiftUp => ride || clickV2,
            PhysicalButton.RightShiftDown => ride,
            // Le power-up n'existe que sur le Ride (bits du buttonMap) : le Play ne l'émet jamais.
            PhysicalButton.LeftPowerUp or PhysicalButton.RightPowerUp => ride,
            // Bouton latéral du Play gauche, palettes et marche / arrêt.
            _ => play || ride,
        };
    }

    /// <summary>
    /// Ajoute, à leur place dans la disposition, les lignes Zwift devenues utiles (nouveau modèle connecté) et retire celles qui
    /// ne le sont plus (premier modèle connecté : les autres disparaissent). Les assignations du profil ne sont pas touchées.
    /// Vrai si la liste a changé.
    /// </summary>
    private bool SyncZwiftRows(bool rebuild = true)
    {
        List<ZwiftModel> seen;
        lock (_config.SyncRoot) seen = [.. _config.KnownZwiftModels];
        ShowClickV2Mode = seen.Contains(ZwiftModel.ClickV2);
        foreach (var p in PaddleSettings) p.IsVisible = seen.Contains(p.Model);
        bool added = false;
        foreach (var (b, _, _, _) in ButtonLayout)
        {
            if (!_shownZwift.Contains(b) || ZwiftButtonApplies(b, seen)) continue;
            if (_rowByButton.TryGetValue(b, out var stale)) RemoveRow(stale, rebuild: false);
            _shownZwift.Remove(b);
            added = true;
        }
        int index = 0; // position dans ButtonRows : les lignes Zwift sont en tête, dans l'ordre de ButtonLayout
        foreach (var (b, group, label, tip) in ButtonLayout)
        {
            if (_shownZwift.Contains(b)) { index++; continue; }
            if (!ZwiftButtonApplies(b, seen)) continue;
            ButtonKey key = b;
            var row = new ButtonRowViewModel(key, Loc.Get(group), Loc.Get(label), tip is null ? null : Loc.Get(tip), Actions,
                ItemFor(key), OnRowChanged, RepeatFor(key), TargetFor(key), StepsFor(key));
            _rowByButton[key] = row;
            ButtonRows.Insert(Math.Min(index, ButtonRows.Count), row);
            _shownZwift.Add(b);
            index++;
            added = true;
        }
        if (added && rebuild) RebuildButtonGroups();
        return added;
    }

    private void RebuildButtonGroups() =>
        ButtonGroups = [.. ButtonRows.GroupBy(r => r.Group).Select(g => new ButtonGroupViewModel(g.Key, [.. g]))];

    private IReadOnlyList<ButtonGroupViewModel> _buttonGroups = [];

    /// <summary>Les mêmes lignes regroupées par manette (gauche/droite…), pour les interfaces sans liste groupée native.</summary>
    public IReadOnlyList<ButtonGroupViewModel> ButtonGroups
    {
        get => _buttonGroups;
        private set { _buttonGroups = value; OnPropertyChanged(); }
    }

    // ---- Manettes BLE non Zwift : leurs touches n'apparaissent qu'une fois le modèle connu ----

    private readonly HashSet<ControllerKind> _shownKinds = [];

    private HashSet<ControllerKind> KindsToShow()
    {
        HashSet<ControllerKind> kinds = [];
        lock (_config.SyncRoot) foreach (var k in _config.KnownControllerKinds.Values) kinds.Add(k);
        foreach (var c in _bridge.Controllers) kinds.Add(c.Info.Kind);
        foreach (var key in _editProfile.Bindings.Keys.ToArray())
            if (key.TryAsController(out var kind, out _)) kinds.Add(kind);
        kinds.Remove(ControllerKind.Zwift);
        return kinds;
    }

    /// <summary>Ajoute les lignes de touches des modèles de manette connus (une seule fois par modèle). Vrai si des lignes ont été ajoutées.</summary>
    private bool AddControllerRows()
    {
        bool added = false;
        foreach (var kind in KindsToShow().OrderBy(k => k))
        {
            if (!_shownKinds.Add(kind)) continue;
            foreach (var (name, labelKey) in kind.Buttons())
            {
                if (kind == ControllerKind.SramAxs && !IsAxsButtonForMode(name, _config.SramAxsAdvanced)) continue;
                ButtonKey key = ButtonKey.Controller(kind, name);
                var row = new ButtonRowViewModel(key, Loc.Get("Model_" + kind), Loc.Get(labelKey), null, Actions, ItemFor(key),
                    OnRowChanged, RepeatFor(key), TargetFor(key), StepsFor(key));
                _rowByButton[key] = row;
                ButtonRows.Add(row);
            }
            added = true;
        }
        if (added) RebuildButtonGroups();
        return added;
    }

    /// <summary>
    /// Touches SRAM AXS réellement émises dans le mode choisi : simple/double appui en mode simple, pignon plus petit/plus grand
    /// (Up/Down) en mode avancé. Afficher les autres ne ferait que des lignes qui ne réagissent jamais.
    /// </summary>
    public static bool IsAxsButtonForMode(string name, bool advanced) =>
        advanced ? name is "Up" or "Down" : name is "Single" or "Double";

    /// <summary>Reconstruit les lignes AXS après un changement de mode (les assignations du profil ne sont pas touchées).</summary>
    private void RefreshAxsRows()
    {
        if (!_shownKinds.Remove(ControllerKind.SramAxs)) return;
        foreach (var row in ButtonRows.Where(r => r.Button.TryAsController(out var k, out _) && k == ControllerKind.SramAxs).ToList())
            RemoveRow(row);
        if (!AddControllerRows()) RebuildButtonGroups();
    }

    private ActionItem? ItemFor(ButtonKey b)
    {
        var id = _editProfile.Bindings.TryGetValue(b, out var binding) && binding.Actions.Count > 0
            ? binding.Actions[0] : ObcButtonId.None;
        return Actions.FirstOrDefault(a => a.Id == id) ?? Actions[0];
    }

    private bool RepeatFor(ButtonKey b) =>
        _editProfile.Bindings.TryGetValue(b, out var binding) && binding.RepeatOnHold;

    private int TargetFor(ButtonKey b) =>
        _editProfile.Bindings.TryGetValue(b, out var binding) ? binding.GearTarget : 0;

    private int StepsFor(ButtonKey b) =>
        _editProfile.Bindings.TryGetValue(b, out var binding) ? binding.GearSteps : 0;

    private void OnRowChanged(ButtonRowViewModel row)
    {
        if (_loading) return;
        if (row.Selected is null || row.Selected.Id == ObcButtonId.None)
            _editProfile.RemoveBinding(row.Button);
        else
        {
            // Les délais par touche ne servent plus (la vitesse de répétition est globale) : on les conserve tels quels.
            var previous = _editProfile.Bindings.GetValueOrDefault(row.Button);
            _editProfile.SetBinding(row.Button, new ButtonBinding
            {
                Actions = [row.Selected.Id],
                RepeatOnHold = row.RepeatOnHold && row.CanRepeat,
                RepeatDelayMs = previous?.RepeatDelayMs ?? 500,
                RepeatIntervalMs = previous?.RepeatIntervalMs ?? 250,
                GearTarget = row.CanTarget ? row.GearTarget : 0,
                GearSteps = row.CanStep ? row.GearSteps : 0,
            });
        }
        SaveConfig();
        _bridge.RefreshLocalInput(); // la liste des touches écoutées / avalées dépend des assignations
        RefreshSummaries();
    }

    [RelayCommand]
    private async Task ResetProfileAsync()
    {
        if (!await _host.ConfirmAsync(Strings.Profile_ConfirmReset, Strings.Buttons_Reset, destructive: true)) return;
        _bridge.ResetProfile(_editKey); // un profil neuf remplace l'ancien d'un bloc : le mapping ne voit jamais un état à moitié vidé
        _editProfile = _bridge.GetProfile(_editKey);
        ReloadRows(); // les touches clavier/manette ajoutées disparaissent avec leurs assignations
        SaveConfig();
        _bridge.RefreshLocalInput();
        RefreshSummaries();
    }

    /// <summary>Recharge les lignes de l'onglet Touches d'après le profil édité (changement de profil, réinitialisation).</summary>
    private void ReloadRows()
    {
        foreach (var r in ButtonRows.Where(r => r.CanRemove).ToList()) RemoveRow(r, rebuild: false);
        if (HasLocalInput)
            foreach (var key in _editProfile.Bindings.Keys.Where(k => k.IsLocalInput).OrderBy(k => k.Id, StringComparer.Ordinal))
                AddLocalRow(key, rebuild: false);
        foreach (var r in ButtonRows.Where(r => !r.CanRemove))
            r.SetSilently(ItemFor(r.Button), RepeatFor(r.Button), TargetFor(r.Button), StepsFor(r.Button));
        RebuildButtonGroups();
    }

    // ---------- Profils par appli ----------

    /// <summary>« Par défaut » puis un profil par appli d'entraînement : celui qu'on modifie dans l'onglet Touches.</summary>
    public ObservableCollection<ProfileOption> ProfileOptions { get; } = [];

    [ObservableProperty] private ProfileOption? _selectedProfileOption;
    /// <summary>Profil que ShiftBridge utilise en ce moment (celui de l'appli connectée, ou le profil par défaut).</summary>
    [ObservableProperty] private string _activeProfileText = "";
    [ObservableProperty] private string _createAppProfileText = "";
    /// <summary>L'appli que ShiftBridge a détectée (nom annoncé dans App Info), ou pourquoi aucun profil ne peut lui être proposé.</summary>
    [ObservableProperty] private string _connectedAppText = "";
    /// <summary>Une appli est connectée et n'a pas encore de profil : on propose d'en créer un.</summary>
    [ObservableProperty] private bool _canCreateAppProfile;
    /// <summary>Le profil modifié est celui d'une appli (le profil par défaut ne se supprime pas).</summary>
    [ObservableProperty] private bool _canDeleteProfile;
    private bool _profileRefreshing;

    /// <summary>
    /// L'utilisateur a choisi lui-même le profil à modifier : l'éditeur ne suit plus le profil actif. Tant qu'il ne l'a pas fait
    /// (ou s'il revient au profil utilisé), l'éditeur suit le profil actif : avant, on modifiait « Par défaut » pendant que le
    /// profil de l'appli connectée s'appliquait, sans effet visible.
    /// </summary>
    private bool _profileChosenByUser;

    /// <summary>Le profil modifié n'est pas celui que ShiftBridge utilise : avertissement de la page Touches.</summary>
    [ObservableProperty] private string _profileMismatchText = "";
    [ObservableProperty] private bool _hasProfileMismatch;

    partial void OnSelectedProfileOptionChanged(ProfileOption? value)
    {
        if (_profileRefreshing || value is null || value.Key == _editKey) return;
        _profileChosenByUser = value.Key != _bridge.ActiveProfileKey;
        _editKey = value.Key;
        _editProfile = _bridge.GetProfile(_editKey);
        CanDeleteProfile = _editKey.Length > 0;
        ReloadRows();
        LoadProfileTrainer();
    }

    private void RefreshProfiles()
    {
        var apps = _bridge.AppProfiles;
        string activeKey = _bridge.ActiveProfileKey;
        // L'éditeur suit le profil actif (connexion ou départ d'une appli) tant que l'utilisateur n'en a pas choisi un autre.
        if (!_profileChosenByUser && _editKey != activeKey)
        {
            _editKey = activeKey;
            _editProfile = _bridge.GetProfile(_editKey);
            ReloadRows();
            LoadProfileTrainer();
        }
        _profileRefreshing = true;
        try
        {
            if (_editKey.Length > 0 && !apps.ContainsKey(_editKey))
            {
                _editKey = ""; // le profil modifié a disparu : retour au profil par défaut
                _editProfile = _bridge.DefaultProfile;
                ReloadRows();
                LoadProfileTrainer();
            }
            // Sur place : la liste déroulante garde sa sélection (elle était vidée à chaque changement de profil actif).
            List<ProfileOption> options = [new ProfileOption("", Strings.Profile_Default)];
            foreach (var (key, profile) in apps.OrderBy(kv => kv.Value.Name, StringComparer.CurrentCultureIgnoreCase))
                options.Add(new ProfileOption(key, profile.Name));
            ListMerge.Apply(ProfileOptions, options, o => o.Key, (a, b) => a == b);
            SelectedProfileOption = ProfileOptions.First(o => o.Key == _editKey);
            CanDeleteProfile = _editKey.Length > 0;
        }
        finally { _profileRefreshing = false; }

        string active = _bridge.ActiveProfileKey;
        string activeName = active.Length > 0 && apps.TryGetValue(active, out var current) ? current.Name : Strings.Profile_Default;
        ActiveProfileText = Loc.Fmt(Strings.Profile_Active, activeName);
        string editedName = _editKey.Length > 0 && apps.TryGetValue(_editKey, out var edited) ? edited.Name : Strings.Profile_Default;
        HasProfileMismatch = _editKey != active;
        ProfileMismatchText = HasProfileMismatch ? Loc.Fmt(Strings.Profile_Mismatch, editedName, activeName) : "";
        string connected = _bridge.ConnectedAppId;
        CanCreateAppProfile = connected.Length > 0 && !apps.ContainsKey(_bridge.ConnectedAppKey);
        CreateAppProfileText = Loc.Fmt(Strings.Profile_Create, connected);
        ConnectedAppText = connected.Length > 0 ? Loc.Fmt(Strings.Profile_AppConnected, connected) : Strings.Profile_AppNone;
    }

    [RelayCommand]
    private void CreateAppProfile()
    {
        if (_bridge.CreateAppProfile(_bridge.ConnectedAppId) is not { } key) return;
        _profileChosenByUser = false; // le profil créé est celui de l'appli connectée : il devient actif
        _editKey = key;
        _editProfile = _bridge.GetProfile(key);
        ReloadRows();
        LoadProfileTrainer();
        SaveConfig();
        RefreshProfiles();
        RefreshSummaries();
    }

    [RelayCommand]
    private async Task DeleteProfileAsync()
    {
        if (_editKey.Length == 0) return;
        if (!await _host.ConfirmAsync(Strings.Profile_ConfirmDelete, Strings.Confirm_Delete, destructive: true)) return;
        string key = _editKey;
        _profileChosenByUser = false;
        _editKey = "";
        _editProfile = _bridge.DefaultProfile;
        ReloadRows();
        LoadProfileTrainer();
        _bridge.RemoveAppProfile(key);
        SaveConfig();
        RefreshProfiles();
        RefreshSummaries();
    }

    // ---------- Clavier, télécommandes et manettes de jeu ----------

    /// <summary>Faux sur Android : l'interface masque alors tout ce qui touche au clavier et aux manettes de jeu.</summary>
    public bool HasLocalInput { get; }

    public ObservableCollection<LocalDeviceRowViewModel> LocalDevices { get; } = [];

    [ObservableProperty] private bool _keyboardInputEnabled;
    [ObservableProperty] private bool _gamepadInputEnabled;
    [ObservableProperty] private bool _suppressBoundKeys;
    [ObservableProperty] private bool _isCapturing;
    [ObservableProperty] private string _inputCaptureStatus = "";

    partial void OnKeyboardInputEnabledChanged(bool value) => ApplyLocalInputSetting(() => _config.KeyboardInputEnabled = value);
    partial void OnGamepadInputEnabledChanged(bool value) => ApplyLocalInputSetting(() => _config.GamepadInputEnabled = value);
    partial void OnSuppressBoundKeysChanged(bool value) => ApplyLocalInputSetting(() => _config.SuppressBoundKeys = value);

    private void ApplyLocalInputSetting(Action set)
    {
        if (_loading) return;
        set();
        SaveConfig();
        _bridge.RefreshLocalInput();
        if (IsCapturing && !KeyboardInputEnabled && !GamepadInputEnabled) CancelCapture();
        RefreshSummaries(); // l'étape 1 du bandeau de l'Accueil compte le clavier et la manette de jeu
    }

    private void RefreshLocalDevices()
    {
        var rows = _bridge.LocalInput.Devices.Select(d => new LocalDeviceRowViewModel(d.Name, d.Kind switch
        {
            LocalInputKind.Keyboard => Strings.Input_KindKeyboard,
            LocalInputKind.Gamepad => Strings.Input_KindGamepad,
            _ => Strings.Input_KindJoystick,
        }, d.CanVibrate)).ToList();
        // Sur place (record : la ligne est sa propre clé) ; deux périphériques identiques restent deux lignes.
        ListMerge.Apply(LocalDevices, rows, r => r, (a, b) => a == b);
    }

    /// <param name="rebuild">Faux dans une boucle : l'appelant regroupe une seule fois à la fin.</param>
    private ButtonRowViewModel AddLocalRow(ButtonKey key, bool rebuild = true)
    {
        if (_rowByButton.TryGetValue(key, out var existing)) return existing;
        var row = new ButtonRowViewModel(key, LocalInputGroup, ButtonKeyNames.Label(key), null, Actions, ItemFor(key),
            OnRowChanged, RepeatFor(key), TargetFor(key), StepsFor(key)) { CanRemove = true };
        _rowByButton[key] = row;
        ButtonRows.Add(row);
        // Les vues groupées (Android, macOS) lisent ButtonGroups : sans regroupement, la nouvelle ligne n'y apparaissait pas.
        if (rebuild) RebuildButtonGroups();
        return row;
    }

    private void RemoveRow(ButtonRowViewModel row, bool rebuild = true)
    {
        _rowByButton.Remove(row.Button);
        ButtonRows.Remove(row);
        if (rebuild) RebuildButtonGroups();
    }

    private int _captureToken;

    /// <summary>Attend la prochaine touche (clavier, manette ou joystick) pour créer une ligne d'assignation.</summary>
    [RelayCommand]
    private void AddInputKey()
    {
        if (!HasLocalInput) return;
        if (!KeyboardInputEnabled && !GamepadInputEnabled)
        {
            InputCaptureStatus = Strings.Capture_EnableFirst;
            return;
        }
        IsCapturing = true;
        InputCaptureStatus = KeyboardInputEnabled
            ? Strings.Capture_PressKey
            : Strings.Capture_PressPad;
        _bridge.LocalInput.CaptureNext = true;

        // Filet de sécurité : le clavier étant avalé pendant la capture, on ne reste jamais bloqué plus de 15 s.
        int token = ++_captureToken;
        _ = Task.Delay(TimeSpan.FromSeconds(15), _lifetimeCts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return; // application en cours d'arrêt
            OnUi(() => { if (IsCapturing && token == _captureToken) { CancelCapture(); InputCaptureStatus = Strings.Capture_Timeout; } });
        }, TaskScheduler.Default);
    }

    [RelayCommand]
    private void CancelCapture()
    {
        _captureToken++;
        _bridge.LocalInput.CaptureNext = false;
        IsCapturing = false;
        InputCaptureStatus = "";
    }

    private void OnInputCaptured(ButtonKey key)
    {
        if (!IsCapturing) return;
        _captureToken++;
        IsCapturing = false;
        var row = AddLocalRow(key);
        InputCaptureStatus = row.Selected is { Id: not ObcButtonId.None }
            ? Loc.Fmt(Strings.Capture_AlreadyAssigned, row.Label)
            : Loc.Fmt(Strings.Capture_Added, row.Label);
    }

    [RelayCommand]
    private void RemoveInputKey(ButtonRowViewModel? row)
    {
        if (row is not { CanRemove: true }) return;
        _editProfile.RemoveBinding(row.Button);
        RemoveRow(row);
        SaveConfig();
        _bridge.RefreshLocalInput();
        RefreshSummaries();
    }

    // ---------- Verrou de la Click v2 (page Appareils) ----------

    public IReadOnlyList<ClickV2ModeOption> ClickV2ModeOptions { get; } =
    [
        new(ClickV2Mode.RestartLeft, Strings.ClickV2_RestartLeft),
        new(ClickV2Mode.RightOnly, Strings.ClickV2_RightOnly),
        new(ClickV2Mode.ZwiftUnlock, Strings.ClickV2_ZwiftUnlock),
    ];

    [ObservableProperty] private ClickV2ModeOption? _selectedClickV2Mode;
    /// <summary>Une Click v2 a déjà été connectée : le réglage a un sens.</summary>
    [ObservableProperty] private bool _showClickV2Mode;

    partial void OnSelectedClickV2ModeChanged(ClickV2ModeOption? value)
    {
        if (_loading || value is null) return;
        _ = ApplyClickV2ModeAsync(value.Mode);
    }

    private async Task ApplyClickV2ModeAsync(ClickV2Mode mode)
    {
        var applied = _bridge.SetClickV2ModeAsync(mode); // réglage et profil sont modifiés avant le premier await
        ReloadRows(); // B de la manette droite a pu changer d'action
        SaveConfig();
        RefreshSummaries();
        try { await applied; }
        catch (Exception) { /* la manette gauche était déjà coupée */ }
    }

    // ---------- Palettes analogiques (page Appareils) ----------

    private IReadOnlyList<PaddleSettingViewModel>? _paddleSettings;

    public IReadOnlyList<PaddleSettingViewModel> PaddleSettings => _paddleSettings ??=
    [
        new(ZwiftModel.Play, Strings.Paddle_Play, _config.PlayPaddleThreshold, OnPaddleThresholdChanged),
        new(ZwiftModel.Ride, Strings.Paddle_Ride, _config.RidePaddleThreshold, OnPaddleThresholdChanged),
    ];

    private void OnPaddleThresholdChanged(PaddleSettingViewModel setting)
    {
        _bridge.SetPaddleThreshold(setting.Model, setting.ThresholdPercent);
        SaveConfig();
    }

    /// <summary>Dernière position reçue, par modèle (Play, Ride) et côté (gauche, droite) : écrite par le thread Bluetooth.</summary>
    private readonly int[] _paddlePositions = new int[4];

    private void OnPaddleChanged(ZwiftModel model, PhysicalButton paddle, int value, bool pressed, Action refresh)
    {
        if (model is not (ZwiftModel.Play or ZwiftModel.Ride)) return;
        int i = (model == ZwiftModel.Play ? 0 : 2) + (paddle == PhysicalButton.LeftPaddle ? 0 : 1);
        Volatile.Write(ref _paddlePositions[i], pressed ? value | 0x100 : value);
        refresh();
    }

    private void RefreshPaddles()
    {
        for (int m = 0; m < PaddleSettings.Count; m++)
        {
            var p = PaddleSettings[m];
            int left = Volatile.Read(ref _paddlePositions[m * 2]), right = Volatile.Read(ref _paddlePositions[m * 2 + 1]);
            p.LeftValue = left & 0xFF; p.LeftPressed = left > 0xFF;
            p.RightValue = right & 0xFF; p.RightPressed = right > 0xFF;
        }
    }

    // ---------- Vitesse de répétition (vitesse + / − tenue) ----------

    public IReadOnlyList<RepeatSpeedOption> RepeatSpeedOptions { get; } =
    [
        new(RepeatSpeed.Slow, Strings.RepeatSpeed_Slow),
        new(RepeatSpeed.Normal, Strings.RepeatSpeed_Normal),
        new(RepeatSpeed.Fast, Strings.RepeatSpeed_Fast),
        new(RepeatSpeed.VeryFast, Strings.RepeatSpeed_VeryFast),
    ];

    [ObservableProperty] private RepeatSpeedOption? _selectedRepeatSpeed;

    partial void OnSelectedRepeatSpeedChanged(RepeatSpeedOption? value)
    {
        if (_loading || value is null) return;
        _config.RepeatSpeed = value.Speed; // lu à chaque appui par BridgeService : effet immédiat
        SaveConfig();
    }
}
