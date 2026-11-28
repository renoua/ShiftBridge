namespace ShiftBridge.Platform.Input;

/// <summary>
/// Usage HID d'une télécommande (Consumer Control, System Control, Téléphonie) → nom de touche « kbd:&lt;nom&gt; ».
/// Les touches que Windows traduit aussi en touche virtuelle (volume, lecture, navigateur) gardent le nom que leur donne le
/// hook clavier (<see cref="KeyboardKeyNames"/>) : reçues par les deux chemins, elles se fusionnent en un seul appui dans
/// <see cref="InputAggregator"/>, et une touche déjà assignée par le clavier reste valable.
/// </summary>
public static class ConsumerUsageNames
{
    public const ushort PageGenericDesktop = 0x01, PageButton = 0x09, PageTelephony = 0x0B, PageConsumer = 0x0C;
    /// <summary>Consumer « Volume » : valeur relative (−1 / +1 par cran) sur beaucoup de télécommandes et de kits audio.</summary>
    public const ushort UsageVolume = 0xE0;

    private static readonly Dictionary<ushort, string> Consumer = new()
    {
        [0x20] = "Plus10", [0x30] = "Power", [0x40] = "Menu", [0x41] = "MenuPick", [0x42] = "MenuUp", [0x43] = "MenuDown",
        [0x44] = "MenuLeft", [0x45] = "MenuRight", [0x46] = "MenuEscape",
        [0xB0] = "Play", [0xB1] = "Pause", [0xB3] = "FastForward", [0xB4] = "Rewind",
        [0xB5] = "MediaNextTrack", [0xB6] = "MediaPrevTrack", [0xB7] = "MediaStop", [0xCD] = "MediaPlayPause",
        [0x65] = "Snapshot", [0xE2] = "VolumeMute", [0xE9] = "VolumeUp", [0xEA] = "VolumeDown",
        [0x183] = "MediaPlayer", [0x221] = "Search", [0x223] = "BrowserHome", [0x224] = "BrowserBack", [0x225] = "BrowserForward", [0x227] = "BrowserRefresh",
    };

    private static readonly Dictionary<ushort, string> Telephony = new()
    {
        [0x20] = "PhoneHook", [0x21] = "PhoneFlash", [0x24] = "PhoneRedial", [0x26] = "PhoneDrop", [0x2F] = "PhoneMute",
    };

    public static string For(ushort page, ushort usage) => page switch
    {
        PageConsumer => Consumer.TryGetValue(usage, out var c) ? c : $"Consumer{usage:X3}",
        PageTelephony => Telephony.TryGetValue(usage, out var t) ? t : $"Phone{usage:X2}",
        PageButton => $"Btn{usage:X2}",
        _ => $"System{usage:X2}",
    };

    /// <summary>Cran de volume relatif (usage 0xE0) → nom de touche : + → VolumeUp, − → VolumeDown, 0 → aucune.</summary>
    public static string? RelativeVolumeKey(long value) => value > 0 ? "VolumeUp" : value < 0 ? "VolumeDown" : null;
}
