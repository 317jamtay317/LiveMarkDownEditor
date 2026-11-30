using System.Windows;
using System.Windows.Controls;

namespace UI.Controls;

/// <summary>
/// An attached behaviour that keeps a <see cref="ListBox"/>'s selected item on screen: whenever the
/// selection changes, the list scrolls it into view. Go to File moves its selected File Match with the
/// arrow keys while focus stays in its box (INV-092), so the list itself never scrolls to follow.
/// </summary>
/// <remarks>
/// Scrolling a specific view element is view-interaction logic, so it lives in a behaviour rather than a
/// View's code-behind.
/// </remarks>
public static class ScrollSelectionIntoView
{
    /// <summary>Identifies the <c>IsEnabled</c> attached property.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(ScrollSelectionIntoView),
        new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>Turns scrolling the selection into view on or off for <paramref name="element"/>.</summary>
    /// <param name="element">The list whose selection is kept on screen.</param>
    /// <param name="value"><see langword="true"/> to scroll each new selection into view.</param>
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>Gets whether the selection of <paramref name="element"/> is kept on screen.</summary>
    /// <param name="element">The list to query.</param>
    /// <returns><see langword="true"/> when each new selection is scrolled into view.</returns>
    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListBox list)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            list.SelectionChanged += OnSelectionChanged;
        }
        else
        {
            list.SelectionChanged -= OnSelectionChanged;
        }
    }

    private static void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: { } selected } list)
        {
            list.ScrollIntoView(selected);
        }
    }
}
