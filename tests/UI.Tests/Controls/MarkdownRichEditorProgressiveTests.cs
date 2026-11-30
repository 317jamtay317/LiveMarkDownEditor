using System.Windows.Documents;
using Shouldly;
using UI.Controls;
using UI.Tests.Wysiwyg;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Controls;

/// <summary>
/// Tests for how the <see cref="MarkdownRichEditor"/> opens a Large Document by Progressive Projection
/// (INV-095): the first piece is shown at once and read-only, the Markdown stays the whole source while
/// it loads, the finished Visual Document is exactly a one-go Projection, a newer source abandons the old
/// one, and a document under the threshold is Projected whole as before.
/// </summary>
public sealed class MarkdownRichEditorProgressiveTests
{
    private static readonly string Large = string.Join(
        "\n\n",
        Enumerable.Range(0, 400).Select(index => $"Paragraph {index} " + new string('x', 200)));

    [Fact]
    public void ALargeDocument_ShowsItsFirstPiece_ReadOnly_WhileTheMarkdownStaysWhole_INV095()
    {
        StaThread.Run(() =>
        {
            Large.Length.ShouldBeGreaterThanOrEqualTo(MarkdownRichEditor.LargeDocumentLength);

            var editor = new MarkdownRichEditor { Markdown = Large };

            editor.IsLoading.ShouldBeTrue();
            editor.IsReadOnly.ShouldBeTrue();
            editor.Document.Blocks.Count.ShouldBeLessThan(400);
            editor.Document.Blocks.Count.ShouldBeGreaterThan(0);
            editor.Markdown.ShouldBe(Large);
        });
    }

    [Fact]
    public void ALargeDocument_OnceWhole_IsExactlyAOneGoProjection_AndEditable_INV095()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = Large };

            editor.FlushPendingProjection();

            editor.IsLoading.ShouldBeFalse();
            editor.IsReadOnly.ShouldBeFalse();
            editor.Document.Blocks.Count.ShouldBe(400);
            editor.Capture().ShouldBe(new FlowDocumentToMarkdownCapturer().Capture(new MarkdownToFlowDocumentProjector().Project(Large)));
        });
    }

    [Fact]
    public void ALargeDocument_OnceWhole_CapturesEditsAgain_INV095()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = Large };
            editor.FlushPendingProjection();

            editor.Document.Blocks.FirstBlock.ContentStart.GetInsertionPosition(LogicalDirection.Forward).InsertTextInRun("Edited ");

            editor.Markdown.ShouldStartWith("Edited Paragraph 0");
        });
    }

    [Fact]
    public void ANewerSource_AbandonsTheRestOfTheOldOne_INV095()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = Large };

            editor.Markdown = "just this";
            editor.FlushPendingProjection();

            editor.IsLoading.ShouldBeFalse();
            editor.IsReadOnly.ShouldBeFalse();
            new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text.Trim().ShouldBe("just this");
        });
    }

    [Fact]
    public void AnEditorThatWasReadOnly_StaysReadOnlyOnceWhole_INV095()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { IsReadOnly = true };
            editor.Markdown = Large;

            editor.FlushPendingProjection();

            editor.IsReadOnly.ShouldBeTrue();
        });
    }

    [Fact]
    public void ADocumentUnderTheThreshold_IsProjectedWhole_AtOnce_INV095()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = "one\n\ntwo" };

            editor.IsLoading.ShouldBeFalse();
            editor.IsReadOnly.ShouldBeFalse();
            editor.Document.Blocks.Count.ShouldBe(2);
        });
    }
}
