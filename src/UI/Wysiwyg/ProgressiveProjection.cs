using System.Windows.Documents;
using Markdig.Syntax;
using WpfBlock = System.Windows.Documents.Block;

namespace UI.Wysiwyg;

/// <summary>
/// A Progressive Projection (INV-095): a parsed Markdown Document whose blocks are Projected into
/// <see cref="Document"/> a piece at a time, in source order, so a Large Document can be shown before it
/// is whole. Once the last block is in, the Footnote Section and the other closing blocks are added and the
/// projection is complete — exactly what <see cref="MarkdownToFlowDocumentProjector.Project"/> gives, which
/// is this run to the end in one go.
/// </summary>
internal sealed class ProgressiveProjection
{
    private readonly MarkdownDocument _ast;
    private readonly Func<Markdig.Syntax.Block, WpfBlock?> _projectBlock;
    private readonly Action<FlowDocument, IReadOnlyList<(int Line, WpfBlock Block)>> _finish;

    // Where each projected block began in the source. A Footnote Definition is shown in the Footnote
    // Section at the end but captured where it was *authored*, so it remembers the block it followed
    // (INV-065).
    private readonly List<(int Line, WpfBlock Block)> _anchors = [];
    private int _next;

    /// <summary>Creates a projection over a parsed Markdown Document; nothing is Projected yet.</summary>
    /// <param name="ast">The parsed source.</param>
    /// <param name="projectBlock">Projects one parsed top-level block, or gives nothing for a block that shows nothing.</param>
    /// <param name="finish">Adds the closing blocks once every authored block is in.</param>
    internal ProgressiveProjection(
        MarkdownDocument ast,
        Func<Markdig.Syntax.Block, WpfBlock?> projectBlock,
        Action<FlowDocument, IReadOnlyList<(int Line, WpfBlock Block)>> finish)
    {
        _ast = ast;
        _projectBlock = projectBlock;
        _finish = finish;
    }

    /// <summary>The Visual Document, holding every piece Projected so far.</summary>
    public FlowDocument Document { get; } = new();

    /// <summary>Whether every block, and the closing blocks after them, are in.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>
    /// Projects the next piece: up to <paramref name="maxBlocks"/> more blocks, in source order — and, once
    /// the last authored block is in, the closing blocks too.
    /// </summary>
    /// <param name="maxBlocks">The most blocks this piece may add to the Visual Document.</param>
    /// <returns><see langword="true"/> when anything was Projected; <see langword="false"/> once complete.</returns>
    public bool ProjectNext(int maxBlocks)
    {
        if (IsComplete)
        {
            return false;
        }

        var added = 0;
        while (_next < _ast.Count && added < maxBlocks)
        {
            var block = _ast[_next++];
            if (_projectBlock(block) is { } projected)
            {
                Document.Blocks.Add(projected);
                _anchors.Add((block.Line, projected));
                added++;
            }
        }

        if (_next >= _ast.Count)
        {
            _finish(Document, _anchors);
            IsComplete = true;
        }

        return true;
    }
}
