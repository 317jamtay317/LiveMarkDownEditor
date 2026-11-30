using Infrastructure.Storage;
using Shouldly;
using Xunit;

namespace Infrastructure.Tests;

/// <summary>
/// Tests for <see cref="GitIgnoreSession"/>: one running <c>git check-ignore</c> that answers question
/// after question about a root, so reading a Folder Listing level by level (INV-091) costs one Git start
/// rather than one per level, and answers exactly as a one-off check does (INV-084).
/// </summary>
public sealed class GitIgnoreSessionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"lmde-gitsession-{Guid.NewGuid():N}");

    [Fact]
    public async Task IgnoredAsync_AnswersSeveralQuestions_OnOneSession_INV091()
    {
        Repository("bin/\nobj/\n*.tmp.md\n");
        Write("bin/a.md");
        Write("obj/b.md");
        Write("docs/c.md");
        Write("docs/d.tmp.md");

        await using var session = await new GitIgnoreChecker().StartSessionAsync(_root);

        (await session.IgnoredAsync(["bin", "obj", "docs"])).ShouldBe(["bin", "obj"], ignoreOrder: true);
        (await session.IgnoredAsync(["docs/c.md", "docs/d.tmp.md"])).ShouldBe(["docs/d.tmp.md"]);
        (await session.IgnoredAsync(["docs/c.md"])).ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoredAsync_DoesNotNameAPathANegationReincludes_INV091()
    {
        Repository("*.md\n!keep.md\n");
        Write("drop.md");
        Write("keep.md");

        await using var session = await new GitIgnoreChecker().StartSessionAsync(_root);

        (await session.IgnoredAsync(["drop.md", "keep.md"])).ShouldBe(["drop.md"]);
    }

    [Fact]
    public async Task IgnoredAsync_DoesNotNameAFileGitTracks_INV091()
    {
        Repository(string.Empty);
        Write("tracked.md");
        GitRepository.Run(_root, "add", "tracked.md");
        File.WriteAllText(Path.Combine(_root, ".gitignore"), "tracked.md\n");

        await using var session = await new GitIgnoreChecker().StartSessionAsync(_root);

        (await session.IgnoredAsync(["tracked.md"])).ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoredAsync_ForARootThatIsNotARepository_NamesNothing_INV091()
    {
        Write("node_modules/pkg/readme.md");

        await using var session = await new GitIgnoreChecker().StartSessionAsync(_root);

        (await session.IgnoredAsync(["node_modules"])).ShouldBeEmpty();
        (await session.IgnoredAsync(["node_modules/pkg"])).ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoredAsync_WithoutGit_NamesNothing_INV091()
    {
        Repository("node_modules/\n");

        await using var session = await new GitIgnoreChecker("git-that-is-not-installed").StartSessionAsync(_root);

        (await session.IgnoredAsync(["node_modules"])).ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoredAsync_GivenNoPaths_NamesNothing_INV091()
    {
        Repository("*\n");

        await using var session = await new GitIgnoreChecker().StartSessionAsync(_root);

        (await session.IgnoredAsync([])).ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoredAsync_ForManyPaths_AnswersForEveryOne_INV091()
    {
        Repository("gen/\n");
        Directory.CreateDirectory(Path.Combine(_root, "gen"));
        var paths = Enumerable.Range(0, 3000).Select(index => $"gen/file{index}.md").ToList();

        await using var session = await new GitIgnoreChecker().StartSessionAsync(_root);

        (await session.IgnoredAsync(paths)).Count.ShouldBe(3000);
        (await session.IgnoredAsync(["gen"])).ShouldBe(["gen"]);
    }

    private void Repository(string gitignore)
    {
        GitRepository.Init(_root);
        File.WriteAllText(Path.Combine(_root, ".gitignore"), gitignore);
    }

    private void Write(string relativePath)
    {
        var full = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "content");
    }

    public void Dispose() => GitRepository.Delete(_root);
}
