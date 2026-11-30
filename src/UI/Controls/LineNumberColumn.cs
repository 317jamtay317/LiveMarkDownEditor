namespace UI.Controls;

/// <summary>
/// The width of the Editor Gutter's Line Number column: never narrower than its minimum, and always wide
/// enough for the widest Line Number the gutter has drawn, so a four- or five-digit Line Number is never
/// clipped to its last digits.
/// </summary>
/// <remarks>
/// The column only grows. Scrolling back and forth across line 1000 would otherwise widen and narrow it
/// on every pass, shifting the Sheet beside it each time; the gutter resets it when it is given a
/// different Visual Document instead.
/// </remarks>
/// <param name="minimumWidth">The narrowest the column ever is — room for a three-digit Line Number.</param>
public sealed class LineNumberColumn(double minimumWidth)
{
    /// <summary>The space kept to the left of the widest Line Number, so it never touches the gutter's edge.</summary>
    public const double Inset = 4d;

    private readonly double _minimumWidth = minimumWidth;

    /// <summary>The column's current width.</summary>
    public double Width { get; private set; } = minimumWidth;

    /// <summary>Widens the column, if need be, to hold a Line Number of <paramref name="numberWidth"/>.</summary>
    /// <param name="numberWidth">The rendered width of a Line Number about to be drawn.</param>
    /// <returns><see langword="true"/> when the column grew.</returns>
    public bool Fit(double numberWidth)
    {
        var needed = numberWidth + Inset;
        if (needed <= Width)
        {
            return false;
        }

        Width = needed;
        return true;
    }

    /// <summary>Returns the column to its minimum width, for a different Visual Document.</summary>
    public void Reset() => Width = _minimumWidth;
}
