using System.Windows;
using System.Windows.Controls;
using Shouldly;
using UI.Controls;
using UI.Core;
using UI.Tests.Wysiwyg;
using Xunit;

namespace UI.Tests.Controls;

/// <summary>
/// Tests that Page View lays the Document Sheet out at the Page Setup's oriented Page width and Print
/// Margins — the on-screen surface of the one editor-wide setup (INV-058, INV-061).
/// </summary>
public sealed class PageViewTests
{
    private sealed record Surface(Grid Grid, MarkdownRichEditor Editor);

    private static Surface BuildSurface(PageSetup? setup)
    {
        var editor = new MarkdownRichEditor();
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1d, GridUnitType.Star) });
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);

        if (setup is not null)
        {
            PageView.SetSetup(grid, setup);
        }

        PageView.SetEditor(grid, editor);
        PageView.SetIsEnabled(grid, true);
        return new Surface(grid, editor);
    }

    [Fact]
    public void EnterPageView_LaysTheSheetOutAtTheSetupsPageWidthAndMargins_INV061()
    {
        StaThread.Run(() =>
        {
            var setup = new PageSetup(PageOrientation.Landscape, PrintMargins.For(MarginPreset.Narrow));

            var surface = BuildSurface(setup);

            surface.Editor.Width.ShouldBe(1056d);
            surface.Editor.ContentInset.ShouldBe(new Thickness(48d));
        });
    }

    [Fact]
    public void EnterPageView_WithNoSetup_UsesTheDefault_INV061()
    {
        StaThread.Run(() =>
        {
            var surface = BuildSurface(setup: null);

            surface.Editor.Width.ShouldBe(816d);
            surface.Editor.ContentInset.ShouldBe(new Thickness(96d));
        });
    }

    [Fact]
    public void ChangingTheSetup_WhileInPageView_RelaysTheSheetOut_INV061()
    {
        StaThread.Run(() =>
        {
            var surface = BuildSurface(PageSetup.Default);

            PageView.SetSetup(
                surface.Grid,
                new PageSetup(PageOrientation.Landscape, PrintMargins.For(MarginPreset.Wide)));

            surface.Editor.Width.ShouldBe(1056d);
            surface.Editor.ContentInset.ShouldBe(new Thickness(192d, 96d, 192d, 96d));
        });
    }

    [Fact]
    public void EnterPageView_PutsTheMarginsOnTheDocument_NotOnTheControlsPadding_INV079()
    {
        StaThread.Run(() =>
        {
            var surface = BuildSurface(PageSetup.Default);

            // A padded surface whose own scrolling is off places a Pointer Selection's moving end
            // Padding.Top pixels below the pointer, so the Print Margins ride on the Visual Document
            // instead — where they are part of the text layout and the drag lands where the pointer is.
            surface.Editor.Document.PagePadding.ShouldBe(new Thickness(96d));
            surface.Editor.Padding.ShouldBe(new Thickness(0d));
        });
    }

    private sealed record Hosted(
        Window Window, ScrollViewer Canvas, Grid Grid, MarkdownRichEditor Editor, DocumentSheetBackdrop Backdrop, EditorGutter Gutter);

    // A Page View surface as MainWindow.xaml builds it — the canvas, the surface, the Editor Gutter, the
    // Sheet's backdrop and the editor — shown in a real window so it lays out.
    private static Hosted Host(string markdown, double windowWidth = 1200)
    {
        var editor = new MarkdownRichEditor { Markdown = markdown };
        var backdrop = new DocumentSheetBackdrop { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var gutter = new EditorGutter { Editor = editor, Width = 52 };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1d, GridUnitType.Star) });
        Grid.SetColumn(gutter, 0);
        Grid.SetColumn(backdrop, 1);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(gutter);
        grid.Children.Add(backdrop);
        grid.Children.Add(editor);
        var canvas = new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var window = new Window
        {
            Content = canvas,
            Width = windowWidth,
            Height = 900,
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
        };

        PageView.SetSetup(grid, PageSetup.Default);
        PageView.SetEditor(grid, editor);
        PageView.SetCanvas(grid, canvas);
        PageView.SetIsEnabled(grid, true);
        window.Show();
        Settle(window);
        return new Hosted(window, canvas, grid, editor, backdrop, gutter);
    }

    // Where the Editor Gutter's left edge sits in the canvas's Viewport; negative is cut off.
    private static double GutterLeftInCanvas(Hosted hosted) =>
        hosted.Gutter.TranslatePoint(new Point(0, 0), hosted.Canvas).X;

    [Fact]
    public void APaneNarrowerThanTheSheet_KeepsTheGutterInView_INV058()
    {
        StaThread.Run(() =>
        {
            // 700 wide is narrower than the 52-wide gutter beside the 816-wide Sheet, as a pinned Side
            // Dock makes the Editor Pane on a modest window.
            var hosted = Host("A short note.", windowWidth: 700);

            // Centring an over-wide Sheet would push the gutter off the canvas's left edge, Line
            // Numbers and all; it starts at the edge instead, and the canvas scrolls sideways to the rest.
            GutterLeftInCanvas(hosted).ShouldBeGreaterThanOrEqualTo(0d);
            hosted.Canvas.ScrollableWidth.ShouldBeGreaterThan(0d);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void FourDigitLineNumbers_FitTheirColumn()
    {
        StaThread.Run(() =>
        {
            var lines = string.Join("\n\n", Enumerable.Range(0, 1100).Select(index => $"Line {index}."));
            var hosted = Host(lines);
            hosted.Editor.FontFamily = new System.Windows.Media.FontFamily("Segoe UI"); // the editor's own style
            hosted.Editor.FontSize = 15;
            Settle(hosted.Window);

            // To the document's last lines — not the canvas's end, which is the blank rest of the last Page.
            hosted.Canvas.ScrollToVerticalOffset(hosted.Editor.ExtentHeight - (hosted.Canvas.ViewportHeight / 2));
            Settle(hosted.Window);

            // Every Line Number drawn is no wider than the box it is drawn in, so none loses a digit to the
            // gutter's clip — line 1100 shows as 1100, not as 100.
            var numbers = hosted.Gutter.Children.OfType<TextBlock>()
                .Where(label => label.Text.All(char.IsDigit) && label.Text.Length > 0)
                .ToList();
            numbers.ShouldNotBeEmpty();
            numbers.Max(label => int.Parse(label.Text, System.Globalization.CultureInfo.InvariantCulture))
                .ShouldBeGreaterThanOrEqualTo(1000);
            foreach (var label in numbers)
            {
                var formatted = new System.Windows.Media.FormattedText(
                    label.Text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new System.Windows.Media.Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch),
                    label.FontSize, System.Windows.Media.Brushes.Black, 1d);
                formatted.WidthIncludingTrailingWhitespace.ShouldBeLessThanOrEqualTo(label.Width, label.Text);
            }

            hosted.Window.Close();
        });
    }

    [Fact]
    public void APaneWiderThanTheSheet_CentresIt_INV058()
    {
        StaThread.Run(() =>
        {
            var hosted = Host("A short note.", windowWidth: 1200);

            var left = GutterLeftInCanvas(hosted);
            var right = hosted.Canvas.ViewportWidth - (left + hosted.Grid.ActualWidth);
            Math.Abs(left - right).ShouldBeLessThan(1d);
            hosted.Canvas.ScrollableWidth.ShouldBe(0d);
            hosted.Window.Close();
        });
    }

    private static void Settle(Window window)
    {
        for (var pass = 0; pass < 6; pass++)
        {
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private static readonly string Long = string.Join("\n\n", Enumerable.Range(0, 300).Select(index => $"Paragraph {index} of a long document."));

    [Fact]
    public void SnappingToWholePages_DrawsTheFillerBehindTheText_WithoutTouchingTheEditor_INV061()
    {
        StaThread.Run(() =>
        {
            var hosted = Host("A short note.");

            // The filler that makes the Sheet whole Pages is part of the Sheet's drawing: changing the Visual
            // Document's own page padding re-lays out every line of it, which on a long document is seconds
            // of work each time the content grows by a line.
            hosted.Editor.Document.PagePadding.ShouldBe(new Thickness(96d));
            hosted.Editor.Padding.ShouldBe(new Thickness(0d));
            var pages = hosted.Backdrop.ActualHeight / PageSetup.Default.PageHeight;
            pages.ShouldBeGreaterThanOrEqualTo(1d);
            Math.Abs(pages - Math.Round(pages)).ShouldBeLessThan(0.01);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void ALongDocument_InPageView_IsLaidOutOnlyAsTallAsTheCanvasShows_INV096()
    {
        StaThread.Run(() =>
        {
            var hosted = Host(Long);

            hosted.Editor.ActualHeight.ShouldBeLessThanOrEqualTo(hosted.Canvas.ViewportHeight + 1d);
            hosted.Backdrop.ActualHeight.ShouldBeGreaterThan(hosted.Canvas.ViewportHeight * 3d);
            hosted.Canvas.ExtentHeight.ShouldBeGreaterThan(hosted.Backdrop.ActualHeight);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void ScrollingTheCanvas_ScrollsTheEditorToTheSameStretchOfTheSheet_INV096()
    {
        StaThread.Run(() =>
        {
            var hosted = Host(Long);

            hosted.Canvas.ScrollToVerticalOffset(3000d);
            Settle(hosted.Window);

            var sheetTop = hosted.Editor.TranslatePoint(default, hosted.Backdrop).Y;
            hosted.Editor.VerticalOffset.ShouldBe(sheetTop, tolerance: 1d);
            sheetTop.ShouldBeGreaterThan(2000d);
            hosted.Editor.TranslatePoint(default, hosted.Canvas).Y.ShouldBe(0d, tolerance: 1d);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void TheEditorScrollingItself_ScrollsTheCanvasToMatch_INV096()
    {
        StaThread.Run(() =>
        {
            var hosted = Host(Long);

            hosted.Editor.ScrollToVerticalOffset(2500d);
            Settle(hosted.Window);

            var sheetTop = hosted.Editor.TranslatePoint(default, hosted.Backdrop).Y;
            hosted.Editor.VerticalOffset.ShouldBe(sheetTop, tolerance: 1d);
            hosted.Editor.VerticalOffset.ShouldBe(2500d, tolerance: 1d);
            hosted.Editor.TranslatePoint(default, hosted.Canvas).Y.ShouldBe(0d, tolerance: 1d);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void ScrollingIsPresentationOnly_TheMarkdownIsUnchanged_INV096()
    {
        StaThread.Run(() =>
        {
            var hosted = Host(Long);
            var before = hosted.Editor.Markdown;

            hosted.Canvas.ScrollToVerticalOffset(4000d);
            Settle(hosted.Window);

            hosted.Editor.Markdown.ShouldBe(before);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void LeavingPageView_GivesTheEditorItsWholePaneBack_INV096()
    {
        StaThread.Run(() =>
        {
            var hosted = Host(Long);
            hosted.Canvas.ScrollToVerticalOffset(3000d);
            Settle(hosted.Window);

            PageView.SetIsEnabled(hosted.Grid, false);
            Settle(hosted.Window);

            hosted.Editor.ReadLocalValue(FrameworkElement.HeightProperty).ShouldBe(DependencyProperty.UnsetValue);
            hosted.Editor.ReadLocalValue(FrameworkElement.MarginProperty).ShouldBe(DependencyProperty.UnsetValue);
            hosted.Window.Close();
        });
    }

    [Fact]
    public void ExitPageView_RestoresTheSurfacesOwnPadding_AndDropsTheInset_INV079()
    {
        StaThread.Run(() =>
        {
            var surface = BuildSurface(PageSetup.Default);

            PageView.SetIsEnabled(surface.Grid, false);

            surface.Editor.ContentInset.ShouldBe(default(Thickness));
            surface.Editor.Document.PagePadding.ShouldBe(default(Thickness));
            surface.Editor.ReadLocalValue(Control.PaddingProperty)
                .ShouldBe(DependencyProperty.UnsetValue);
        });
    }
}
