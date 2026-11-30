using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using UI.Scrolling;

namespace UI.Controls;

// Rendering a Mermaid Diagram as it nears the Viewport (INV-047): opening a document renders the
// diagrams the user can see, and scrolling — the editor's own, or the Page View canvas around it —
// renders the rest as they come within one Viewport of the screen.
public sealed partial class MarkdownRichEditor
{
    private ScrollViewer? _diagramCanvas;
    private bool _isRenderNearQueued;
    private bool _isWatchingDiagramViewport;

    // Fills every diagram from the cache, renders the near ones, and checks again once the new document
    // has been laid out — a diagram is only measurable once WPF has placed it.
    private void RenderDiagrams()
    {
        _diagramRenderer.RenderAll(Document, DiagramImageRenderer, IsDarkTheme, IsDiagramNear);
        QueueRenderNear();
    }

    // Listens for scrolling that can bring a waiting diagram near: the editor's own, and the Page View
    // canvas's, which the editor itself never hears of.
    private void WatchDiagramViewport()
    {
        // Loaded is raised again whenever the editor is re-parented; the handlers are added once.
        if (_isWatchingDiagramViewport)
        {
            return;
        }

        _isWatchingDiagramViewport = true;
        AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => QueueRenderNear()));
        SizeChanged += (_, _) => QueueRenderNear();

        _diagramCanvas = DrawnBand.CanvasOf(this);
        if (_diagramCanvas is not null)
        {
            _diagramCanvas.ScrollChanged += (_, _) => QueueRenderNear();
        }
    }

    // One check per burst of scroll events, after layout has placed whatever the scroll revealed.
    private void QueueRenderNear()
    {
        if (_isRenderNearQueued || !_diagramRenderer.HasWaiting)
        {
            return;
        }

        _isRenderNearQueued = true;
        Dispatcher.BeginInvoke(
            () =>
            {
                _isRenderNearQueued = false;
                _diagramRenderer.RenderNear(IsDiagramNear);
            },
            DispatcherPriority.Loaded);
    }

    // Whether a diagram is on screen or within one Viewport of it. An editor in no window cannot measure
    // anything, so it renders every diagram; a diagram WPF has not placed yet is not near.
    private bool IsDiagramNear(MermaidDiagramView view)
    {
        if (PresentationSource.FromVisual(this) is null)
        {
            return true;
        }

        if (!view.IsDescendantOf(this) || view.ActualHeight <= 0)
        {
            return false;
        }

        try
        {
            var visible = DrawnBand.VisibleOf(this, _diagramCanvas ?? DrawnBand.CanvasOf(this));
            var top = view.TransformToAncestor(this).Transform(default).Y;
            var bottom = top + view.ActualHeight;
            return bottom >= visible.Top - visible.Height && top <= visible.Bottom + visible.Height;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
