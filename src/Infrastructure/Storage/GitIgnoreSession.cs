using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Infrastructure.Storage;

/// <summary>
/// One running <c>git check-ignore -v -n -z --stdin</c> in a Folder Workspace's root, which answers
/// question after question about which paths Git ignores (INV-084). Reading a Folder Listing level by
/// level asks Git once per level (INV-091); keeping one Git running for the whole read costs one Git
/// start instead of one per level. With <c>-n</c>, Git answers every path it is asked about — a path it
/// does not ignore with an empty pattern — so each question reads back exactly as many answers as it
/// asked, and the session never waits on an answer that is not coming.
/// </summary>
/// <remarks>
/// A session that cannot ask Git — no Git installed, a root outside any repository (Git exits at once),
/// a Git that fails or takes too long — answers that nothing is ignored, from then on, rather than
/// failing the read. Questions are answered one at a time.
/// </remarks>
public sealed class GitIgnoreSession : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    private readonly Process? _git;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly char[] _buffer = new char[16 * 1024];
    private readonly StringBuilder _field = new();
    private int _bufferLength;
    private int _bufferPosition;
    private bool _isBroken;

    private GitIgnoreSession(Process? git)
    {
        _git = git;
        _isBroken = git is null;
    }

    /// <summary>
    /// The paths among <paramref name="relativePaths"/> that the Git repository holding the session's
    /// root ignores (INV-084), exactly as a one-off <c>git check-ignore</c> would answer: a <c>!</c>
    /// negation re-includes a path, a file Git tracks is never named, and everything inside an ignored
    /// folder is named.
    /// </summary>
    /// <param name="relativePaths">Root-relative, <c>/</c>-separated paths of folders and files to ask about.</param>
    /// <param name="cancellationToken">Cancels the question, answering it with nothing.</param>
    /// <returns>The ignored paths, spelled exactly as they were asked about; empty when Git cannot say.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePaths"/> is null.</exception>
    public async Task<IReadOnlySet<string>> IgnoredAsync(
        IEnumerable<string> relativePaths, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(relativePaths);

        var paths = relativePaths.Where(path => !string.IsNullOrWhiteSpace(path)).ToList();
        if (paths.Count == 0 || _isBroken)
        {
            return Nothing;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return _isBroken ? Nothing : await AskAsync(paths, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
                                              or OperationCanceledException or ObjectDisposedException)
        {
            // A Git that has gone, closed its pipe, or is too slow can say nothing more this session.
            Break();
            return Nothing;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Ends the session: Git is told there are no more questions, and stopped if it lingers.</summary>
    /// <returns>A task that completes once Git has ended.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_git is null)
        {
            return;
        }

        try
        {
            if (!_git.HasExited)
            {
                _git.StandardInput.Close();
                using var linger = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _git.WaitForExitAsync(linger.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
                                              or OperationCanceledException)
        {
            Break();
        }
        finally
        {
            _git.Dispose();
            _gate.Dispose();
        }
    }

    /// <summary>Starts Git for a session, or a session that answers nothing when Git cannot start.</summary>
    /// <param name="start">How to start <c>git check-ignore</c> in the root.</param>
    /// <returns>The session.</returns>
    internal static GitIgnoreSession Start(ProcessStartInfo start)
    {
        try
        {
            return new GitIgnoreSession(Process.Start(start));
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
        {
            // No Git to run, or a root Git cannot start in: nothing is ignored (INV-084).
            return new GitIgnoreSession(null);
        }
    }

    private async Task<IReadOnlySet<string>> AskAsync(List<string> paths, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        // Write while reading: a long question fills Git's output pipe, and Git stops until it is drained.
        var writing = WriteAsync(paths, timeout.Token);

        var ignored = new HashSet<string>(StringComparer.Ordinal);
        for (var answer = 0; answer < paths.Count; answer++)
        {
            // With -v -n -z, each answer is four NUL-terminated fields: source, line number, pattern, path.
            await ReadFieldAsync(timeout.Token).ConfigureAwait(false);
            await ReadFieldAsync(timeout.Token).ConfigureAwait(false);
            var pattern = await ReadFieldAsync(timeout.Token).ConfigureAwait(false);
            var path = await ReadFieldAsync(timeout.Token).ConfigureAwait(false);
            if (pattern.Length > 0 && !pattern.StartsWith('!'))
            {
                ignored.Add(path);
            }
        }

        await writing.ConfigureAwait(false);
        return ignored;
    }

    private Task WriteAsync(List<string> paths, CancellationToken cancellationToken) =>
        Task.Run(
            async () =>
            {
                var input = _git!.StandardInput;
                foreach (var path in paths)
                {
                    await input.WriteAsync((path + '\0').AsMemory(), cancellationToken).ConfigureAwait(false);
                }

                await input.FlushAsync(cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    // Reads Git's output up to the next NUL. The end of the output mid-answer means Git has gone.
    private async Task<string> ReadFieldAsync(CancellationToken cancellationToken)
    {
        _field.Clear();
        while (true)
        {
            if (_bufferPosition == _bufferLength)
            {
                _bufferLength = await _git!.StandardOutput.ReadAsync(_buffer.AsMemory(), cancellationToken)
                    .ConfigureAwait(false);
                _bufferPosition = 0;
                if (_bufferLength == 0)
                {
                    throw new IOException("Git ended before it answered.");
                }
            }

            var end = Array.IndexOf(_buffer, '\0', _bufferPosition, _bufferLength - _bufferPosition);
            if (end >= 0)
            {
                _field.Append(_buffer, _bufferPosition, end - _bufferPosition);
                _bufferPosition = end + 1;
                return _field.ToString();
            }

            _field.Append(_buffer, _bufferPosition, _bufferLength - _bufferPosition);
            _bufferPosition = _bufferLength;
        }
    }

    private void Break()
    {
        _isBroken = true;
        try
        {
            if (_git is { HasExited: false })
            {
                _git.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // Git ended on its own in the meantime.
        }
    }
}
