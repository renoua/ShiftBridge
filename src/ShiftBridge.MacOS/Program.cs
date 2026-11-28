using Avalonia;
using ShiftBridge.Core.Config;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.MacOS;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        AppLanguage.Apply(ConfigStore.Load().Language);
        // Journal des plantages (crash.log, repris par le rapport de diagnostic) : macOS n'en avait pas.
        ShiftBridge.Presentation.CrashLog.HookProcess();
        ObjCRuntime.Runtime.MarshalManagedException += (_, e) => ShiftBridge.Presentation.CrashLog.Write("Exception vers le code natif", e.Exception);
        AppBuilder.Configure<MacApp>()
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);
    }
}
