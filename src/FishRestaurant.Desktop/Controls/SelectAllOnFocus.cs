using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FishRestaurant.Desktop.Controls;

/// <summary>
/// Selects the whole text when a price box gets focus, so typing replaces the old price
/// instead of mixing with it (a click would otherwise only place the caret).
/// </summary>
public static class SelectAllOnFocus
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(SelectAllOnFocus), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsEnabledProperty);
    }

    public static void SetIsEnabled(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsEnabledProperty, value);
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            box.GotKeyboardFocus += OnGotKeyboardFocus;
            box.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        }
        else
        {
            box.GotKeyboardFocus -= OnGotKeyboardFocus;
            box.PreviewMouseLeftButtonDown -= OnPreviewMouseLeftButtonDown;
        }
    }

    private static void OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => ((TextBox)sender).SelectAll();

    private static void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var box = (TextBox)sender;
        if (!box.IsKeyboardFocusWithin)
        {
            // Take focus ourselves; letting the click through would collapse the selection to a caret.
            e.Handled = true;
            box.Focus();
        }
    }
}
