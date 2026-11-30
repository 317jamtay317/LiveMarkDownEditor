using System.Windows.Input;
using UI.Core;

namespace UI.ViewModels;

/// <summary>Reaching Go to File from anywhere in the Workspace with Ctrl+E (INV-092).</summary>
public sealed partial class WorkspaceViewModel
{
    private ICommand? _goToFileCommand;

    /// <summary>
    /// Go to File (Ctrl+E): shows the Folder Panel, brings its Side Dock tab to the front, and moves
    /// keyboard focus to its Go to File box. Available only while a Folder Workspace is open.
    /// </summary>
    public ICommand GoToFileCommand => _goToFileCommand ??= new RelayCommand(GoToFile, () => Folder.HasFolder);

    private void GoToFile()
    {
        Folder.ShowFolderPanel();
        SideDock.SelectFolderTabCommand.Execute(null);
        Folder.GoToFile.RequestFocus();
    }
}
