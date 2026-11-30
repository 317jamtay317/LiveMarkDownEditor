using System.Windows.Controls;
using System.Windows.Documents;

namespace UI.Wysiwyg;

/// <summary>
/// Names the top-level blocks of a Visual Document that an edit touched, from the
/// <see cref="TextChange"/>s the editor reports — so Spell Check and Capture can redo only those blocks
/// rather than the whole document (INV-093, INV-094). A change reaching across several blocks names every
/// block from the first it touches to the last; a block the edit added is named; a block the edit removed
/// is gone from the document and so is not.
/// </summary>
internal static class ChangedBlocks
{
    /// <summary>The top-level blocks of <paramref name="document"/> the given changes touched, in document order.</summary>
    /// <param name="document">The Visual Document the changes were made to.</param>
    /// <param name="changes">The changes, as a <c>TextChanged</c> event reports them.</param>
    /// <returns>The changed top-level blocks, each once, in document order.</returns>
    public static IReadOnlyList<Block> Of(FlowDocument document, IEnumerable<TextChange> changes)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(changes);

        var changed = new HashSet<Block>();
        var origin = document.ContentStart.DocumentStart;
        foreach (var change in changes)
        {
            var first = TopLevelBlockAt(document, origin.GetPositionAtOffset(change.Offset), LogicalDirection.Forward);
            var last = TopLevelBlockAt(
                document, origin.GetPositionAtOffset(change.Offset + change.AddedLength), LogicalDirection.Backward) ?? first;
            first ??= last;
            for (var block = first; block is not null; block = block.NextBlock)
            {
                changed.Add(block);
                if (block == last)
                {
                    break;
                }
            }
        }

        return [.. document.Blocks.Where(changed.Contains)];
    }

    /// <summary>
    /// The top-level block of <paramref name="document"/> holding <paramref name="position"/>, or — for a
    /// position between two top-level blocks — the one on the <paramref name="preferred"/> side of it,
    /// or the other when there is none there.
    /// </summary>
    /// <param name="document">The Visual Document.</param>
    /// <param name="position">A position in it, or <see langword="null"/>.</param>
    /// <param name="preferred">Which neighbour a position between two blocks names: the start of a change
    /// names the block after it, and its end the block before it.</param>
    /// <returns>The top-level block, or <see langword="null"/> when there is none to name.</returns>
    public static Block? TopLevelBlockAt(FlowDocument document, TextPointer? position, LogicalDirection preferred)
    {
        if (position is null)
        {
            return null;
        }

        for (var element = position.Parent as TextElement; element is not null; element = element.Parent as TextElement)
        {
            if (element is Block block && block.Parent == document)
            {
                return block;
            }
        }

        // Between top-level blocks (or at either end of the document): the neighbour on the preferred side.
        var other = preferred == LogicalDirection.Forward ? LogicalDirection.Backward : LogicalDirection.Forward;
        return NeighbourIn(document, position, preferred) ?? NeighbourIn(document, position, other);
    }

    private static Block? NeighbourIn(FlowDocument document, TextPointer position, LogicalDirection direction) =>
        position.GetAdjacentElement(direction) is Block block && block.Parent == document ? block : null;
}
