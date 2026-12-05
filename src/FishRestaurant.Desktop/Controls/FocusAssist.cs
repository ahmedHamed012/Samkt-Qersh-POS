using System.Windows;
using System.Windows.Input;

namespace FishRestaurant.Desktop.Controls;

/// <summary>Focuses an element once it is loaded (first field of a form, so the cashier can type at once).</summary>
public static class FocusAssist
{
    public static readonly DependencyProperty FocusOnLoadProperty = DependencyProperty.RegisterAttached(
        "FocusOnLoad", typeof(bool), typeof(FocusAssist), new PropertyMetadata(false, OnChanged));

    public static bool GetFocusOnLoad(DependencyObject element) => (bool)element.GetValue(FocusOnLoadProperty);

    public static void SetFocusOnLoad(DependencyObject element, bool value) => element.SetValue(FocusOnLoadProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && e.NewValue is true)
        {
            element.Loaded += (_, _) => Keyboard.Focus(element);
        }
    }
}
