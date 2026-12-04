namespace ShiftBridge.Presentation;

/// <summary>Marshalisation vers le thread d'interface (Dispatcher WPF, MainThread MAUI…).</summary>
public interface IUiDispatcher
{
    /// <summary>Exécute l'action sur le thread UI : tout de suite si on y est déjà, sinon en différé. Sans UI (arrêt), ne fait rien.</summary>
    void Post(Action action);
}

/// <summary>Services de l'application hôte dont le ViewModel a besoin, propres à chaque interface.</summary>
public interface IAppHost
{
    /// <summary>Version affichée (p. ex. « 0.7.2 »).</summary>
    string AppVersion { get; }

    /// <summary>Copie un texte dans le presse-papiers ; ne lève jamais d'exception (presse-papiers occupé…).</summary>
    void CopyText(string text);

    /// <summary>Ouvre les réglages système de l'application (permissions). Sans effet là où cela n'a pas de sens (Windows).</summary>
    void OpenAppSettings() { }

    /// <summary>Ouvre les réglages d'optimisation de la batterie (Android : sans exclusion, le système peut tuer le pont).</summary>
    void OpenBatterySettings() { }

    /// <summary>Bluetooth allumé ? Toujours vrai là où l'hôte ne peut pas le savoir (Windows).</summary>
    bool IsBluetoothOn => true;

    /// <summary>Écran tactile (Android) : « Touchez » plutôt que « Cliquez » dans les textes d'aide.</summary>
    bool IsTouch => false;

    /// <summary>Icône de zone de notification, démarrage avec le système et superposition (Windows).</summary>
    bool SupportsTray => false;

    /// <summary>
    /// L'application demande des permissions au système (Android) : l'assistant les explique, puis les demande via
    /// <see cref="RequestPermissionsAsync"/> au lieu de les demander sans explication au lancement.
    /// </summary>
    bool AsksPermissions => false;
    Task RequestPermissionsAsync() => Task.CompletedTask;

    /// <summary>Affiche la demande système d'activation du Bluetooth. La reprise passe par <c>MainViewModel.OnBluetoothTurnedOn</c>.</summary>
    void RequestBluetoothOn() { }
    bool PromptForBluetoothOnAutomatically => true;

    /// <summary>Ouvre les paramètres Bluetooth du système (appairage d'une télécommande HID, par exemple).</summary>
    void OpenBluetoothSettings() { }
    void OpenLocalNetworkSettings() { }
    void OpenReleaseDownloads() { }

    /// <summary>Appareil connecté à un réseau local (Wi-Fi ou Ethernet) ? Toujours vrai là où l'hôte ne peut pas le savoir.</summary>
    bool IsWifiOn => true;

    /// <summary>Ouvre le panneau Wi-Fi (Android ne permet plus à une appli de l'activer elle-même).</summary>
    void RequestWifiOn() { }

    /// <summary>Pose une question oui/non à l'utilisateur. Vrai par défaut là où l'hôte n'a pas de boîte de dialogue.</summary>
    bool Confirm(string message) => true;

    /// <summary>Question oui/non asynchrone (la boîte de dialogue mobile ne bloque pas le thread). Par défaut : <see cref="Confirm"/>.</summary>
    Task<bool> ConfirmAsync(string message) => Task.FromResult(Confirm(message));

    /// <summary>
    /// Question dont le bouton de validation nomme l'action (« Oublier », « Supprimer »…) plutôt qu'un « OK » générique.
    /// <paramref name="destructive"/> : l'action perd quelque chose, l'hôte peut le montrer et proposer « Annuler » par défaut.
    /// Par défaut (boîte Oui / Non) : <see cref="ConfirmAsync(string)"/>.
    /// </summary>
    Task<bool> ConfirmAsync(string message, string confirmLabel, bool destructive = false) => ConfirmAsync(message);

    /// <summary>Demande une ligne de texte (valeur initiale proposée). Null si l'utilisateur annule ou si l'hôte n'a pas de saisie.</summary>
    Task<string?> PromptTextAsync(string message, string initial) => Task.FromResult<string?>(null);

    /// <summary>Mise à jour intégrée ; null là où l'application est mise à jour par une boutique (Android).</summary>
    IAppUpdater? Updater => null;

    /// <summary>Recherche de mises à jour, y compris pour les hôtes qui laissent l'installation à l'utilisateur.</summary>
    IAppUpdateChecker? UpdateChecker => Updater;

    /// <summary>Ouvre une adresse https dans le navigateur par défaut ; ne lève jamais d'exception.</summary>
    void OpenUrl(string url) { }

    /// <summary>
    /// Enregistre un texte dans un fichier choisi par l'utilisateur (boîte « Enregistrer sous », ou partage sous Android).
    /// Faux si l'utilisateur annule ou si l'hôte ne sait pas le faire.
    /// </summary>
    Task<bool> SaveTextFileAsync(string suggestedName, string content) => Task.FromResult(false);

    /// <summary>Lit un fichier texte choisi par l'utilisateur ; null s'il annule ou si l'hôte ne sait pas le faire.</summary>
    Task<string?> OpenTextFileAsync() => Task.FromResult<string?>(null);

    /// <summary>Relance l'application (après un import de réglages). Faux si l'hôte ne sait pas le faire : l'utilisateur relance lui-même.</summary>
    bool Restart() => false;

    /// <summary>L'hôte sait se relancer lui-même (<see cref="Restart"/>) : un bouton « Redémarrer maintenant » est alors proposé.</summary>
    bool CanRestart => false;
}
