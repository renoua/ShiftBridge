namespace ShiftBridge.Core.Trainer;

/// <summary>Ce que le trainer relayé permet, pour la carte « Compatibilité » de la page Trainer.</summary>
/// <param name="NotRelayed">Services du trainer qui ne sont pas présentés à l'appli (UUID courts).</param>
public sealed record TrainerCompatibility(TrainerControl Control, FtmsFeatures? Features, bool OffersZwiftShifting,
    bool NativeActive, IReadOnlyList<string> NotRelayed);
