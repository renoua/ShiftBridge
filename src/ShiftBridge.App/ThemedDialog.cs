using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.App;

/// <summary>
/// Petite boîte de dialogue au thème de l'application (fond sombre, barre de titre sombre, boutons du thème), à la place des
/// boîtes Windows claires : confirmation dont le bouton nomme l'action (« Oublier », « Supprimer »…), ou saisie d'une ligne.
/// </summary>
internal static class ThemedDialog
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Confirmation : vrai si l'utilisateur choisit <paramref name="confirmLabel"/>. Échap ou la croix annulent.</summary>
    public static bool Confirm(string message, string confirmLabel, bool destructive)
    {
        var (window, ok) = Build(message, null, confirmLabel, destructive);
        // Action destructive : le bouton par défaut (Entrée) est « Annuler », pour ne rien perdre sur une frappe machinale.
        if (destructive) window.Loaded += (_, _) => FindCancel(window)?.Focus();
        else window.Loaded += (_, _) => ok.Focus();
        return window.ShowDialog() == true;
    }

    /// <summary>Saisie d'une ligne de texte ; null si annulée.</summary>
    public static string? Prompt(string message, string initial, int maxLength = 40)
    {
        var box = new TextBox { Text = initial, MaxLength = maxLength, Margin = new Thickness(0, 10, 0, 0) };
        var (window, _) = Build(message, box, Strings.State_Ok, destructive: false);
        window.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return window.ShowDialog() == true ? box.Text : null;
    }

    private static (Window Window, Button Ok) Build(string message, TextBox? input, string okLabel, bool destructive)
    {
        var app = Application.Current;
        var ok = new Button { Content = okLabel, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0), IsDefault = !destructive };
        if (app?.TryFindResource(destructive ? "DangerButton" : "PrimaryButton") is Style okStyle) ok.Style = okStyle;
        var cancel = new Button { Content = Strings.Buttons_Cancel, MinWidth = 96, IsCancel = true, IsDefault = destructive, Tag = "cancel" };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        panel.Children.Add(text);
        if (input is not null) panel.Children.Add(input);
        panel.Children.Add(buttons);

        var owner = app?.MainWindow;
        var window = new Window
        {
            Title = "ShiftBridge", Content = panel, Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            Owner = owner is { IsVisible: true } ? owner : null,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false,
        };
        if (app?.TryFindResource("Surface") is System.Windows.Media.Brush bg) window.Background = bg;
        else if (app?.TryFindResource("Bg") is System.Windows.Media.Brush bg2) window.Background = bg2;
        if (app?.TryFindResource("Text") is System.Windows.Media.Brush fg) { window.Foreground = fg; text.Foreground = fg; }
        System.Windows.Automation.AutomationProperties.SetName(window, message);

        window.SourceInitialized += (_, _) =>
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                int on = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
            }
            catch { /* cosmétique */ }
        };
        ok.Click += (_, _) => window.DialogResult = true;
        return (window, ok);
    }

    private static Button? FindCancel(Window window) =>
        (window.Content as StackPanel)?.Children.OfType<StackPanel>().LastOrDefault()?.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, "cancel"));
}
