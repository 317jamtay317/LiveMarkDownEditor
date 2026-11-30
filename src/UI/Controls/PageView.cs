using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using UI.Core;

namespace UI.Controls;

/// <summary>
/// The Page View behaviour: it lays the WYSIWYG editing surface out on a <see cref="DocumentSheet"/> of
/// whole 8.5 × 11 Pages floating on a scrolling canvas, so every element — tables included — is confined
/// to one page width, the Sheet grows a Page as soon as the content needs it, and the caret is kept in
/// view by driving that canvas. Turning Page View off restores the plain, full-pane editing surface
/// (INV-058).
/// </summary>
/// <remarks>
/// Authored as an attached behaviour — the sanctioned home for view-interaction logic outside a
/// ViewModel — so the page-view concern lives here rather than swelling <see cref="MarkdownRichEditor"/>.
/// It is attached to the surface <see cref="Grid"/> that holds the Editor Gutter and the editor, and is
/// given the outer <see cref="ScrollViewer"/> (the canvas) and the editor to reconfigure between the two
/// modes. In Page View the editor stops scrolling itself and grows to its content's full height, so the
/// whole Sheet moves as one piece when the canvas scrolls.
/// </remarks>
public static partial class PageView
{
    // The gap kept between the caret and the viewport edge when scrolling the caret into view, and the
    // band of canvas kept above and below the Sheet so it reads as a page floating on a surface.
    private const double CaretMargin = 48d;
    private const double SheetBand = 28d;

    private static readonly ConditionalWeakTable<Grid, SurfaceState> States = new();

    /// <summary>Identifies the <c>IsEnabled</c> attached property: whether the surface is in Page View.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(PageView),
        new PropertyMetadata(false, OnConfigurationChanged));

    /// <summary>Identifies the <c>Editor</c> attached property: the editing surface Page View lays out.</summary>
    public static readonly DependencyProperty EditorProperty = DependencyProperty.RegisterAttached(
        "Editor",
        typeof(MarkdownRichEditor),
        typeof(PageView),
        new PropertyMetadata(null, OnEditorChanged));

    /// <summary>Identifies the <c>Canvas</c> attached property: the outer scroller the Sheet floats on.</summary>
    public static readonly DependencyProperty CanvasProperty = DependencyProperty.RegisterAttached(
        "Canvas",
        typeof(ScrollViewer),
        typeof(PageView),
        new PropertyMetadata(null, OnConfigurationChanged));

    /// <summary>
    /// Identifies the <c>Source</c> attached property: the Source Panel to keep Scroll-Synced with the
    /// page. In Page View the editor's scrolling moves onto the canvas, so the Source Panel is synced to
    /// the canvas instead of the editor (INV-015, INV-058).
    /// </summary>
    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source",
        typeof(TextBoxBase),
        typeof(PageView),
        new PropertyMetadata(null, OnConfigurationChanged));

    /// <summary>
    /// Identifies the <c>Setup</c> attached property: the Page Setup the Sheet is laid out under — its
    /// oriented Page size and its Print Margins. Left unset, the default (Portrait, Normal margins)
    /// applies; changing it while in Page View re-lays the Sheet out (INV-061).
    /// </summary>
    public static readonly DependencyProperty SetupProperty = DependencyProperty.RegisterAttached(
        "Setup",
        typeof(PageSetup),
        typeof(PageView),
        new PropertyMetadata(null, OnConfigurationChanged));

    /// <summary>Sets whether <paramref name="surface"/> is in Page View.</summary>
    /// <param name="surface">The surface holding the Editor Gutter and the editor.</param>
    /// <param name="value"><see langword="true"/> to enter Page View; <see langword="false"/> to leave it.</param>
    public static void SetIsEnabled(DependencyObject surface, bool value) =>
        surface.SetValue(IsEnabledProperty, value);

    /// <summary>Gets whether <paramref name="surface"/> is in Page View.</summary>
    /// <param name="surface">The surface to query.</param>
    /// <returns><see langword="true"/> when the surface is in Page View.</returns>
    public static bool GetIsEnabled(DependencyObject surface) =>
        (bool)surface.GetValue(IsEnabledProperty);

    /// <summary>Sets the editor Page View lays out on <paramref name="surface"/>.</summary>
    /// <param name="surface">The surface holding the editor.</param>
    /// <param name="value">The editing surface to lay out as a Document Sheet.</param>
    public static void SetEditor(DependencyObject surface, MarkdownRichEditor? value) =>
        surface.SetValue(EditorProperty, value);

    /// <summary>Gets the editor Page View lays out on <paramref name="surface"/>.</summary>
    /// <param name="surface">The surface to query.</param>
    /// <returns>The editing surface, or <see langword="null"/> when none is set.</returns>
    public static MarkdownRichEditor? GetEditor(DependencyObject surface) =>
        (MarkdownRichEditor?)surface.GetValue(EditorProperty);

    /// <summary>Sets the canvas the Document Sheet floats on for <paramref name="surface"/>.</summary>
    /// <param name="surface">The surface whose Sheet floats on the canvas.</param>
    /// <param name="value">The outer scroller that scrolls the Sheet.</param>
    public static void SetCanvas(DependencyObject surface, ScrollViewer? value) =>
        surface.SetValue(CanvasProperty, value);

    /// <summary>Gets the canvas the Document Sheet floats on for <paramref name="surface"/>.</summary>
    /// <param name="surface">The surface to query.</param>
    /// <returns>The outer scroller, or <see langword="null"/> when none is set.</returns>
    public static ScrollViewer? GetCanvas(DependencyObject surface) =>
        (ScrollViewer?)surface.GetValue(CanvasProperty);

    /// <summary>Sets the Source Panel kept Scroll-Synced with the page for <paramref name="surface"/>.</summary>
    /// <param name="surface">The surface whose page is synced to the Source Panel.</param>
    /// <param name="value">The Source Panel text view.</param>
    public static void SetSource(DependencyObject surface, TextBoxBase? value) =>
        surface.SetValue(SourceProperty, value);

    /// <summary>Gets the Source Panel kept Scroll-Synced with the page for <paramref name="surface"/>.</summary>
    /// <param name="surface">The surface to query.</param>
    /// <returns>The Source Panel text view, or <see langword="null"/> when none is set.</returns>
    public static TextBoxBase? GetSource(DependencyObject surface) =>
        (TextBoxBase?)surface.GetValue(SourceProperty);

    /// <summary>Sets the Page Setup the Sheet is laid out under for <paramref name="surface"/> (INV-061).</summary>
    /// <param name="surface">The surface whose Sheet the setup shapes.</param>
    /// <param name="value">The Page Setup, or <see langword="null"/> for the default.</param>
    public static void SetSetup(DependencyObject surface, PageSetup? value) =>
        surface.SetValue(SetupProperty, value);

    /// <summary>Gets the Page Setup the Sheet is laid out under for <paramref name="surface"/> (INV-061).</summary>
    /// <param name="surface">The surface to query.</param>
    /// <returns>The Page Setup, or <see langword="null"/> when the default applies.</returns>
    public static PageSetup? GetSetup(DependencyObject surface) =>
        (PageSetup?)surface.GetValue(SetupProperty);

    // The setup every layout decision reads: the one set on the surface, or the default when none is.
    private static PageSetup SetupFor(DependencyObject surface) => GetSetup(surface) ?? PageSetup.Default;

    private static void OnConfigurationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        Apply(d);

    private static void OnEditorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Grid surface)
        {
            return;
        }

        var state = States.GetValue(surface, _ => new SurfaceState());

        if (e.OldValue is MarkdownRichEditor oldEditor)
        {
            oldEditor.TextChanged -= state.OnCaretMoved;
            oldEditor.SelectionChanged -= state.OnCaretMoved;
            state.Detach();
        }

        if (e.NewValue is MarkdownRichEditor newEditor)
        {
            state.Bind(surface, newEditor);
            newEditor.TextChanged += state.OnCaretMoved;
            newEditor.SelectionChanged += state.OnCaretMoved;
        }

        Apply(surface);
    }

    private static void Apply(DependencyObject host)
    {
        if (host is not Grid surface || GetEditor(surface) is not { } editor)
        {
            return;
        }

        var state = States.GetValue(surface, _ => new SurfaceState());
        state.Bind(surface, editor);
        var canvas = GetCanvas(surface);

        if (GetIsEnabled(surface))
        {
            EnterPageView(surface, editor, canvas, state);
        }
        else
        {
            ExitPageView(surface, editor, canvas, state);
        }
    }

    private static void EnterPageView(Grid surface, MarkdownRichEditor editor, ScrollViewer? canvas, SurfaceState state)
    {
        // The editor covers only the Sheet Window and scrolls itself — without a scroll bar of its own —
        // to keep its text where the Sheet is, so WPF lays out only the lines on screen (INV-096).
        editor.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        editor.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

        // A fixed-width page — the width the Page Setup's orientation gives the US Letter Page — with
        // its Print Margins and a visible edge (INV-061)...
        editor.Width = SetupFor(surface).PageWidth;

        // ...and nothing but those Margins between the paper's edge and the text: the surface's
        // ordinary reading gutter would otherwise stack on top of them, making every Page Margin wider
        // than the Page Setup asked for. The Margins themselves ride on the Content Inset (INV-079).
        editor.Padding = new Thickness(0d);
        editor.VerticalAlignment = VerticalAlignment.Top;
        editor.BorderThickness = new Thickness(0d);
        state.ResetPageMargins();

        // The paper, its edge and the Page Break rules are drawn by the DocumentSheetBackdrop for the whole
        // Sheet — a whole number of Pages tall — behind the editing surface, so a break passes under the
        // text; the surface itself goes transparent to let it show (INV-061, INV-096).
        editor.Background = Brushes.Transparent;
        if (GutterOf(surface) is { } gutter)
        {
            gutter.VerticalAlignment = VerticalAlignment.Top;
        }

        // The surface hugs [gutter | Sheet] and is centred on the canvas with equal margins, a band of
        // canvas kept above and below it. Centring is native: while the surface fits, the canvas arranges
        // it at the Viewport's width and HorizontalAlignment=Center centres it. When the pane is narrower
        // than the surface — a pinned Side Dock on a modest window — the canvas scrolls sideways instead
        // and lays the surface out from its left edge, so the Editor Gutter is never centred off the
        // canvas, Line Numbers and all (INV-058).
        surface.HorizontalAlignment = HorizontalAlignment.Center;
        surface.Margin = new Thickness(0d, SheetBand, 0d, SheetBand);
        SetEditorColumnWidth(surface, editor, GridLength.Auto);

        if (canvas is not null)
        {
            canvas.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            canvas.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            canvas.SetResourceReference(Control.BackgroundProperty, "EditorCanvasBrush");

            // Reveal find matches and heading jumps by scrolling the canvas, not the editor's own (now
            // disabled) scroll.
            editor.RevealRectOverride = rect => Reveal(canvas, editor, rect);

            // The canvas is what the user scrolls, so the Source Panel is Scroll-Synced to the canvas.
            if (GetSource(surface) is { } source)
            {
                ScrollSync.SetSyncPartner(editor, null);
                ScrollSync.SetSyncPartner(canvas, source);
                ScrollSync.SetSyncPartner(source, canvas);
            }
        }

        state.Attach(canvas);
    }

    private static void ExitPageView(Grid surface, MarkdownRichEditor editor, ScrollViewer? canvas, SurfaceState state)
    {
        // The Sheet Window goes with the Sheet; the editor keeps the place it is scrolled to.
        state.Detach();

        // Back to a plain surface that fills the pane, paints its own background, and scrolls itself.
        editor.ClearValue(TextBoxBase.VerticalScrollBarVisibilityProperty);
        editor.ClearValue(TextBoxBase.HorizontalScrollBarVisibilityProperty);
        editor.ClearValue(FrameworkElement.WidthProperty);
        editor.ClearValue(FrameworkElement.HeightProperty);
        editor.ClearValue(FrameworkElement.MarginProperty);
        editor.ClearValue(FrameworkElement.VerticalAlignmentProperty);
        editor.ClearValue(Control.PaddingProperty);
        editor.ClearValue(MarkdownRichEditor.ContentInsetProperty);
        editor.ClearValue(Control.BorderThicknessProperty);
        editor.ClearValue(Control.BorderBrushProperty);
        editor.ClearValue(Control.BackgroundProperty);
        editor.RevealRectOverride = null;

        if (GutterOf(surface) is { } gutter)
        {
            gutter.ClearValue(FrameworkElement.HeightProperty);
            gutter.ClearValue(FrameworkElement.MarginProperty);
            gutter.ClearValue(FrameworkElement.VerticalAlignmentProperty);
        }

        BackdropOf(surface)?.ClearValue(FrameworkElement.HeightProperty);
        surface.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
        surface.ClearValue(FrameworkElement.MarginProperty);
        SetEditorColumnWidth(surface, editor, new GridLength(1d, GridUnitType.Star));

        if (canvas is not null)
        {
            canvas.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            canvas.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            canvas.ClearValue(Control.BackgroundProperty);

            // The editor scrolls itself again, so the Source Panel is Scroll-Synced back to the editor.
            if (GetSource(surface) is { } source)
            {
                ScrollSync.SetSyncPartner(canvas, null);
                ScrollSync.SetSyncPartner(editor, source);
                ScrollSync.SetSyncPartner(source, editor);
            }
        }
    }

    private static void SetEditorColumnWidth(Grid surface, UIElement editor, GridLength width)
    {
        var column = Grid.GetColumn(editor);
        if (column >= 0 && column < surface.ColumnDefinitions.Count)
        {
            surface.ColumnDefinitions[column].Width = width;
        }
    }

    private static void Reveal(ScrollViewer canvas, MarkdownRichEditor editor, Rect rect)
    {
        if (rect == Rect.Empty || !editor.IsDescendantOf(canvas))
        {
            return;
        }

        var top = editor.TransformToAncestor(canvas).Transform(new Point(rect.X, rect.Y)).Y;
        if (top < CaretMargin)
        {
            canvas.ScrollToVerticalOffset(canvas.VerticalOffset + top - CaretMargin);
        }
        else if (top + rect.Height > canvas.ViewportHeight - CaretMargin)
        {
            canvas.ScrollToVerticalOffset(
                canvas.VerticalOffset + (top + rect.Height) - canvas.ViewportHeight + CaretMargin);
        }
    }
}
