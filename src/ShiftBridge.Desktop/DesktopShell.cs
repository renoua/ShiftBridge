using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ShiftBridge.Core.Localization;
using ShiftBridge.Presentation;

namespace ShiftBridge.Desktop;

/// <summary>
/// Fonctionnement en arrière-plan (macOS) : icône de la barre des menus portant la vitesse courante, avec un menu vitesse + / − /
/// centrale, virtual shifting, superposition, Ouvrir et Quitter ; superposition affichée ou masquée selon le réglage ; fenêtre
/// rouverte depuis le menu ou le Dock. Fermer la fenêtre la cache (réglage « MinimizeToTray ») : le pont continue de tourner.
/// </summary>
public sealed class DesktopShell : IDisposable
{
    private readonly MainViewModel _vm;
    private readonly Window _main;
    private readonly Func<Task> _quit;
    private readonly TrayIcon _tray;
    private readonly NativeMenuItem _proxy, _overlay, _lock;
    private GearOverlayWindow? _overlayWindow;
    private string _iconGear = "";
    private bool _disposed;

    public DesktopShell(Application app, MainViewModel vm, Window main, Func<Task> quit)
    {
        _vm = vm;
        _main = main;
        _quit = quit;

        var menu = new NativeMenu();
        menu.Add(Item(Strings.Tray_Open, ShowMain));
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item(Strings.Btn_ShiftUp, () => vm.ShiftUpCommand.Execute(null)));
        menu.Add(Item(Strings.Btn_ShiftDown, () => vm.ShiftDownCommand.Execute(null)));
        menu.Add(Item(Strings.Action_CenterGear, () => vm.CenterGearCommand.Execute(null)));
        menu.Add(new NativeMenuItemSeparator());
        _proxy = Item("", () => { if (vm.ToggleProxyCommand.CanExecute(null)) vm.ToggleProxyCommand.Execute(null); });
        _overlay = Item(Strings.Tray_ShowOverlay, () => vm.ShowOverlay = !vm.ShowOverlay);
        _overlay.ToggleType = MenuItemToggleType.CheckBox;
        _lock = Item(Strings.Tray_LockOverlay, () => vm.OverlayLocked = !vm.OverlayLocked);
        _lock.ToggleType = MenuItemToggleType.CheckBox;
        menu.Add(_proxy);
        menu.Add(_overlay);
        menu.Add(_lock);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item(Strings.Tray_Quit, () => _ = _quit()));

        _tray = new TrayIcon { Menu = menu, IsVisible = true };
        _tray.Clicked += (_, _) => ShowMain();
        TrayIcon.SetIcons(app, [_tray]);

        // Dock : un clic sur l'icône rouvre la fenêtre cachée.
        if (app.TryGetFeature<IActivatableLifetime>() is { } activatable)
            activatable.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) ShowMain(); };

        vm.PropertyChanged += OnViewModelChanged;
        vm.LowBatteryAlert += ShowAlert;
        Refresh();
        SyncOverlay();
    }

    private NativeMenuItem? _alert;

    /// <summary>
    /// Batterie faible : pas de bulle de notification dans la barre des menus, le message est placé en tête du menu et dans
    /// l'infobulle, jusqu'au clic dessus (qui ouvre la fenêtre).
    /// </summary>
    private void ShowAlert(string message)
    {
        if (_disposed || _tray.Menu is not { } menu) return;
        if (_alert is not null) menu.Items.Remove(_alert);
        _alert = Item("⚠ " + message, () =>
        {
            if (_alert is not null) menu.Items.Remove(_alert);
            _alert = null;
            Refresh();
            ShowMain();
        });
        menu.Items.Insert(0, _alert);
        Refresh();
    }

    private static NativeMenuItem Item(string header, Action click)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Affiche et met au premier plan la fenêtre principale.</summary>
    public void ShowMain()
    {
        if (_disposed) return;
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.ShowOverlay):
                SyncOverlay();
                Refresh();
                break;
            case nameof(MainViewModel.OverlayLocked):
            case nameof(MainViewModel.ProxyButtonText):
            case nameof(MainViewModel.ProxyActive):
            case nameof(MainViewModel.OverlayGear):
            case nameof(MainViewModel.OverlayDetail):
            case nameof(MainViewModel.IsTrainerLost):
                Refresh();
                break;
        }
    }

    private void Refresh()
    {
        if (_disposed) return;
        _proxy.Header = _vm.ProxyButtonText;
        _proxy.IsEnabled = _vm.ToggleProxyCommand.CanExecute(null);
        _overlay.IsChecked = _vm.ShowOverlay;
        _lock.IsChecked = _vm.OverlayLocked;
        _lock.IsEnabled = _vm.ShowOverlay;
        _tray.ToolTipText = _alert is null ? _vm.TrayTooltip : $"{_vm.TrayTooltip}\n{_alert.Header}";
        if (_vm.OverlayGear != _iconGear)
        {
            _iconGear = _vm.OverlayGear;
            try { _tray.Icon = new WindowIcon(DrawIcon(_iconGear)); }
            catch { /* icône : cosmétique */ }
        }
    }

    /// <summary>Icône de la barre des menus : disque d'accent portant la vitesse courante.</summary>
    private static Bitmap DrawIcon(string gear)
    {
        const int size = 44;
        var bitmap = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#87E1CB")), null, new Rect(2, 2, size - 4, size - 4));
            var text = new FormattedText(gear.Length > 0 ? gear : "SB", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), gear.Length > 1 ? 22 : 26, new SolidColorBrush(Color.Parse("#102823")));
            ctx.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
        }
        return bitmap;
    }

    /// <summary>Superposition ouverte ou fermée selon le réglage.</summary>
    private void SyncOverlay()
    {
        if (_disposed) return;
        if (_vm.ShowOverlay && _overlayWindow is null)
        {
            _overlayWindow = new GearOverlayWindow(_vm);
            _overlayWindow.Closed += (_, _) => _overlayWindow = null;
            _overlayWindow.Show();
        }
        else if (!_vm.ShowOverlay && _overlayWindow is { } window)
        {
            _overlayWindow = null;
            window.Close();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _vm.PropertyChanged -= OnViewModelChanged;
        _vm.LowBatteryAlert -= ShowAlert;
        _overlayWindow?.Close();
        _overlayWindow = null;
        _tray.IsVisible = false;
        _tray.Dispose();
    }
}
