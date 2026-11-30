using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using UI.Diagnostics;
using UI.Find;
using UI.Scrolling;

namespace UI.Controls;

/// <summary>
/// Draws the Find highlights over a <see cref="RichTextBox"/>'s Visual Document: a translucent fill
/// behind every Match, with the Current Match filled more strongly and outlined. It is a read-only
/// overlay — it only paints from the Match ranges the editor hands it — so Find never changes the
/// Markdown Document (INV-016).
/// </summary>
/// <remarks>
/// The editor owns the Find computation and calls <see cref="Update"/> with the
/// <see cref="FindSnapshot"/>, its Matches and the Current Match index whenever they change. Matches
/// are held as offsets into the snapshot: a repaint locates the Viewport's edges in the snapshot,
/// slices the Matches between them, and resolves a document range only for those — so neither a query
/// with thousands of Matches nor a scroll costs more than the Viewport shows (INV-074, INV-097).
/// Scrolling and resizing only repaint; they never recompute Matches.
/// </remarks>
public sealed class FindHighlightAdorner : Adorner
{
    private readonly RichTextBox _editor;

    private FindSnapshot? _snapshot;
    private IReadOnlyList<Match> _matches = [];
    private int _currentIndex = -1;

    private Brush _matchBrush = Brushes.Transparent;
    private Brush _currentBrush = Brushes.Transparent;
    private Pen? _currentOutline;

    /// <summary>Creates the adorner over <paramref name="editor"/>, repainting as it scrolls or resizes.</summary>
    /// <param name="editor">The editor whose Matches are highlighted.</param>
    public FindHighlightAdorner(RichTextBox editor)
        : base(editor)
    {
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        IsHitTestVisible = false;

        _editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnRepaintNeeded));
        _editor.SizeChanged += OnRepaintNeeded;
    }

    /// <summary>
    /// Sets the highlight colors, so the overlay follows the active light/dark palette. The Match
    /// fill sits behind all Matches; the Current-Match fill and outline mark the one in focus.
    /// </summary>
    /// <param name="matchBrush">The fill behind every Match.</param>
    /// <param name="currentBrush">The fill behind the Current Match.</param>
    /// <param name="currentOutline">The outline around the Current Match.</param>
    public void SetColors(Brush matchBrush, Brush currentBrush, Pen currentOutline)
    {
        _matchBrush = matchBrush;
        _currentBrush = currentBrush;
        _currentOutline = currentOutline;
        InvalidateVisual();
    }

    private void OnRepaintNeeded(object? sender, EventArgs e) => InvalidateVisual();

    /// <summary>Replaces the highlighted Matches and which one is the Current Match, then repaints.</summary>
    /// <param name="snapshot">The Find Snapshot the Matches were found in; <see langword="null"/> for none.</param>
    /// <param name="matches">The Matches to highlight, as offsets into <paramref name="snapshot"/>, in order.</param>
    /// <param name="currentIndex">The index of the Current Match, or <c>-1</c> when there is none.</param>
    public void Update(FindSnapshot? snapshot, IReadOnlyList<Match> matches, int currentIndex)
    {
        _snapshot = snapshot;
        _matches = matches;
        _currentIndex = currentIndex;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        // A snapshot of a document the editor no longer shows would resolve to positions in the old one;
        // the editor re-finds against the new document and calls Update again.
        if (_matches.Count == 0 || _snapshot is null || !_snapshot.Describes(_editor.Document))
        {
            return;
        }

        var stopwatch = ScrollProfiler.Start();
        var drawn = 0;
        var layoutQueries = 2;

        var slice = OnScreen(_snapshot);
        if (slice.IsEmpty)
        {
            ScrollProfiler.Record(stopwatch, "FindHighlightAdorner.OnRender", 0, 0, layoutQueries);
            return;
        }

        var viewportHeight = _editor.ActualHeight;
        drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, _editor.ActualWidth, viewportHeight)));
        for (var index = slice.First; index <= slice.Last; index++)
        {
            var isCurrent = index == _currentIndex;
            if (DrawHighlight(drawingContext, _snapshot, _matches[index], viewportHeight, isCurrent))
            {
                drawn++;
            }
        }

        drawingContext.Pop();
        // Both ends of each sliced Match are resolved, so two queries per Match drawn.
        ScrollProfiler.Record(
            stopwatch, "FindHighlightAdorner.OnRender", slice.Count, drawn, layoutQueries + (slice.Count * 2));
    }

    // The Matches between the Viewport's top and bottom edges. The edges are hit-tested — two layout
    // queries however long the document — and located in the snapshot; the bottom edge is carried to
    // the end of its line, so a Match further along the last, partly shown line is still reached.
    private ViewportSlice OnScreen(FindSnapshot snapshot)
    {
        try
        {
            var top = _editor.GetPositionFromPoint(new Point(0, 0), snapToText: true);
            var bottom = _editor.GetPositionFromPoint(new Point(0, _editor.ActualHeight), snapToText: true);
            if (top is null || bottom is null)
            {
                return ViewportSlice.Empty;
            }

            var bottomLineEnd = bottom.GetLineStartPosition(1) ?? _editor.Document.ContentEnd;
            return MatchFinder.Within(_matches, snapshot.OffsetOf(top), snapshot.OffsetOf(bottomLineEnd));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return ViewportSlice.Empty;
        }
    }

    private bool DrawHighlight(
        DrawingContext drawingContext, FindSnapshot snapshot, Match match, double viewportHeight, bool isCurrent)
    {
        try
        {
            if (snapshot.RangeOf(match) is not { } range)
            {
                return false;
            }

            var startRect = range.Start.GetCharacterRect(LogicalDirection.Forward);
            var endRect = range.End.GetCharacterRect(LogicalDirection.Backward);
            if (startRect == Rect.Empty || endRect == Rect.Empty)
            {
                return false;
            }

            // Highlight only same-line, in-viewport Matches; a wrapped Match (rare for a short query)
            // is skipped rather than painted as a giant band.
            if (Math.Abs(startRect.Top - endRect.Top) > 0.5 || startRect.Bottom < 0 || startRect.Top > viewportHeight)
            {
                return false;
            }

            var left = startRect.Left;
            var right = endRect.Right;
            if (right - left < 1)
            {
                return false;
            }

            var box = new Rect(left - 1, startRect.Top, right - left + 2, startRect.Height);
            var fill = isCurrent ? _currentBrush : _matchBrush;
            drawingContext.DrawRoundedRectangle(fill, isCurrent ? _currentOutline : null, box, 2, 2);
            return true;
        }
        catch (InvalidOperationException)
        {
            // A pointer left over from a document that has just been replaced — ignore; the editor
            // recomputes the Match ranges against the new document.
            return false;
        }
    }
}
