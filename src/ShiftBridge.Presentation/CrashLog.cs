namespace ShiftBridge.Presentation;

/// <summary>
/// Écrit les erreurs inattendues dans crash.log, à côté de config.json et log.txt (%APPDATA%\ShiftBridge sous Windows, dossier
/// de l'appli sous Android et macOS), à joindre à un rapport de bug. Commun aux trois plateformes : seul Windows en avait un.
/// </summary>
public static class CrashLog
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Gate = new();

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShiftBridge", "crash.log");

    public static void Write(string what, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                if (File.Exists(Path) && new FileInfo(Path).Length > MaxBytes) File.Delete(Path);
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {what}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch { /* le journal d'erreurs ne doit jamais provoquer d'erreur */ }
    }

    /// <summary>
    /// Branche les gestionnaires communs (exception fatale, tâche en échec non observée). L'hôte ajoute ceux de sa plateforme
    /// (fil de l'interface WPF, AndroidEnvironment…).
    /// </summary>
    public static void HookProcess()
    {
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Write("Tâche en échec non observée", args.Exception);
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Write("Exception fatale", args.ExceptionObject as Exception);
    }

    /// <summary>Contenu actuel (dernières erreurs), pour le rapport de diagnostic ; vide s'il n'y en a pas.</summary>
    public static string ReadTail(int maxChars = 4000)
    {
        try
        {
            if (!File.Exists(Path)) return "";
            string text = File.ReadAllText(Path);
            return text.Length <= maxChars ? text : text[^maxChars..];
        }
        catch { return ""; }
    }
}
