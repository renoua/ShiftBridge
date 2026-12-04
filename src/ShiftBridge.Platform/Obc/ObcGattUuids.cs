namespace ShiftBridge.Platform.Obc;

/// <summary>UUID GATT du service OpenBikeControl (utilisés par l'OBC Bluetooth, quelle que soit la plateforme, et par DirCon).</summary>
public static class ObcGattUuids
{
    public static readonly Guid Service = new("d273f680-d548-419d-b9d1-fa0472345229");
    public static readonly Guid ButtonState = new("d273f681-d548-419d-b9d1-fa0472345229");
    public static readonly Guid Haptic = new("d273f682-d548-419d-b9d1-fa0472345229");
    public static readonly Guid AppInfo = new("d273f683-d548-419d-b9d1-fa0472345229");

    /// <summary>
    /// Caractéristique propre à ShiftBridge (hors spec), publiée par ses périphériques Bluetooth : un autre ShiftBridge la voit
    /// et refuse de les lire comme une manette, sans quoi un PC et un téléphone se renverraient les appuis sans fin.
    /// </summary>
    public static readonly Guid ShiftBridgeMarker = new("6b1f9c2e-3a7d-4e0b-9c4a-5d2f8a1e7b90");
}
