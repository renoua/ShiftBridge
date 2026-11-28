using System.Globalization;

namespace ShiftBridge.Core.Localization;

public enum UnitSystem { Metric, Imperial }

/// <summary>
/// Unités affichées : métriques (km/h, kg, mètres de développement) ou impériales (mph, lb, gear inches). Les valeurs restent
/// stockées en métrique (config.json, protocoles) : seules la saisie et l'affichage sont convertis.
/// </summary>
public static class UnitFormat
{
    public const string Auto = "auto", Metric = "metric", Imperial = "imperial";
    public const double KgPerLb = 0.45359237;
    private const double MphPerMs = 2.2369362920544;

    /// <summary>Réglage → système d'unités ; « auto » suit la région du système (États-Unis, Royaume-Uni… : impérial).</summary>
    public static UnitSystem Resolve(string? setting) => Normalize(setting) switch
    {
        Metric => UnitSystem.Metric,
        Imperial => UnitSystem.Imperial,
        _ => RegionIsMetric() ? UnitSystem.Metric : UnitSystem.Imperial,
    };

    public static string Normalize(string? setting) => setting?.Trim().ToLowerInvariant() switch
    {
        Metric => Metric,
        Imperial => Imperial,
        _ => Auto,
    };

    private static bool RegionIsMetric()
    {
        try { return RegionInfo.CurrentRegion.IsMetric; }
        catch { return true; }
    }

    /// <summary>« 32,4 km/h » ou « 20,1 mph ».</summary>
    public static string Speed(double metersPerSecond, UnitSystem units) => units == UnitSystem.Metric
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} km/h", metersPerSecond * 3.6)
        : string.Format(CultureInfo.CurrentCulture, "{0:0.0} mph", metersPerSecond * MphPerMs);

    public static string WeightUnit(UnitSystem units) => units == UnitSystem.Metric ? "kg" : "lb";

    public static double KgToDisplay(double kg, UnitSystem units) => units == UnitSystem.Metric ? kg : kg / KgPerLb;

    public static double DisplayToKg(double value, UnitSystem units) => units == UnitSystem.Metric ? value : value * KgPerLb;

    /// <summary>Poids affiché dans un champ de saisie : entier en livres, au dixième en kilogrammes.</summary>
    public static string WeightText(double kg, UnitSystem units) => units == UnitSystem.Metric
        ? kg.ToString("0.#", CultureInfo.CurrentCulture)
        : Math.Round(kg / KgPerLb).ToString("0", CultureInfo.CurrentCulture);

    /// <summary>
    /// Distance parcourue par tour de pédale : développement en mètres (rapport × circonférence de roue), ou « gear inches »
    /// (rapport × diamètre de roue en pouces), l'usage anglo-saxon.
    /// </summary>
    public static string Development(double ratio, double wheelCircumferenceM, UnitSystem units)
    {
        if (!(ratio > 0) || !(wheelCircumferenceM > 0)) return "";
        return units == UnitSystem.Metric
            ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} m", ratio * wheelCircumferenceM)
            : string.Format(CultureInfo.CurrentCulture, "{0:0} in", ratio * wheelCircumferenceM / Math.PI / 0.0254);
    }
}
