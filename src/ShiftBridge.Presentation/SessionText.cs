using ShiftBridge.Core;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.Presentation;

/// <summary>Ligne « Séance » de l'Accueil.</summary>
public static class SessionText
{
    public static string Describe(SessionSnapshot? session)
    {
        if (session is null) return "";
        var parts = new List<string>();
        if (session.Duration >= TimeSpan.FromMinutes(1)) parts.Add(TrainerOutage.Duration(session.Duration));
        if (session.Shifts > 0) parts.Add(Loc.Plural(session.Shifts, Strings.Session_Shifts_One, Strings.Session_Shifts_Many));
        if (session.Reconnections > 0)
            parts.Add(Loc.Plural(session.Reconnections, Strings.Session_Reconnects_One, Strings.Session_Reconnects_Many));
        if (session.AveragePowerW is { } watts) parts.Add(Loc.Fmt(Strings.Session_AvgPower, watts));
        return parts.Count == 0 ? "" : Loc.Fmt(Strings.Session_Line, string.Join(", ", parts));
    }
}
