using Domain;
using System.Diagnostics;
using System.Windows.Threading;
using UI.Wysiwyg;

namespace UI.Controls;

// Projecting the Markdown into the Visual Document. A Large Document is Projected progressively
// (INV-095): its first piece is shown at once, the rest arrives a piece at a time at background priority
// while the editor is read-only and Captures nothing, and the view work — Syntax Highlighting, diagrams,
// the Outline, Find — runs once it is whole. A newer source abandons the rest of an older one.
public sealed partial class MarkdownRichEditor
{
    /// <summary>
    /// The length of source text, in characters, at which a Markdown Document is a Large Document and is
    /// opened by Progressive Projection (INV-095).
    /// </summary>
    internal const int LargeDocumentLength = MarkdownSource.LargeDocumentLength;

    // How many blocks the first piece shows — comfortably more than a screen — and how long each later
    // piece may hold the UI thread before yielding to input.
    private const int FirstPieceBlocks = 40;
    private const int BlocksPerStep = 8;
    private static readonly TimeSpan PieceBudget = TimeSpan.FromMilliseconds(15);

    private ProgressiveProjection? _loading;
    private bool _wasReadOnly;

    /// <summary>Whether a Large Document is still loading, so the Visual Document holds only part of it (INV-095).</summary>
    internal bool IsLoading => _loading is not null;

    /// <summary>Projects the rest of a loading Large Document now, rather than a piece at a time — for tests.</summary>
    internal void FlushPendingProjection()
    {
        while (_loading is not null)
        {
            LoadNextPiece(TimeSpan.MaxValue, schedule: false);
        }
    }

    private void ProjectFromMarkdown(string markdown)
    {
        // A newer source wins: the rest of an older one is never added to the new Visual Document.
        AbandonLoading();

        _isSynchronising = true;
        try
        {
            // Fold state references the outgoing document's blocks; a fresh projection clears it.
            _foldedBodies.Clear();
            _incrementalCapture.ForgetAll();
            if (new MarkdownSource(markdown).IsLargeDocument)
            {
                var projection = _projector.Begin(markdown, BaseDirectory);
                projection.ProjectNext(FirstPieceBlocks);
                if (!projection.IsComplete)
                {
                    StartLoading(projection);
                }

                Document = projection.Document;
            }
            else
            {
                Document = _projector.Project(markdown, BaseDirectory);
            }

            ApplyContentInset();

            // Color each Code Block by its Highlighting Language. Inside the guard, so the Runs it
            // rebuilds raise no Capture — the coloring is view-only (INV-064).
            _pendingReHighlight = null;
            if (!IsLoading)
            {
                HighlightAllCodeBlocks();
            }
        }
        finally
        {
            _isSynchronising = false;
        }

        // Track the source now shown so the echo check in OnMarkdownChanged reflects the current
        // Visual Document. Without this, re-binding to a different session whose Markdown happens to
        // equal the stale value (e.g. switching back to an empty tab) would be mistaken for an echo
        // and skip re-projection, leaving the previous document visible.
        _lastCaptured = markdown;

        InvalidateOutline();
        if (!IsLoading)
        {
            FinishProjection();
        }
    }

    // The view work a whole Visual Document needs.
    private void FinishProjection()
    {
        // Render each Mermaid Diagram's picture into its inline view (async — INV-047). The picture
        // arrives after this projection and changes no structure (INV-003); it is cached by source and
        // theme, so an unchanged diagram is not re-rendered as the user types elsewhere.
        RenderDiagrams();

        InvalidateOutline();

        // A fresh document invalidates the Match ranges (they point into the old one); re-run the Find
        // once the new document has laid out so the highlights follow the content.
        if (IsFindActive)
        {
            Dispatcher.BeginInvoke(RecomputeMatches, DispatcherPriority.Loaded);
        }
    }

    private void StartLoading(ProgressiveProjection projection)
    {
        _loading = projection;
        _wasReadOnly = IsReadOnly;
        IsReadOnly = true;
        Dispatcher.BeginInvoke(() => LoadNextPiece(PieceBudget, schedule: true), DispatcherPriority.Background);
    }

    // Adds pieces for one budget of time, then yields to input before the next, so the user can scroll and
    // click while the rest arrives.
    private void LoadNextPiece(TimeSpan budget, bool schedule)
    {
        if (_loading is not { } projection)
        {
            return;
        }

        // The Visual Document was replaced some other way; its loading is over.
        if (!ReferenceEquals(Document, projection.Document))
        {
            AbandonLoading();
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        _isSynchronising = true;
        try
        {
            while (!projection.IsComplete && stopwatch.Elapsed < budget)
            {
                projection.ProjectNext(BlocksPerStep);
            }
        }
        finally
        {
            _isSynchronising = false;
        }

        if (projection.IsComplete)
        {
            CompleteLoading();
        }
        else if (schedule)
        {
            Dispatcher.BeginInvoke(() => LoadNextPiece(PieceBudget, schedule: true), DispatcherPriority.Background);
        }
    }

    private void CompleteLoading()
    {
        AbandonLoading();

        _isSynchronising = true;
        try
        {
            HighlightAllCodeBlocks();
        }
        finally
        {
            _isSynchronising = false;
        }

        UpdateStatistics();
        FinishProjection();
    }

    // Ends a load, whole or not, and gives the editor back the read-only state it had before.
    private void AbandonLoading()
    {
        if (_loading is null)
        {
            return;
        }

        _loading = null;
        IsReadOnly = _wasReadOnly;
    }
}
