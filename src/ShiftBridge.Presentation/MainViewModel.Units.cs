using CommunityToolkit.Mvvm.ComponentModel;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.Presentation;

/// <summary>Un choix d'unités proposé dans les Réglages (<see cref="Code"/> : « auto », « metric » ou « imperial »).</summary>
public sealed record UnitOption(string Code, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class MainViewModel
{
    // ---------- Unités (métriques ou impériales) ----------
    // Les valeurs restent stockées en métrique : seules la saisie des poids et l'affichage (vitesse, développement) changent.

    public IReadOnlyList<UnitOption> UnitOptions { get; } =
    [
        new(UnitFormat.Auto, Strings.Units_Auto),
        new(UnitFormat.Metric, Strings.Units_Metric),
        new(UnitFormat.Imperial, Strings.Units_Imperial),
    ];

    [ObservableProperty] private UnitOption? _selectedUnitOption;

    private UnitSystem _units = UnitSystem.Metric;
    public UnitSystem Units => _units;

    /// <summary>« Poids du cycliste (kg) » ou « (lb) ».</summary>
    public string RiderWeightLabel => Loc.Fmt(Strings.Trainer_RiderWeightIn, UnitFormat.WeightUnit(_units));
    public string BikeWeightLabel => Loc.Fmt(Strings.Trainer_BikeWeightIn, UnitFormat.WeightUnit(_units));

    private void InitUnits()
    {
        string code = UnitFormat.Normalize(_config.Units);
#pragma warning disable MVVMTK0034 // appelé depuis le constructeur : pas de notification, pas de sauvegarde
        _selectedUnitOption = UnitOptions.First(o => o.Code == code);
#pragma warning restore MVVMTK0034
        _units = UnitFormat.Resolve(code);
    }

    partial void OnSelectedUnitOptionChanged(UnitOption? value)
    {
        if (_loading || value is null) return;
        _config.Units = value.Code;
        SaveConfig();
        _units = UnitFormat.Resolve(value.Code);
        OnPropertyChanged(nameof(Units));
        OnPropertyChanged(nameof(RiderWeightLabel));
        OnPropertyChanged(nameof(BikeWeightLabel));
        // Champs de poids réécrits dans la nouvelle unité, sans renvoyer la valeur au trainer (elle n'a pas changé).
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            RiderWeightText = UnitFormat.WeightText(_config.RiderWeightKg, _units);
            BikeWeightText = UnitFormat.WeightText(_config.BikeWeightKg, _units);
        }
        finally { _loading = wasLoading; }
        WeightsError = "";
        RefreshGear();
        LiveTelemetry = BuildTelemetry();
    }

    /// <summary>Texte affiché près du rapport : « Rapport 2,40 · 5,1 m » (ou « 67 in » en impérial).</summary>
    private string DescribeRatio(double ratio)
    {
        string development = UnitFormat.Development(ratio, _config.WheelCircumferenceM, _units);
        string text = Loc.Fmt(Strings.Gear_Ratio, ratio);
        return development.Length > 0 ? $"{text} · {development}" : text;
    }
}
