using System.IO;
using System.Windows.Input;
using Domain;
using UI.Core;

namespace UI.ViewModels;

/// <summary>
/// Reading an Unread Folder (INV-091): the Folder Listing names an Ignored Folder without its contents,
/// and the user Expanding it — or Following the Active Session into it — reads them. The folders read are
/// remembered for the open root, so a refresh re-reads them and the tree inside them still follows the
/// disk (INV-044).
/// </summary>
public sealed partial class FolderWorkspaceViewModel
{
    // The open root's Folder Listing, with every folder read so far merged into it, and those folders'
    // paths, so a refresh can re-read them.
    private FolderListing? _listing;
    private readonly List<string> _readFolders = [];

    /// <summary>
    /// Reads an Unread Folder's contents into the Folder Tree (INV-091). Parameter: the Folder Entry being
    /// Expanded; any entry that is not an Unread Folder of the open tree reads nothing.
    /// </summary>
    /// <remarks>
    /// Each read runs on its own rather than through an <see cref="AsyncRelayCommand{T}"/>, which refuses
    /// to start while it is busy: the user Expanding a second folder before the first is read must still
    /// read the second.
    /// </remarks>
    public ICommand ReadFolderCommand =>
        _readFolderCommand ??= new RelayCommand<FolderEntry?>(folder => _ = ReadFolderAsync(folder));

    private ICommand? _readFolderCommand;

    private GoToFileViewModel? _goToFile;

    /// <summary>Go to File: finds a File of this Folder Workspace by a File Query (INV-092).</summary>
    public GoToFileViewModel GoToFile => _goToFile ??= new GoToFileViewModel(this);

    /// <summary>
    /// Reads <paramref name="folder"/>'s contents into the Folder Tree when it is an Unread Folder of the
    /// open root, and remembers it so a refresh re-reads it (INV-091). A folder that has gone since it
    /// was listed reads nothing and leaves the tree as it was.
    /// </summary>
    /// <param name="folder">The Folder Entry to read.</param>
    /// <returns><see langword="true"/> when the folder was read; otherwise <see langword="false"/>.</returns>
    public async Task<bool> ReadFolderAsync(FolderEntry? folder)
    {
        if (folder is not { Kind: FolderEntryKind.Folder, IsUnread: true } || Folder is null || _listing is null)
        {
            return false;
        }

        var root = Folder.RootPath;
        FolderListing contents;
        try
        {
            contents = await _reader.ReadFolderAsync(root, folder.RelativePath).ConfigureAwait(true);
        }
        catch (IOException)
        {
            return false;
        }

        // The user may have opened a different root while the folder was being read.
        if (Folder is null || !string.Equals(Folder.RootPath, root, StringComparison.OrdinalIgnoreCase) || _listing is null)
        {
            return false;
        }

        _readFolders.Add(folder.RelativePath);
        _listing = _listing.WithFolderRead(folder.RelativePath, contents);
        Folder = FolderWorkspace.From(root, _listing);
        return true;
    }

    // The root's listing with every folder read so far read again, shallowest first, so a refresh keeps
    // the user's place inside build output (INV-044, INV-091). A folder that has gone is forgotten.
    private async Task<FolderListing> ReReadFoldersAsync(string root, FolderListing listing)
    {
        foreach (var folderPath in _readFolders.OrderBy(path => path.Count(character => character == '/')).ToList())
        {
            if (!listing.Unread.Contains(folderPath))
            {
                _readFolders.Remove(folderPath);
                continue;
            }

            try
            {
                listing = listing.WithFolderRead(
                    folderPath, await _reader.ReadFolderAsync(root, folderPath).ConfigureAwait(true));
            }
            catch (IOException)
            {
                _readFolders.Remove(folderPath);
            }
        }

        return listing;
    }

    // Reads each Unread Folder on the way to the Watched File, then highlights it — as long as it is still
    // the Active Session's file and every folder on the way could be read (INV-083, INV-091).
    private async Task ReadTowardAsync(string path)
    {
        while (string.Equals(_activeFilePath, path, StringComparison.Ordinal)
               && Folder?.UnreadFolderToward(path) is { } unread)
        {
            if (!await ReadFolderAsync(unread).ConfigureAwait(true))
            {
                return;
            }
        }

        if (string.Equals(_activeFilePath, path, StringComparison.Ordinal))
        {
            SelectedEntry = Folder?.FileFor(path);
        }
    }

    // A different root forgets every folder read in the old one.
    private void ForgetReadFolders(FolderListing listing)
    {
        _listing = listing;
        _readFolders.Clear();
    }
}
