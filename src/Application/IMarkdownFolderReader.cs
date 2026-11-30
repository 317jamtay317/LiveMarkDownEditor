using Domain;

namespace Application;

/// <summary>
/// Port for reading the Folder Listing beneath a folder, so the Folder Workspace can be built without
/// the Domain or ViewModels touching the file system. The Application layer owns the contract; an
/// adapter in the Infrastructure layer implements it (INV-042, INV-084, INV-091). It is asynchronous because
/// reading a large folder tree is I/O that must not block the UI thread.
/// </summary>
public interface IMarkdownFolderReader
{
    /// <summary>
    /// Reads the Folder Listing beneath <paramref name="rootPath"/>: every folder except what lies in an
    /// Excluded Folder, the Markdown Documents, and which of them Git ignores — each as a root-relative,
    /// <c>/</c>-separated path (the input contract of <c>FolderWorkspace.From</c>). It does not descend
    /// into an Ignored Folder, which it lists as an Unread Folder instead (INV-091). Unreadable locations
    /// are omitted rather than raised, and with no Git to ask, nothing is Ignored and nothing is Unread.
    /// </summary>
    /// <param name="rootPath">The absolute path of the root folder to read.</param>
    /// <param name="cancellationToken">Cancels a long read.</param>
    /// <returns>The Folder Listing beneath the root.</returns>
    /// <exception cref="DirectoryNotFoundException">Thrown when the root folder does not exist.</exception>
    Task<FolderListing> ReadListingAsync(string rootPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the contents of one Unread Folder beneath <paramref name="rootPath"/> (INV-091): its own
    /// folders, each an Unread Folder in turn, and its own Markdown Documents — each as a root-relative,
    /// <c>/</c>-separated path, ready for <c>FolderListing.WithFolderRead</c>. An Excluded Folder is not
    /// listed. Git is not asked: everything inside an Ignored Folder is Ignored already (INV-084).
    /// </summary>
    /// <param name="rootPath">The absolute path of the Folder Workspace's root.</param>
    /// <param name="folderPath">The root-relative, <c>/</c>-separated path of the folder to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The folder's contents, as a Folder Listing of root-relative paths.</returns>
    /// <exception cref="DirectoryNotFoundException">Thrown when the folder does not exist.</exception>
    Task<FolderListing> ReadFolderAsync(string rootPath, string folderPath, CancellationToken cancellationToken = default);
}
