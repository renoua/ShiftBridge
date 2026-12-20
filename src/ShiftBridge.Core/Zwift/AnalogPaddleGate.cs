using ShiftBridge.Core.Input;

namespace ShiftBridge.Core.Zwift;

/// <summary>
/// Transforme la valeur des palettes analogiques en appui / relâchement : appui à partir du seuil, relâchement seulement
/// sous le seuil moins l'hystérésis (une valeur qui oscille autour du seuil ne mitraille pas). Le signe est ignoré.
/// </summary>
public sealed class AnalogPaddleGate(int threshold)
{
    private volatile int _threshold = threshold;
    private bool _left, _right;

    /// <summary>Seuil d'appui, en % de la course.</summary>
    public int Threshold { get => _threshold; set => _threshold = value; }

    /// <summary>Ajoute à <paramref name="pressed"/> les palettes tenues. Une palette absente de la trame est relâchée.</summary>
    public void Apply(HashSet<PhysicalButton> pressed, IReadOnlyDictionary<PhysicalButton, int>? analog)
    {
        _left = Next(_left, analog, PhysicalButton.LeftPaddle);
        _right = Next(_right, analog, PhysicalButton.RightPaddle);
        if (_left) pressed.Add(PhysicalButton.LeftPaddle);
        if (_right) pressed.Add(PhysicalButton.RightPaddle);
    }

    public void Reset() => _left = _right = false;

    private bool Next(bool held, IReadOnlyDictionary<PhysicalButton, int>? analog, PhysicalButton paddle)
    {
        if (analog is null || !analog.TryGetValue(paddle, out int value)) return false;
        int threshold = _threshold;
        // Borné à la moitié du seuil : avec un seuil très bas, « seuil − 10 » ne relâcherait jamais.
        int release = Math.Max(threshold / 2, threshold - ZwiftConstants.PaddleHysteresis);
        return Math.Abs(value) >= (held ? release : threshold);
    }
}
