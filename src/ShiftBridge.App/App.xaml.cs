using System.IO;
using System.Threading;
using System.Windows;
using ShiftBridge.Core.Config;
using ShiftBridge.Core.Localization;
using ShiftBridge.Presentation;

namespace ShiftBridge.App;

/// <summary>
/// Démarrage de l'application : une seule instance (deux instances décaleraient silencieusement les ports et se disputeraient
/// les manettes) et un journal d'erreurs <c>crash.log</c> pour les exceptions qui n'appartiennent à aucun appelant.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private EventWaitHandle? _activate;
    private RegisteredWaitHandle? _activateWait;
    private const string ActivateEventName = @"Local\ShiftBridge.Activate";

    /// <summary>Lancée avec --minimized (démarrage avec Windows) : la fenêtre ne s'affiche pas.</summary>
    public static bool LaunchedMinimized { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        // La langue doit être fixée avant toute fenêtre / ViewModel (et avant le MessageBox ci-dessous).
        AppLanguage.Apply(ConfigStore.Load().Language);
        LaunchedMinimized = e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);

        _singleInstance = new Mutex(initiallyOwned: true, @"Local\ShiftBridge.SingleInstance", out bool first);
        if (!first && (e.Args.Contains("--after-update", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--restart", StringComparer.OrdinalIgnoreCase)))
        {
            // Relancé par la mise à jour (ou après un import de réglages) : l'ancienne instance finit de se fermer, on attend
            // qu'elle libère l'instance unique.
            try { first = _singleInstance.WaitOne(TimeSpan.FromSeconds(30)); } // l'arrêt peut prendre 5 s, plus la libération du Bluetooth
            catch (AbandonedMutexException) { first = true; } // l'ancienne instance s'est arrêtée sans libérer : le mutex nous appartient
        }
        if (first) Updates.GitHubUpdater.CleanupOld();
        if (!first)
        {
            // L'instance en cours (souvent cachée dans la zone de notification après un démarrage avec Windows) se montre :
            // relancer ShiftBridge depuis le menu Démarrer suffit à la retrouver. Message seulement si elle ne répond pas.
            if (!SignalRunningInstance())
                MessageBox.Show(Strings.App_AlreadyRunning, "ShiftBridge", MessageBoxButton.OK, MessageBoxImage.Information);
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }
        ListenForActivation();

        DispatcherUnhandledException += (_, args) =>
        {
            CrashLog.Write("Exception de l'interface", args.Exception);
            args.Handled = true; // un bug d'affichage ne doit pas couper les manettes en pleine séance
        };
        CrashLog.HookProcess(); // exception fatale, tâche en échec non observée (commun aux trois plateformes)

        base.OnStartup(e);
    }

    /// <summary>Demande à l'instance déjà lancée de montrer sa fenêtre. Faux si elle n'écoute pas (version plus ancienne).</summary>
    private static bool SignalRunningInstance()
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(ActivateEventName);
            return handle.Set();
        }
        catch { return false; }
    }

    /// <summary>Une seconde instance signale l'événement : on montre la fenêtre (restaurée, au premier plan).</summary>
    private void ListenForActivation()
    {
        try
        {
            _activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _activateWait = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) =>
                Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.BringToFront()), null, Timeout.Infinite, executeOnlyOnce: false);
        }
        catch { /* sans activation : la seconde instance affichera le message d'avant */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _activateWait?.Unregister(null);
        _activate?.Dispose();
        try { _singleInstance?.ReleaseMutex(); } catch { /* pas propriétaire */ }
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
