using System.ComponentModel;
using System.Windows.Input;
using Domain;
using UI.Core;

namespace UI.ViewModels;

/// <summary>
/// Go to File (INV-092): the box at the top of the Folder Panel that finds a File of the open Folder
/// Workspace by a File Query. Typing lists the File Matches, best first, with the first one selected; the
/// arrow keys move the selection; Enter — or clicking a match — opens it through the Folder Workspace's own
/// activation, so an open File activates its existing Tab (INV-009, INV-043), and clears the query. A
/// rebuilt Folder Tree re-runs the query. Searching changes no document and opens nothing.
/// </summary>
public sealed class GoToFileViewModel : ObservableObject
{
    private readonly FolderWorkspaceViewModel _folder;
    private string _query = string.Empty;
    private IReadOnlyList<FileMatch> _matches = [];
    private FileMatch? _selectedMatch;
    private object? _focusRequest;

    /// <summary>Creates Go to File over a Folder Workspace, following its tree as it is rebuilt.</summary>
    /// <param name="folder">The Folder Workspace whose Files are searched and activated.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="folder"/> is null.</exception>
    public GoToFileViewModel(FolderWorkspaceViewModel folder)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _folder.PropertyChanged += OnFolderChanged;

        SelectNextCommand = new RelayCommand(() => MoveSelection(1));
        SelectPreviousCommand = new RelayCommand(() => MoveSelection(-1));
        OpenSelectedCommand = new RelayCommand(() => _ = OpenAsync(SelectedMatch));
        OpenMatchCommand = new RelayCommand<FileMatch?>(match => _ = OpenAsync(match));
        ClearCommand = new RelayCommand(() => Query = string.Empty);
    }

    /// <summary>The File Query, exactly as typed. Changing it re-lists the File Matches.</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (Set(ref _query, value ?? string.Empty))
            {
                Search();
            }
        }
    }

    /// <summary>The File Matches for the <see cref="Query"/>, best first; empty for a blank query.</summary>
    public IReadOnlyList<FileMatch> Matches
    {
        get => _matches;
        private set
        {
            if (Set(ref _matches, value))
            {
                Raise(nameof(HasMatches));
                Raise(nameof(IsSearching));
            }
        }
    }

    /// <summary>The File Match Enter opens: the first one after every search, moved by the arrow keys.</summary>
    public FileMatch? SelectedMatch
    {
        get => _selectedMatch;
        set => Set(ref _selectedMatch, value);
    }

    /// <summary>Whether the query found at least one File.</summary>
    public bool HasMatches => Matches.Count > 0;

    /// <summary>
    /// Whether there is a File Query to show results for — the Folder Panel shows the File Matches (or
    /// that there are none) in place of the Folder Tree while it is.
    /// </summary>
    public bool IsSearching => !new FileQuery(Query).IsBlank;

    /// <summary>A new object each time the Go to File box should take keyboard focus (Ctrl+E).</summary>
    public object? FocusRequest
    {
        get => _focusRequest;
        private set => Set(ref _focusRequest, value);
    }

    /// <summary>Moves the selection to the next File Match, stopping at the last.</summary>
    public ICommand SelectNextCommand { get; }

    /// <summary>Moves the selection to the previous File Match, stopping at the first.</summary>
    public ICommand SelectPreviousCommand { get; }

    /// <summary>Opens the selected File Match (Enter) and clears the query; with none, does nothing.</summary>
    public ICommand OpenSelectedCommand { get; }

    /// <summary>Opens the given File Match (a click) and clears the query. Parameter: the <see cref="FileMatch"/>.</summary>
    public ICommand OpenMatchCommand { get; }

    /// <summary>Clears the query (Escape), which returns the Folder Panel to the Folder Tree.</summary>
    public ICommand ClearCommand { get; }

    /// <summary>Asks for the Go to File box to take keyboard focus.</summary>
    public void RequestFocus() => FocusRequest = new object();

    private void Search()
    {
        var query = new FileQuery(Query);
        Matches = _folder.Folder?.FilesMatching(query) ?? [];
        SelectedMatch = Matches.Count > 0 ? Matches[0] : null;
        Raise(nameof(IsSearching));
    }

    private void MoveSelection(int step)
    {
        if (Matches.Count == 0)
        {
            return;
        }

        var index = SelectedMatch is null ? -1 : IndexOf(SelectedMatch);
        SelectedMatch = Matches[Math.Clamp(index + step, 0, Matches.Count - 1)];
    }

    private int IndexOf(FileMatch match)
    {
        for (var index = 0; index < Matches.Count; index++)
        {
            if (ReferenceEquals(Matches[index], match))
            {
                return index;
            }
        }

        return -1;
    }

    private async Task OpenAsync(FileMatch? match)
    {
        if (match is null)
        {
            return;
        }

        Query = string.Empty;
        await _folder.ActivateAsync(match.File).ConfigureAwait(true);
    }

    private void OnFolderChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FolderWorkspaceViewModel.Folder))
        {
            Search();
        }
    }
}
