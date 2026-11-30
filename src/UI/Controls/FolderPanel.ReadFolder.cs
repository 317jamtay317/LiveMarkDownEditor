using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace UI.Controls;

/// <summary>
/// Reading an Unread Folder from the Folder Panel (INV-091): Expanding the row of a Folder whose contents
/// have not been read raises the <see cref="ReadFolderCommand"/> with its entry, so the Folder Workspace
/// reads it and the rebuilt tree fills the row in. The row stays Expanded across that rebuild (INV-044).
/// </summary>
public sealed partial class FolderPanel
{
    /// <summary>Identifies the <see cref="ReadFolderCommand"/> dependency property.</summary>
    public static readonly DependencyProperty ReadFolderCommandProperty = DependencyProperty.Register(
        nameof(ReadFolderCommand),
        typeof(ICommand),
        typeof(FolderPanel),
        new PropertyMetadata(defaultValue: null));

    /// <summary>
    /// The command run when the user Expands an Unread Folder's row, with that Folder's
    /// <see cref="Domain.FolderEntry"/> as its parameter (INV-091).
    /// </summary>
    public ICommand? ReadFolderCommand
    {
        get => (ICommand?)GetValue(ReadFolderCommandProperty);
        set => SetValue(ReadFolderCommandProperty, value);
    }

    // Expanded bubbles from every row, at any depth; only the row that was itself Expanded counts.
    private void OnRowExpanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem { DataContext: FolderPanelRow { IsUnread: true } row })
        {
            Run(ReadFolderCommand, row.Entry);
        }
    }
}
