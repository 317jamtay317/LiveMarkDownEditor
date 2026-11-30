using System.Windows.Input;
using Domain;
using Shouldly;
using UI.Controls;
using UI.Tests.Wysiwyg;
using Xunit;
using static UI.Tests.Controls.FolderPanelHarness;

namespace UI.Tests.Controls;

/// <summary>
/// Tests for how the <see cref="FolderPanel"/> reads an Unread Folder (INV-091): Expanding its row raises
/// the <see cref="FolderPanel.ReadFolderCommand"/> with its entry, a Folder already read raises nothing,
/// and the row says it is Unread so the template can show its Expander with no children known.
/// </summary>
public sealed class FolderPanelReadFolderTests
{
    private static readonly FolderListing Listing =
        new(["bin", "docs"], ["docs/a.md"], ignored: ["bin"], unread: ["bin"]);

    [Fact]
    public void ExpandingAnUnreadFolder_RaisesReadFolderCommand_WithItsEntry_INV091()
    {
        StaThread.Run(() =>
        {
            var panel = BuildPanel(out _);
            var read = new List<FolderEntry>();
            panel.ReadFolderCommand = new Recording(read);
            Rebuild(panel, Listing);

            ExistingRow(panel, "bin").IsExpanded = true;

            read.Select(entry => entry.RelativePath).ShouldBe(["bin"]);
        });
    }

    [Fact]
    public void ExpandingAFolderThatIsRead_RaisesNothing_INV091()
    {
        StaThread.Run(() =>
        {
            var panel = BuildPanel(out _);
            var read = new List<FolderEntry>();
            panel.ReadFolderCommand = new Recording(read);
            Rebuild(panel, Listing);

            ExistingRow(panel, "docs").IsExpanded = true;

            read.ShouldBeEmpty();
        });
    }

    [Fact]
    public void AnUnreadFolderRow_HoldsAPlaceholder_SoTheKeyboardAndUIAutomationCanExpandIt_INV091()
    {
        StaThread.Run(() =>
        {
            var panel = BuildPanel(out var activated);
            Rebuild(panel, Listing);
            var bin = ExistingRow(panel, "bin");

            // WPF only lets a row with items be expanded from the keyboard or UI Automation.
            bin.HasItems.ShouldBeTrue();
            var placeholder = ((FolderPanelRow)bin.DataContext).Children.ShouldHaveSingleItem();
            placeholder.IsPlaceholder.ShouldBeTrue();
            placeholder.Kind.ShouldBe(FolderEntryKind.Folder);

            ((FolderPanelRow)ExistingRow(panel, "docs").DataContext).Children.ShouldAllBe(row => !row.IsPlaceholder);
        });
    }

    [Fact]
    public void AnUnreadFolderRow_SaysItIsUnread_UntilItIsRead_INV091()
    {
        StaThread.Run(() =>
        {
            var panel = BuildPanel(out _);
            Rebuild(panel, Listing);
            var row = (FolderPanelRow)ExistingRow(panel, "bin").DataContext;

            row.IsUnread.ShouldBeTrue();

            Rebuild(panel, Listing.WithFolderRead("bin", new FolderListing([], ["bin/readme.md"])));

            row.IsUnread.ShouldBeFalse();
            row.Children.Select(child => child.Name).ShouldBe(["readme.md"]);
        });
    }

    private sealed class Recording(List<FolderEntry> read) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => read.Add((FolderEntry)parameter!);
    }
}
