using System.Diagnostics;
using System.Text;

namespace Infrastructure.Storage;

/// <summary>
/// Asks Git which paths beneath a Folder Workspace's root it ignores, so the Folder Tree can dim them
/// (INV-084). It does exactly what VS Code's Git extension does: it runs <c>git check-ignore</c> in the
/// root, and drops a path whose matching pattern is a <c>!</c> negation, which re-includes it rather than
/// ignoring it. Git itself leaves out a file it tracks, and reports everything inside an ignored folder. A
/// root outside any repository, a machine without Git, and a Git that fails or takes too long each answer
/// that nothing is ignored.
/// </summary>
/// <param name="gitExecutable">The Git to run: <c>git</c> on the <c>PATH</c> unless a test says otherwise.</param>
public sealed class GitIgnoreChecker(string gitExecutable = "git")
{
    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    /// <summary>
    /// The paths among <paramref name="relativePaths"/> that the Git repository holding
    /// <paramref name="rootPath"/> ignores (INV-084) — a one-off question, on a session of its own.
    /// </summary>
    /// <param name="rootPath">The absolute path of the Folder Workspace's root.</param>
    /// <param name="relativePaths">Root-relative, <c>/</c>-separated paths of folders and files to ask about.</param>
    /// <param name="cancellationToken">Cancels the question, answering it with nothing.</param>
    /// <returns>The ignored paths, spelled exactly as they were asked about; empty when Git cannot say.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="rootPath"/> is null or blank.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePaths"/> is null.</exception>
    public async Task<IReadOnlySet<string>> IgnoredAsync(
        string rootPath, IEnumerable<string> relativePaths, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(relativePaths);

        var paths = relativePaths.Where(path => !string.IsNullOrWhiteSpace(path)).ToList();
        if (paths.Count == 0)
        {
            return Nothing;
        }

        await using var session = await StartSessionAsync(rootPath, cancellationToken).ConfigureAwait(false);
        return await session.IgnoredAsync(paths, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a <see cref="GitIgnoreSession"/> in <paramref name="rootPath"/>: one running Git that
    /// answers question after question, so a level-by-level read of the Folder Listing starts Git once
    /// (INV-091). It never fails: without Git, or outside a repository, the session answers nothing.
    /// </summary>
    /// <param name="rootPath">The absolute path of the Folder Workspace's root.</param>
    /// <param name="cancellationToken">Reserved for a start that waits; starting does not block today.</param>
    /// <returns>The session, to be disposed when the read is done.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="rootPath"/> is null or blank.</exception>
    public Task<GitIgnoreSession> StartSessionAsync(string rootPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(GitIgnoreSession.Start(StartInfo(rootPath)));
    }

    private ProcessStartInfo StartInfo(string rootPath)
    {
        var start = new ProcessStartInfo(gitExecutable)
        {
            WorkingDirectory = rootPath,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = false,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
        };

        // Asking never takes Git's optional locks, so it cannot get in the way of the user's own Git.
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";

        // -n answers every path, ignored or not, so each question reads back exactly one answer per path.
        foreach (var argument in (string[])["check-ignore", "-v", "-n", "-z", "--stdin"])
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }
}
