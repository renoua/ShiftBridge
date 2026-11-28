using System.Text;

namespace ShiftBridge.Presentation;

/// <summary>Une manette, telle que décrite dans le rapport de diagnostic.</summary>
public sealed record DiagnosticDevice(string Name, string Model, string State, int? Battery, string? Firmware, short Rssi);

/// <summary>Ce que le rapport de diagnostic décrit, relevé au moment de la copie.</summary>
public sealed record DiagnosticSnapshot(
    string AppVersion,
    string System,
    bool BluetoothOn,
    bool NetworkOn,
    IReadOnlyList<string> Outputs,
    string ConnectedApp,
    IReadOnlyList<DiagnosticDevice> Controllers,
    string Trainer,
    string? TrainerCompatibility,
    string HeartRate,
    IReadOnlyList<(string Name, string Value)> Settings,
    IReadOnlyList<string> RecentLog,
    string CrashLog);

/// <summary>
/// Rapport de diagnostic en texte brut, à coller dans une issue GitHub : version, système, état du Bluetooth et du réseau,
/// sorties et appli connectée, chaque manette (modèle, état, batterie, micrologiciel, signal), trainer et compatibilité, cardio,
/// réglages utiles et fin du journal. Aucune clé ni adresse réseau privée n'y figure (les clés SRAM ne sont jamais lues ici).
/// </summary>
public static class DiagnosticReport
{
    public static string Build(DiagnosticSnapshot s)
    {
        var b = new StringBuilder();
        b.AppendLine($"ShiftBridge {s.AppVersion} — rapport de diagnostic ({DateTime.Now:yyyy-MM-dd HH:mm})");
        b.AppendLine($"Système : {s.System}");
        b.AppendLine($"Bluetooth : {(s.BluetoothOn ? "allumé" : "ÉTEINT")} · réseau local : {(s.NetworkOn ? "oui" : "NON")}");
        b.AppendLine();

        b.AppendLine("## Sorties vers l'appli");
        foreach (var o in s.Outputs) b.AppendLine($"- {o}");
        b.AppendLine($"Appli connectée : {(s.ConnectedApp.Length > 0 ? s.ConnectedApp : "aucune")}");
        b.AppendLine();

        b.AppendLine("## Manettes");
        if (s.Controllers.Count == 0) b.AppendLine("- aucune");
        foreach (var c in s.Controllers)
        {
            var details = new List<string> { c.Model, c.State };
            if (c.Battery is { } pct) details.Add($"batterie {pct} %");
            if (!string.IsNullOrEmpty(c.Firmware)) details.Add($"micrologiciel {c.Firmware}");
            if (c.Rssi != 0) details.Add($"{c.Rssi} dBm");
            b.AppendLine($"- {c.Name} : {string.Join(", ", details)}");
        }
        b.AppendLine();

        b.AppendLine("## Trainer");
        b.AppendLine(s.Trainer);
        if (!string.IsNullOrWhiteSpace(s.TrainerCompatibility)) b.AppendLine(s.TrainerCompatibility.TrimEnd());
        b.AppendLine($"Cardio : {s.HeartRate}");
        b.AppendLine();

        b.AppendLine("## Réglages");
        foreach (var (name, value) in s.Settings) b.AppendLine($"- {name} : {value}");
        b.AppendLine();

        b.AppendLine("## Fin du journal");
        foreach (var line in s.RecentLog) b.AppendLine(line);

        if (!string.IsNullOrWhiteSpace(s.CrashLog))
        {
            b.AppendLine();
            b.AppendLine("## Erreurs inattendues (crash.log)");
            b.AppendLine(s.CrashLog.TrimEnd());
        }
        return b.ToString();
    }
}
