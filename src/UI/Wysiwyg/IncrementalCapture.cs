using System.Runtime.CompilerServices;
using System.Windows.Documents;

namespace UI.Wysiwyg;

/// <summary>
/// Capture that costs by the edit, not by the document (INV-094): each top-level block's Captured
/// Markdown is remembered, an edit marks the blocks it changed, and the next Capture re-Captures only
/// those — and any block it has not seen before — reusing every other block's text. The Markdown it
/// produces is exactly what a Capture of the whole Visual Document produces, because it is assembled by
/// the same <see cref="FlowDocumentToMarkdownCapturer"/> from the same per-block text.
/// </summary>
internal sealed class IncrementalCapture
{
    private readonly FlowDocumentToMarkdownCapturer _capturer = new();
    private ConditionalWeakTable<Block, Remembered> _remembered = new();

    /// <summary>
    /// Captures <paramref name="blocks"/> — the Visual Document's logical top-level blocks, Folded bodies
    /// spliced in — re-Capturing only the blocks marked changed or not seen before.
    /// </summary>
    /// <param name="blocks">The logical top-level blocks, in document order.</param>
    /// <returns>The canonical Markdown source text, exactly as a whole Capture gives it.</returns>
    public string Capture(IEnumerable<Block> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        return _capturer.Capture(blocks, CaptureBlock);
    }

    /// <summary>Marks <paramref name="blocks"/> as changed by an edit, so the next Capture re-Captures them.</summary>
    /// <param name="blocks">The top-level blocks the edit changed.</param>
    public void MarkChanged(IEnumerable<Block> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (var block in blocks)
        {
            _remembered.Remove(block);
        }
    }

    /// <summary>
    /// Forgets every remembered block, so the next Capture re-Captures them all — after a fresh projection,
    /// or any rebuild of the Visual Document's blocks that the editor cannot pin to particular blocks.
    /// </summary>
    public void ForgetAll() => _remembered = new ConditionalWeakTable<Block, Remembered>();

    private string? CaptureBlock(Block block)
    {
        if (_remembered.TryGetValue(block, out var remembered))
        {
            return remembered.Text;
        }

        var text = FlowDocumentToMarkdownCapturer.CaptureBlockText(block);
        _remembered.Add(block, new Remembered(text));
        return text;
    }

    // A ConditionalWeakTable holds reference values; a block that Captures to nothing is remembered too.
    private sealed record Remembered(string? Text);
}
