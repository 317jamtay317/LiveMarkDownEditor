using System.Windows.Documents;
using Shouldly;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Wysiwyg;

/// <summary>
/// Tests for <see cref="ProgressiveProjection"/> (INV-095): a Markdown Document Projected a piece at a
/// time ends up exactly as Projecting it in one go, and each piece adds no more blocks than it was allowed.
/// </summary>
public sealed class ProgressiveProjectionTests
{
    private const string Source =
        "# Title\n\nSome *prose*.[^n]\n\n- one\n- two\n\n```csharp\nvar x = 1;\n```\n\n> quoted\n\n" +
        "Term\n:   Description\n\n| A | B |\n| --- | --- |\n| 1 | 2 |\n\n[^n]: A note.";

    [Theory]
    [InlineData(Source)]
    [InlineData("")]
    [InlineData("just text")]
    [InlineData("| A |\n| --- |\n| 1 |")]
    public void ProjectingInPieces_GivesExactlyWhatProjectingInOneGoGives_INV095(string markdown)
    {
        StaThread.Run(() =>
        {
            var projector = new MarkdownToFlowDocumentProjector();
            var whole = projector.Project(markdown);

            var pieces = projector.Begin(markdown);
            while (pieces.ProjectNext(maxBlocks: 1))
            {
            }

            pieces.IsComplete.ShouldBeTrue();
            Shapes(pieces.Document).ShouldBe(Shapes(whole));
            new FlowDocumentToMarkdownCapturer().Capture(pieces.Document)
                .ShouldBe(new FlowDocumentToMarkdownCapturer().Capture(whole));
        });
    }

    [Fact]
    public void ProjectNext_AddsNoMoreBlocksThanItIsAllowed_INV095()
    {
        StaThread.Run(() =>
        {
            var pieces = new MarkdownToFlowDocumentProjector().Begin("one\n\ntwo\n\nthree\n\nfour\n\nfive");

            pieces.ProjectNext(maxBlocks: 2).ShouldBeTrue();
            pieces.Document.Blocks.Count.ShouldBe(2);
            pieces.IsComplete.ShouldBeFalse();

            pieces.ProjectNext(maxBlocks: 2).ShouldBeTrue();
            pieces.Document.Blocks.Count.ShouldBe(4);
        });
    }

    [Fact]
    public void ProjectNext_OnceComplete_DoesNothing_INV095()
    {
        StaThread.Run(() =>
        {
            var pieces = new MarkdownToFlowDocumentProjector().Begin("one");
            while (pieces.ProjectNext(maxBlocks: 10))
            {
            }

            var count = pieces.Document.Blocks.Count;
            pieces.ProjectNext(maxBlocks: 10).ShouldBeFalse();
            pieces.Document.Blocks.Count.ShouldBe(count);
        });
    }

    // Each top-level block's kind and text, which together say the two documents are built alike.
    private static List<string> Shapes(FlowDocument document) =>
        [.. document.Blocks.Select(block => $"{block.GetType().Name}:{block.Tag}:{new TextRange(block.ContentStart, block.ContentEnd).Text}")];
}
