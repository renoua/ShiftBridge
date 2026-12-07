using ShiftBridge.Core.Input;

namespace ShiftBridge.Core.Zwift;

/// <summary>
/// Que faire du verrou Zwift de la Click v2 gauche (environ une minute après la connexion, sauf déverrouillage par Zwift
/// dans les dernières 24 h). La droite ne se verrouille pas.
/// </summary>
public enum ClickV2Mode
{
    /// <summary>La gauche est redémarrée avant que le verrou ne tombe.</summary>
    RestartLeft,
    /// <summary>La gauche n'est pas connectée ; B de la droite passe la vitesse inférieure.</summary>
    RightOnly,
    /// <summary>Déverrouillage par l'appli Zwift : ShiftBridge ne fait que signaler le verrou.</summary>
    ZwiftUnlock,
}

public static class ZwiftSides
{
    /// <summary>La touche appartient à la manette de ce côté (côté inconnu : toutes).</summary>
    public static bool IsOnSide(this PhysicalButton button, ZwiftSide side) => side switch
    {
        ZwiftSide.Left => button >= PhysicalButton.LeftShiftUp,
        ZwiftSide.Right => button is >= PhysicalButton.RightShiftUp and <= PhysicalButton.RightPaddle,
        _ => true,
    };
}
