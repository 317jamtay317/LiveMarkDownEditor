using System.IO;
using Shouldly;
using UI.Tests.TestDoubles;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

/// <summary>
/// Tests for <see cref="GoToFileViewModel"/> (INV-092): typing a File Query lists the File Matches best
/// first with the first one selected, the selection moves with the arrow keys, picking a match opens it
/// through the Folder Workspace's activation and clears the query, a rebuilt tree re-runs the query, and
/// searching itself opens nothing.
/// </summary>
public sealed class GoToFileViewModelTests
{
    private const string Root = @"C:\vault";

    private readonly StubFolderPicker _picker = new() { FolderResult = Root };
    private readonly FakeMarkdownFolderReader _reader = new()
    {
        Result = ["docs/domain/UbiquitousLanguage.md", "docs/domain/Invariants.md", "docs/guide.md", "README.md"],
    };

    private readonly List<string> _opened = [];

    [Fact]
    public async Task Query_ListsTheFileMatches_BestFirst_AndSelectsTheFirst_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;

        goToFile.Query = "domain";

        Paths(goToFile).ShouldBe(["docs/domain/Invariants.md", "docs/domain/UbiquitousLanguage.md"]);
        goToFile.SelectedMatch.ShouldBe(goToFile.Matches[0]);
        goToFile.HasMatches.ShouldBeTrue();
    }

    [Fact]
    public async Task ABlankQuery_ListsNothing_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        goToFile.Query = "guide";

        goToFile.Query = "  ";

        goToFile.Matches.ShouldBeEmpty();
        goToFile.SelectedMatch.ShouldBeNull();
        goToFile.HasMatches.ShouldBeFalse();
        goToFile.IsSearching.ShouldBeFalse();
    }

    [Fact]
    public async Task AQueryThatMatchesNothing_IsStillSearching_WithNoMatches_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;

        goToFile.Query = "zzz";

        goToFile.IsSearching.ShouldBeTrue();
        goToFile.HasMatches.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectNextAndPrevious_MoveTheSelection_AndStopAtTheEnds_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        goToFile.Query = "domain";

        goToFile.SelectNextCommand.Execute(null);
        goToFile.SelectNextCommand.Execute(null);
        goToFile.SelectedMatch.ShouldBe(goToFile.Matches[1]);

        goToFile.SelectPreviousCommand.Execute(null);
        goToFile.SelectPreviousCommand.Execute(null);
        goToFile.SelectedMatch.ShouldBe(goToFile.Matches[0]);
    }

    [Fact]
    public async Task OpenSelected_OpensTheSelectedMatch_AndClearsTheQuery_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        goToFile.Query = "domain";
        goToFile.SelectNextCommand.Execute(null);

        goToFile.OpenSelectedCommand.Execute(null);

        _opened.ShouldBe([Path.GetFullPath(@"C:\vault\docs\domain\UbiquitousLanguage.md")]);
        goToFile.Query.ShouldBeEmpty();
        goToFile.Matches.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenMatch_OpensThatMatch_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        goToFile.Query = "md";
        var readme = goToFile.Matches.Single(match => match.File.Name == "README.md");

        goToFile.OpenMatchCommand.Execute(readme);

        _opened.ShouldBe([Path.GetFullPath(@"C:\vault\README.md")]);
    }

    [Fact]
    public async Task OpenSelected_WithNoMatch_OpensNothing_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        goToFile.Query = "zzz";

        goToFile.OpenSelectedCommand.Execute(null);

        _opened.ShouldBeEmpty();
        goToFile.Query.ShouldBe("zzz");
    }

    [Fact]
    public async Task Typing_OpensNothing_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;

        goToFile.Query = "g";
        goToFile.Query = "gu";
        goToFile.Query = "guide";

        _opened.ShouldBeEmpty();
    }

    [Fact]
    public async Task ARebuiltFolderTree_ReRunsTheQuery_INV092()
    {
        var folder = await OpenFolderAsync();
        folder.GoToFile.Query = "notes";
        folder.GoToFile.Matches.ShouldBeEmpty();

        _reader.Result = [.. _reader.Result, "notes.md"];
        await folder.RefreshAsync();

        Paths(folder.GoToFile).ShouldBe(["notes.md"]);
    }

    [Fact]
    public async Task Clear_EmptiesTheQuery_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        goToFile.Query = "guide";

        goToFile.ClearCommand.Execute(null);

        goToFile.Query.ShouldBeEmpty();
        goToFile.Matches.ShouldBeEmpty();
    }

    [Fact]
    public async Task RequestFocus_MakesANewFocusRequest_INV092()
    {
        var goToFile = (await OpenFolderAsync()).GoToFile;
        var before = goToFile.FocusRequest;

        goToFile.RequestFocus();

        goToFile.FocusRequest.ShouldNotBeNull();
        goToFile.FocusRequest.ShouldNotBeSameAs(before);
    }

    private static List<string> Paths(GoToFileViewModel goToFile) =>
        [.. goToFile.Matches.Select(match => match.File.RelativePath)];

    private async Task<FolderWorkspaceViewModel> OpenFolderAsync()
    {
        var folder = new FolderWorkspaceViewModel(
            _picker, _reader, new FakeFolderWatcher(), new InlineUiDispatcher(), new StubDeleteFilePrompt(),
            new FakeFileDeleter(), new FakeFileRenamer(), new StubRenameFileNotice(), new FakeEntryCreator(),
            new StubNewEntryNotice())
        {
            OpenFile = path =>
            {
                _opened.Add(path);
                return Task.CompletedTask;
            },
        };
        await folder.OpenFolderAsync();
        return folder;
    }
}
