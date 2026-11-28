using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ShiftBridge.Core.Localization;
using ShiftBridge.Desktop;
using ShiftBridge.Platform.MacOS;
using ShiftBridge.Presentation;

namespace ShiftBridge.MacOS;

public sealed class MacApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var platform = new MacBlePlatform();
            var window = new MainWindow();
            var dispatcher = new AvaloniaDispatcher();
            var model = new MainViewModel(platform, dispatcher, new MacAppHost(window, platform),
                mdns: new BonjourServiceDiscovery());
            var previous = MacBluetoothState.Starting;
            bool closing = false;
            bool stopped = false;
            bool started = false;
            Task startup = Task.CompletedTask;
            DesktopShell? shell = null;

            void RefreshBluetooth()
            {
                if (closing) return;
                var state = platform.State;
                if (state == MacBluetoothState.Starting) return;
                model.SetPermissionProblem(state switch
                {
                    MacBluetoothState.Unauthorized => Strings.Mac_BluetoothDenied,
                    MacBluetoothState.Unsupported => Strings.Err_BleUnavailablePlatform,
                    _ => null
                });
                model.SetBluetoothOff(state == MacBluetoothState.Off);
                if (state == MacBluetoothState.Available && previous is MacBluetoothState.Off or MacBluetoothState.Unauthorized)
                    model.OnBluetoothTurnedOn();
                previous = state;
            }

            void OnBluetoothStateChanged() => dispatcher.Post(RefreshBluetooth);

            async Task StartAsync()
            {
                try { await model.StartAsync(); }
                catch (Exception ex) { model.ReportError(ex.Message); }
            }

            void StartOnce()
            {
                if (started) return;
                started = true;
                startup = StartAsync();
            }

            async Task StopAsync()
            {
                if (closing) return;
                closing = true;
                platform.StateChanged -= OnBluetoothStateChanged;
                try
                {
                    // Même borne que sous Windows et Android : une liaison Bluetooth bloquée ne doit pas empêcher de quitter.
                    await startup.WaitAsync(TimeSpan.FromSeconds(5));
                    await model.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (TimeoutException) { /* on quitte quand même */ }
                finally
                {
                    shell?.Dispose();
                    MacBackground.EndActivity();
                    await platform.DisposeAsync();
                    stopped = true;
                    desktop.Shutdown();
                }
            }

            platform.StateChanged += OnBluetoothStateChanged;
            RefreshBluetooth();
            window.DataContext = model;

            // Arrière-plan : barre des menus, superposition, activité déclarée (App Nap), ouverture à la session.
            GearOverlayWindow.ClickThrough = MacBackground.SetClickThrough;
            shell = new DesktopShell(this, model, window, StopAsync);
            MacBackground.BeginActivity();
            if (model.StartWithWindows && MacBackground.SetLaunchAtLogin(true) is { } loginError)
                model.ReportError(Loc.Fmt(Strings.Mac_LoginItemFailed, loginError));
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.StartWithWindows) && MacBackground.SetLaunchAtLogin(model.StartWithWindows) is { } error)
                    model.ReportError(Loc.Fmt(Strings.Mac_LoginItemFailed, error));
            };

            window.Opened += (_, _) => StartOnce();
            window.Closing += (_, e) =>
            {
                if (stopped) return;
                e.Cancel = true;
                // Réglage « fermer cache la fenêtre » : le pont continue, la barre des menus (ou le Dock) la rouvre.
                if (!closing && model.MinimizeToTray) { window.Hide(); return; }
                _ = StopAsync();
            };
            desktop.ShutdownRequested += (_, e) =>
            {
                if (stopped) return;
                e.Cancel = true;
                _ = StopAsync();
            };
            // Démarrage sans fenêtre (ouverture à la session) : le pont démarre aussitôt, la fenêtre s'ouvre depuis la barre des menus.
            if (model.ShouldStartMinimized) StartOnce();
            else desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
