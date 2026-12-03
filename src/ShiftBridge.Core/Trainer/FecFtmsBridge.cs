namespace ShiftBridge.Core.Trainer;

/// <summary>
/// Traduction FTMS ↔ FE-C pour les trainers qui n'ont que le FE-C sur Bluetooth (Tacx Neo, Neo 2T…). Les applis qui joignent
/// un trainer en réseau (DirCon) attendent FTMS et écartent un appareil sans lui (« données du trainer introuvables ») : le
/// proxy leur présente un service FTMS de synthèse, et traduit les commandes et les mesures.
/// </summary>
public static class FecFtmsBridge
{
    public static readonly Guid ResistanceRange = FtmsCodec.BaseUuid(0x2AD6);
    public static readonly Guid PowerRange = FtmsCodec.BaseUuid(0x2AD8);

    // Codes de résultat du Control Point FTMS.
    public const byte Success = 0x01;
    public const byte NotSupported = 0x02;
    public const byte InvalidParameter = 0x03;
    public const byte OperationFailed = 0x04;

    /// <summary>Résistance maximale déclarée (unité 0,1 : 20,0). Une unité FTMS vaut alors une unité FE-C (0,5 %).</summary>
    private const int MaxResistanceRaw = 200;
    private const int MaxPowerW = 2200;

    /// <summary>Caractéristiques du service FTMS de synthèse (propriétés au format DirCon).</summary>
    public static List<(Guid Uuid, byte Props)> Characteristics() =>
    [
        (FtmsCodec.FitnessMachineFeature, DirCon.DirConProps.Read),
        (FtmsCodec.IndoorBikeData, DirCon.DirConProps.Notify),
        (FtmsCodec.ControlPoint, (byte)(DirCon.DirConProps.Write | DirCon.DirConProps.Indicate)),
        (FtmsCodec.FitnessMachineStatus, DirCon.DirConProps.Notify),
        (ResistanceRange, DirCon.DirConProps.Read),
        (PowerRange, DirCon.DirConProps.Read),
    ];

    /// <summary>Valeur d'une caractéristique lisible du service de synthèse ; null si elle ne se lit pas.</summary>
    public static byte[]? ReadValue(Guid characteristic)
    {
        // Fonctions : cadence (bit 1) et puissance (bit 14). Cibles : résistance (2), puissance (3), simulation (13).
        if (characteristic == FtmsCodec.FitnessMachineFeature) return [0x02, 0x40, 0x00, 0x00, 0x0C, 0x20, 0x00, 0x00];
        if (characteristic == ResistanceRange) return [0, 0, MaxResistanceRaw, 0, 1, 0];
        if (characteristic == PowerRange) return [0, 0, MaxPowerW & 0xFF, MaxPowerW >> 8, 1, 0];
        return null;
    }

    /// <summary>
    /// Commande FTMS de l'appli → messages FE-C à envoyer au trainer, et code de résultat à lui renvoyer. La demande de
    /// contrôle, le démarrage et l'arrêt n'ont pas d'équivalent FE-C : acceptés sans rien envoyer.
    /// </summary>
    public static (List<byte[]> Messages, byte Result) TranslateControlPoint(ReadOnlySpan<byte> cp)
    {
        if (cp.Length == 0) return ([], InvalidParameter);
        switch (cp[0])
        {
            case FtmsCodec.OpRequestControl or FtmsCodec.OpReset or FtmsCodec.OpStart or FtmsCodec.OpStop:
                return ([], Success);

            case FtmsCodec.OpSetTargetPower:
                if (cp.Length < 3) return ([], InvalidParameter);
                int watts = Math.Clamp((int)(short)(cp[1] | (cp[2] << 8)), 0, MaxPowerW);
                return ([FecCodec.TargetPower(watts)], Success);

            case FtmsCodec.OpSetTargetResistance:
                if (cp.Length < 2) return ([], InvalidParameter);
                int raw = Math.Min((int)cp[1], MaxResistanceRaw);
                return ([FecCodec.BasicResistance(raw * 100.0 / MaxResistanceRaw)], Success);

            case FtmsCodec.OpSetSimulation:
                if (!FtmsCodec.TryParseSimulation(cp, out var sim)) return ([], InvalidParameter);
                // La traînée d'abord : le trainer (et la correction de pente) l'ont quand la pente arrive.
                return ([FecCodec.WindResistance(sim.Cw, sim.WindMs), FecCodec.TrackResistance(sim.GradeRaw, sim.Crr)], Success);

            default:
                return ([], NotSupported);
        }
    }

    /// <summary>Indoor Bike Data : vitesse, puis cadence et puissance si elles sont connues.</summary>
    public static byte[] BuildIndoorBikeData(double speedMs, double? cadenceRpm, int? powerW)
    {
        ushort flags = 0;
        var data = new List<byte> { 0, 0 };
        void Add(int value) { data.Add((byte)(value & 0xFF)); data.Add((byte)((value >> 8) & 0xFF)); }

        Add((int)Math.Clamp(Math.Round(speedMs * 360), 0, ushort.MaxValue)); // 0,01 km/h
        if (cadenceRpm is { } rpm) { flags |= 0x04; Add((int)Math.Clamp(Math.Round(rpm * 2), 0, ushort.MaxValue)); }
        if (powerW is { } w) { flags |= 0x40; Add(Math.Clamp(w, short.MinValue, short.MaxValue)); }

        data[0] = (byte)(flags & 0xFF);
        data[1] = (byte)(flags >> 8);
        return [.. data];
    }
}
