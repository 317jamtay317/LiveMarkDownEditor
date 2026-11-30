using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using UI.Diagnostics;
using UI.Scrolling;
using UI.Spelling;
using UI.Wysiwyg;

namespace UI.Controls;

/// <summary>
/// Draws red squiggles under the misspelled words of a <see cref="RichTextBox"/>'s Visual Document,
/// replacing WPF's built-in spell check. Because it segments text with the camelCase-aware
/// <see cref="WordTokenizer"/> and checks each sub-word individually, only a genuinely misspelled
/// part of a code-like identifier is underlined (e.g. only <c>Invld</c> in <c>this.ShouldBe().Invld()</c>).
/// Runs marked as code (Language <c>zxx</c>) are skipped entirely.
/// </summary>
/// <remarks>
/// Spell Check costs by the edit, not by the document (INV-093): the Misspellings are kept per block by
/// <see cref="DocumentMisspellings"/>, an edit forgets only the blocks it changed, and once typing settles
/// those blocks — or, for a fresh document, every block — are judged in slices of a few milliseconds at
/// background priority, so judging never holds the UI thread long enough to swallow input. Drawing is
/// bounded by the Viewport (INV-074): where the Page View canvas scrolls the editor, only the Drawn Band
/// is drawn, and the squiggles are drawn again only once the Viewport leaves it.
/// </remarks>
public sealed class SpellCheckAdorner : Adorner
{
    // How long one slice of judging may hold the UI thread before yielding to input.
    private static readonly TimeSpan JudgingSlice = TimeSpan.FromMilliseconds(8);

    private static readonly Pen SquigglePen = CreateSquigglePen();

    private readonly RichTextBox _editor;
    private readonly DocumentMisspellings _misspellings;
    private readonly DispatcherTimer _debounce;

    // The Viewport Slice index over the Misspellings, so a repaint measures only the squiggles on
    // screen rather than every Misspelling in the document (INV-074).
    private readonly EditorViewportIndex _onScreen = new();

    private bool _isJudging;
    private ScrollViewer? _canvas;
    private DrawnBand _drawn;

    /// <summary>Creates the adorner over <paramref name="editor"/> and begins watching for edits.</summary>
    /// <param name="editor">The editor whose Visual Document is spell-checked.</param>
    /// <param name="dictionary">The dictionary used to judge each word.</param>
    public SpellCheckAdorner(RichTextBox editor, ISpellDictionary dictionary)
        : base(editor)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        _misspellings = new DocumentMisspellings(dictionary ?? throw new ArgumentNullException(nameof(dictionary)));
        IsHitTestVisible = false;

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            StartJudging();
        };

        _editor.TextChanged += OnTextChanged;
        _editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrolled));
        _editor.SizeChanged += OnScrolled;

        QueueRescan();
    }

    /// <summary>
    /// The Misspelling whose span contains <paramref name="position"/>, or <see langword="null"/> if
    /// none does. The editor calls this on a right-click to decide whether to offer Spelling
    /// Suggestions for the word under the pointer. Read-only — it never changes the document.
    /// </summary>
    /// <param name="position">A document position, typically the right-click location.</param>
    /// <returns>The <see cref="TextRange"/> of the Misspelling under <paramref name="position"/>, if any.</returns>
    public TextRange? MisspellingAt(TextPointer? position)
    {
        if (position is null)
        {
            return null;
        }

        foreach (var range in _misspellings.Misspellings)
        {
            if (range.Contains(position))
            {
                return range;
            }
        }

        return null;
    }

    /// <summary>
    /// Re-checks the document and repaints. Used after the User Dictionary changes (Add to Dictionary):
    /// the text has not changed, but what counts as a Misspelling has (INV-040), so every block is
    /// judged again (INV-093).
    /// </summary>
    public void Refresh()
    {
        _misspellings.Reset();
        Reindex();
        QueueRescan();
    }

    private void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        // Only the blocks the edit touched lose their Misspellings and are judged again once typing
        // settles; every other block keeps its squiggles (INV-093). A fresh document is judged afresh.
        if (_editor.Document is { } document)
        {
            _misspellings.UseDocument(document);
            _misspellings.MarkChanged(ChangedBlocks.Of(document, e.Changes));
        }

        Reindex();
        QueueRescan();
    }

    // A scroll or resize of the editor itself moves the squiggles with it, so they are drawn again.
    private void OnScrolled(object? sender, EventArgs e) => InvalidateVisual();

    // The Page View canvas scrolls the editor from outside, which the editor never hears of. Drawing
    // again is needed only once the Viewport leaves the Drawn Band (INV-074).
    private void OnCanvasScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (!_drawn.Covers(DrawnBand.VisibleOf(_editor, _canvas)))
        {
            InvalidateVisual();
        }
    }

    private void QueueRescan()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    private void StartJudging()
    {
        if (_isJudging)
        {
            return;
        }

        _isJudging = true;
        JudgeSlice();
    }

    // Judges blocks for one slice of time, shows what has been found, and yields to input before the next
    // slice, so even a long document's first Spell Check never freezes the editor (INV-093).
    private void JudgeSlice()
    {
        if (_editor.Document is not { } document)
        {
            _isJudging = false;
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var more = false;
        try
        {
            while (stopwatch.Elapsed < JudgingSlice && (more = _misspellings.JudgeNext(document)))
            {
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            // The document changed under the judging in a way no edit reported. Squiggles are presentation
            // only, so judge it afresh rather than let a view-only pass take the editor down.
            _misspellings.Reset();
            more = true;
        }

        Reindex();
        if (more)
        {
            Dispatcher.BeginInvoke(JudgeSlice, DispatcherPriority.Background);
        }
        else
        {
            _isJudging = false;
        }
    }

    private void Reindex()
    {
        // DocumentMisspellings lists them in document order, as the Viewport Slice index needs.
        _onScreen.Rebuild(_misspellings.Misspellings);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        WatchCanvas();

        var visible = DrawnBand.VisibleOf(_editor, _canvas);
        _drawn = visible.ToDraw(_editor.ActualHeight);

        var misspellings = _misspellings.Misspellings;
        if (misspellings.Count == 0)
        {
            return;
        }

        var stopwatch = ScrollProfiler.Start();
        var drawn = 0;
        var layoutQueries = 0;

        var slice = _onScreen.Slice(_editor, _drawn, misspellings.Count, ref layoutQueries);
        if (slice.IsEmpty)
        {
            ScrollProfiler.Record(stopwatch, "SpellCheckAdorner.OnRender", 0, 0, layoutQueries);
            return;
        }

        drawingContext.PushClip(new RectangleGeometry(new Rect(0, _drawn.Top, _editor.ActualWidth, _drawn.Height)));
        for (var index = slice.First; index <= slice.Last; index++)
        {
            if (DrawSquiggle(drawingContext, misspellings[index], _drawn))
            {
                drawn++;
            }
        }

        drawingContext.Pop();
        // DrawSquiggle resolves both ends of each range it is given, so two queries per sliced range.
        ScrollProfiler.Record(
            stopwatch, "SpellCheckAdorner.OnRender", slice.Count, drawn, layoutQueries + (slice.Count * 2));
    }

    // Listens to the canvas around the editor, which Page View scrolls instead of the editor itself; a
    // different canvas (the editor moved in the tree) is listened to instead.
    private void WatchCanvas()
    {
        var canvas = DrawnBand.CanvasOf(_editor);
        if (ReferenceEquals(canvas, _canvas))
        {
            return;
        }

        if (_canvas is not null)
        {
            _canvas.ScrollChanged -= OnCanvasScrolled;
        }

        _canvas = canvas;
        if (_canvas is not null)
        {
            _canvas.ScrollChanged += OnCanvasScrolled;
        }
    }

    private static bool DrawSquiggle(DrawingContext drawingContext, TextRange range, DrawnBand band)
    {
        try
        {
            var startRect = range.Start.GetCharacterRect(LogicalDirection.Forward);
            var endRect = range.End.GetCharacterRect(LogicalDirection.Backward);
            if (startRect == Rect.Empty || endRect == Rect.Empty)
            {
                return false;
            }

            // Only the same-line, in-band case; a wrapped word (rare for an identifier) is skipped.
            if (Math.Abs(startRect.Top - endRect.Top) > 0.5 || startRect.Bottom < band.Top || startRect.Top > band.Bottom)
            {
                return false;
            }

            var left = startRect.Left;
            var right = endRect.Right;
            var y = startRect.Bottom - 1;
            if (right - left < 1)
            {
                return false;
            }

            drawingContext.DrawGeometry(null, SquigglePen, BuildSquiggle(left, right, y));
            return true;
        }
        catch (InvalidOperationException)
        {
            // A pointer left over from a document that has just been replaced — ignore; the pending
            // rescan will rebuild the ranges against the new document.
            return false;
        }
    }

    private static Geometry BuildSquiggle(double left, double right, double y)
    {
        const double step = 2d;
        const double amplitude = 1.5d;

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(left, y), isFilled: false, isClosed: false);
            var up = true;
            for (var x = left + step; x <= right; x += step)
            {
                context.LineTo(new Point(x, up ? y - amplitude : y), isStroked: true, isSmoothJoin: false);
                up = !up;
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private static Pen CreateSquigglePen()
    {
        var pen = new Pen(Brushes.Red, 1d);
        pen.Freeze();
        return pen;
    }
}
