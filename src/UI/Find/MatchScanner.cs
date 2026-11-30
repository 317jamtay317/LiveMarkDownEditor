using System.Windows.Documents;

namespace UI.Find;

/// <summary>
/// Maps the Matches of a query onto a Visual Document: it reads the document's
/// <see cref="FindSnapshot"/>, delegates the search to the pure <see cref="MatchFinder"/>, and resolves
/// each Match's offsets back into a document range. It only ever reads the document, so finding never
/// changes the Markdown Document (INV-016) — it is the Find counterpart of
/// <see cref="Wysiwyg.CodeShadingScanner"/>.
/// </summary>
/// <remarks>
/// A caller searching the same document for query after query — the Find Bar as the user types — keeps
/// the <see cref="FindSnapshot"/> itself rather than calling this, so the document is read once (INV-097).
/// </remarks>
public static class MatchScanner
{
    /// <summary>
    /// Finds every occurrence of <paramref name="query"/> in <paramref name="document"/> and returns
    /// one range per Match. A Match may span an inline formatting boundary — it still yields a single
    /// contiguous range — but never bridges two blocks.
    /// </summary>
    /// <param name="document">The Visual Document to search; only read, never changed.</param>
    /// <param name="query">The query to find; an empty or null query yields no Matches.</param>
    /// <returns>The Matches as ranges in document order; empty when there are none.</returns>
    public static IReadOnlyList<TextRange> Scan(FlowDocument? document, string? query) =>
        document is null || string.IsNullOrEmpty(query) ? [] : FindSnapshot.Of(document).Scan(query);
}
