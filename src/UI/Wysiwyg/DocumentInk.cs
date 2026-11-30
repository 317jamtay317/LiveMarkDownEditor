using System.Windows.Media;

namespace UI.Wysiwyg;

/// <summary>
/// The Document Ink: the fixed, translucent colors the Visual Document draws its rules — a Table cell's
/// border, a Block Quote's bar, a thematic break, the Footnote Section's divider — and its Row Banding in.
/// Each is chosen to read over both the light and the dark palette's paper as that palette's own border
/// or band, so a theme change has nothing to recolor in the document and never re-formats it (INV-098).
/// </summary>
/// <remarks>
/// WPF re-formats a text element whenever a brush on its border or background changes, even when only
/// the brush's color does; a brush on its foreground it merely repaints. The document's text therefore
/// follows the palette live, while everything drawn as a border or a background is Document Ink.
/// </remarks>
public static class DocumentInk
{
    /// <summary>
    /// The ink of every rule in the Visual Document. Over white it reads as the light palette's
    /// <c>#E2E4E8</c> border; over the dark paper, as the dark palette's <c>#2E2E34</c>.
    /// </summary>
    public static SolidColorBrush Rule { get; } = Frozen(Color.FromArgb(0x30, 0x65, 0x6F, 0x85));

    /// <summary>
    /// The ink of a banded Table row (INV-068). Over white it reads as the light palette's 6% black
    /// band; over the dark paper, as the dark palette's 8% white.
    /// </summary>
    public static SolidColorBrush RowBand { get; } = Frozen(Color.FromArgb(0x25, 0x98, 0x98, 0x98));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
