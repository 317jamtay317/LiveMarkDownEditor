using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UI.Scrolling;

/// <summary>
/// A vertical band of a surface, in the surface's own coordinates — the Viewport as the surface sees it,
/// or the **Drawn Band** an overlay last drew: the Viewport with one Viewport's height above and below
/// (INV-074). Where an outer view scrolls the surface (the Document Sheet in Page View), an overlay draws
/// its Drawn Band rather than the whole surface, and draws again only when the Viewport leaves it.
/// </summary>
/// <param name="Top">The band's top edge, from the surface's top.</param>
/// <param name="Bottom">The band's bottom edge, from the surface's top.</param>
internal readonly record struct DrawnBand(double Top, double Bottom)
{
    /// <summary>Whether the band holds nothing — a surface entirely out of view.</summary>
    public bool IsEmpty => Bottom <= Top;

    /// <summary>The band's height.</summary>
    public double Height => Math.Max(0, Bottom - Top);

    /// <summary>
    /// The stretch of a surface a Viewport shows, in the surface's coordinates.
    /// </summary>
    /// <param name="surfaceTop">Where the surface's top sits relative to the Viewport's top — negative once scrolled past.</param>
    /// <param name="surfaceHeight">The surface's full height.</param>
    /// <param name="viewportHeight">The Viewport's height.</param>
    /// <returns>The visible band, held to the surface; empty when none of it is in view.</returns>
    public static DrawnBand Visible(double surfaceTop, double surfaceHeight, double viewportHeight)
    {
        var top = Math.Clamp(-surfaceTop, 0, Math.Max(0, surfaceHeight));
        var bottom = Math.Clamp(viewportHeight - surfaceTop, 0, Math.Max(0, surfaceHeight));
        return new DrawnBand(top, Math.Max(top, bottom));
    }

    /// <summary>
    /// The stretch of <paramref name="surface"/> its Viewport shows: through the nearest
    /// <see cref="ScrollViewer"/> around it when there is one (the Page View canvas), or the whole surface
    /// when nothing outside it scrolls.
    /// </summary>
    /// <param name="surface">The surface an overlay draws over.</param>
    /// <param name="canvas">The outer view that scrolls it, or <see langword="null"/> when none does.</param>
    /// <returns>The visible band, in the surface's coordinates.</returns>
    public static DrawnBand VisibleOf(FrameworkElement surface, ScrollViewer? canvas)
    {
        var whole = new DrawnBand(0, surface.ActualHeight);
        if (canvas is null || !canvas.IsAncestorOf(surface))
        {
            return whole;
        }

        try
        {
            var surfaceTop = surface.TransformToAncestor(canvas).Transform(default).Y;
            return Visible(surfaceTop, surface.ActualHeight, canvas.ViewportHeight > 0 ? canvas.ViewportHeight : canvas.ActualHeight);
        }
        catch (InvalidOperationException)
        {
            // Not connected to the canvas in this layout pass; draw the whole surface rather than nothing.
            return whole;
        }
    }

    /// <summary>The nearest <see cref="ScrollViewer"/> outside <paramref name="surface"/>, or <see langword="null"/>.</summary>
    /// <param name="surface">The surface to look outward from.</param>
    /// <returns>The outer view that may scroll the surface.</returns>
    public static ScrollViewer? CanvasOf(DependencyObject surface)
    {
        for (var parent = VisualTreeHelper.GetParent(surface); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ScrollViewer canvas)
            {
                return canvas;
            }
        }

        return null;
    }

    /// <summary>
    /// The Drawn Band for this Viewport: one Viewport's height added above and below, held to the surface.
    /// </summary>
    /// <param name="surfaceHeight">The surface's full height.</param>
    /// <returns>The band to draw.</returns>
    public DrawnBand ToDraw(double surfaceHeight) =>
        new(Math.Max(0, Top - Height), Math.Min(Math.Max(0, surfaceHeight), Bottom + Height));

    /// <summary>Whether <paramref name="viewport"/> lies inside this band, so nothing new needs drawing.</summary>
    /// <param name="viewport">The Viewport now, in the same coordinates.</param>
    /// <returns><see langword="true"/> when the Viewport is inside the band, or is empty.</returns>
    public bool Covers(DrawnBand viewport) =>
        viewport.IsEmpty || (viewport.Top >= Top && viewport.Bottom <= Bottom);
}
