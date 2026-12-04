using ShiftBridge.Core.Obc;

namespace ShiftBridge.Core.Controllers.Decoders;

/// <summary>
/// Appareil OpenBikeControl lu comme une manette (Stages SB200…) : messages <c>01 [id état]…</c> qui ne portent que les
/// CHANGEMENTS (état 0 = relâché, 1 à 255 = enfoncé). Le décodeur tient donc l'ensemble des touches enfoncées.
/// À la connexion, un message App Info (liste de boutons vide = tous) présente ShiftBridge à l'appareil.
/// </summary>
public sealed class ObcDeviceDecoder : IButtonDecoder, IPollingDecoder
{
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);
    private readonly HashSet<byte> _unknownIds = [];

    /// <summary>Boutons proposés : ceux de la spec que ShiftBridge sait aussi renvoyer à l'appli.</summary>
    public static IReadOnlyList<ObcButtonId> Buttons { get; } =
        [.. ObcButtonCatalog.Ids.Where(id => id != ObcButtonId.None && !ObcButtonCatalog.IsInternal(id))];

    private static readonly HashSet<ObcButtonId> Known = [.. Buttons];

    /// <summary>
    /// AppId sous lequel ShiftBridge se présente aux appareils : un périphérique ShiftBridge qui le reçoit ne renvoie pas ses
    /// appuis à ce client (sinon les deux se les renverraient sans fin).
    /// </summary>
    public const string OwnAppId = "shiftbridge";

    /// <summary>Version annoncée à l'appareil, renseignée par l'appli au démarrage (Core n'est pas versionné).</summary>
    public static string AppVersion { get; set; } = "";

    public IReadOnlyList<byte[]> InitFrames { get; } = [ObcMessages.EncodeAppInfo(new ObcAppInfo(OwnAppId, AppVersion, []))];

    public IReadOnlyList<byte[]> PollFrames => [];
    public TimeSpan PollInterval => Timeout.InfiniteTimeSpan;

    public DecodedFrame? Decode(Guid characteristic, byte[] data)
    {
        if (data.Length == 0) return null;
        if (data[0] == ObcMessages.TypeDeviceStatus)
            return data.Length >= 3 ? new DecodedFrame(null, DecodedFrame.NoTaps, data[1] <= 100 ? data[1] : null) : null;
        if (data[0] != ObcMessages.TypeButtonState || data.Length < 3) return null;

        List<string>? ignored = null;
        for (int i = 1; i + 1 < data.Length; i += 2)
        {
            var id = (ObcButtonId)data[i];
            if (!Known.Contains(id))
            {
                // Signalé une seule fois par identifiant : un axe analogique inconnu notifierait sans arrêt.
                if (_unknownIds.Add(data[i])) (ignored ??= []).Add($"0x{data[i]:X2}");
                continue;
            }
            if (data[i + 1] == 0) _held.Remove(id.ToString());
            else _held.Add(id.ToString());
        }
        return new DecodedFrame(new HashSet<string>(_held, StringComparer.Ordinal), DecodedFrame.NoTaps,
            Detail: ignored is null ? null : $"bouton OBC non géré : {string.Join(", ", ignored)}");
    }
}
