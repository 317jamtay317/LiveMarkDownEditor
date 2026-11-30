using System.IO;
using System.Windows.Input;
using Application;
using Domain;
using UI.Core;

namespace UI.ViewModels;

/// <summary>
/// The Folder Workspace: the shell that opens a folder and presents its Markdown Documents as a Folder
/// Tree in the Folder Panel. It is navigation chrome — opening a folder, toggling the panel, and
/// browsing never change any Markdown Document (INV-043); activating a File routes it to the
/// <see cref="OpenFile"/> callback that opens it in a Tab. The tree tracks the disk live (INV-044), and
/// the open root is persisted and Restored across runs (INV-045). Its two actions that are not
/// browsing are Delete File, which removes a File from disk only once the user confirms (INV-081),
/// Rename File, which gives a File a New Name only once the user commits one (INV-082), and New File
/// and New Folder, which create an entry only once the user commits its Entry Name (INV-085, INV-086). It is
/// composed as a child of the <see cref="WorkspaceViewModel"/>, alongside the Appearance and Export
/// ViewModels.
/// </summary>
public sealed partial class FolderWorkspaceViewModel : ObservableObject, IDisposable
{
    private readonly IFolderPicker _picker;
    private readonly IMarkdownFolderReader _reader;
    private readonly IFolderWatcher _watcher;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDeleteFilePrompt _deletePrompt;
    private readonly IFileDeleter _deleter;
    private readonly IFileRenamer _renamer;
    private readonly IRenameFileNotice _renameNotice;
    private readonly IEntryCreator _entryCreator;
    private readonly INewEntryNotice _newEntryNotice;

    private FolderWorkspace? _folder;
    private FolderEntry? _selectedEntry;
    private bool _isFolderPanelVisible;

    /// <summary>Creates the Folder Workspace shell.</summary>
    /// <param name="picker">Prompts for a folder to open (INV-043).</param>
    /// <param name="reader">Reads the Folder Listing beneath a folder (INV-042, INV-084).</param>
    /// <param name="watcher">Watches the open folder for structural change, driving live refresh (INV-044).</param>
    /// <param name="dispatcher">Marshals the watcher's background notification onto the UI thread.</param>
    /// <param name="deletePrompt">Asks whether the user is sure before Delete File (INV-081).</param>
    /// <param name="deleter">Deletes a File from disk by sending it to the Recycle Bin (INV-081).</param>
    /// <param name="renamer">Gives a File its New Name on disk, never overwriting (INV-082).</param>
    /// <param name="renameNotice">Tells the user why a Rename File renamed nothing (INV-082).</param>
    /// <param name="entryCreator">Creates New File's and New Folder's empty entry on disk, never overwriting (INV-085, INV-086).</param>
    /// <param name="newEntryNotice">Tells the user why a New File or New Folder created nothing (INV-085, INV-086).</param>
    public FolderWorkspaceViewModel(
        IFolderPicker picker,
        IMarkdownFolderReader reader,
        IFolderWatcher watcher,
        IUiDispatcher dispatcher,
        IDeleteFilePrompt deletePrompt,
        IFileDeleter deleter,
        IFileRenamer renamer,
        IRenameFileNotice renameNotice,
        IEntryCreator entryCreator,
        INewEntryNotice newEntryNotice)
    {
        _picker = picker ?? throw new ArgumentNullException(nameof(picker));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _watcher = watcher ?? throw new ArgumentNullException(nameof(watcher));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _deletePrompt = deletePrompt ?? throw new ArgumentNullException(nameof(deletePrompt));
        _deleter = deleter ?? throw new ArgumentNullException(nameof(deleter));
        _renamer = renamer ?? throw new ArgumentNullException(nameof(renamer));
        _renameNotice = renameNotice ?? throw new ArgumentNullException(nameof(renameNotice));
        _entryCreator = entryCreator ?? throw new ArgumentNullException(nameof(entryCreator));
        _newEntryNotice = newEntryNotice ?? throw new ArgumentNullException(nameof(newEntryNotice));

        _watcher.Changed += OnWatcherChanged;

        OpenFolderCommand = new AsyncRelayCommand(OpenFolderAsync);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => Folder is not null);
        ActivateEntryCommand = new AsyncRelayCommand<FolderEntry>(ActivateAsync);
        DeleteEntryCommand = new AsyncRelayCommand<FolderEntry>(DeleteAsync, CanDelete);
        RenameEntryCommand = new AsyncRelayCommand<RenameFileRequest>(RenameAsync, CanRename);
        NewFolderCommand = new AsyncRelayCommand<NewEntryRequest>(NewFolderAsync, CanCreate);
        NewFileCommand = new AsyncRelayCommand<NewEntryRequest>(NewFileAsync, CanCreate);
        ToggleFolderPanelCommand = new RelayCommand(ToggleFolderPanel);
    }

    /// <summary>
    /// Opens a File in a Tab — the Workspace wires this to its <c>OpenPathAsync</c>, so activating a
    /// File dedupes against the open Tabs (INV-009). Left null in isolation, activation opens nothing.
    /// </summary>
    public Func<string, Task>? OpenFile { get; set; }

    /// <summary>Persists the Workspace State — the Workspace wires this to its <c>PersistStateAsync</c> (INV-045).</summary>
    public Func<Task>? PersistState { get; set; }

    /// <summary>The open Folder Workspace and its Folder Tree, or <see langword="null"/> when none is open.</summary>
    public FolderWorkspace? Folder
    {
        get => _folder;
        private set
        {
            if (Set(ref _folder, value))
            {
                Raise(nameof(HasFolder));
                Raise(nameof(SaveFolder));
            }
        }
    }

    /// <summary>Whether a Folder Workspace is open (a Folder Tree to browse).</summary>
    public bool HasFolder => Folder is not null;

    /// <summary>
    /// The Selected Folder Entry: the highlighted row of the Folder Panel — pushed here by the panel
    /// when the user clicks a row, and set here to Follow the Active Session as Tabs change (INV-083).
    /// Selecting is browsing — it opens and edits nothing (INV-043) — and it is what names the
    /// <see cref="SaveFolder"/> (INV-080). Session-only, like the rest of the panel's state.
    /// </summary>
    public FolderEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (Set(ref _selectedEntry, value))
            {
                Raise(nameof(SaveFolder));
            }
        }
    }

    /// <summary>
    /// The Save Folder: the folder a new Markdown Document is offered to be saved into — the Selected
    /// Folder Entry's folder, or the open root when nothing is selected (INV-080).
    /// <see langword="null"/> when no Folder Workspace is open, which offers no folder at all.
    /// </summary>
    public string? SaveFolder => Folder?.SaveFolderFor(SelectedEntry);

    /// <summary>Whether the Folder Panel is shown. Presentation-only — toggling it edits nothing (INV-043).</summary>
    public bool IsFolderPanelVisible
    {
        get => _isFolderPanelVisible;
        private set => Set(ref _isFolderPanelVisible, value);
    }

    /// <summary>
    /// Closes the Folder Panel — the Panel Header's Close Button path, reached from the Workspace's
    /// <c>ClosePanelCommand</c> wherever the panel stands (INV-062). Its Command Bar toggle reopens it.
    /// </summary>
    public void CloseFolderPanel() => IsFolderPanelVisible = false;

    /// <summary>
    /// Shows the Folder Panel — the path a restored Panel Layout takes to bring the panel back as the
    /// last run left it (INV-067). Only meaningful with a Folder Workspace open; the panel browses a
    /// Folder Tree, so there is nothing to show without one.
    /// </summary>
    public void ShowFolderPanel() => IsFolderPanelVisible = true;

    /// <summary>Prompts for a folder and opens it as a Folder Workspace, showing the Folder Panel.</summary>
    public ICommand OpenFolderCommand { get; }

    /// <summary>Re-enumerates the open folder and rebuilds the Folder Tree.</summary>
    public ICommand RefreshCommand { get; }

    /// <summary>Activates a Folder Entry — a File opens in a Tab; a Folder does nothing here. Parameter: the entry.</summary>
    public ICommand ActivateEntryCommand { get; }

    /// <summary>Shows the Folder Panel if hidden, or hides it if shown.</summary>
    public ICommand ToggleFolderPanelCommand { get; }

    /// <summary>
    /// Prompts for a folder and opens it as a Folder Workspace, showing the Folder Panel, watching the
    /// root for live refresh, and persisting the new state. A folder that has gone since it was picked
    /// opens nothing.
    /// </summary>
    public async Task OpenFolderAsync()
    {
        var root = _picker.PickFolder();
        if (root is null)
        {
            return;
        }

        try
        {
            await LoadRootAsync(root).ConfigureAwait(true);
        }
        catch (IOException)
        {
            return;
        }

        await (PersistState?.Invoke() ?? Task.CompletedTask).ConfigureAwait(true);
    }

    /// <summary>
    /// Re-enumerates the open folder and rebuilds the Folder Tree (INV-044). Does nothing when no folder
    /// is open; keeps the last-known tree if the folder has since gone.
    /// </summary>
    public async Task RefreshAsync()
    {
        var root = Folder?.RootPath;
        if (root is null)
        {
            return;
        }

        try
        {
            var listing = await ReReadFoldersAsync(root, await _reader.ReadListingAsync(root).ConfigureAwait(true))
                .ConfigureAwait(true);
            _listing = listing;
            Folder = FolderWorkspace.From(root, listing);
        }
        catch (IOException)
        {
            // The open folder has gone; keep the last-known tree rather than crashing.
        }
    }

    /// <summary>
    /// Activates a Folder Entry: a File opens its Markdown Document in a Tab through the open callback
    /// (INV-043); a Folder does nothing (its Expand/Collapse is the tree's own). A File that has gone
    /// since it was enumerated opens nothing.
    /// </summary>
    /// <param name="entry">The Folder Entry that was activated.</param>
    public async Task ActivateAsync(FolderEntry? entry)
    {
        if (entry is null || entry.Kind != FolderEntryKind.File || Folder is null || OpenFile is null)
        {
            return;
        }

        var path = Folder.AbsolutePathOf(entry);
        try
        {
            await OpenFile(path).ConfigureAwait(true);
        }
        catch (IOException)
        {
            // A File that has gone since it was enumerated opens nothing.
        }
    }

    /// <summary>
    /// Reopens a persisted folder at startup, skipping one that has gone (INV-045). Restoring is not
    /// itself an open, so it does not re-persist the state.
    /// </summary>
    /// <param name="rootPath">The persisted Folder Workspace root, or <see langword="null"/> when none was open.</param>
    public async Task RestoreAsync(string? rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return;
        }

        try
        {
            await LoadRootAsync(rootPath).ConfigureAwait(true);
        }
        catch (IOException)
        {
            // A saved folder that has gone is simply not restored (INV-045).
        }
    }

    /// <summary>Unsubscribes from and stops the folder watcher.</summary>
    public void Dispose()
    {
        _watcher.Changed -= OnWatcherChanged;
        _watcher.StopWatching();
    }

    private async Task LoadRootAsync(string rootPath)
    {
        var listing = await _reader.ReadListingAsync(rootPath).ConfigureAwait(true);

        // A different root is a different tree, so nothing in the old one stays selected — but the new
        // one highlights the Active Session's File when it holds it (INV-083).
        SelectedEntry = null;
        ForgetReadFolders(listing);
        Folder = FolderWorkspace.From(rootPath, listing);
        FollowActiveFile();
        _watcher.StopWatching();
        _watcher.Watch(rootPath);
        IsFolderPanelVisible = true;
    }

    private void ToggleFolderPanel() => IsFolderPanelVisible = !IsFolderPanelVisible;

    private void OnWatcherChanged(object? sender, EventArgs e) =>
        _dispatcher.Post(() => _ = RefreshAsync());
}
