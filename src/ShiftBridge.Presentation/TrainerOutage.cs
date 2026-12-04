using ShiftBridge.Core;
using ShiftBridge.Core.Localization;
using ShiftBridge.Platform.Trainer;

namespace ShiftBridge.Presentation;

/// <summary>Texte d'une coupure du trainer qui dure : depuis quand, combien d'essais, et quoi vérifier.</summary>
public static class TrainerOutage
{
    /// <summary>En deçà, c'est un accroc que la reconnexion règle seule : rien n'est signalé en plus de « Reconnexion… ».</summary>
    public static readonly TimeSpan UnreachableAfter = TimeSpan.FromSeconds(30);

    public static string Describe(TimeSpan outage, int attempts, RelocateOutcome search) =>
        Loc.Fmt(Strings.Trainer_UnreachableSince, Duration(outage),
            Loc.Plural(attempts, Strings.Trainer_Attempts_One, Strings.Trainer_Attempts_Many))
        + " " + Advice(search);

    /// <summary>Conseil selon ce que la recherche du trainer sur le réseau a donné (aucune en Bluetooth).</summary>
    public static string Advice(RelocateOutcome search) => search switch
    {
        RelocateOutcome.NotFound => Strings.Trainer_Advice_NotFound,
        RelocateOutcome.SameAddress => Strings.Trainer_Advice_Refusing,
        RelocateOutcome.Ambiguous => Strings.Trainer_Advice_Ambiguous,
        _ => Strings.Trainer_Advice_Generic,
    };

    /// <summary>« 45 s », « 12 min » ou « 1 h 05 » (mêmes abréviations en français et en anglais).</summary>
    public static string Duration(TimeSpan time) =>
        time.TotalMinutes < 1 ? $"{(int)time.TotalSeconds} s"
        : time.TotalHours < 1 ? $"{(int)time.TotalMinutes} min"
        : $"{(int)time.TotalHours} h {time.Minutes:00}";
}
