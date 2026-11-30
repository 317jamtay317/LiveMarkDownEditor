using System.IO;
using Domain;
using Shouldly;
using UI.Tests.TestDoubles;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

/// <summary>
/// Tests for how the <see cref="FolderWorkspaceViewModel"/> reads an Unread Folder (INV-091): Expanding
/// it reads its contents into the Folder Tree, a refresh re-reads what has been read, a different root
/// forgets it, and Following the Active Session reads its way down to a File inside one.
/// </summary>
public sealed class FolderWorkspaceViewModelReadFolderTests
{
    private const string Root = @"C:\vault";

    private readonly StubFolderPicker _picker = new() { FolderResult = Root };
    private readonly FakeMarkdownFolderReader _reader = new()
    {
        Folders = ["bin", "docs"],
        Result = ["docs/a.md"],
        Ignored = ["bin"],
        Unread = ["bin"],
    };

    private readonly FakeFolderWatcher _watcher = new();
    private readonly InlineUiDispatcher _dispatcher = new();

    /// <summary>Scripts what each Unread Folder holds.</summary>
    public FolderWorkspaceViewModelReadFolderTests()
    {
        _reader.FolderContents["bin"] = (["bin/Debug"], ["bin/readme.md"]);
        _reader.FolderContents["bin/Debug"] = ([], ["bin/Debug/notes.md"]);
    }

    [Fact]
    public async Task OpenFolder_ListsAnUnreadFolder_WithoutReadingIt_INV091()
    {
        var folder = await OpenFolderAsync();

        Entry(folder, "bin").IsUnread.ShouldBeTrue();
        _reader.ReadFolders.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReadFolderCommand_ReadsTheUnreadFolder_IntoTheFolderTree_INV091()
    {
        var folder = await OpenFolderAsync();

        folder.ReadFolderCommand.Execute(Entry(folder, "bin"));

        var bin = Entry(folder, "bin");
        bin.IsUnread.ShouldBeFalse();
        bin.Children.Select(child => (child.RelativePath, child.IsUnread, child.IsIgnored))
            .ShouldBe([("bin/Debug", true, true), ("bin/readme.md", false, true)]);
    }

    [Fact]
    public async Task ReadFolderCommand_GivenAFolderThatIsNotUnread_ReadsNothing_INV091()
    {
        var folder = await OpenFolderAsync();

        folder.ReadFolderCommand.Execute(Entry(folder, "docs"));

        _reader.ReadFolders.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReadFolderCommand_GivenAFolderThatHasGone_KeepsTheTree_INV091()
    {
        _reader.FolderContents.Remove("bin");
        var folder = await OpenFolderAsync();

        folder.ReadFolderCommand.Execute(Entry(folder, "bin"));

        Entry(folder, "bin").IsUnread.ShouldBeTrue();
    }

    [Fact]
    public async Task Refresh_ReReadsTheFoldersThatHaveBeenRead_INV091()
    {
        var folder = await OpenFolderAsync();
        folder.ReadFolderCommand.Execute(Entry(folder, "bin"));
        _reader.FolderContents["bin"] = (["bin/Debug"], ["bin/readme.md", "bin/new.md"]);

        await folder.RefreshAsync();

        Entry(folder, "bin").Children.Select(child => child.RelativePath)
            .ShouldBe(["bin/Debug", "bin/new.md", "bin/readme.md"]);
    }

    [Fact]
    public async Task OpeningADifferentRoot_ForgetsTheFoldersRead_INV091()
    {
        var folder = await OpenFolderAsync();
        folder.ReadFolderCommand.Execute(Entry(folder, "bin"));
        _reader.ReadFolders.Clear();

        _picker.FolderResult = @"C:\other";
        await folder.OpenFolderAsync();

        Entry(folder, "bin").IsUnread.ShouldBeTrue();
        _reader.ReadFolders.ShouldBeEmpty();
    }

    [Fact]
    public async Task FollowActiveSession_AFileInsideUnreadFolders_ReadsTheWayDown_AndHighlightsIt_INV091()
    {
        var folder = await OpenFolderAsync();

        folder.FollowActiveSession(Path.Combine(Root, "bin", "Debug", "notes.md"));

        _reader.ReadFolders.ShouldBe(["bin", "bin/Debug"]);
        folder.SelectedEntry?.RelativePath.ShouldBe("bin/Debug/notes.md");
    }

    [Fact]
    public async Task FollowActiveSession_AFileNoUnreadFolderLeadsTo_ReadsNothing_INV091()
    {
        var folder = await OpenFolderAsync();

        folder.FollowActiveSession(Path.Combine(Root, "docs", "missing.md"));

        _reader.ReadFolders.ShouldBeEmpty();
        folder.SelectedEntry.ShouldBeNull();
    }

    [Fact]
    public async Task FollowActiveSession_IntoAFolderThatHasGone_StopsReading_AndHighlightsNothing_INV091()
    {
        _reader.FolderContents.Remove("bin/Debug");
        var folder = await OpenFolderAsync();

        folder.FollowActiveSession(Path.Combine(Root, "bin", "Debug", "notes.md"));

        _reader.ReadFolders.ShouldBe(["bin", "bin/Debug"]);
        folder.SelectedEntry.ShouldBeNull();
    }

    private static FolderEntry Entry(FolderWorkspaceViewModel folder, string relativePath) =>
        Flatten(folder.Folder!.Entries).Single(entry => entry.RelativePath == relativePath);

    private static IEnumerable<FolderEntry> Flatten(IEnumerable<FolderEntry> entries) =>
        entries.SelectMany(entry => Flatten(entry.Children).Prepend(entry));

    private async Task<FolderWorkspaceViewModel> OpenFolderAsync()
    {
        var folder = new FolderWorkspaceViewModel(
            _picker, _reader, _watcher, _dispatcher, new StubDeleteFilePrompt(), new FakeFileDeleter(),
            new FakeFileRenamer(), new StubRenameFileNotice(), new FakeEntryCreator(), new StubNewEntryNotice());
        await folder.OpenFolderAsync();
        return folder;
    }
}
