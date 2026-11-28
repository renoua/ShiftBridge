namespace ShiftBridge.Mobile;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        // Thème sombre imposé : sinon les boîtes natives (alertes, listes déroulantes) s'affichent en clair sur un téléphone en thème clair.
        UserAppTheme = AppTheme.Dark;
    }

    protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage());
}
