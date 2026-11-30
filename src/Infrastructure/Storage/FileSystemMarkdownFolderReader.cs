using Application;
using Domain;

namespace Infrastructure.Storage;

/// <summary>
/// File-system adapter for <see cref="IMarkdownFolderReader"/>. Reads the Folder Listing beneath a root
/// folder as root-relative, <c>/</c>-separated paths for <c>FolderWorkspace.From</c>, the way VS Code's
/// Explorer sees a folder: every folder, hidden ones included, and the Markdown Documents in them —
/// but nothing inside an Excluded Folder, which it never descends into (INV-042). It reads one level at a
/// time and asks Git, through one <see cref="GitIgnoreSession"/>, which of each level's entries it ignores
/// (INV-084); an Ignored Folder is listed as an Unread Folder and not descended into, so build output is
/// never read until the user Expands it (INV-091). Inaccessible locations are skipped, and a symbolic link
/// or junction is not followed, so a link loop cannot trap it.
/// </summary>
/// <param name="gitIgnore">Says which listed paths the Git repository holding the root ignores.</param>
public sealed class FileSystemMarkdownFolderReader(GitIgnoreChecker gitIgnore) : IMarkdownFolderReader
{
    // One level at a time, so an Excluded or Ignored Folder is never entered at all. Only a link is
    // skipped: hidden and system entries are listed, as VS Code lists them.
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <inheritdoc />
    public async Task<FolderListing> ReadListingAsync(string rootPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        var root = Path.GetFullPath(rootPath);
        if (!Directory.Exists(root))
        {
            // A root that is not there is raised (not silently empty), so Restore can tell a Folder
            // Workspace that has gone from one that is merely empty (INV-045).
            throw new DirectoryNotFoundException($"Folder not found: {root}");
        }

        await using var session = await gitIgnore.StartSessionAsync(root, cancellationToken).ConfigureAwait(false);

        var folders = new List<string>();
        var files = new List<string>();
        var ignored = new List<string>();
        var unread = new List<string>();
        var level = new List<string> { string.Empty };
        while (level.Count > 0)
        {
            var (childFolders, childFiles) = await Task.Run(() => ReadLevel(root, level, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            var levelIgnored = await session.IgnoredAsync(childFolders.Concat(childFiles), cancellationToken)
                .ConfigureAwait(false);

            folders.AddRange(childFolders);
            files.AddRange(childFiles);
            ignored.AddRange(levelIgnored);

            // An Ignored Folder is listed but not entered: it is an Unread Folder until the user Expands it.
            level = [.. childFolders.Where(folder => !levelIgnored.Contains(folder))];
            unread.AddRange(childFolders.Where(levelIgnored.Contains));
        }

        return new FolderListing(folders, files, ignored, unread);
    }

    /// <inheritdoc />
    public Task<FolderListing> ReadFolderAsync(string rootPath, string folderPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        var root = Path.GetFullPath(rootPath);
        return Task.Run(
            () =>
            {
                if (!Directory.Exists(Absolute(root, folderPath)))
                {
                    throw new DirectoryNotFoundException($"Folder not found: {folderPath}");
                }

                // Inside an Ignored Folder everything is Ignored already, so Git is not asked; each folder
                // found is Unread in turn, so build output is read only as deep as the user goes.
                var (folders, files) = ReadLevel(root, [folderPath], cancellationToken);
                return new FolderListing(folders, files, unread: folders);
            },
            cancellationToken);
    }

    // The folders (but no Excluded Folder) and Markdown files directly inside each of the given folders.
    private static (List<string> Folders, List<string> Files) ReadLevel(
        string root, IEnumerable<string> level, CancellationToken cancellationToken)
    {
        var folders = new List<string>();
        var files = new List<string>();
        foreach (var relative in level)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folder = Absolute(root, relative);
            try
            {
                foreach (var child in Directory.EnumerateDirectories(folder, "*", Options))
                {
                    var name = Path.GetFileName(child);
                    if (!FolderListing.IsExcluded(name))
                    {
                        folders.Add(Join(relative, name));
                    }
                }

                files.AddRange(Directory.EnumerateFiles(folder, "*", Options)
                    .Where(MarkdownFile.IsMarkdown)
                    .Select(file => Join(relative, Path.GetFileName(file))));
            }
            catch (DirectoryNotFoundException)
            {
                // A folder removed while it was being read holds nothing; the live refresh catches up.
            }
        }

        return (folders, files);
    }

    private static string Absolute(string root, string relative) =>
        relative.Length == 0 ? root : Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Join(string parent, string name) => parent.Length == 0 ? name : $"{parent}/{name}";
}
