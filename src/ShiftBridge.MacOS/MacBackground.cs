using AppKit;
using Foundation;
using ServiceManagement;

namespace ShiftBridge.MacOS;

/// <summary>
/// Fonctionnement en arrière-plan propre à macOS : activité déclarée au système (App Nap ne ralentit pas le pont), ouverture à
/// la session (SMAppService, macOS 13+) et superposition transparente aux clics (NSWindow.IgnoresMouseEvents).
/// </summary>
internal static class MacBackground
{
    private static NSObject? _activity;

    /// <summary>
    /// Déclare une activité « initiée par l'utilisateur, sensible à la latence » tant que le pont tourne : sans elle, App Nap
    /// espace les minuteurs et les rappels Bluetooth d'une application cachée, et les changements de vitesse arrivent en retard.
    /// </summary>
    public static void BeginActivity()
    {
        if (_activity is not null) return;
        try
        {
            _activity = NSProcessInfo.ProcessInfo.BeginActivity(
                NSActivityOptions.UserInitiated | NSActivityOptions.LatencyCritical,
                "ShiftBridge relaie les manettes et le trainer");
        }
        catch { /* sans effet : le pont fonctionne, App Nap peut seulement le ralentir */ }
    }

    public static void EndActivity()
    {
        if (_activity is not { } activity) return;
        _activity = null;
        try { NSProcessInfo.ProcessInfo.EndActivity(activity); }
        catch { /* l'application se termine */ }
    }

    /// <summary>Inscrit ou retire l'ouverture à la session ; renvoie le message d'erreur, ou null si c'est fait.</summary>
    public static string? SetLaunchAtLogin(bool enabled)
    {
        try
        {
            var service = SMAppService.MainApp;
            bool registered = service.Status == SMAppServiceStatus.Enabled;
            if (enabled == registered) return null;
            NSError? error;
            bool ok = enabled ? service.Register(out error) : service.Unregister(out error);
            return ok ? null : error?.LocalizedDescription ?? "?";
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Superposition verrouillée : les clics la traversent et atteignent le jeu en dessous.</summary>
    public static void SetClickThrough(Avalonia.Controls.Window window, bool enabled)
    {
        var handle = window.TryGetPlatformHandle();
        if (handle is null || handle.Handle == IntPtr.Zero) return;
        NSWindow? native = handle.HandleDescriptor == "NSView"
            ? ObjCRuntime.Runtime.GetNSObject<NSView>(handle.Handle)?.Window
            : ObjCRuntime.Runtime.GetNSObject<NSWindow>(handle.Handle);
        if (native is not null) native.IgnoresMouseEvents = enabled;
    }
}
