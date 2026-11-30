using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using UI.Scrolling;

namespace UI.Controls;

public static partial class PageView
{
    // Per-surface state: the caret-follow debounce, the Sheet Window, and the handlers bound to this
    // surface's editor and canvas, kept so they can be removed when Page View is turned off or the editor is
    // detached.
    private sealed class SurfaceState
    {
        private bool _caretFollowQueued;
        private bool _windowQueued;
        private Grid? _surface;
        private MarkdownRichEditor? _editor;
        private ScrollViewer? _canvas;

        // The offset this state last asked the editor to scroll to. A scroll the editor reports at any
        // other offset is the editor scrolling itself; one at this offset — or a mere resize, which
        // reports its offset before a pending scroll lands — must not push the canvas back (INV-096).
        private double _requestedOffset = double.NaN;

        public void Bind(Grid surface, MarkdownRichEditor editor)
        {
            _surface = surface;
            _editor = editor;
        }

        // Starts keeping the editor to the Sheet Window as the canvas scrolls and the editor scrolls or
        // grows itself (INV-096).
        public void Attach(ScrollViewer? canvas)
        {
            Detach();
            _canvas = canvas;
            if (_canvas is not null)
            {
                _canvas.ScrollChanged += OnCanvasScrolled;
            }

            _editor?.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnEditorScrolled));
            QueueWindow();
        }

        public void Detach()
        {
            if (_canvas is not null)
            {
                _canvas.ScrollChanged -= OnCanvasScrolled;
            }

            _editor?.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnEditorScrolled));
            _canvas = null;
        }

        // The Page Setup's Print Margins are the Content Inset; nothing else sits between the paper's edge
        // and the text (INV-061, INV-079).
        public void ResetPageMargins()
        {
            if (_surface is { } surface && _editor is { } editor)
            {
                editor.ContentInset = SetupFor(surface).Margins.ToThickness();
                editor.Padding = new Thickness(0d);
            }
        }

        // The canvas moved the Sheet: the window — and the editor's own scroll — follow it.
        private void OnCanvasScrolled(object? sender, ScrollChangedEventArgs e) => UpdateWindow();

        // The editor scrolled or grew itself. Growing changes the Sheet and the window; scrolling itself —
        // the caret typed past the window's edge, a selection dragged beyond it — takes the canvas along.
        private void OnEditorScrolled(object? sender, ScrollChangedEventArgs e)
        {
            if (!ReferenceEquals(e.OriginalSource, EditorScroller()))
            {
                return;
            }

            if (e.ExtentHeightChange != 0d)
            {
                QueueWindow();
            }

            if (e.VerticalChange == 0d || _canvas is not { } canvas || _editor is not { } editor || !IsActive())
            {
                return;
            }

            var offset = editor.VerticalOffset;
            if (!double.IsNaN(_requestedOffset) && Math.Abs(offset - _requestedOffset) <= 0.5d)
            {
                return;
            }

            // The editor scrolled itself: the canvas takes the Sheet to the same place, and the window
            // that follows already starts where the editor is.
            _requestedOffset = offset;
            if (Math.Abs(WindowNow(canvas, editor).Top - offset) > 0.5d)
            {
                canvas.ScrollToVerticalOffset(SheetWindow.CanvasOffsetFor(offset, SheetBand));
            }
        }

        // One recomputation per dispatcher cycle, once layout has measured whatever changed.
        public void QueueWindow()
        {
            if (_windowQueued || _editor is not { } editor)
            {
                return;
            }

            _windowQueued = true;
            editor.Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                () =>
                {
                    _windowQueued = false;
                    UpdateWindow();
                });
        }

        // Places the editor (and the Editor Gutter beside it) over the Sheet Window, scrolls it to the
        // window's top, and makes the Sheet's drawing whole Pages tall (INV-096, INV-061).
        private void UpdateWindow()
        {
            if (!IsActive() || _surface is not { } surface || _editor is not { } editor || _canvas is not { } canvas)
            {
                return;
            }

            var content = editor.ExtentHeight;
            if (BackdropOf(surface) is { } backdrop)
            {
                var sheet = DocumentSheet.HeightFor(content, SetupFor(surface).PageHeight);
                if (Math.Abs(backdrop.Height - sheet) > 0.5d || double.IsNaN(backdrop.Height))
                {
                    backdrop.Height = sheet;
                }
            }

            // Before the first layout there is no content height to cut the window off at; the window is
            // the canvas's Viewport until there is.
            var window = content > 0d
                ? WindowNow(canvas, editor)
                : new SheetWindow(0d, Math.Max(canvas.ViewportHeight, canvas.ActualHeight));

            Place(editor, window);
            if (GutterOf(surface) is { } gutter)
            {
                Place(gutter, window);
            }

            if (Math.Abs(editor.VerticalOffset - window.Top) > 0.5d
                && (double.IsNaN(_requestedOffset) || Math.Abs(_requestedOffset - window.Top) > 0.5d))
            {
                _requestedOffset = window.Top;
                editor.ScrollToVerticalOffset(window.Top);
            }
        }

        private static SheetWindow WindowNow(ScrollViewer canvas, MarkdownRichEditor editor) =>
            SheetWindow.For(canvas.VerticalOffset, canvas.ViewportHeight, SheetBand, editor.ExtentHeight);

        private static void Place(FrameworkElement element, SheetWindow window)
        {
            var margin = new Thickness(0d, window.Top, 0d, 0d);
            if (element.Margin != margin)
            {
                element.Margin = margin;
            }

            if (double.IsNaN(element.Height) || Math.Abs(element.Height - window.Height) > 0.5d)
            {
                element.Height = window.Height;
            }
        }

        private bool IsActive() => _surface is { } surface && GetIsEnabled(surface);

        // The editor's own ScrollViewer, whose ScrollChanged is the editor scrolling itself; others (a
        // ScrollViewer inside the document, such as a code block's) are not.
        private ScrollViewer? EditorScroller() =>
            _editor?.Template?.FindName("PART_ContentHost", _editor) as ScrollViewer;

        // Coalesces caret moves (typing, navigation) to one canvas scroll per dispatcher cycle, and only
        // follows the caret while the user is actually editing this surface in Page View.
        public void OnCaretMoved(object? sender, EventArgs e)
        {
            if (_caretFollowQueued || _surface is not { } surface || _editor is not { } editor || !GetIsEnabled(surface))
            {
                return;
            }

            _caretFollowQueued = true;
            editor.Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                () =>
                {
                    _caretFollowQueued = false;
                    if (!GetIsEnabled(surface) || !editor.IsKeyboardFocused || GetCanvas(surface) is not { } canvas)
                    {
                        return;
                    }

                    Reveal(canvas, editor, editor.CaretPosition.GetCharacterRect(LogicalDirection.Forward));
                });
        }
    }

    // The Sheet's drawing behind the editor, and the Editor Gutter beside it, among the surface's children.
    private static DocumentSheetBackdrop? BackdropOf(Grid surface) =>
        surface.Children.OfType<DocumentSheetBackdrop>().FirstOrDefault();

    private static EditorGutter? GutterOf(Grid surface) =>
        surface.Children.OfType<EditorGutter>().FirstOrDefault();
}
