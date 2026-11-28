using ShiftBridge.Presentation;

namespace ShiftBridge.Mobile.Views;

public partial class DiagnosticView : ContentView
{
    public DiagnosticView() => InitializeComponent();

    /// <summary>Le journal suit les nouvelles lignes : curseur (donc défilement) placé à la fin à chaque ajout.</summary>
    private void OnLogChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is Editor editor && editor.Text is { Length: > 0 } text)
            Dispatcher.Dispatch(() => { try { editor.CursorPosition = text.Length; } catch { /* éditeur en cours de recyclage */ } });
    }

    private void OnCaptureClicked(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is InspectedDeviceRowViewModel row && BindingContext is MainViewModel vm)
            vm.CaptureInspectedCommand.Execute(row);
    }
}
