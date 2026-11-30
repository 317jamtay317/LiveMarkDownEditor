using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for Unread Folders in a <see cref="FolderWorkspace"/> (INV-091): an Ignored Folder the Folder
/// Listing names but does not descend into appears in the Folder Tree without its contents, a read folder
/// merges into the listing, and the Unread Folder on the way to a Watched File can be named so following
/// the Active Session can read its way down.
/// </summary>
public sealed class FolderWorkspaceUnreadTests
{
    private const string Root = @"C:\vault";

    [Fact]
    public void From_MarksAListedUnreadFolder_AsUnread_INV091()
    {
        var listing = new FolderListing(["bin", "docs"], ["docs/a.md"], ignored: ["bin"], unread: ["bin"]);

        var workspace = FolderWorkspace.From(Root, listing);

        var bin = workspace.Entries.Single(entry => entry.Name == "bin");
        bin.IsUnread.ShouldBeTrue();
        bin.Children.ShouldBeEmpty();
        workspace.Entries.Single(entry => entry.Name == "docs").IsUnread.ShouldBeFalse();
    }

    [Fact]
    public void From_WithNoUnreadFolder_MarksNothingUnread_INV091()
    {
        var workspace = FolderWorkspace.From(Root, new FolderListing(["bin", "bin/x"], ["bin/x/a.md"], ignored: ["bin"]));

        Flatten(workspace.Entries).ShouldAllBe(entry => !entry.IsUnread);
    }

    [Fact]
    public void WithFolderRead_AddsTheFoldersContents_AndItIsNoLongerUnread_INV091()
    {
        var listing = new FolderListing(["bin", "docs"], ["docs/a.md"], ignored: ["bin"], unread: ["bin"]);
        var contents = new FolderListing(["bin/Debug"], ["bin/readme.md"], unread: ["bin/Debug"]);

        var read = listing.WithFolderRead("bin", contents);

        read.Unread.ShouldBe(["bin/Debug"]);
        read.Folders.ShouldBe(["bin", "docs", "bin/Debug"]);
        read.Files.ShouldBe(["docs/a.md", "bin/readme.md"]);
        read.Ignored.ShouldContain("bin");

        var workspace = FolderWorkspace.From(Root, read);
        var bin = workspace.Entries.Single(entry => entry.Name == "bin");
        bin.IsUnread.ShouldBeFalse();
        bin.Children.Select(child => (child.RelativePath, child.IsUnread, child.IsIgnored))
            .ShouldBe([("bin/Debug", true, true), ("bin/readme.md", false, true)]);
    }

    [Fact]
    public void WithFolderRead_ReadingTheSameFolderTwice_ListsItsContentsOnce_INV091()
    {
        var listing = new FolderListing(["bin"], [], ignored: ["bin"], unread: ["bin"]);
        var contents = new FolderListing(["bin/Debug"], ["bin/readme.md"], unread: ["bin/Debug"]);

        var twice = listing.WithFolderRead("bin", contents).WithFolderRead("bin", contents);

        twice.Folders.ShouldBe(["bin", "bin/Debug"]);
        twice.Files.ShouldBe(["bin/readme.md"]);
    }

    [Fact]
    public void WithFolderRead_GivenABlankFolder_Throws_INV091()
    {
        var listing = new FolderListing([], []);

        Should.Throw<ArgumentException>(() => listing.WithFolderRead(" ", new FolderListing([], [])));
    }

    [Fact]
    public void WithIgnored_KeepsTheUnreadFolders_INV091()
    {
        var listing = new FolderListing(["bin"], [], unread: ["bin"]);

        listing.WithIgnored(["bin"]).Unread.ShouldBe(["bin"]);
    }

    [Fact]
    public void UnreadFolderToward_AFileBeneathAnUnreadFolder_NamesThatFolder_INV091()
    {
        var workspace = FolderWorkspace.From(Root, new FolderListing(["bin"], [], ignored: ["bin"], unread: ["bin"]));

        workspace.UnreadFolderToward(@"C:\vault\bin\Debug\readme.md")?.RelativePath.ShouldBe("bin");
    }

    [Fact]
    public void UnreadFolderToward_OnceAFolderIsRead_NamesTheNextUnreadFolderDown_INV091()
    {
        var listing = new FolderListing(["bin"], [], ignored: ["bin"], unread: ["bin"])
            .WithFolderRead("bin", new FolderListing(["bin/Debug"], [], unread: ["bin/Debug"]));
        var workspace = FolderWorkspace.From(Root, listing);

        workspace.UnreadFolderToward(@"C:\VAULT\BIN\debug\readme.md")?.RelativePath.ShouldBe("bin/Debug");
    }

    [Theory]
    [InlineData(@"C:\vault\docs\a.md")]
    [InlineData(@"C:\elsewhere\bin\a.md")]
    [InlineData(@"C:\vault\bin")]
    [InlineData(null)]
    public void UnreadFolderToward_APathNoUnreadFolderLeadsTo_NamesNothing_INV091(string? path)
    {
        var workspace = FolderWorkspace.From(Root, new FolderListing(["bin", "docs"], ["docs/a.md"], unread: ["bin"]));

        workspace.UnreadFolderToward(path).ShouldBeNull();
    }

    private static IEnumerable<FolderEntry> Flatten(IEnumerable<FolderEntry> entries) =>
        entries.SelectMany(entry => Flatten(entry.Children).Prepend(entry));
}
