using System.Windows.Documents;
using Shouldly;
using UI.Spelling;
using UI.Tests.TestDoubles;
using UI.Tests.Wysiwyg;
using Xunit;

namespace UI.Tests.Spelling;

/// <summary>
/// Tests for <see cref="DocumentMisspellings"/>, the Spell Check that costs by the edit rather than by the
/// document (INV-093): every block is judged once, one at a time; a changed block alone is judged again;
/// and however the work is split, the Misspellings found are exactly a whole judgement's, in document
/// order.
/// </summary>
public sealed class DocumentMisspellingsTests
{
    [Fact]
    public void JudgingEveryBlock_FindsTheMisspellings_InDocumentOrder_INV093()
    {
        StaThread.Run(() =>
        {
            var document = Document("a wrnog word", "fine text", "anothr wrnog");
            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog", "anothr"));

            JudgeAll(misspellings, document);

            Texts(misspellings).ShouldBe(["wrnog", "anothr", "wrnog"]);
        });
    }

    [Fact]
    public void JudgeNext_JudgesOneBlockAtATime_UntilNoneIsLeft_INV093()
    {
        StaThread.Run(() =>
        {
            var document = Document("one", "two", "three");
            var dictionary = new CountingDictionary();
            var misspellings = new DocumentMisspellings(dictionary);

            misspellings.JudgeNext(document).ShouldBeTrue();
            dictionary.Judged.ShouldBe(["one"]);

            misspellings.JudgeNext(document).ShouldBeTrue();
            misspellings.JudgeNext(document).ShouldBeTrue();
            misspellings.JudgeNext(document).ShouldBeFalse();
            dictionary.Judged.ShouldBe(["one", "two", "three"]);
        });
    }

    [Fact]
    public void JudgeNext_ALongBlock_IsJudgedAFewRunsAtATime_INV093()
    {
        StaThread.Run(() =>
        {
            // One block of many runs — a long table is one block — must not be judged in a single step.
            var paragraph = new Paragraph();
            for (var index = 0; index < DocumentMisspellings.RunsPerStep * 3; index++)
            {
                paragraph.Inlines.Add(new Run(index % 2 == 0 ? "wrnog " : "fine "));
            }

            var document = new FlowDocument(paragraph);
            var dictionary = new CountingDictionary();
            var misspellings = new DocumentMisspellings(dictionary);

            misspellings.JudgeNext(document).ShouldBeTrue();

            dictionary.Judged.Count.ShouldBe(DocumentMisspellings.RunsPerStep);
            misspellings.Misspellings.ShouldBeEmpty();
        });
    }

    [Fact]
    public void JudgeNext_ALongBlockJudgedInSteps_FindsWhatOneStepWould_INV093()
    {
        StaThread.Run(() =>
        {
            var paragraph = new Paragraph();
            for (var index = 0; index < (DocumentMisspellings.RunsPerStep * 2) + 5; index++)
            {
                paragraph.Inlines.Add(new Run(index % 3 == 0 ? "wrnog " : "fine "));
            }

            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog"));
            JudgeAll(misspellings, new FlowDocument(paragraph));

            misspellings.Misspellings.Count.ShouldBe(paragraph.Inlines.Count(inline => ((Run)inline).Text.StartsWith("wrnog")));
        });
    }

    [Fact]
    public void ABlockRebuiltWhileItIsBeingJudged_NeitherThrowsNorKeepsALostRun_INV093()
    {
        StaThread.Run(() =>
        {
            var paragraph = new Paragraph();
            for (var index = 0; index < DocumentMisspellings.RunsPerStep * 2; index++)
            {
                paragraph.Inlines.Add(new Run("wrnog "));
            }

            var document = new FlowDocument(paragraph);
            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog"));
            misspellings.JudgeNext(document);

            // Rebuilt without the change being reported, as a view-only rebuild of a block's runs can be.
            paragraph.Inlines.Remove(paragraph.Inlines.FirstInline);
            Should.NotThrow(() => JudgeAll(misspellings, document));

            misspellings.Misspellings.ShouldAllBe(range => range.Start.IsInSameDocument(document.ContentStart));
            misspellings.Misspellings.Count.ShouldBe((DocumentMisspellings.RunsPerStep * 2) - 1);
        });
    }

    [Fact]
    public void AfterAnEdit_OnlyTheChangedBlockIsJudgedAgain_INV093()
    {
        StaThread.Run(() =>
        {
            var document = Document("one", "two", "three");
            var dictionary = new CountingDictionary();
            var misspellings = new DocumentMisspellings(dictionary);
            JudgeAll(misspellings, document);
            dictionary.Judged.Clear();

            var second = (Paragraph)document.Blocks.ElementAt(1);
            second.ContentEnd.InsertTextInRun(" more");
            misspellings.MarkChanged([second]);
            JudgeAll(misspellings, document);

            dictionary.Judged.ShouldBe(["two", "more"]);
        });
    }

    [Fact]
    public void MarkChanged_DropsTheBlocksMisspellings_AndKeepsTheOthers_INV093()
    {
        StaThread.Run(() =>
        {
            var document = Document("wrnog here", "wrnog there");
            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog"));
            JudgeAll(misspellings, document);

            misspellings.MarkChanged([document.Blocks.FirstBlock]);

            Texts(misspellings).ShouldBe(["wrnog"]);
            misspellings.Misspellings[0].Start.Paragraph.ShouldBe(document.Blocks.LastBlock);
        });
    }

    [Fact]
    public void AnAddedBlock_IsJudged_AndARemovedBlocksMisspellingsGo_INV093()
    {
        StaThread.Run(() =>
        {
            var document = Document("wrnog one", "two");
            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog", "nwe"));
            JudgeAll(misspellings, document);

            document.Blocks.Remove(document.Blocks.FirstBlock);
            document.Blocks.Add(new Paragraph(new Run("a nwe block")));
            JudgeAll(misspellings, document);

            Texts(misspellings).ShouldBe(["nwe"]);
        });
    }

    [Fact]
    public void ADifferentDocument_IsJudgedAfresh_INV093()
    {
        StaThread.Run(() =>
        {
            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog"));
            JudgeAll(misspellings, Document("wrnog"));

            var next = Document("fine", "wrnog wrnog");
            JudgeAll(misspellings, next);

            Texts(misspellings).ShouldBe(["wrnog", "wrnog"]);
            misspellings.Misspellings.ShouldAllBe(range => range.Start.Paragraph!.Parent == next);
        });
    }

    [Fact]
    public void UseDocument_ADifferentDocument_ForgetsTheOldMisspellingsAtOnce_INV093()
    {
        StaThread.Run(() =>
        {
            var misspellings = new DocumentMisspellings(new StubSpellDictionary("wrnog"));
            JudgeAll(misspellings, Document("wrnog"));

            misspellings.UseDocument(Document("wrnog"));

            misspellings.Misspellings.ShouldBeEmpty();
        });
    }

    [Fact]
    public void Reset_JudgesEveryBlockAgain_INV093()
    {
        StaThread.Run(() =>
        {
            var document = Document("one", "two");
            var dictionary = new CountingDictionary();
            var misspellings = new DocumentMisspellings(dictionary);
            JudgeAll(misspellings, document);
            dictionary.Judged.Clear();

            misspellings.Reset();
            JudgeAll(misspellings, document);

            dictionary.Judged.ShouldBe(["one", "two"]);
        });
    }

    [Fact]
    public void JudgingInPieces_FindsExactlyWhatAWholeJudgementFinds_INV093()
    {
        StaThread.Run(() =>
        {
            string[] paragraphs = ["teh cat", "a dgo and teh", "fine", "teh end"];
            var whole = new DocumentMisspellings(new StubSpellDictionary("teh", "dgo"));
            var wholeDocument = Document(paragraphs);
            JudgeAll(whole, wholeDocument);

            var pieces = new DocumentMisspellings(new StubSpellDictionary("teh", "dgo"));
            var piecesDocument = Document(paragraphs);
            pieces.JudgeNext(piecesDocument);
            pieces.MarkChanged([piecesDocument.Blocks.FirstBlock]);
            JudgeAll(pieces, piecesDocument);

            Texts(pieces).ShouldBe(Texts(whole));
        });
    }

    private static FlowDocument Document(params string[] paragraphs)
    {
        var document = new FlowDocument();
        foreach (var text in paragraphs)
        {
            document.Blocks.Add(new Paragraph(new Run(text)));
        }

        return document;
    }

    private static void JudgeAll(DocumentMisspellings misspellings, FlowDocument document)
    {
        while (misspellings.JudgeNext(document))
        {
        }
    }

    private static List<string> Texts(DocumentMisspellings misspellings) =>
        [.. misspellings.Misspellings.Select(range => range.Text)];

    private sealed class CountingDictionary : ISpellDictionary
    {
        public List<string> Judged { get; } = [];

        public bool IsMisspelled(string word)
        {
            Judged.Add(word);
            return false;
        }

        public IReadOnlyList<string> Suggest(string word) => [];
    }
}
