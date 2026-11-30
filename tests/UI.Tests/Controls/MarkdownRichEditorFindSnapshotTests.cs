using System.Windows.Documents;
using Shouldly;
using UI.Controls;
using UI.Tests.Wysiwyg;
using Xunit;

namespace UI.Tests.Controls;

/// <summary>
/// Tests that the editor's kept Find Snapshot never goes stale: an edit, a Fold, or a fresh Projection
/// discards it, so the next query searches the Visual Document as it is now (INV-097).
/// </summary>
public sealed class MarkdownRichEditorFindSnapshotTests
{
    private const string TwoSectionDocument =
        "# Alpha\n\nAlpha body.\n\n## Alpha one\n\nSub body.\n\n# Beta\n\nBeta body.";

    [Fact]
    public void FindQuery_AfterAnEdit_SearchesTheEditedText_INV097()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = TwoSectionDocument };
            editor.IsFindActive = true;
            editor.FindQuery = "Beta";

            var lastParagraph = (Paragraph)editor.Document.Blocks.LastBlock!;
            lastParagraph.Inlines.Add(new Run(" Gamma"));
            editor.FindQuery = "Gamma";

            editor.MatchCount.ShouldBe(1);
        });
    }

    [Fact]
    public void FindQuery_AfterAFold_SearchesOnlyTheVisibleText_INV097()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = TwoSectionDocument };
            editor.IsFindActive = true;
            editor.FindQuery = "Alpha";
            editor.MatchCount.ShouldBe(3);

            editor.Fold(editor.Document.Blocks.FirstBlock!); // hides "Alpha body." and "## Alpha one"
            editor.FindQuery = "Alph";

            editor.MatchCount.ShouldBe(1);
        });
    }

    [Fact]
    public void FindQuery_AfterANewMarkdownDocument_SearchesTheNewDocument_INV097()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = TwoSectionDocument };
            editor.IsFindActive = true;
            editor.FindQuery = "Alpha";

            editor.Markdown = "Gamma and gamma.";
            editor.FindQuery = "gamma";

            editor.MatchCount.ShouldBe(2);
        });
    }
}
