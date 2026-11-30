using UI.Scrolling;

namespace UI.Find;

/// <summary>
/// The pure text search behind Find: locates every occurrence of a query within a text snapshot and
/// computes wrap-around movement between the resulting Matches. It has no reference to the Visual
/// Document — it works on a plain-text snapshot and returns offsets — so finding can never change the
/// Markdown Document (INV-016).
/// </summary>
public static class MatchFinder
{
    /// <summary>
    /// Finds every occurrence of <paramref name="query"/> in <paramref name="text"/>, in document
    /// order, compared character by character ignoring case, and never overlapping (the search resumes
    /// past the end of each Match).
    /// </summary>
    /// <param name="text">The text to search; a Match spans a run of it equal to the query.</param>
    /// <param name="query">The query to find; an empty or null query yields no Matches.</param>
    /// <returns>The Matches in ascending <see cref="Match.Start"/> order; empty when there are none.</returns>
    public static IReadOnlyList<Match> FindMatches(string? text, string? query)
    {
        var matches = new List<Match>();
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query))
        {
            return matches;
        }

        var from = 0;
        while (from <= text.Length - query.Length)
        {
            // Character by character, ignoring case. A culture-aware comparison costs far more per call
            // once the text holds anything beyond ASCII — every em dash and curly quote in real prose — and
            // it is called once per Match: a one-letter query took most of a second in a long document.
            var at = text.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                break;
            }

            matches.Add(new Match(at, query.Length));
            from = at + query.Length;
        }

        return matches;
    }

    /// <summary>
    /// The run of <paramref name="matches"/> that reaches the span of text from <paramref name="from"/>
    /// to <paramref name="to"/>, both inclusive — the Matches the Viewport shows, once its edges are
    /// expressed as offsets into the searched text (INV-074, INV-097).
    /// </summary>
    /// <param name="matches">Matches in ascending order and never overlapping, as a Find yields them.</param>
    /// <param name="from">The first offset of the span.</param>
    /// <param name="to">The last offset of the span.</param>
    /// <returns>The slice of <paramref name="matches"/> reaching the span; empty when none does.</returns>
    /// <remarks>
    /// Matches never overlap, so their ends ascend as their starts do and both edges are found by
    /// binary search: the cost is logarithmic in the number of Matches, however many there are.
    /// </remarks>
    public static ViewportSlice Within(IReadOnlyList<Match> matches, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(matches);

        // The first Match ending at or after the span's start.
        int low = 0, high = matches.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (matches[middle].Start + matches[middle].Length < from)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        var first = low;

        // One past the last Match starting at or before the span's end.
        high = matches.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (matches[middle].Start <= to)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return new ViewportSlice(first, Math.Max(0, low - first));
    }

    /// <summary>
    /// Moves a Current Match index by <paramref name="delta"/> positions over <paramref name="count"/>
    /// Matches, wrapping around either end so Find Next past the last Match returns to the first and
    /// Find Previous past the first returns to the last.
    /// </summary>
    /// <param name="index">The current index; <c>-1</c> when there is no Current Match.</param>
    /// <param name="delta">The step, typically <c>+1</c> (Find Next) or <c>-1</c> (Find Previous).</param>
    /// <param name="count">The number of Matches to move within.</param>
    /// <returns>The new index in <c>[0, count)</c>, or <c>-1</c> when there are no Matches.</returns>
    public static int Advance(int index, int delta, int count)
    {
        if (count <= 0)
        {
            return -1;
        }

        var start = index < 0 ? 0 : index;
        return ((start + delta) % count + count) % count;
    }
}
