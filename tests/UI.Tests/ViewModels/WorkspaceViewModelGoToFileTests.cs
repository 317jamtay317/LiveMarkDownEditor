using Infrastructure.Markdown;
using Shouldly;
using UI.Tests.TestDoubles;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

/// <summary>
/// Tests for how the <see cref="WorkspaceViewModel"/> reaches Go to File (INV-092): Ctrl+E shows the
/// Folder Panel, brings its Side Dock tab to the front and asks for the Go to File box's focus — and only
/// while a Folder Workspace is open, since there is nothing to search without one.
/// </summary>
public sealed class WorkspaceViewModelGoToFileTests
{
    private readonly InlineUiDispatcher _dispatcher = new();
    private readonly StubFilePicker _picker = new();
    private readonly FakeMarkdownFolderReader _folderReader = new() { Result = ["first.md"] };

    [Fact]
    public async Task GoToFile_ShowsTheFolderPanel_SelectsItsTab_AndFocusesTheBox_INV092()
    {
        var workspace = Create();
        await workspace.Folder.OpenFolderAsync();
        workspace.Folder.CloseFolderPanel();
        workspace.SideDock.SelectNavigationTabCommand.Execute(null);
        var before = workspace.Folder.GoToFile.FocusRequest;

        workspace.GoToFileCommand.Execute(null);

        workspace.Folder.IsFolderPanelVisible.ShouldBeTrue();
        workspace.SideDock.SelectedTab.ShouldBe(SideDockTab.Folder);
        workspace.Folder.GoToFile.FocusRequest.ShouldNotBeSameAs(before);
    }

    [Fact]
    public void GoToFile_WithNoFolderOpen_CannotRun_INV092()
    {
        var workspace = Create();

        workspace.GoToFileCommand.CanExecute(null).ShouldBeFalse();
    }

    private WorkspaceViewModel Create()
    {
        var store = new FakeDocumentStore();
        EditorSessionFactory factory = () =>
            new EditorSessionViewModel(store, new FakeDocumentWatcher(), _dispatcher, new FakeMarkdownRoundTrip());
        var folder = new FolderWorkspaceViewModel(
            new StubFolderPicker { FolderResult = @"C:\vault" }, _folderReader, new FakeFolderWatcher(), _dispatcher,
            new StubDeleteFilePrompt(), new FakeFileDeleter(), new FakeFileRenamer(), new StubRenameFileNotice(),
            new FakeEntryCreator(), new StubNewEntryNotice());
        return new WorkspaceViewModel(
            factory,
            _picker,
            new StubUnsavedEditsPrompt(),
            new StubLinkPrompt(answer: null),
            new FakeDocumentPrinter(),
            new StubMarkdownRenderer(),
            new StubDiagramBuilder(result: null),
            new FakeMermaidImageRenderer(),
            new ColorCodeSyntaxHighlighter(),
            new AppearanceViewModel(new FakeThemeService()),
            new ExportViewModel(
                _picker,
                new StubMarkdownRenderer(),
                new FakeHtmlExportStore(),
                new FakePdfExporter(),
                new FakePdfExportStore(),
                new FakeMermaidScriptSource()),
            folder,
            new SideDockViewModel(folder),
            new FakeWorkspaceStateStore(),
            new FakePageSetupStore(),
            new StubCustomMarginsPrompt(answer: null),
            new FakePrintPreview());
    }
}
