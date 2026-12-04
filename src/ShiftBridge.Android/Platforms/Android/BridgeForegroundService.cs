using ShiftBridge.Core.Localization;
using System.ComponentModel;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;
using ShiftBridge.Presentation;

namespace ShiftBridge.Mobile;

/// <summary>
/// Garde le pont vivant en arrière-plan (écran éteint, appli d'entraînement au premier plan). Il détient aussi :
///  - le verrou multicast Wi-Fi, sans lequel Android filtre le mDNS (annonce et découverte du trainer) ;
///  - un wake lock partiel, pour que le CPU ne s'endorme pas entre deux notifications BLE.
/// La notification affiche la vitesse virtuelle et l'état des manettes en direct.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public class BridgeForegroundService : Service
{
    private const string ChannelId = "shiftbridge_bridge";
    private const string AlertChannelId = "shiftbridge_alerts"; // alertes ponctuelles (batterie faible), avec son
    private const int NotificationId = 1;
    private const string ActionStop = "com.antoinerenou.shiftbridge.STOP";
    private const string ActionShiftUp = "com.antoinerenou.shiftbridge.SHIFT_UP";
    private const string ActionShiftDown = "com.antoinerenou.shiftbridge.SHIFT_DOWN";
    private static readonly long WakeLockMaxMs = (long)TimeSpan.FromHours(6).TotalMilliseconds; // filet de sécurité contre une fuite

    private WifiManager.MulticastLock? _multicast;
    private WifiManager.WifiLock? _wifi;
    private PowerManager.WakeLock? _wake;
    private long _wakeRenewedTick;
    /// <summary>Renouvelle le wake lock même si la notification ne change pas (longue sortie sans changement de vitesse).</summary>
    private System.Threading.Timer? _wakeTimer;
    private MainViewModel? _observed;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == ActionStop)
        {
            _ = StopEverythingAsync();
            return StartCommandResult.NotSticky;
        }

        EnsureChannel();
        var notification = BuildNotification();
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
                StartForeground(NotificationId, notification, ForegroundService.TypeConnectedDevice);
            else
                StartForeground(NotificationId, notification);
        }
        catch (Exception ex)
        {
            // Permission de type refusée, ou démarrage interdit en arrière-plan : on ne plante pas, le pont reste actif dans l'activité.
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
                AppRuntime.ViewModel.ReportError(Loc.Fmt(Strings.Err_ForegroundService, ex.Message)));
            // Relance « sticky » refusée (Android 12+ interdit de passer au premier plan depuis l'arrière-plan) : sans activité,
            // personne ne relancerait le pont. On le dit à l'utilisateur au lieu de s'arrêter en silence.
            if (MainActivity.Current is null) PostReopenNotification();
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        AcquireLocks();
        Observe();

        // Boutons « Vitesse + / − » de la notification : le démarrage ci-dessus est idempotent (le service peut avoir été relancé
        // par ce simple appui), puis la vitesse change comme avec une manette.
        if (intent?.Action is ActionShiftUp or ActionShiftDown)
        {
            bool up = intent.Action == ActionShiftUp;
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
            {
                var vm = AppRuntime.ViewModel;
                (up ? vm.ShiftUpCommand : vm.ShiftDownCommand).Execute(null);
            });
        }

        // Redémarrage « sticky » après une mort du processus : l'activité n'est pas là pour relancer le pont.
        // Sur le thread principal : le ViewModel modifie des propriétés observables et son journal, qui ne sont pas thread-safe.
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(async () =>
        {
            try { await AppRuntime.StartAsync(); } catch { /* journalisé par le ViewModel */ }
        });
        return StartCommandResult.Sticky;
    }

    private void Observe()
    {
        if (_observed is not null) return;
        _observed = AppRuntime.ViewModel;
        _observed.PropertyChanged += OnViewModelChanged;
        _observed.LowBatteryAlert += PostAlert;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.GearText) or nameof(MainViewModel.ControllersSummary) or nameof(MainViewModel.AppSummary)
            or nameof(MainViewModel.IsTrainerUnreachable))
            ScheduleNotificationUpdate();
    }

    private bool _notifyScheduled;

    /// <summary>
    /// Android ignore les mises à jour de notification trop rapprochées : en rafale, la dernière (la bonne) pouvait se perdre.
    /// On regroupe donc les changements et on publie une seule fois, avec la valeur finale, au plus toutes les 500 ms.
    /// </summary>
    private void ScheduleNotificationUpdate()
    {
        if (_notifyScheduled) return;
        _notifyScheduled = true;
        RenewWakeLockIfDue();
        _ = Task.Delay(500).ContinueWith(_ => Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            _notifyScheduled = false;
            try { (GetSystemService(NotificationService) as NotificationManager)?.Notify(NotificationId, BuildNotification()); }
            catch { /* service en cours d'arrêt */ }
        }), TaskScheduler.Default);
    }

    private Notification BuildNotification()
    {
        var vm = AppRuntime.ViewModel;
        var open = PendingIntent.GetActivity(this, 0,
            new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop | ActivityFlags.NewTask),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var stop = PendingIntent.GetService(this, 1,
            new Intent(this, typeof(BridgeForegroundService)).SetAction(ActionStop),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var shiftUp = PendingIntent.GetService(this, 2,
            new Intent(this, typeof(BridgeForegroundService)).SetAction(ActionShiftUp),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var shiftDown = PendingIntent.GetService(this, 3,
            new Intent(this, typeof(BridgeForegroundService)).SetAction(ActionShiftDown),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        string title = string.IsNullOrWhiteSpace(vm.GearText) ? "ShiftBridge" : Loc.Fmt(Strings.Notif_GearTitle, vm.GearText);
        // Android 8+ : le canal porte l'importance. Avant, c'est la priorité de la notification (basse : pas de son).
#pragma warning disable CA1422 // constructeur sans canal et SetPriority : obsolètes en 26+, utilisés seulement avant
        var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? new Notification.Builder(this, ChannelId)
            : new Notification.Builder(this).SetPriority((int)NotificationPriority.Low)!;
#pragma warning restore CA1422
        return builder
            .SetContentTitle(title)!
            .SetContentText($"{(vm.IsTrainerUnreachable ? vm.TrainerSummary : vm.ControllersSummary)} · {vm.AppSummary}")!
            .SetSmallIcon(Resource.Drawable.ic_stat_shiftbridge)!
            .SetContentIntent(open)!
            .SetOngoing(true)!
            .SetOnlyAlertOnce(true)!
            .AddAction(new Notification.Action.Builder(null, Strings.Notif_ShiftDown, shiftDown).Build())!
            .AddAction(new Notification.Action.Builder(null, Strings.Notif_ShiftUp, shiftUp).Build())!
            .AddAction(new Notification.Action.Builder(null, Strings.Notif_Quit, stop).Build())!
            .Build()!;
    }

    /// <summary>Notification simple (non permanente) qui rouvre l'appli : le pont n'a pas pu repartir seul en arrière-plan.</summary>
    private void PostReopenNotification()
    {
        try
        {
            var open = PendingIntent.GetActivity(this, 0,
                new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop | ActivityFlags.NewTask),
                PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
#pragma warning disable CA1422 // constructeur sans canal : seulement avant Android 8
            var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
                ? new Notification.Builder(this, ChannelId)
                : new Notification.Builder(this);
#pragma warning restore CA1422
            var notification = builder
                .SetContentTitle(Strings.Notif_ReopenTitle)!
                .SetContentText(Strings.Notif_ReopenText)!
                .SetSmallIcon(Resource.Drawable.ic_stat_shiftbridge)!
                .SetContentIntent(open)!
                .SetAutoCancel(true)!
                .Build()!;
            (GetSystemService(NotificationService) as NotificationManager)?.Notify(NotificationId + 1, notification);
        }
        catch { /* notifications refusées : rien d'autre à faire */ }
    }

    /// <summary>Batterie faible : notification à part, visible écran verrouillé, qui rouvre l'appli.</summary>
    private void PostAlert(string message)
    {
        try
        {
            if (GetSystemService(NotificationService) is not NotificationManager nm) return;
            var open = PendingIntent.GetActivity(this, 0,
                new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop | ActivityFlags.NewTask),
                PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                nm.CreateNotificationChannel(new NotificationChannel(AlertChannelId, Strings.Notif_AlertChannelName, NotificationImportance.Default));
#pragma warning disable CA1422 // constructeur sans canal : seulement avant Android 8
            var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
                ? new Notification.Builder(this, AlertChannelId)
                : new Notification.Builder(this);
#pragma warning restore CA1422
            var notification = builder
                .SetContentTitle("ShiftBridge")!
                .SetContentText(message)!
                .SetSmallIcon(Resource.Drawable.ic_stat_shiftbridge)!
                .SetContentIntent(open)!
                .SetAutoCancel(true)!
                .Build()!;
            // Une notification par manette : la seconde alerte ne remplace pas la première.
            nm.Notify(NotificationId + 2 + Math.Abs(message.GetHashCode() % 1000), notification);
        }
        catch { /* notifications refusées */ }
    }

    private void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return; // pas de canaux avant Android 8
        if (GetSystemService(NotificationService) is not NotificationManager nm) return;
        // Importance basse : pas de son à chaque changement de rapport. Recréer un canal existant met à jour son nom et sa
        // description : ils suivent ainsi la langue choisie (l'importance, elle, n'est pas modifiée).
        nm.CreateNotificationChannel(new NotificationChannel(ChannelId, Strings.Notif_ChannelName, NotificationImportance.Low)
        {
            Description = Strings.Notif_ChannelDesc,
        });
    }

    private void AcquireLocks()
    {
        try
        {
            if (_multicast is null && GetSystemService(WifiService) is WifiManager wifi)
            {
                _multicast = wifi.CreateMulticastLock("shiftbridge-mdns");
                _multicast?.SetReferenceCounted(false);
            }
            if (_multicast is { IsHeld: false }) _multicast.Acquire();

            // Wi-Fi à faible latence : écran éteint, l'économie d'énergie du Wi-Fi ajoutait 100 à 300 ms aux appuis envoyés
            // en OBC réseau ou DirCon vers un PC ou une Apple TV.
            if (_wifi is null && GetSystemService(WifiService) is WifiManager wifiManager)
            {
#pragma warning disable CA1422 // FullHighPerf : obsolète en 29+, utilisé seulement avant
                var mode = OperatingSystem.IsAndroidVersionAtLeast(29) ? global::Android.Net.WifiMode.FullLowLatency : global::Android.Net.WifiMode.FullHighPerf;
#pragma warning restore CA1422
                _wifi = wifiManager.CreateWifiLock(mode, "shiftbridge-wifi");
                _wifi?.SetReferenceCounted(false);
            }
            if (_wifi is { IsHeld: false }) _wifi.Acquire();

            if (_wake is null && GetSystemService(PowerService) is PowerManager pm)
            {
                _wake = pm.NewWakeLock(WakeLockFlags.Partial, "shiftbridge:bridge");
                _wake?.SetReferenceCounted(false); // un nouvel Acquire(délai) repousse l'échéance au lieu d'empiler
            }
            _wake?.Acquire(WakeLockMaxMs);
            _wakeRenewedTick = System.Environment.TickCount64;
            var period = TimeSpan.FromMinutes(31);
            _wakeTimer ??= new System.Threading.Timer(_ => RenewWakeLockIfDue(), null, period, period);
        }
        catch (Exception ex) { AppRuntime.ViewModel.ReportError(Loc.Fmt(Strings.Err_LocksUnavailable, ex.Message)); }
    }

    /// <summary>
    /// Le wake lock expire au bout de 6 h (filet contre une fuite) : sans renouvellement, une très longue séance perdait le
    /// maintien du CPU. Renouvelé au plus toutes les 30 min, au fil des mises à jour de la notification et par minuterie.
    /// </summary>
    private void RenewWakeLockIfDue()
    {
        if (System.Environment.TickCount64 - _wakeRenewedTick < (long)TimeSpan.FromMinutes(30).TotalMilliseconds) return;
        _wakeRenewedTick = System.Environment.TickCount64;
        try { _wake?.Acquire(WakeLockMaxMs); } catch { /* service en cours d'arrêt */ }
    }

    private void ReleaseLocks()
    {
        _wakeTimer?.Dispose();
        _wakeTimer = null;
        try { if (_multicast is { IsHeld: true }) _multicast.Release(); } catch { }
        try { if (_wifi is { IsHeld: true }) _wifi.Release(); } catch { }
        try { if (_wake is { IsHeld: true }) _wake.Release(); } catch { }
    }

    private async Task StopEverythingAsync()
    {
        await AppRuntime.StopAsync();
        StopForeground(StopForegroundFlags.Remove);
        StopSelf();
        Process.KillProcess(Process.MyPid()); // « Quitter » : on ne laisse pas un processus vide en mémoire
    }

    public override void OnDestroy()
    {
        if (_observed is not null)
        {
            _observed.PropertyChanged -= OnViewModelChanged;
            _observed.LowBatteryAlert -= PostAlert;
        }
        _observed = null;
        ReleaseLocks();
        base.OnDestroy();
    }
}
