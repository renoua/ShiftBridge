using CommunityToolkit.Mvvm.ComponentModel;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Obc;

namespace ShiftBridge.Presentation;

public sealed partial class MainViewModel
{
    // ---------- Testeur de touches (page Touches) ----------
    // Chaque appui affiche, sur sa ligne, l'action qu'il déclenche. Le mode test permet d'essayer sans rien envoyer à l'appli :
    // il se coupe en quittant la page, pour ne jamais rester actif pendant une séance.

    [ObservableProperty] private bool _buttonTestMode;

    partial void OnButtonTestModeChanged(bool value) => _bridge.TestMode = value;

    private void OnActionsTriggered(ButtonKey key, IReadOnlyList<ObcButtonId> actions)
    {
        if (!_rowByButton.TryGetValue(key, out var row)) return;
        row.ShowTriggered(DescribeActions(actions));
    }

    /// <summary>« → Vitesse supérieure », « → Vitesse supérieure, Émote », ou « → aucune action assignée ».</summary>
    private string DescribeActions(IReadOnlyList<ObcButtonId> actions)
    {
        if (actions.Count == 0) return Strings.Buttons_NoActionTriggered;
        var labels = actions.Select(id => Actions.FirstOrDefault(a => a.Id == id)?.Label ?? id.ToString());
        return Loc.Fmt(Strings.Buttons_Triggered, string.Join(", ", labels));
    }

    /// <summary>Le mode test ne survit pas à la page Touches.</summary>
    private void StopButtonTestIfLeaving(string page)
    {
        if (ButtonTestMode && page != Pages.Buttons) ButtonTestMode = false;
    }
}
