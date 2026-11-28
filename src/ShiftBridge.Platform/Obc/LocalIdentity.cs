namespace ShiftBridge.Platform.Obc;

/// <summary>
/// Identité réseau propre à cet appareil (6 octets, adresse « administrée localement ») quand la vraie adresse MAC est masquée
/// (Android 10+) : tirée au hasard une fois, puis mémorisée à côté de la configuration pour rester stable d'un lancement à
/// l'autre (une appli d'entraînement reconnaît ainsi le même appareil).
/// </summary>
internal static class LocalIdentity
{
    private static readonly Lazy<byte[]> Value = new(Load);

    public static byte[] Bytes() => [.. Value.Value];

    private static byte[] Load()
    {
        string? path = null;
        try
        {
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShiftBridge", "device-id");
            if (File.Exists(path) && Convert.FromHexString(File.ReadAllText(path).Trim()) is { Length: 6 } saved) return saved;
        }
        catch { /* illisible : on en tire un nouveau */ }

        var b = new byte[6];
        Random.Shared.NextBytes(b);
        b[0] = (byte)((b[0] & 0xFC) | 0x02); // unicast, administrée localement
        try
        {
            if (path is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, Convert.ToHexString(b));
            }
        }
        catch { /* non mémorisée : stable au moins pour cette séance */ }
        return b;
    }
}
