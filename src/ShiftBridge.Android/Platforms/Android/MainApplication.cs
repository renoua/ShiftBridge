using Android.App;
using Android.Runtime;

namespace ShiftBridge.Mobile;

[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp()
    {
        // Journal des plantages (crash.log, repris par le rapport de diagnostic) : Android n'en avait pas.
        ShiftBridge.Presentation.CrashLog.HookProcess();
        AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => ShiftBridge.Presentation.CrashLog.Write("Exception fatale (Android)", e.Exception);
        return MauiProgram.CreateMauiApp();
    }
}
