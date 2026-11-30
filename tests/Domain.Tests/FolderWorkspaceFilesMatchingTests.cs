using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for <see cref="FolderWorkspace.FilesMatching"/>, Go to File's search of the Folder Tree
/// (INV-092): every File that is not Ignored, ranked name-match first, then tightest, then shortest, then
/// A–Z, at most 50, and the same order every time.
/// </summary>
public sealed class FolderWorkspaceFilesMatchingTests
{
    private const string Root = @"C:\vault";

    [Fact]
    public void FilesMatching_FindsFilesAtAnyDepth_INV092()
    {
        var workspace = FolderWorkspace.From(Root, ["top.md", "docs/domain/UbiquitousLanguage.md", "docs/guide.md"]);

        Paths(workspace.FilesMatching(new FileQuery("ulang"))).ShouldBe(["docs/domain/UbiquitousLanguage.md"]);
    }

    [Fact]
    public void FilesMatching_LeavesOutIgnoredFiles_AndFilesInIgnoredFolders_INV092()
    {
        var listing = new FolderListing(
            ["bin", "docs"], ["bin/notes.md", "docs/notes.md", "scratch-notes.md"], ignored: ["bin", "scratch-notes.md"]);
        var workspace = FolderWorkspace.From(Root, listing);

        Paths(workspace.FilesMatching(new FileQuery("notes"))).ShouldBe(["docs/notes.md"]);
    }

    [Fact]
    public void FilesMatching_ABlankQuery_FindsNothing_INV092()
    {
        var workspace = FolderWorkspace.From(Root, ["a.md", "b.md"]);

        workspace.FilesMatching(new FileQuery("  ")).ShouldBeEmpty();
    }

    [Fact]
    public void FilesMatching_RanksAMatchInTheName_AboveOneThatNeedsTheFolders_INV092()
    {
        var workspace = FolderWorkspace.From(Root, ["guide/intro.md", "docs/guide-notes.md"]);

        Paths(workspace.FilesMatching(new FileQuery("guide"))).ShouldBe(["docs/guide-notes.md", "guide/intro.md"]);
    }

    [Fact]
    public void FilesMatching_RanksATighterMatch_AboveALooserOne_INV092()
    {
        // "pxlan" skips one character to spell "plan"; "planning" skips none, so it ranks first though longer.
        var workspace = FolderWorkspace.From(Root, ["pxlan.md", "planning.md"]);

        Paths(workspace.FilesMatching(new FileQuery("plan"))).ShouldBe(["planning.md", "pxlan.md"]);
    }

    [Fact]
    public void FilesMatching_RanksTheShorterPath_ThenAToZ_WhenMatchesAreEquallyTight_INV092()
    {
        var workspace = FolderWorkspace.From(Root, ["beta/notes.md", "acme/notes.md", "notes.md"]);

        Paths(workspace.FilesMatching(new FileQuery("notes"))).ShouldBe(["notes.md", "acme/notes.md", "beta/notes.md"]);
    }

    [Fact]
    public void FilesMatching_ListsAtMostFifty_INV092()
    {
        var workspace = FolderWorkspace.From(Root, Enumerable.Range(0, 80).Select(index => $"note{index:00}.md"));

        workspace.FilesMatching(new FileQuery("note")).Count.ShouldBe(50);
    }

    [Fact]
    public void FilesMatching_IsDeterministic_INV092()
    {
        string[] files = ["b/x.md", "a/x.md", "x.md", "c/d/x.md"];
        var once = Paths(FolderWorkspace.From(Root, files).FilesMatching(new FileQuery("x")));
        var shuffled = Paths(FolderWorkspace.From(Root, files.Reverse()).FilesMatching(new FileQuery("x")));

        shuffled.ShouldBe(once);
    }

    [Fact]
    public void FilesMatching_GivenNull_Throws_INV092()
    {
        Should.Throw<ArgumentNullException>(() => FolderWorkspace.From(Root, ["a.md"]).FilesMatching(null!));
    }

    private static List<string> Paths(IEnumerable<FileMatch> matches) =>
        [.. matches.Select(match => match.File.RelativePath)];
}
