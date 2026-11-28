using System.Windows;
using ShiftBridge.Presentation;

namespace ShiftBridge.App;

/// <summary>Marshalisation vers le thread UI WPF.</summary>
internal sealed class WpfDispatcher : IUiDispatcher
{
    public void Post(Action action)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null) return;
        if (d.CheckAccess()) action(); else d.BeginInvoke(action);
    }
}

/// <summary>Services de l'application WPF pour le ViewModel partagé.</summary>
internal sealed class WpfAppHost : IAppHost
{
    public string AppVersion { get; } = typeof(WpfAppHost).Assembly.GetName().Version?.ToString(3) ?? "?";

    public IAppUpdater? Updater { get; } = new Updates.GitHubUpdater(typeof(WpfAppHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0");

    /// <summary>Radio Bluetooth du PC : bandeau « Bluetooth éteint » de l'Accueil (démarrée par la fenêtre principale).</summary>
    public ShiftBridge.Platform.Windows.WindowsBluetoothRadio Radio { get; } = new();
    public bool IsBluetoothOn => Radio.IsOn;
    public void RequestBluetoothOn() => _ = Radio.RequestOnAsync();
    public void OpenBluetoothSettings()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); }
        catch { /* Paramètres indisponibles : rien à faire de plus */ }
    }
    /// <summary>Sur PC, on n'ouvre pas les Paramètres d'office : le bandeau de l'Accueil propose de l'allumer.</summary>
    public bool PromptForBluetoothOnAutomatically => false;
    public bool SupportsTray => true;

    public bool Confirm(string message) => ThemedDialog.Confirm(message, ShiftBridge.Core.Localization.Strings.State_Ok, destructive: false);

    /// <summary>Confirmation au thème de l'application ; le bouton nomme l'action. Actions destructives : « Annuler » par défaut.</summary>
    public Task<bool> ConfirmAsync(string message, string confirmLabel)
    {
        var s = ShiftBridge.Core.Localization.Strings.ResourceManager;
        var culture = ShiftBridge.Core.Localization.Strings.Culture;
        bool destructive = confirmLabel == s.GetString("Confirm_Delete", culture) || confirmLabel == s.GetString("Confirm_Forget", culture)
                           || confirmLabel == s.GetString("Buttons_Reset", culture) || confirmLabel == s.GetString("Backup_ImportConfirmButton", culture);
        return Task.FromResult(ThemedDialog.Confirm(message, confirmLabel, destructive));
    }

    /// <summary>Petite fenêtre de saisie d'une ligne de texte, au thème de l'application ; null si annulée.</summary>
    public Task<string?> PromptTextAsync(string message, string initial) => Task.FromResult(ThemedDialog.Prompt(message, initial));

    public void CopyText(string text)
    {
        try { Clipboard.SetText(text); } catch { /* presse-papiers occupé */ }
    }

    public void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* aucun navigateur disponible */ }
    }

    private const string JsonFilter = "JSON (*.json)|*.json|*.*|*.*";
    private const string TextFilter = "Texte (*.txt)|*.txt|*.*|*.*";

    /// <summary>Type proposé d'après l'extension du nom suggéré : réglages (.json) ou journal (.txt).</summary>
    public Task<bool> SaveTextFileAsync(string suggestedName, string content)
    {
        bool text = suggestedName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = suggestedName, DefaultExt = text ? ".txt" : ".json", Filter = text ? TextFilter : JsonFilter, AddExtension = true,
        };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true) return Task.FromResult(false);
        System.IO.File.WriteAllText(dialog.FileName, content, new System.Text.UTF8Encoding(false));
        return Task.FromResult(true);
    }

    public Task<string?> OpenTextFileAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { DefaultExt = ".json", Filter = JsonFilter, CheckFileExists = true };
        return Task.FromResult(dialog.ShowDialog(Application.Current?.MainWindow) == true ? System.IO.File.ReadAllText(dialog.FileName) : null);
    }

    /// <summary>
    /// Lance une nouvelle instance (qui attend que celle-ci libère l'instance unique) puis ferme proprement celle-ci : les
    /// manettes et le trainer sont libérés avant que la nouvelle ne les reprenne.
    /// </summary>
    public bool CanRestart => Environment.ProcessPath is not null;

    public bool Restart()
    {
        if (Environment.ProcessPath is not { } exe) return false;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--restart") { UseShellExecute = false })?.Dispose(); }
        catch { return false; }
        Application.Current?.MainWindow?.Close();
        return true;
    }
}
