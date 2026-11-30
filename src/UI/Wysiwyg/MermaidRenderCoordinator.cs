using System.IO;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Domain;
using UI.Controls;

namespace UI.Wysiwyg;

/// <summary>
/// Renders each Mermaid Diagram in a Visual Document to its picture and fills the corresponding
/// <see cref="MermaidDiagramView"/>, so diagrams appear inline as pictures (INV-047). Rendering is
/// asynchronous — the picture arrives after the projection and changes no structure (INV-003) — and a
/// diagram the renderer cannot produce is left showing its source-text fallback. Rendered pictures are
/// cached by source <em>and</em> theme, so typing elsewhere (which re-projects) never re-renders an
/// unchanged diagram, and toggling the theme re-renders each diagram once per theme and no more.
/// </summary>
/// <remarks>
/// A diagram is rendered as it nears the Viewport: the editor says which diagrams are near, the rest wait
/// with their fallback, and <see cref="RenderNear"/> renders them as scrolling brings them near. A picture
/// already cached in the theme fills its diagram wherever it is.
/// </remarks>
internal sealed class MermaidRenderCoordinator
{
    private readonly Dictionary<(string Source, bool Dark), ImageSource> _cache = new();

    // The diagrams of the current document still waiting for a render in the current theme, and those
    // whose render is under way, so scrolling never starts the same render twice.
    private readonly List<MermaidDiagramView> _waiting = [];
    private readonly HashSet<MermaidDiagramView> _rendering = [];

    private IMermaidImageRenderer? _renderer;
    private bool _dark;

    /// <summary>
    /// Fills every Mermaid Diagram in the document with its picture in the given theme: from the cache at
    /// once, by a render when the diagram is near the Viewport, and otherwise once it nears it.
    /// </summary>
    /// <param name="document">The Visual Document to scan for Mermaid Diagrams.</param>
    /// <param name="renderer">The Mermaid image renderer, or <see langword="null"/> to leave the source fallbacks.</param>
    /// <param name="dark">Whether to render in the dark theme, so the picture matches the editor palette.</param>
    /// <param name="isNear">
    /// Whether a diagram is on screen or within one Viewport of it; <see langword="null"/> when that cannot be
    /// measured, which renders every diagram.
    /// </param>
    internal void RenderAll(
        FlowDocument document, IMermaidImageRenderer? renderer, bool dark, Func<MermaidDiagramView, bool>? isNear = null)
    {
        _dark = dark;
        _renderer = renderer;
        _waiting.Clear();
        if (renderer is null)
        {
            return;
        }

        foreach (var view in DiagramViews(document))
        {
            if (_cache.TryGetValue((view.Source ?? string.Empty, dark), out var cached))
            {
                view.Rendered = cached;
            }
            else
            {
                _waiting.Add(view);
            }
        }

        RenderNear(isNear ?? (_ => true));
    }

    /// <summary>Renders each waiting diagram that is now near the Viewport (INV-047).</summary>
    /// <param name="isNear">Whether a diagram is on screen or within one Viewport of it.</param>
    internal void RenderNear(Func<MermaidDiagramView, bool> isNear)
    {
        ArgumentNullException.ThrowIfNull(isNear);
        if (_renderer is not { } renderer)
        {
            return;
        }

        for (var index = _waiting.Count - 1; index >= 0; index--)
        {
            var view = _waiting[index];
            if (_rendering.Contains(view) || !isNear(view))
            {
                continue;
            }

            _waiting.RemoveAt(index);
            _ = RenderOneAsync(view, view.Source ?? string.Empty, _dark, renderer);
        }
    }

    /// <summary>Whether any diagram is still waiting to near the Viewport.</summary>
    internal bool HasWaiting => _waiting.Count > 0;

    // Renders one diagram off the UI thread and, back on it, fills the view — unless the view has since
    // been re-projected to a different source, or the theme has since changed (a stale render must not
    // overwrite a newer one). A diagram the renderer cannot produce keeps its fallback.
    private async Task RenderOneAsync(MermaidDiagramView view, string source, bool dark, IMermaidImageRenderer renderer)
    {
        _rendering.Add(view);
        try
        {
            var image = await renderer.RenderAsync(source, dark).ConfigureAwait(true);
            if (image is null)
            {
                return;
            }

            var picture = ToBitmap(image.Png);
            _cache[(source, dark)] = picture;
            if (_dark == dark && string.Equals(view.Source, source, StringComparison.Ordinal))
            {
                view.Rendered = picture;
            }
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ArgumentException)
        {
            // A picture that cannot be decoded leaves the source-text fallback (INV-047).
        }
        finally
        {
            _rendering.Remove(view);
        }
    }

    private static IEnumerable<MermaidDiagramView> DiagramViews(FlowDocument document) =>
        document.Blocks.OfType<BlockUIContainer>().Select(container => container.Child).OfType<MermaidDiagramView>();

    private static ImageSource ToBitmap(byte[] png)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = new MemoryStream(png);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
