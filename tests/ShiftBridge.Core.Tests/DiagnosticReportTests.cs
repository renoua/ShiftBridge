using ShiftBridge.Presentation;

namespace ShiftBridge.Core.Tests;

/// <summary>Rapport de diagnostic (E1) : toutes les sections, et rien de secret.</summary>
public class DiagnosticReportTests
{
    private static DiagnosticSnapshot Sample(string crash = "", IReadOnlyList<DiagnosticDevice>? controllers = null) => new(
        "0.27.0", "Windows 10 (X64)", BluetoothOn: true, NetworkOn: false,
        ["Bluetooth : annonce en cours", "DirCon : désactivé"], "Zwift",
        controllers ?? [new DiagnosticDevice("Ma Click", "Zwift Click v2 Right", "Connected", 80, "1.2.0", -60)],
        "Proxy actif", "Compatibilité : FTMS", "aucun",
        [("Vitesse", "12/24")], ["10:00:00 ligne 1", "10:00:01 ligne 2"], crash);

    [Fact]
    public void Every_section_is_present()
    {
        string r = DiagnosticReport.Build(Sample());
        foreach (var part in new[] { "ShiftBridge 0.27.0", "Système : Windows 10", "réseau local : NON", "## Sorties vers l'appli",
                     "Appli connectée : Zwift", "## Manettes", "## Trainer", "Compatibilité : FTMS", "Cardio : aucun", "## Réglages",
                     "- Vitesse : 12/24", "## Fin du journal", "10:00:01 ligne 2" })
            Assert.Contains(part, r);
        Assert.DoesNotContain("crash.log", r);
    }

    [Fact]
    public void Controllers_list_their_details_or_none()
    {
        Assert.Contains("- Ma Click : Zwift Click v2 Right, Connected, batterie 80 %, micrologiciel 1.2.0, -60 dBm", DiagnosticReport.Build(Sample()));
        Assert.Contains("## Manettes" + Environment.NewLine + "- aucune", DiagnosticReport.Build(Sample(controllers: [])));
    }

    [Fact]
    public void The_crash_log_is_appended_only_when_there_is_one()
    {
        string r = DiagnosticReport.Build(Sample(crash: "System.NullReferenceException at X\n"));
        Assert.Contains("## Erreurs inattendues (crash.log)", r);
        Assert.Contains("NullReferenceException", r);
    }

    [Fact]
    public void The_snapshot_has_no_field_that_could_carry_a_key()
    {
        // Les clés SRAM AXS ne doivent jamais entrer dans le rapport : le relevé n'a aucun champ pour elles.
        var names = typeof(DiagnosticSnapshot).GetProperties().Select(p => p.Name)
            .Concat(typeof(DiagnosticDevice).GetProperties().Select(p => p.Name));
        Assert.DoesNotContain(names, n => n.Contains("Key", StringComparison.OrdinalIgnoreCase) || n.Contains("Sram", StringComparison.OrdinalIgnoreCase));
    }
}
