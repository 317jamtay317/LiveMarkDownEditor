namespace Domain;

/// <summary>
/// A File Query: what the user types into Go to File (INV-092). A path matches it when every part of the
/// query — the parts are separated by spaces — is a subsequence of the path, in order and without regard
/// to capitals, so <c>ulang</c> matches <c>docs/domain/UbiquitousLanguage.md</c>. A blank File Query
/// matches nothing.
/// </summary>
/// <param name="text">The query as typed; <see langword="null"/> is a blank query.</param>
public sealed class FileQuery(string? text)
{
    private readonly string[] _parts = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The query exactly as the user typed it.</summary>
    public string Text { get; } = text ?? string.Empty;

    /// <summary>Whether the query has nothing to match — empty or only spaces — and so matches nothing.</summary>
    public bool IsBlank => _parts.Length == 0;

    /// <summary>
    /// How <paramref name="relativePath"/> matches this query: whether every part matched within the
    /// path's last segment (the File's own name), and how many characters the tightest match skipped.
    /// </summary>
    /// <param name="relativePath">A File's root-relative, <c>/</c>-separated path.</param>
    /// <returns>The match, or <see langword="null"/> when the path does not match or the query is blank.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/> is null.</exception>
    public FileQueryMatch? Match(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        if (IsBlank)
        {
            return null;
        }

        var name = relativePath[(relativePath.LastIndexOf('/') + 1)..];
        if (Skipped(name) is { } inName)
        {
            return new FileQueryMatch(InName: true, inName);
        }

        return Skipped(relativePath) is { } inPath ? new FileQueryMatch(InName: false, inPath) : null;
    }

    // The characters skipped by the tightest match of every part within the text, or null when a part
    // does not match at all.
    private int? Skipped(string text)
    {
        var total = 0;
        foreach (var part in _parts)
        {
            if (TightestWindow(text, part) is not { } window)
            {
                return null;
            }

            total += window - part.Length;
        }

        return total;
    }

    // The shortest stretch of text holding the part as a subsequence: from each place the part's first
    // character occurs, its characters are taken as early as they come.
    private static int? TightestWindow(string text, string part)
    {
        int? best = null;
        for (var start = 0; start < text.Length; start++)
        {
            if (!SameLetter(text[start], part[0]))
            {
                continue;
            }

            var matched = 1;
            var index = start + 1;
            for (; index < text.Length && matched < part.Length; index++)
            {
                if (SameLetter(text[index], part[matched]))
                {
                    matched++;
                }
            }

            if (matched < part.Length)
            {
                break;
            }

            var window = index - start;
            if (best is null || window < best)
            {
                best = window;
            }
        }

        return best;
    }

    private static bool SameLetter(char left, char right) => char.ToUpperInvariant(left) == char.ToUpperInvariant(right);
}

/// <summary>How a path matches a <see cref="FileQuery"/> (INV-092).</summary>
/// <param name="InName">Whether every part of the query matched within the File's own name.</param>
/// <param name="Skipped">How many characters the tightest match skipped between the query's characters.</param>
public readonly record struct FileQueryMatch(bool InName, int Skipped);
