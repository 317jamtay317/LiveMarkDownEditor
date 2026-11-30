namespace Domain;

/// <summary>Go to File's search of the Folder Tree (INV-092).</summary>
public sealed partial class FolderWorkspace
{
    /// <summary>The most File Matches Go to File lists for one File Query.</summary>
    public const int MaxFileMatches = 50;

    /// <summary>
    /// The File Matches for <paramref name="query"/>: every File of this Folder Tree that is not Ignored
    /// and whose root-relative path matches the query (INV-092). A match within the File's own name ranks
    /// first, then the one that skipped fewer characters, then the shorter path, then the path A–Z; at
    /// most <see cref="MaxFileMatches"/> are listed. A blank query finds nothing.
    /// </summary>
    /// <param name="query">The File Query the user typed.</param>
    /// <returns>The File Matches, best first.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> is null.</exception>
    public IReadOnlyList<FileMatch> FilesMatching(FileQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.IsBlank)
        {
            return [];
        }

        return
        [
            .. SearchableFiles(Entries)
                .Select(file => query.Match(file.RelativePath) is { } match ? new FileMatch(file, match) : null)
                .OfType<FileMatch>()
                .OrderByDescending(found => found.Match.InName)
                .ThenBy(found => found.Match.Skipped)
                .ThenBy(found => found.File.RelativePath.Length)
                .ThenBy(found => found.File.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(found => found.File.RelativePath, StringComparer.Ordinal)
                .Take(MaxFileMatches),
        ];
    }

    // Every File that is not Ignored. Nothing beneath an Ignored Folder is searched: it is Ignored too.
    private static IEnumerable<FolderEntry> SearchableFiles(IEnumerable<FolderEntry> entries) =>
        entries.Where(entry => !entry.IsIgnored)
            .SelectMany(entry => entry.Kind == FolderEntryKind.File ? [entry] : SearchableFiles(entry.Children));
}
