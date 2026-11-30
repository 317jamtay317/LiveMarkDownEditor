using System.Windows.Documents;
using Shouldly;
using UI.Controls;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Wysiwyg;

/// <summary>
/// Tests for <see cref="IncrementalCapture"/> (INV-094): an edit re-Captures only the blocks it changed,
/// reusing every other block's Captured text, and the Markdown is exactly what a whole Capture produces.
/// </summary>
public sealed class IncrementalCaptureTests
{
    private const string Source =
        "# Title\n\nSome *prose* here.[^1]\n\n- one\n- two\n\n| A | B |\n| --- | --- |\n| 1 | 2 |\n\n> quoted\n\n[^1]: The note.";

    [Fact]
    public void Capture_IsExactlyAWholeCapture_INV094()
    {
        StaThread.Run(() =>
        {
            var document = new MarkdownToFlowDocumentProjector().Project(Source);

            new IncrementalCapture().Capture(document.Blocks).ShouldBe(new FlowDocumentToMarkdownCapturer().Capture(document));
        });
    }

    [Fact]
    public void Capture_AfterAMarkedEdit_IsExactlyAWholeCapture_INV094()
    {
        StaThread.Run(() =>
        {
            var document = new MarkdownToFlowDocumentProjector().Project(Source);
            var capture = new IncrementalCapture();
            capture.Capture(document.Blocks);

            var prose = (Paragraph)document.Blocks.ElementAt(1);
            prose.ContentStart.GetInsertionPosition(LogicalDirection.Forward).InsertTextInRun("Edited. ");
            capture.MarkChanged([prose]);

            capture.Capture(document.Blocks).ShouldBe(new FlowDocumentToMarkdownCapturer().Capture(document));
            capture.Capture(document.Blocks).ShouldContain("Edited. Some *prose* here.");
        });
    }

    [Fact]
    public void Capture_ReusesABlockThatWasNotMarked_INV094()
    {
        StaThread.Run(() =>
        {
            var document = new MarkdownToFlowDocumentProjector().Project("first\n\nsecond");
            var capture = new IncrementalCapture();
            capture.Capture(document.Blocks);

            // Changed without being marked: the remembered text is what proves the block was not re-Captured.
            ((Paragraph)document.Blocks.LastBlock).ContentEnd.InsertTextInRun(" more");

            capture.Capture(document.Blocks).ShouldBe("first\n\nsecond");
        });
    }

    [Fact]
    public void Capture_ANewBlock_IsCaptured_AndARemovedOneIsGone_INV094()
    {
        StaThread.Run(() =>
        {
            var document = new MarkdownToFlowDocumentProjector().Project("first\n\nsecond");
            var capture = new IncrementalCapture();
            capture.Capture(document.Blocks);

            document.Blocks.Remove(document.Blocks.FirstBlock);
            document.Blocks.Add(new Paragraph(new Run("third")));

            capture.Capture(document.Blocks).ShouldBe("second\n\nthird");
        });
    }

    [Fact]
    public void ForgetAll_ReCapturesEveryBlock_INV094()
    {
        StaThread.Run(() =>
        {
            var document = new MarkdownToFlowDocumentProjector().Project("first\n\nsecond");
            var capture = new IncrementalCapture();
            capture.Capture(document.Blocks);
            ((Paragraph)document.Blocks.LastBlock).ContentEnd.InsertTextInRun(" more");

            capture.ForgetAll();

            capture.Capture(document.Blocks).ShouldBe("first\n\nsecond more");
        });
    }

    [Fact]
    public void TypingInTheEditor_CapturesExactlyAWholeCapture_INV094()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = Source };
            var third = editor.Document.Blocks.ElementAt(2);
            editor.CaretPosition = third.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);

            editor.CaretPosition.InsertTextInRun("x");

            editor.Markdown.ShouldBe(new FlowDocumentToMarkdownCapturer().Capture(editor.Document));
            editor.Markdown.ShouldNotBe(new FlowDocumentToMarkdownCapturer().Capture(
                new MarkdownToFlowDocumentProjector().Project(Source)));
        });
    }

    [Fact]
    public void FormattingTheSelection_CapturesIt_INV094()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = "alpha beta\n\ngamma" };
            var first = (Paragraph)editor.Document.Blocks.FirstBlock;
            editor.Selection.Select(first.ContentStart, first.ContentEnd);

            EditingCommands.ToggleBold.Execute(null, editor);

            editor.Markdown.ShouldBe("**alpha beta**\n\ngamma");
        });
    }
}
