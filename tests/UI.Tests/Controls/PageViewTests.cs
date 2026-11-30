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

    private sealed record Hosted(Window Window, ScrollViewer Canvas, Grid Grid, MarkdownRichEditor Editor, DocumentSheetBackdrop Backdrop);

    // A Page View surface as MainWindow.xaml builds it — the canvas, the surface, the Sheet's backdrop and
    // the editor — shown in a real window so it lays out.
    private static Hosted Host(string markdown)
    {
        var editor = new MarkdownRichEditor { Markdown = markdown };
        var backdrop = new DocumentSheetBackdrop { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1d, GridUnitType.Star) });
        Grid.SetColumn(backdrop, 1);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(backdrop);
        grid.Children.Add(editor);
        var canvas = new ScrollViewer { Content = grid };
        var window = new Window
        {
            Content = canvas,
            Width = 1200,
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
        return new Hosted(window, canvas, grid, editor, backdrop);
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
