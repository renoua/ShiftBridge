using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ShiftBridge.Core.Gears;
using ShiftBridge.Presentation;

namespace ShiftBridge.Desktop;

/// <summary>
/// Superposition de la vitesse virtuelle : fenêtre sans bordure, transparente, toujours au premier plan. Déplaçable à la souris
/// (position mémorisée), taille à la molette. Verrouillée, elle laisse passer les clics : c'est l'hôte qui le fait
/// (<see cref="ClickThrough"/>, NSWindow.IgnoresMouseEvents sous macOS), Avalonia n'ayant pas d'équivalent portable.
/// </summary>
public sealed partial class GearOverlayWindow : Window
{
    /// <summary>Rend la fenêtre transparente aux clics (vrai) ou non ; fourni par l'hôte. Null : sans effet.</summary>
    public static Action<Window, bool>? ClickThrough { get; set; }

    private static readonly IBrush DefaultFrame = new SolidColorBrush(Color.Parse("#55FFFFFF"));
    private static readonly IBrush AccentFrame = new SolidColorBrush(Color.Parse("#87E1CB"));
    private static readonly IBrush LimitFrame = new SolidColorBrush(Color.Parse("#FF6B6F"));

    private readonly MainViewModel _vm;
    private DispatcherTimer? _flashTimer;

    /// <summary>Requis par le chargeur XAML (prévisualisation) ; l'application utilise le constructeur avec le ViewModel.</summary>
    public GearOverlayWindow() : this(null!) { }

    public GearOverlayWindow(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        if (vm is null) return;
        DataContext = vm;
        vm.PropertyChanged += OnViewModelChanged;
        vm.GearFlashRequested += Flash;
        Opened += (_, _) => { Place(); ApplyLock(); };
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnViewModelChanged;
            vm.GearFlashRequested -= Flash;
            _flashTimer?.Stop();
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.OverlayLocked)) ApplyLock();
    }

    private void ApplyLock()
    {
        try { ClickThrough?.Invoke(this, _vm.OverlayLocked); }
        catch { /* cosmétique : la superposition reste utilisable */ }
    }

    /// <summary>Cadre coloré bref à chaque changement de vitesse (rouge en butée).</summary>
    private void Flash(GearChange change)
    {
        if (this.FindControl<Border>("Frame") is not { } frame) return;
        bool limit = change is GearChange.AtTopLimit or GearChange.AtBottomLimit;
        frame.BorderBrush = limit ? LimitFrame : AccentFrame;
        frame.BorderThickness = new Thickness(3);
        _flashTimer?.Stop();
        _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer?.Stop();
            frame.BorderBrush = DefaultFrame;
            frame.BorderThickness = new Thickness(1);
        };
        _flashTimer.Start();
    }

    /// <summary>Position mémorisée si elle tombe encore sur un écran, sinon en haut à droite de l'écran principal.</summary>
    private void Place()
    {
        var screens = Screens;
        if (_vm.SavedOverlayLeft is { } l && _vm.SavedOverlayTop is { } t)
        {
            var point = new PixelPoint((int)l, (int)t);
            if (screens.All.Any(s => s.WorkingArea.Contains(point + new PixelVector(40, 10)))) { Position = point; return; }
        }
        if (screens.Primary is { } primary)
        {
            var area = primary.WorkingArea;
            int width = (int)Math.Ceiling(Bounds.Width * primary.Scaling);
            Position = new PixelPoint(area.Right - width - 24, area.Y + 24);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm.OverlayLocked || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        BeginMoveDrag(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _vm.SaveOverlayPosition(Position.X, Position.Y);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Delta.Y == 0) return;
        _vm.OverlayScale = Math.Clamp(Math.Round(_vm.OverlayScale + (e.Delta.Y > 0 ? 0.1 : -0.1), 1), 0.5, 3.0);
    }
}
