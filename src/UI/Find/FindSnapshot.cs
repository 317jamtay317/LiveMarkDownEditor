using System.Text;
using System.Windows.Documents;

namespace UI.Find;

/// <summary>
/// The Find Snapshot: a Visual Document's plain text as a Find reads it, together with where each run of
/// that text sits in the document. It is read once and searched again for every query, so typing in the
/// Find Bar never re-reads the document; it only reads the document, so finding never changes the
/// Markdown Document (INV-016, INV-097).
/// </summary>
public sealed class FindSnapshot
{
    private readonly FlowDocument _document;
    private readonly string _text;
    private readonly List<RunAnchor> _anchors;

    private FindSnapshot(FlowDocument document, string text, List<RunAnchor> anchors)
    {
        _document = document;
        _text = text;
        _anchors = anchors;
    }

    /// <summary>
    /// Reads <paramref name="document"/>'s text. A separator stands between blocks so a Match never
    /// bridges two of them, while adjacent inline runs are joined so a Match may span a formatting
    /// boundary within a line.
    /// </summary>
    /// <param name="document">The Visual Document to read; only read, never changed.</param>
    /// <returns>The snapshot of <paramref name="document"/> as it is now.</returns>
    public static FindSnapshot Of(FlowDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var builder = new StringBuilder();
        var anchors = new List<RunAnchor>();
        var pointer = document.ContentStart;

        while (pointer is not null)
        {
            switch (pointer.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.Text:
                    var runText = pointer.GetTextInRun(LogicalDirection.Forward);
                    anchors.Add(new RunAnchor(builder.Length, runText.Length, pointer));
                    builder.Append(runText);
                    pointer = pointer.GetPositionAtOffset(runText.Length, LogicalDirection.Forward);
                    break;

                case TextPointerContext.ElementStart:
                case TextPointerContext.ElementEnd:
                    if (pointer.GetAdjacentElement(LogicalDirection.Forward) is Block or LineBreak
                        && builder.Length > 0 && builder[^1] != '\n')
                    {
                        builder.Append('\n');
                    }

                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;

                default:
                    pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
                    break;
            }
        }

        return new FindSnapshot(document, builder.ToString(), anchors);
    }

    /// <summary>Whether this snapshot was read from <paramref name="document"/>.</summary>
    /// <param name="document">The Visual Document to compare against.</param>
    /// <returns><see langword="true"/> when the snapshot was read from that very document.</returns>
    /// <remarks>
    /// Only identity is compared: a snapshot of a document that has since been edited still describes
    /// it, so the owner discards it whenever the document changes.
    /// </remarks>
    public bool Describes(FlowDocument? document) => ReferenceEquals(_document, document);

    /// <summary>
    /// Finds every occurrence of <paramref name="query"/> and returns one range per Match, in document
    /// order. A Match may span an inline formatting boundary — it is still one contiguous range — but
    /// never bridges two blocks.
    /// </summary>
    /// <param name="query">The query to find; an empty or null query yields no Matches.</param>
    /// <returns>The Matches as ranges in document order; empty when there are none.</returns>
    public IReadOnlyList<TextRange> Scan(string? query) => RangesOf(Find(query));

    /// <summary>
    /// Finds every occurrence of <paramref name="query"/> as offsets into this snapshot, in document
    /// order, without resolving any of them to a document position — the Find Bar resolves only the
    /// Matches it draws (INV-097).
    /// </summary>
    /// <param name="query">The query to find; an empty or null query yields no Matches.</param>
    /// <returns>The Matches in ascending order; empty when there are none.</returns>
    public IReadOnlyList<Match> Find(string? query) => MatchFinder.FindMatches(_text, query);

    /// <summary>The document range one Match found in this snapshot spans.</summary>
    /// <param name="match">A Match this snapshot's <see cref="Find"/> yielded.</param>
    /// <returns>The range, or <see langword="null"/> when the Match lies outside every text run.</returns>
    public TextRange? RangeOf(Match match)
    {
        var startRun = FirstRunReaching(match.Start);
        var endRun = FirstRunReaching(match.Start + match.Length);
        var start = PointerAt(match.Start, atEnd: false, ref startRun);
        var end = PointerAt(match.Start + match.Length, atEnd: true, ref endRun);
        return start is null || end is null ? null : new TextRange(start, end);
    }

    /// <summary>
    /// The document ranges of <paramref name="matches"/>, resolved in one forward pass over the runs.
    /// </summary>
    /// <param name="matches">Matches this snapshot's <see cref="Find"/> yielded, in the order it gave them.</param>
    /// <returns>One range per Match that lies within a text run, in document order.</returns>
    public IReadOnlyList<TextRange> RangesOf(IReadOnlyList<Match> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);

        // Matches arrive in document order and never overlap, so both their starts and their ends only
        // ever move forward: each is located by walking on from where the previous one was found, and
        // the whole pass walks the runs once (INV-097).
        var ranges = new List<TextRange>(matches.Count);
        var startRun = 0;
        var endRun = 0;
        foreach (var match in matches)
        {
            var start = PointerAt(match.Start, atEnd: false, ref startRun);
            var end = PointerAt(match.Start + match.Length, atEnd: true, ref endRun);
            if (start is not null && end is not null)
            {
                ranges.Add(new TextRange(start, end));
            }
        }

        return ranges;
    }

    /// <summary>
    /// Where a document position falls in this snapshot's text — how a Viewport edge, found by a
    /// hit-test, is compared with the Matches' offsets (INV-074, INV-097).
    /// </summary>
    /// <param name="position">A position in the document this snapshot was read from.</param>
    /// <returns>
    /// The offset of the text at <paramref name="position"/>; a position between runs maps to the end of
    /// the run before it, and one before the first run to zero.
    /// </returns>
    public int OffsetOf(TextPointer position)
    {
        ArgumentNullException.ThrowIfNull(position);

        // The last run starting at or before the position.
        int low = 0, high = _anchors.Count - 1, found = -1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            if (_anchors[middle].Pointer.CompareTo(position) <= 0)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (found < 0)
        {
            return 0;
        }

        var anchor = _anchors[found];
        var within = Math.Clamp(anchor.Pointer.GetOffsetToPosition(position), 0, anchor.Length);
        return anchor.Offset + within;
    }

    // The first run whose text reaches the snapshot index — where a forward walk to the index would stop.
    private int FirstRunReaching(int index)
    {
        int low = 0, high = _anchors.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (_anchors[middle].Offset + _anchors[middle].Length < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // The document position at a snapshot index, found in the first run that holds it at or after
    // <paramref name="run"/>, which is left on that run for the next, later index. For a Match's start the
    // character at the index must lie in the run; for its end, the character before it. An index that
    // falls on a block separator lies in no run, and yields nothing.
    private TextPointer? PointerAt(int index, bool atEnd, ref int run)
    {
        while (run < _anchors.Count && index > _anchors[run].Offset + _anchors[run].Length)
        {
            run++;
        }

        if (run >= _anchors.Count)
        {
            return null;
        }

        var anchor = _anchors[run];
        var withinStart = atEnd ? index > anchor.Offset : index >= anchor.Offset;
        return withinStart
            ? anchor.Pointer.GetPositionAtOffset(index - anchor.Offset, LogicalDirection.Forward)
            : null;
    }

    // Where one run of the document's text begins in the snapshot, how long it is, and the position at
    // its start in the document.
    private readonly record struct RunAnchor(int Offset, int Length, TextPointer Pointer);
}
