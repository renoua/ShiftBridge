using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;

namespace ShiftBridge.Mobile;

/// <summary>
/// Propriétés d'accessibilité absentes de MAUI, posées sur la vue Android : rôle « bouton » (TalkBack dit « bouton » et
/// « appuyez deux fois pour activer ») et état « sélectionné » (onglet courant). Exemple :
/// <c>ctl:A11y.IsButton="True" ctl:A11y.IsSelected="{Binding …}"</c>.
/// </summary>
public static class A11y
{
    public static readonly BindableProperty IsButtonProperty =
        BindableProperty.CreateAttached("IsButton", typeof(bool), typeof(A11y), false, propertyChanged: OnChanged);

    public static readonly BindableProperty IsSelectedProperty =
        BindableProperty.CreateAttached("IsSelected", typeof(bool?), typeof(A11y), null, propertyChanged: OnChanged);

    public static bool GetIsButton(BindableObject view) => (bool)view.GetValue(IsButtonProperty);
    public static void SetIsButton(BindableObject view, bool value) => view.SetValue(IsButtonProperty, value);
    public static bool? GetIsSelected(BindableObject view) => (bool?)view.GetValue(IsSelectedProperty);
    public static void SetIsSelected(BindableObject view, bool? value) => view.SetValue(IsSelectedProperty, value);

    private static void OnChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element) return;
        element.HandlerChanged -= OnHandlerChanged;
        element.HandlerChanged += OnHandlerChanged;
        Apply(element);
    }

    private static void OnHandlerChanged(object? sender, EventArgs e)
    {
        if (sender is VisualElement element) Apply(element);
    }

    private static void Apply(VisualElement element)
    {
        if (element.Handler?.PlatformView is not Android.Views.View view) return;
        try
        {
            ViewCompat.SetAccessibilityDelegate(view, new Delegate(element));
            view.Focusable = true; // un conteneur (onglet en VerticalStackLayout) doit pouvoir recevoir le focus de TalkBack
        }
        catch { /* accessibilité : jamais bloquant */ }
    }

    private sealed class Delegate(VisualElement element) : AccessibilityDelegateCompat
    {
        public override void OnInitializeAccessibilityNodeInfo(Android.Views.View? host, AccessibilityNodeInfoCompat? info)
        {
            base.OnInitializeAccessibilityNodeInfo(host, info);
            if (info is null) return;
            if (GetIsButton(element))
            {
                info.ClassName = "android.widget.Button";
                info.Clickable = true;
            }
            if (GetIsSelected(element) is bool selected) info.Selected = selected;
        }
    }
}
