namespace Domain;

/// <summary>
/// A File Match: a File of the Folder Tree that matches Go to File's File Query, with how it matched, so
/// the File Matches can be ranked (INV-092).
/// </summary>
/// <param name="File">The matching File.</param>
/// <param name="Match">How its path matched the query.</param>
public sealed record FileMatch(FolderEntry File, FileQueryMatch Match);
