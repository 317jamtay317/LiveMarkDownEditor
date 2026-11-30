using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Shouldly;
using UI.Tests.Wysiwyg;
using Xunit;

namespace UI.Tests.Themes;

/// <summary>
/// Tests for the app-wide scroll bar style in <c>Themes/Scrollbars.xaml</c>: however long the content, the
/// scroll bar reads as a scroll bar — a thumb long enough to see and grab, on a visible rail — rather
/// than a dot floating at the window's edge.
/// </summary>
public sealed class ScrollbarStyleTests
{
    private static readonly SolidColorBrush Rail = Brushes.Orange;

    [Fact]
    public void Thumb_OverAVeryLongDocument_IsStillLongEnoughToSeeAndGrab()
    {
        StaThread.Run(() =>
        {
            // A 730 KB document's extent dwarfs its Viewport: a proportional thumb would be under a pixel.
            var (window, bar) = Show(maximum: 1_000_000, viewport: 600);

            var thumb = ((Track)bar.Template.FindName("PART_Track", bar)).Thumb;
            thumb.ActualHeight.ShouldBeGreaterThanOrEqualTo(40d);
            window.Close();
        });
    }

    [Fact]
    public void Track_ShowsARail_InThePalettesTrackColor()
    {
        StaThread.Run(() =>
        {
            var (window, bar) = Show(maximum: 1_000_000, viewport: 600);

            // The rail is what places the thumb: it says "this is a scroll bar, and you are here".
            var rail = (Border)bar.Template.FindName("Rail", bar);
            rail.Background.ShouldBeSameAs(Rail);
            rail.ActualHeight.ShouldBeGreaterThan(bar.ActualHeight / 2);
            window.Close();
        });
    }

    private static (Window Window, ScrollBar Bar) Show(double maximum, double viewport)
    {
        var bar = new ScrollBar { Orientation = Orientation.Vertical, Maximum = maximum, ViewportSize = viewport };
        var window = new Window
        {
            Content = new Grid { Children = { bar } },
            Width = 200,
            Height = 600,
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
        };
        window.Resources.MergedDictionaries.Add(LoadScrollbars());
        window.Resources["ScrollTrackBrush"] = Rail;
        window.Resources["ScrollThumbBrush"] = Brushes.Purple;
        window.Resources["AccentBrush"] = Brushes.Purple;
        window.Show();
        window.UpdateLayout();
        return (window, bar);
    }

    /// <summary>
    /// Loads the scroll bar styles. Touching <see cref="System.Windows.Application.ResourceAssembly"/>
    /// first is what registers the <c>pack:</c> URI scheme, as in <see cref="CommandIconTests"/>.
    /// </summary>
    private static ResourceDictionary LoadScrollbars()
    {
        _ = System.Windows.Application.ResourceAssembly;

        return new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/UI;component/Themes/Scrollbars.xaml", UriKind.Absolute),
        };
    }
}
