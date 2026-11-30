namespace UI.Scrolling;

/// <summary>
/// The Sheet Window (INV-096): the stretch of the Document Sheet the editing surface covers in Page View —
/// the part of the Sheet the canvas shows, cut off where the content ends — in Sheet coordinates, measured
/// down from the Sheet's top. The editing surface is placed at <see cref="Top"/>, made <see cref="Height"/>
/// tall, and scrolled itself to <see cref="Top"/>, so its lines sit exactly where the whole Sheet would
/// put them while WPF lays out only the lines on screen.
/// </summary>
/// <param name="Top">How far down the Sheet the window starts.</param>
/// <param name="Height">How tall the window is; zero when the canvas shows none of the content.</param>
internal readonly record struct SheetWindow(double Top, double Height)
{
    /// <summary>The Sheet Window for the canvas as it is scrolled now.</summary>
    /// <param name="canvasOffset">How far the canvas is scrolled.</param>
    /// <param name="viewportHeight">The canvas's Viewport height.</param>
    /// <param name="sheetBand">The band of canvas kept above the Sheet.</param>
    /// <param name="contentHeight">How tall the editing surface's content lays out — its own scroll extent.</param>
    /// <returns>The window.</returns>
    public static SheetWindow For(double canvasOffset, double viewportHeight, double sheetBand, double contentHeight)
    {
        var content = Math.Max(0d, contentHeight);
        var top = Math.Clamp(canvasOffset - sheetBand, 0d, content);
        var bottom = Math.Clamp(canvasOffset + viewportHeight - sheetBand, 0d, content);
        return new SheetWindow(top, Math.Max(0d, bottom - top));
    }

    /// <summary>The canvas offset that puts <paramref name="sheetTop"/> at the top of the canvas's Viewport.</summary>
    /// <param name="sheetTop">How far down the Sheet the stretch to show starts.</param>
    /// <param name="sheetBand">The band of canvas kept above the Sheet.</param>
    /// <returns>The canvas offset.</returns>
    public static double CanvasOffsetFor(double sheetTop, double sheetBand) => sheetTop + sheetBand;
}
