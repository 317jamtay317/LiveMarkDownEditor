using System.Windows;
using System.Windows.Controls;
using Shouldly;
using UI.Controls;
using UI.Tests.Wysiwyg;
using Xunit;

namespace UI.Tests.Controls;

/// <summary>
/// Tests for <see cref="ScrollSelectionIntoView"/>, which keeps a list's selected item on screen as the
/// selection moves — Go to File's arrow keys move the selected File Match from the box (INV-092).
/// </summary>
public sealed class ScrollSelectionIntoViewTests
{
    [Fact]
    public void SelectingAnItemBelowTheViewport_ScrollsItIntoView_INV092()
    {
        StaThread.Run(() =>
        {
            var (window, list) = Show(enabled: true);

            list.SelectedIndex = 150;
            FolderPanelHarness.Layout(window);
            FolderPanelHarness.Layout(window);

            list.ItemContainerGenerator.ContainerFromIndex(150).ShouldNotBeNull();
            window.Close();
        });
    }

    [Fact]
    public void WithoutTheBehavior_ASelectionBelowTheViewport_StaysOffScreen_INV092()
    {
        StaThread.Run(() =>
        {
            var (window, list) = Show(enabled: false);

            list.SelectedIndex = 150;
            FolderPanelHarness.Layout(window);
            FolderPanelHarness.Layout(window);

            // A virtualized list only realizes rows on screen, so no row for item 150 means it was not shown.
            list.ItemContainerGenerator.ContainerFromIndex(150).ShouldBeNull();
            window.Close();
        });
    }

    private static (Window Window, ListBox List) Show(bool enabled)
    {
        var list = new ListBox { ItemsSource = Enumerable.Range(0, 200).Select(index => $"item {index}").ToList() };
        ScrollSelectionIntoView.SetIsEnabled(list, enabled);
        var window = new Window
        {
            Content = list,
            Width = 200,
            Height = 120,
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
        };
        window.Show();
        FolderPanelHarness.Layout(window);
        return (window, list);
    }
}
