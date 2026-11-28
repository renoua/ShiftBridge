using CommunityToolkit.Mvvm.ComponentModel;
using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Mapping;
using ShiftBridge.Core.Trainer;

namespace ShiftBridge.Presentation;

public sealed partial class MainViewModel
{
    // ---------- Réglages du trainer par appli (page Touches, profil d'appli modifié) ----------
    // Cochés, ils remplacent ceux de la page Trainer tant que l'appli est connectée. Les quatre réglages vont ensemble : à
    // l'activation, ils partent des réglages généraux en cours.

    /// <summary>Le profil modifié est celui d'une appli : la section « Trainer pour cette appli » est proposée.</summary>
    public bool IsEditingAppProfile => _editKey.Length > 0;

    [ObservableProperty] private bool _profileTrainerEnabled;
    [ObservableProperty] private double _profileGearCountValue = 24;
    [ObservableProperty] private string _profileGearCountText = "";
    [ObservableProperty] private string _profileChainringText = "34";
    [ObservableProperty] private string _profileCogText = "14";
    [ObservableProperty] private bool _profileAppHandlesShifting;
    [ObservableProperty] private string _profileDrivetrainError = "";

    /// <summary>Page Trainer : les réglages affichés sont ceux d'un profil d'appli actif (vide sinon).</summary>
    [ObservableProperty] private string _trainerSettingsNotice = "";

    private bool _profileTrainerLoading;
    private CancellationTokenSource? _profileTrainerCts;

    /// <summary>Recharge la section d'après le profil modifié (changement de profil, création, suppression).</summary>
    private void LoadProfileTrainer()
    {
        OnPropertyChanged(nameof(IsEditingAppProfile));
        var o = _bridge.GetProfileTrainer(_editKey);
        _profileTrainerLoading = true;
        try
        {
            ProfileTrainerEnabled = o is not null;
            int count = o?.GearCount ?? _config.GearCount;
            ProfileGearCountValue = count;
            ProfileGearCountText = Loc.Fmt(Strings.Trainer_GearCountValue, count);
            ProfileChainringText = (o?.ChainringTeeth ?? _config.ChainringTeeth).ToString();
            ProfileCogText = (o?.CogTeeth ?? _config.CogTeeth).ToString();
            ProfileAppHandlesShifting = o?.AppHandlesShifting ?? _config.AppHandlesShifting;
            ProfileDrivetrainError = "";
        }
        finally { _profileTrainerLoading = false; }
    }

    partial void OnProfileTrainerEnabledChanged(bool value) => SaveProfileTrainerSoon(immediate: true);
    partial void OnProfileAppHandlesShiftingChanged(bool value) => SaveProfileTrainerSoon(immediate: true);
    partial void OnProfileChainringTextChanged(string value) => SaveProfileTrainerSoon();
    partial void OnProfileCogTextChanged(string value) => SaveProfileTrainerSoon();

    partial void OnProfileGearCountValueChanged(double value)
    {
        int count = (int)Math.Clamp(Math.Round(value), 8, 24);
        ProfileGearCountText = Loc.Fmt(Strings.Trainer_GearCountValue, count);
        SaveProfileTrainerSoon();
    }

    private void SaveProfileTrainerSoon(bool immediate = false)
    {
        if (_loading || _profileTrainerLoading || _editKey.Length == 0) return;
        if (immediate) { _profileTrainerCts?.Cancel(); SaveProfileTrainerNow(); }
        else Debounce(ref _profileTrainerCts, SaveProfileTrainerNow, TimeSpan.FromMilliseconds(400));
    }

    private void SaveProfileTrainerNow()
    {
        if (_editKey.Length == 0) return;
        TrainerOverrides? o = null;
        if (ProfileTrainerEnabled)
        {
            bool drivetrainOk = int.TryParse(ProfileChainringText, out int chainring) && int.TryParse(ProfileCogText, out int cog)
                                && new Drivetrain(chainring, cog).IsValid;
            ProfileDrivetrainError = drivetrainOk ? ""
                : Loc.Fmt(Strings.Drive_Range, Drivetrain.MinChainring, Drivetrain.MaxChainring, Drivetrain.MinCog, Drivetrain.MaxCog);
            var current = _bridge.GetProfileTrainer(_editKey);
            o = new TrainerOverrides
            {
                GearCount = (int)Math.Clamp(Math.Round(ProfileGearCountValue), 8, 24),
                // Braquet en cours de saisie (invalide) : on garde le dernier valable plutôt que d'effacer le réglage.
                ChainringTeeth = drivetrainOk ? int.Parse(ProfileChainringText) : current?.ChainringTeeth ?? _config.ChainringTeeth,
                CogTeeth = drivetrainOk ? int.Parse(ProfileCogText) : current?.CogTeeth ?? _config.CogTeeth,
                AppHandlesShifting = ProfileAppHandlesShifting,
            };
        }
        else ProfileDrivetrainError = "";
        _bridge.SetProfileTrainer(_editKey, o);
        SaveConfig();
    }

    /// <summary>
    /// Page Trainer : reprend les valeurs EFFECTIVES (profil d'appli actif ou réglages généraux) sans les réappliquer. Appelé quand
    /// le profil actif change (une appli se connecte ou part) ou que les réglages d'un profil changent.
    /// </summary>
    private void SyncTrainerSettingsFromBridge()
    {
        bool wasLoading = _loading;
        _loading = true; // les champs ci-dessous ne doivent pas renvoyer leur valeur au pont
        try
        {
            if ((int)Math.Round(GearCountValue) != _bridge.Gear.GearCount) GearCountValue = _bridge.Gear.GearCount;
            GearCountText = Loc.Fmt(Strings.Trainer_GearCountValue, _bridge.Gear.GearCount);
            string chainring = _bridge.Drivetrain.ChainringTeeth.ToString(), cog = _bridge.Drivetrain.CogTeeth.ToString();
            if (ChainringText != chainring) ChainringText = chainring;
            if (CogText != cog) CogText = cog;
            if (AppHandlesShifting != _bridge.AppHandlesShiftingSetting) AppHandlesShifting = _bridge.AppHandlesShiftingSetting;
        }
        finally { _loading = wasLoading; }
        TrainerSettingsNotice = _bridge.TrainerSettingsProfileName is { } name ? Loc.Fmt(Strings.Trainer_ProfileSettings, name) : "";
        UpdateDrivetrainInfo();
    }
}
