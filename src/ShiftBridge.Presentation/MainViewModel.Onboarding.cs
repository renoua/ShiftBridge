using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.Presentation;

/// <summary>Étapes de l'assistant de démarrage.</summary>
public enum OnboardingStep { Welcome, Controllers, Trainer, App, Done }

public sealed partial class MainViewModel
{
    // ---------- Assistant de démarrage ----------
    // Plein écran au premier lancement : bienvenue (et permissions sous Android), manettes, trainer, appli, récapitulatif.
    // Chaque étape réutilise les commandes et listes des pages ordinaires : rien n'est propre à l'assistant sauf la navigation.

    private const OnboardingStep LastOnboardingStep = OnboardingStep.Done;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnboardingProgress), nameof(OnboardingNextText), nameof(CanOnboardingGoBack))]
    [NotifyPropertyChangedFor(nameof(IsOnbWelcome), nameof(IsOnbControllers), nameof(IsOnbTrainer), nameof(IsOnbApp), nameof(IsOnbDone))]
    private OnboardingStep _onboardingStep;

    public bool IsOnbWelcome => OnboardingStep == OnboardingStep.Welcome;
    public bool IsOnbControllers => OnboardingStep == OnboardingStep.Controllers;
    public bool IsOnbTrainer => OnboardingStep == OnboardingStep.Trainer;
    public bool IsOnbApp => OnboardingStep == OnboardingStep.App;
    public bool IsOnbDone => OnboardingStep == OnboardingStep.Done;

    /// <summary>L'assistant occupe l'écran : les vues masquent la navigation (barre latérale, onglets).</summary>
    public bool IsOnboarding => CurrentPage == Pages.Onboarding;

    public string OnboardingProgress => Loc.Fmt(Strings.Onb_Progress, (int)OnboardingStep + 1, (int)LastOnboardingStep + 1);
    public string OnboardingNextText => OnboardingStep == LastOnboardingStep ? Strings.Onb_Finish : Strings.Onb_Next;
    public bool CanOnboardingGoBack => OnboardingStep > OnboardingStep.Welcome;

    /// <summary>Récapitulatif : « Activer le virtual shifting » seulement si un trainer a été choisi et que le proxy est arrêté.</summary>
    public bool CanStartFromOnboarding => !ProxyActive && TrainerState != UiState.Off;
    partial void OnTrainerStateChanged(UiState value) => OnPropertyChanged(nameof(CanStartFromOnboarding));

    /// <summary>Explication des permissions sur la page de bienvenue (hôtes qui en demandent : Android).</summary>
    public bool ShowsPermissionNote => _host.AsksPermissions;

    /// <summary>Consigne de l'étape « Appli » : le nom sous lequel ShiftBridge apparaît dans l'appli d'entraînement.</summary>
    public string OnboardingAppText => Loc.Fmt(Strings.Onb_AppBody, ControllerNameForApp());

    /// <summary>Nom annoncé en Bluetooth (celui du PC sous Windows), sinon « ShiftBridge » (nom réseau).</summary>
    private string ControllerNameForApp() => _ble?.AdvertisedName is { Length: > 0 } name ? name : "ShiftBridge";

    partial void OnOnboardingStepChanged(OnboardingStep value)
    {
        if (value == OnboardingStep.Controllers && !IsScanning) StartScan(); // les manettes apparaissent pendant la lecture
        if (value == OnboardingStep.App) OnPropertyChanged(nameof(OnboardingAppText));
    }

    private bool _permissionsRequested;

    [RelayCommand]
    private async Task OnboardingNextAsync()
    {
        // Les permissions sont demandées APRÈS l'explication de la page de bienvenue, et non à froid au lancement.
        if (OnboardingStep == OnboardingStep.Welcome && _host.AsksPermissions && !_permissionsRequested)
        {
            _permissionsRequested = true;
            await _host.RequestPermissionsAsync();
        }
        // Quitter l'étape Trainer avec un trainer choisi démarre le proxy : l'étape suivante demande de choisir « ShiftBridge
        // Trainer » dans l'appli, qui n'existait pas encore (le proxy ne démarrait qu'au récapitulatif).
        if (OnboardingStep == OnboardingStep.Trainer && CanStartFromOnboarding && ToggleProxyCommand.CanExecute(null))
            await ToggleProxyCommand.ExecuteAsync(null);
        if (OnboardingStep < LastOnboardingStep) OnboardingStep++;
        else CompleteOnboarding();
    }

    // Étape « Appli » : deux voyants distincts. Avant, un seul voyant passait au vert dès que la manette était reçue, ce qui
    // laissait croire que tout était prêt alors que l'appli n'utilisait pas encore « ShiftBridge Trainer ».
    [ObservableProperty] private UiState _controllerLinkState = UiState.Waiting;
    [ObservableProperty] private string _controllerLinkText = Strings.Onb_LinkControllerWaiting;
    [ObservableProperty] private UiState _trainerLinkState = UiState.Off;
    [ObservableProperty] private string _trainerLinkText = Strings.Onb_LinkTrainerOff;

    private void RefreshOnboardingLinks()
    {
        bool controller = new[] { _ble, _tcp, _dircon }.Any(t => t is { HasClient: true });
        ControllerLinkState = controller ? UiState.Ok : UiState.Waiting;
        ControllerLinkText = controller ? Strings.Onb_LinkController : Strings.Onb_LinkControllerWaiting;
        // Trainer perdu : ce n'est pas « OK », même si l'appli reste reliée à ShiftBridge.
        TrainerLinkState = !_bridge.TrainerProxyActive ? UiState.Off : IsTrainerLost ? UiState.Warning
            : _bridge.TrainerProxyHasApp ? UiState.Ok : UiState.Waiting;
        // Arrêté avec un trainer choisi (démarrage impossible ou pas encore fait) : ne pas dire « aucun trainer choisi ».
        TrainerLinkText = !_bridge.TrainerProxyActive
                ? (TrainerState == UiState.Off ? Strings.Onb_LinkTrainerOff : Strings.Onb_LinkTrainerNotStarted)
            : IsTrainerLost ? Strings.Onb_LinkTrainerLost
            : _bridge.TrainerProxyHasApp ? Strings.Onb_LinkTrainer : Strings.Onb_LinkTrainerWaiting;
    }

    [RelayCommand]
    private void OnboardingBack()
    {
        if (OnboardingStep > OnboardingStep.Welcome) OnboardingStep--;
    }

    [RelayCommand]
    private void SkipOnboarding() => CompleteOnboarding();

    /// <summary>Relance l'assistant (Réglages, ou bandeau de l'Accueil).</summary>
    [RelayCommand]
    private void OpenOnboarding()
    {
        OnboardingStep = OnboardingStep.Welcome;
        CurrentPage = Pages.Onboarding;
        // Relancer l'assistant, c'est vouloir être guidé : le bandeau « Prochaine étape » masqué revient ensuite.
        if (_config.HideNextStep) { _config.HideNextStep = false; SaveConfig(); OnPropertyChanged(nameof(ShowNextStepBanner)); }
    }

    /// <summary>Réglages : afficher le bandeau « Prochaine étape » de l'Accueil (décochable, à la différence de « Masquer »).</summary>
    public bool ShowNextStepBanner
    {
        get => !_config.HideNextStep;
        set
        {
            if (_config.HideNextStep == !value) return;
            _config.HideNextStep = !value;
            SaveConfig();
            OnPropertyChanged();
            RefreshSummaries();
        }
    }

    /// <summary>Masque le bandeau « Prochaine étape » de l'Accueil (utilisateur sans trainer, clavier seul…).</summary>
    [RelayCommand]
    private void HideNextStep()
    {
        _config.HideNextStep = true;
        SaveConfig();
        OnPropertyChanged(nameof(ShowNextStepBanner));
        RefreshSummaries();
    }

    private void CompleteOnboarding()
    {
        bool firstTime = !_config.OnboardingCompleted;
        _config.OnboardingCompleted = true;
        // Assistant terminé ou passé : le bandeau de l'Accueil reprend le relais pour ce qui reste à faire.
        if (firstTime) _config.HideNextStep = false;
        SaveConfig();
        // Assistant passé dès la bienvenue : les permissions (et le démarrage du pont qui les suit) n'ont pas encore été demandées.
        if (_host.AsksPermissions && !_permissionsRequested) { _permissionsRequested = true; _ = _host.RequestPermissionsAsync(); }
        CurrentPage = Pages.Home;
        RefreshSummaries();
    }
}
