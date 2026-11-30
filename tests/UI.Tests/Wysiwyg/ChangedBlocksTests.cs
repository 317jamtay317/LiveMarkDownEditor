using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Shouldly;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Wysiwyg;

/// <summary>
/// Tests for <see cref="ChangedBlocks"/>, which names the top-level blocks of a Visual Document an edit
/// touched, from the changes the editor reports — what lets Spell Check and Capture redo only those
/// blocks (INV-093, INV-094).
/// </summary>
public sealed class ChangedBlocksTests
{
    [Fact]
    public void Of_TypingInOneParagraph_NamesThatParagraph_INV094()
    {
        StaThread.Run(() =>
        {
            var (editor, blocks) = Editor("one", "two", "three");
            var changes = Record(editor);

            blocks[1].ContentStart.GetInsertionPosition(LogicalDirection.Forward).InsertTextInRun("x");

            ChangedBlocks.Of(editor.Document, changes).ShouldBe([blocks[1]]);
        });
    }

    [Fact]
    public void Of_AnEditInsideATable_NamesTheTable_INV094()
    {
        StaThread.Run(() =>
        {
            var cell = new Paragraph(new Run("cell"));
            var table = new Table();
            table.RowGroups.Add(new TableRowGroup());
            table.RowGroups[0].Rows.Add(new TableRow());
            table.RowGroups[0].Rows[0].Cells.Add(new TableCell(cell));
            var before = new Paragraph(new Run("before"));
            var editor = new RichTextBox(new FlowDocument());
            editor.Document.Blocks.Add(before);
            editor.Document.Blocks.Add(table);
            var changes = Record(editor);

            cell.ContentEnd.InsertTextInRun("!");

            ChangedBlocks.Of(editor.Document, changes).ShouldBe([table]);
        });
    }

    [Fact]
    public void Of_AnEditSpanningParagraphs_NamesEveryParagraphItReaches_INV094()
    {
        StaThread.Run(() =>
        {
            var (editor, blocks) = Editor("one", "two", "three", "four");
            var changes = Record(editor);
            var inserted = new[] { new Paragraph(new Run("x")), new Paragraph(new Run("y")) };

            editor.BeginChange();
            editor.Document.Blocks.InsertAfter(blocks[1], inserted[0]);
            editor.Document.Blocks.InsertAfter(inserted[0], inserted[1]);
            blocks[1].ContentEnd.InsertTextInRun("!");
            editor.EndChange();

            ChangedBlocks.Of(editor.Document, changes).ShouldBe([blocks[1], inserted[0], inserted[1]]);
        });
    }

    [Fact]
    public void Of_AnAddedParagraph_NamesIt_INV094()
    {
        StaThread.Run(() =>
        {
            var (editor, blocks) = Editor("one", "two");
            var changes = Record(editor);
            var added = new Paragraph(new Run("added"));

            editor.Document.Blocks.InsertAfter(blocks[0], added);

            ChangedBlocks.Of(editor.Document, changes).ShouldContain(added);
            ChangedBlocks.Of(editor.Document, changes).ShouldNotContain(blocks[1]);
        });
    }

    [Fact]
    public void Of_ARemovedParagraph_NamesNothingThatIsGone_AndDoesNotThrow_INV094()
    {
        StaThread.Run(() =>
        {
            var (editor, blocks) = Editor("one", "two", "three");
            var changes = Record(editor);

            editor.Document.Blocks.Remove(blocks[1]);

            ChangedBlocks.Of(editor.Document, changes).ShouldAllBe(block => block.Parent == editor.Document);
        });
    }

    private static (RichTextBox Editor, Paragraph[] Blocks) Editor(params string[] paragraphs)
    {
        var blocks = paragraphs.Select(text => new Paragraph(new Run(text))).ToArray();
        var document = new FlowDocument();
        document.Blocks.AddRange(blocks);
        return (new RichTextBox(document), blocks);
    }

    private static List<TextChange> Record(RichTextBox editor)
    {
        var changes = new List<TextChange>();
        editor.TextChanged += (_, e) => changes.AddRange(e.Changes);
        return changes;
    }
}
