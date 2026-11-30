using System.Runtime.CompilerServices;
using System.Windows.Documents;

namespace UI.Spelling;

/// <summary>
/// The Misspellings of a Visual Document, kept per top-level block so a Spell Check costs by the edit,
/// not by the document (INV-093). Each block is judged once, one block at a time — so the judging of a
/// long document can be spread out and never holds the UI thread for long — and after an edit only the
/// blocks it changed are judged again. However the work is split, <see cref="Misspellings"/> is exactly
/// what judging the whole document at once would find, in document order (INV-040, INV-074).
/// </summary>
/// <remarks>Runs marked as code (Language <c>zxx</c>) are never judged.</remarks>
/// <param name="dictionary">The Dictionary each word is judged against.</param>
internal sealed class DocumentMisspellings(ISpellDictionary dictionary)
{
    // "zxx" (no linguistic content) is the tag the projector puts on code, so code is never spell-checked.
    private const string CodeLanguageTag = "zxx";

    private ConditionalWeakTable<Block, List<TextRange>> _judged = new();
    private FlowDocument? _document;
    private Block? _lastJudged;
    private List<TextRange>? _misspellings;

    // The block being judged a few runs at a time, how far through its runs judging has got, and what it
    // has found so far — a long table is a single block, and judging it whole would hold the UI thread.
    private Block? _current;
    private List<Run>? _currentRuns;
    private int _currentRun;
    private List<TextRange> _currentFound = [];

    /// <summary>How many of a block's runs one call of <see cref="JudgeNext"/> judges at most.</summary>
    public const int RunsPerStep = 64;

    /// <summary>
    /// Every Misspelling of the blocks judged so far, in document order. A block not yet judged — or
    /// changed since — contributes none until it is.
    /// </summary>
    public IReadOnlyList<TextRange> Misspellings => _misspellings ??= Collect();

    /// <summary>
    /// Forgets every judgement, so every block is judged again — after the User Dictionary changes, when
    /// what counts as a Misspelling has (INV-040).
    /// </summary>
    public void Reset()
    {
        _judged = new ConditionalWeakTable<Block, List<TextRange>>();
        _misspellings = null;
        AbandonCurrent();
    }

    /// <summary>
    /// Forgets the judgement of each of <paramref name="blocks"/>, which an edit changed, so they are
    /// judged again; every other block keeps its Misspellings.
    /// </summary>
    /// <param name="blocks">The top-level blocks the edit changed.</param>
    public void MarkChanged(IEnumerable<Block> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (var block in blocks)
        {
            _judged.Remove(block);
            if (block == _current)
            {
                AbandonCurrent();
            }
        }

        _misspellings = null;
    }

    /// <summary>
    /// Judges up to <see cref="RunsPerStep"/> more runs of the first top-level block of
    /// <paramref name="document"/> that is not judged yet; a block's Misspellings appear once all its
    /// runs are judged. A different document than last time is judged afresh.
    /// </summary>
    /// <param name="document">The Visual Document being spell-checked.</param>
    /// <returns><see langword="true"/> when anything was judged; <see langword="false"/> when nothing was left.</returns>
    public bool JudgeNext(FlowDocument document)
    {
        UseDocument(document);

        if (_current is null || _current.Parent != document)
        {
            AbandonCurrent();

            // Judging runs through the document in order, so the next block to judge is usually the one
            // after the last judged; the whole document is looked through only when it is not.
            var block = Pending(_lastJudged?.Parent == document ? _lastJudged.NextBlock : null)
                        ?? Pending(document.Blocks.FirstBlock);
            if (block is null)
            {
                return false;
            }

            _current = block;
            // The runs are listed up front: an edit to the block while it is being judged would otherwise
            // pull the collection out from under the walk.
            _currentRuns = [.. ProseRuns([block])];
            _currentRun = 0;
            _currentFound = [];
        }

        for (var judged = 0; judged < RunsPerStep; judged++)
        {
            if (_currentRun >= _currentRuns!.Count)
            {
                // A run the block lost while it was being judged has nowhere to be drawn.
                _judged.AddOrUpdate(_current, [.. _currentFound.Where(range => !range.IsEmpty && range.Start.IsInSameDocument(document.ContentStart))]);
                _lastJudged = _current;
                _misspellings = null;
                AbandonCurrent();
                return true;
            }

            JudgeRun(_currentRuns[_currentRun++], _currentFound);
        }

        return true;
    }

    /// <summary>
    /// Makes <paramref name="document"/> the Visual Document being spell-checked. A different document
    /// than before — a fresh projection — forgets every Misspelling at once, so none of the old
    /// document's is ever drawn over the new one, and is judged afresh.
    /// </summary>
    /// <param name="document">The Visual Document now shown.</param>
    public void UseDocument(FlowDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!ReferenceEquals(document, _document))
        {
            _document = document;
            _lastJudged = null;
            Reset();
        }
    }

    // The first block from `start` on that is not judged yet.
    private Block? Pending(Block? start)
    {
        for (var block = start; block is not null; block = block.NextBlock)
        {
            if (!_judged.TryGetValue(block, out _))
            {
                return block;
            }
        }

        return null;
    }

    private List<TextRange> Collect()
    {
        if (_document is null)
        {
            return [];
        }

        var all = new List<TextRange>();
        foreach (var block in _document.Blocks)
        {
            if (_judged.TryGetValue(block, out var ranges))
            {
                all.AddRange(ranges);
            }
        }

        return all;
    }

    private void JudgeRun(Run run, List<TextRange> found)
    {
        foreach (var word in SpellCheckScanner.FindMisspellings(run.Text, dictionary))
        {
            if (RangeFor(run, word) is { } range)
            {
                found.Add(range);
            }
        }
    }

    private void AbandonCurrent()
    {
        _currentRuns = null;
        _currentRun = 0;
        _current = null;
        _currentFound = [];
    }

    private static TextRange? RangeFor(Run run, Word word)
    {
        var start = run.ContentStart.GetPositionAtOffset(word.Start, LogicalDirection.Forward);
        var end = start?.GetPositionAtOffset(word.Length, LogicalDirection.Forward);
        return start is null || end is null ? null : new TextRange(start, end);
    }

    // Every text Run of the blocks except those marked as code (Language zxx), walking into the block and
    // inline containers the projector produces (sections, lists, tables, spans).
    private static IEnumerable<Run> ProseRuns(IEnumerable<Block> blocks)
    {
        foreach (var block in blocks)
        {
            var runs = block switch
            {
                Paragraph paragraph when !IsCode(paragraph) => ProseRunsIn(paragraph.Inlines),
                Section section => ProseRuns(section.Blocks),
                List list => list.ListItems.SelectMany(item => ProseRuns(item.Blocks)),
                Table table => table.RowGroups
                    .SelectMany(group => group.Rows)
                    .SelectMany(row => row.Cells)
                    .SelectMany(cell => ProseRuns(cell.Blocks)),
                _ => [],
            };

            foreach (var run in runs)
            {
                yield return run;
            }
        }
    }

    private static IEnumerable<Run> ProseRunsIn(IEnumerable<Inline> inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run run when !IsCode(run):
                    yield return run;
                    break;
                case Span span:
                    foreach (var nested in ProseRunsIn(span.Inlines))
                    {
                        yield return nested;
                    }

                    break;
            }
        }
    }

    private static bool IsCode(TextElement element) => element.Language?.IetfLanguageTag == CodeLanguageTag;
}
