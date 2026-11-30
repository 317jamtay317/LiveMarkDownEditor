using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using WpfList = System.Windows.Documents.List;
using WpfTable = System.Windows.Documents.Table;

namespace UI.Wysiwyg;

/// <summary>
/// Captures a Visual Document (a <see cref="FlowDocument"/>) back into canonical Markdown Document
/// source text. The inverse of <see cref="MarkdownToFlowDocumentProjector"/>.
/// </summary>
/// <remarks>
/// Formatting is detected from each leaf <see cref="Run"/>'s <em>effective</em> properties
/// (<see cref="TextElement.FontWeight"/>, <see cref="TextElement.FontStyle"/>,
/// <see cref="Inline.TextDecorations"/>) and role tags, so both formatting loaded from Markdown and
/// formatting applied by the user through the editor's toolbar are captured uniformly. Adjacent
/// runs sharing the same formatting are merged and canonical delimiters are emitted, so repeated
/// Round-Trips converge (INV-005) and the captured text renders identically to the original
/// (INV-004).
/// </remarks>
public sealed partial class FlowDocumentToMarkdownCapturer
{
    /// <summary>Captures the Visual Document as canonical Markdown source text.</summary>
    /// <param name="document">The Visual Document to serialise.</param>
    /// <returns>The canonical Markdown source text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is <see langword="null"/>.</exception>
    public string Capture(FlowDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Capture(document.Blocks);
    }

    /// <summary>Captures an explicit sequence of blocks as canonical Markdown source text.</summary>
    /// <remarks>
    /// Used to capture the full logical document even when some Section Bodies are Folded: the editor
    /// supplies the visible blocks with each Folded body spliced back in at its Section Heading, so a
    /// Fold never changes the captured source (INV-011).
    /// </remarks>
    /// <param name="blocks">The blocks to serialise, in document order.</param>
    /// <returns>The canonical Markdown source text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="blocks"/> is <see langword="null"/>.</exception>
    public string Capture(IEnumerable<Block> blocks) => Capture(blocks, CaptureBlock);

    /// <summary>
    /// Captures an explicit sequence of blocks, taking each top-level block's own Markdown from
    /// <paramref name="captureBlock"/> — which may remember it from an earlier Capture — so an edit can
    /// re-Capture only the blocks it changed and still produce exactly a whole Capture's text (INV-094).
    /// </summary>
    /// <param name="blocks">The blocks to serialise, in document order.</param>
    /// <param name="captureBlock">
    /// Gives a top-level block's Markdown; it must give what <see cref="CaptureBlockText"/> gives for it.
    /// </param>
    /// <returns>The canonical Markdown source text.</returns>
    /// <exception cref="ArgumentNullException">Thrown when either argument is <see langword="null"/>.</exception>
    internal string Capture(IEnumerable<Block> blocks, Func<Block, string?> captureBlock)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(captureBlock);

        var ordered = blocks.ToList();

        // The Footnote Section is shown at the end of the Visual Document, but each Footnote Definition
        // it holds is written where it was authored — so the Definitions are lifted out and spliced in
        // after the blocks they remember, and the Section itself is never emitted (INV-065).
        var pending = FootnoteDefinitions(ordered);

        var captured = new List<string>();
        captured.AddRange(TakeAnchoredTo(pending, anchor: null));

        foreach (var block in ordered)
        {
            if (block is Section { Tag: BlockSemantic.FootnoteSection })
            {
                continue;
            }

            var text = captureBlock(block);
            if (text is not null)
            {
                captured.Add(text);
            }

            captured.AddRange(TakeAnchoredTo(pending, block));
        }

        // A Block Island (a Table, a Mermaid Diagram) is always followed by an empty paragraph so the
        // caret can reach the line below it (INV-055). That paragraph is a caret affordance, not
        // content: emitting it would append a blank line the user never typed, which Markdown drops
        // on the way back in — so the source would not converge on Round-Trip (INV-005).
        while (captured.Count > 0 && captured[^1].Length == 0)
        {
            captured.RemoveAt(captured.Count - 1);
        }

        // A Definition whose remembered block is no longer in the document — the user deleted it —
        // falls to the end rather than disappearing along with it (INV-065).
        captured.AddRange(pending.Select(Emit));

        return string.Join("\n\n", captured);
    }

    // Every Footnote Definition held by a Footnote Section among `blocks`, in the order it is shown.
    private static List<Section> FootnoteDefinitions(List<Block> blocks) =>
    [
        .. blocks
            .OfType<Section>()
            .Where(section => section.Tag is BlockSemantic.FootnoteSection)
            .SelectMany(section => section.Blocks.OfType<Section>())
            .Where(definition => definition.Tag is FootnoteDefinitionRole),
    ];

    // Emits and removes the Definitions authored after `anchor`, so each is written exactly once.
    private static List<string> TakeAnchoredTo(List<Section> pending, Block? anchor)
    {
        var due = pending.Where(definition => Role(definition).Anchor == anchor).ToList();
        due.ForEach(definition => pending.Remove(definition));
        return [.. due.Select(Emit)];
    }

    // Emits one Footnote Definition: `[^label]: ` then the note's own blocks, their continuation lines
    // indented so they stay inside the note. A blank separator line stays blank rather than becoming
    // indented whitespace, so repeated Round-Trips converge (INV-005).
    private static string Emit(Section definition)
    {
        var note = Indent(
            new FlowDocumentToMarkdownCapturer().Capture(definition.Blocks),
            FootnoteContinuationIndent);

        // An empty note — the state Insert Footnote leaves a new Footnote in until the user types it —
        // is emitted without the separating space rather than with a trailing one. It still parses back
        // as the Definition it is, so nothing is lost by not writing whitespace into the user's file.
        return note.Length == 0
            ? "[^" + Role(definition).Label + "]:"
            : "[^" + Role(definition).Label + "]: " + note;
    }

    private static FootnoteDefinitionRole Role(Section definition) => (FootnoteDefinitionRole)definition.Tag;

    // What a Footnote Definition's continuation lines are indented by, so they stay inside the note.
    private const string FootnoteContinuationIndent = "    ";

    // A Definition Description's colon and the three spaces that make it one (INV-066), and the indent
    // its continuation lines carry so they stay inside the Description.
    private const string DefinitionDescriptionMarker = ":   ";
    private const string DefinitionContinuationIndent = "    ";

    /// <summary>
    /// One top-level block's own Markdown, or <see langword="null"/> for a block that Captures to nothing.
    /// It reads nothing outside the block, which is what lets it be remembered between edits (INV-094).
    /// </summary>
    /// <param name="block">A top-level block of the Visual Document.</param>
    /// <returns>The block's Markdown, or <see langword="null"/>.</returns>
    internal static string? CaptureBlockText(Block block) => CaptureBlock(block);

    private static string? CaptureBlock(Block block) => block switch
    {
        Paragraph { Tag: HeadingRole heading } paragraph =>
            new string('#', heading.Level) + " " + CaptureInlines(paragraph.Inlines),
        Paragraph { Tag: CodeBlockRole codeRole } paragraph => CaptureCodeBlock(paragraph, codeRole),
        Paragraph { Tag: BlockSemantic.ThematicBreak } => "---",
        Paragraph paragraph => CaptureInlines(paragraph.Inlines),
        BlockUIContainer { Tag: MermaidDiagramRole diagram } => CaptureMermaidDiagram(diagram),
        WpfList list => CaptureList(list),
        Section { Tag: BlockSemantic.Quote } quote => CaptureQuote(quote),
        Section { Tag: BlockSemantic.DefinitionList } definitionList => CaptureDefinitionList(definitionList),
        WpfTable table => CaptureTable(table),
        _ => null,
    };

    // Emits canonical Markdown list syntax: "- " before each Unordered item, "N. " (incrementing
    // from the list's StartIndex) before each Ordered item. Content lines after the first are
    // indented to the marker's width so nested content stays inside the item, keeping repeated
    // Round-Trips convergent (INV-005).
    private static string CaptureList(WpfList list)
    {
        var ordered = list.MarkerStyle == TextMarkerStyle.Decimal;
        var number = list.StartIndex;

        var lines = new List<string>();
        foreach (var item in list.ListItems)
        {
            var marker = ordered ? number.ToString(CultureInfo.InvariantCulture) + ". " : "- ";
            var content = CaptureListItem(item);
            var indented = content.Replace("\n", "\n" + new string(' ', marker.Length));
            lines.Add(marker + indented);
            number++;
        }

        return string.Join("\n", lines);
    }

    private static string CaptureListItem(ListItem item)
    {
        var parts = new List<string>();
        foreach (var block in item.Blocks)
        {
            var text = CaptureBlock(block);
            if (text is not null)
            {
                parts.Add(text);
            }
        }

        return string.Join("\n", parts);
    }

    // Emits a block quote by capturing its inner blocks and prefixing every line with "> " (a blank
    // separator line becomes ">"), the canonical form Markdig re-parses to the same quote.
    private static string CaptureQuote(Section section)
    {
        var inner = new FlowDocumentToMarkdownCapturer().Capture(section.Blocks);
        var lines = inner.Split('\n');
        return string.Join("\n", lines.Select(line => line.Length == 0 ? ">" : "> " + line));
    }

    // Emits a Definition List: each Definition Term on its own line, each Definition Description behind
    // a colon and three spaces with its continuation lines indented. The canonical form is exact
    // because the syntax is unforgiving (INV-066): a colon followed by fewer than three spaces is a
    // paragraph rather than a definition list, and an Item that has a Term needs the blank line before
    // it — without one its Term is absorbed into the Description above — while a term-less one must
    // *not* have it, because a blank line there makes that Description loose and changes the render.
    private static string CaptureDefinitionList(Section definitionList)
    {
        var lines = new List<string>();
        var afterDescription = false;

        foreach (var block in definitionList.Blocks)
        {
            if (block is Section { Tag: BlockSemantic.DefinitionDescription } description)
            {
                lines.Add(DefinitionDescriptionMarker + Indent(
                    new FlowDocumentToMarkdownCapturer().Capture(description.Blocks),
                    DefinitionContinuationIndent));
                afterDescription = true;
                continue;
            }

            if (block is Paragraph term)
            {
                // A Term following a Description begins a new Item; consecutive Terms share one.
                if (afterDescription)
                {
                    lines.Add(string.Empty);
                }

                lines.Add(CaptureInlines(term.Inlines));
                afterDescription = false;
            }
        }

        return string.Join("\n", lines);
    }

    // Indents every line of `text` after the first, leaving blank separator lines blank so repeated
    // Round-Trips converge (INV-005). Shared by a Footnote Definition and a Definition Description,
    // which carry their continuation lines the same way.
    private static string Indent(string text, string indent) =>
        string.Join("\n", text.Split('\n').Select((line, index) =>
            index == 0 || line.Length == 0 ? line : indent + line));

    // Emits a fenced code block. The code text is read back from the paragraph's own inlines (Runs
    // separated by LineBreaks) so any edits to the code are captured; the language comes from the role.
    private static string CaptureCodeBlock(Paragraph paragraph, CodeBlockRole role)
    {
        var code = InlineText(paragraph.Inlines);
        return "```" + (role.Language ?? string.Empty) + "\n" + code + "\n```";
    }

    // Emits a Mermaid Diagram as its fenced ```mermaid``` block, from the source carried on the diagram
    // block's role — the block shows the rendered picture, so the source lives on the role (INV-047).
    private static string CaptureMermaidDiagram(MermaidDiagramRole diagram) =>
        "```mermaid\n" + diagram.Source + "\n```";

    // Emits a GFM pipe table: the header row, an alignment-aware delimiter row, then the body rows.
    private static string CaptureTable(WpfTable table)
    {
        var alignments = (table.Tag as TableRole)?.Alignments ?? [];
        var rows = table.RowGroups.Count > 0 ? table.RowGroups[0].Rows : null;
        if (rows is null || rows.Count == 0)
        {
            return string.Empty;
        }

        var columnCount = rows[0].Cells.Count;
        // The header row is displayed bold; that emphasis is a header convention, not authored inline
        // bold, so it is suppressed when capturing (the delimiter row already marks it as the header).
        var lines = new List<string> { CaptureRow(rows[0], suppressBold: true), DelimiterRow(alignments, columnCount) };
        for (var i = 1; i < rows.Count; i++)
        {
            lines.Add(CaptureRow(rows[i]));
        }

        return string.Join("\n", lines);
    }

    private static string CaptureRow(TableRow row, bool suppressBold = false)
    {
        var cells = row.Cells.Select(cell =>
            cell.Blocks.FirstBlock is Paragraph paragraph ? CaptureInlines(paragraph.Inlines, suppressBold) : string.Empty);
        return "| " + string.Join(" | ", cells) + " |";
    }

    private static string DelimiterRow(IReadOnlyList<ColumnAlignment> alignments, int columnCount)
    {
        var cells = new List<string>();
        for (var i = 0; i < columnCount; i++)
        {
            var alignment = i < alignments.Count ? alignments[i] : ColumnAlignment.None;
            cells.Add(alignment switch
            {
                ColumnAlignment.Left => ":---",
                ColumnAlignment.Center => ":---:",
                ColumnAlignment.Right => "---:",
                _ => "---",
            });
        }

        return "| " + string.Join(" | ", cells) + " |";
    }

}
