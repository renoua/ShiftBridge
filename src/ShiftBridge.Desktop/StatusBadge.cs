using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ShiftBridge.Presentation;

namespace ShiftBridge.Desktop;

/// <summary>
/// Pastille d'état : disque coloré portant un symbole (✓, …, !, ✕, ○), pour ne pas dépendre de la seule couleur, et nom accessible
/// lu par VoiceOver (« Connecté », « En attente »…). Mêmes teintes que Windows et Android.
/// </summary>
public sealed class StatusBadge : Border
{
    public static readonly StyledProperty<UiState> StateProperty = AvaloniaProperty.Register<StatusBadge, UiState>(nameof(State), UiState.Off);

    private static readonly UiStateBrushConverter Brushes = new();
    private readonly TextBlock _glyph;

    public UiState State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }

    public StatusBadge()
    {
        Width = Height = 18;
        CornerRadius = new CornerRadius(9);
        VerticalAlignment = VerticalAlignment.Center;
        _glyph = new TextBlock
        {
            FontSize = 11, FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        Child = _glyph;
        Refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Refresh();
    }

    private void Refresh()
    {
        Background = (IBrush)Brushes.Convert(State, typeof(IBrush), null, System.Globalization.CultureInfo.CurrentCulture);
        _glyph.Text = UiStateInfo.Glyph(State);
        _glyph.Foreground = UiStateInfo.NeedsLightGlyph(State) ? new SolidColorBrush(Color.Parse("#E6EDF3")) : new SolidColorBrush(Color.Parse("#0E1116"));
        AutomationProperties.SetName(this, UiStateInfo.Text(State));
        ToolTip.SetTip(this, UiStateInfo.Text(State));
    }
}
