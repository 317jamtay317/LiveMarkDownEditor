using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using Domain;
using Infrastructure.Markdown;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.Footnotes;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdigTable = Markdig.Extensions.Tables.Table;
using MarkdigTableRow = Markdig.Extensions.Tables.TableRow;
using MarkdigTableCell = Markdig.Extensions.Tables.TableCell;
using MarkdigTableColumnAlign = Markdig.Extensions.Tables.TableColumnAlign;
using MarkdigTaskList = Markdig.Extensions.TaskLists.TaskList;
using WpfInline = System.Windows.Documents.Inline;
using WpfBlock = System.Windows.Documents.Block;

namespace UI.Wysiwyg;

/// <summary>
/// Projects a Markdown Document's source text into a Visual Document (a <see cref="FlowDocument"/>)
/// for single-pane WYSIWYG editing. Formatting is expressed as real <see cref="FlowDocument"/>
/// elements — a heading looks like a heading, bold is bold — so raw Markdown syntax is never shown.
/// </summary>
/// <remarks>
/// Parsing uses the shared <see cref="GfmPipeline"/>, the same pipeline the HTML renderer uses, so
/// the editing surface and any exported HTML agree on the GFM feature set. Each element is tagged
/// with its <see cref="InlineSemantic"/> / role so the inverse <see cref="FlowDocumentToMarkdownCapturer"/>
/// can reconstruct the original Markdown. Satisfies INV-003: the projection is a pure function of its
/// two inputs — the source text and the Base Directory a relative Image Source resolves against.
/// </remarks>
public sealed class MarkdownToFlowDocumentProjector
{
    // WPF's default Paragraph margin double-spaces the Visual Document, which reads as large gaps
    // between lines. A small, uniform block spacing looks like a real editor; a heading gets a little
    // extra room above so it stands off the preceding Section.
    private static readonly Thickness BodySpacing = new(0, 0, 0, 6);
    private static readonly Thickness HeadingSpacing = new(0, 12, 0, 4);

    /// <summary>Projects Markdown source text into a Visual Document.</summary>
    /// <param name="markdown">The Markdown source text. <see langword="null"/> is treated as empty.</param>
    /// <param name="baseDirectory">The Base Directory a relative Image Source resolves against — the
    /// folder the Editor Session's file lives in — or <see langword="null"/> for an unsaved Editor
    /// Session, whose relative Images fall back to their alt text (INV-031). It is Project's second
    /// input, not hidden state: the same text and the same Base Directory project alike (INV-003).</param>
    /// <returns>A <see cref="FlowDocument"/> presenting the formatted content.</returns>
    public FlowDocument Project(string markdown, string? baseDirectory = null)
    {
        // Projecting in one go is Progressive Projection run to the end, so the two can never differ (INV-095).
        var projection = Begin(markdown, baseDirectory);
        while (projection.ProjectNext(int.MaxValue))
        {
        }

        return projection.Document;
    }

    /// <summary>
    /// Begins a Progressive Projection of Markdown source text (INV-095): the source is parsed now, and
    /// its blocks are Projected into the returned projection's Visual Document a piece at a time. Run to
    /// the end, it gives exactly what <see cref="Project"/> gives.
    /// </summary>
    /// <param name="markdown">The Markdown source text. <see langword="null"/> is treated as empty.</param>
    /// <param name="baseDirectory">The Base Directory a relative Image Source resolves against (INV-031).</param>
    /// <returns>The projection, with nothing Projected yet.</returns>
    internal ProgressiveProjection Begin(string? markdown, string? baseDirectory = null)
    {
        var text = markdown ?? string.Empty;
        var ast = Markdig.Markdown.Parse(text, GfmPipeline.Create());

        // Where each block came from in the source, recorded on the block itself. It is what lets a
        // line-based comparison of source text — the Reload Difference behind the Change Highlight —
        // be shown against the Visual Document (INV-060).
        var lines = new SourceLineIndex(text);

        return new ProgressiveProjection(
            ast,
            block =>
            {
                var projected = ProjectBlock(block, baseDirectory);
                if (projected is not null)
                {
                    SourceLines.SetRange(projected, lines.RangeOf(block.Line, block.Span.End));
                }

                return projected;
            },
            (document, anchors) => Finish(document, ast, anchors, baseDirectory));
    }

    // What follows the last authored block: the caret's line after a trailing Block Island, the Footnote
    // Section, and the one empty paragraph a document of no blocks needs.
    private static void Finish(
        FlowDocument document, Markdig.Syntax.MarkdownDocument ast, IReadOnlyList<(int Line, WpfBlock Block)> anchors, string? baseDirectory)
    {
        // A document ending in a Block Island — a Table or a Mermaid Diagram — leaves the caret
        // nowhere to type below it, so it gets the same trailing line an inserted one does
        // (INV-055). Capture drops that empty paragraph again, so this costs the source nothing and
        // the projection stays a pure function of the text (INV-003).
        if (document.Blocks.LastBlock is Table or BlockUIContainer)
        {
            VisualDocumentTraversal.EnsureParagraphAfter(document, document.Blocks.LastBlock);
        }

        // Every Footnote Definition is gathered at the end, where a reader expects notes and where the
        // Rendered Output puts them. The Section is composed, not authored: Capture lifts the
        // Definitions out of it and writes each at its own authored position (INV-065).
        var footnotes = FootnoteProjection.Collect(ast);
        if (footnotes.Count > 0)
        {
            document.Blocks.Add(FootnoteProjection.CreateSection(
                footnotes, [.. anchors], block => ProjectBlock(block, baseDirectory)));
        }

        // Markdown holding no block at all — an empty document, or nothing but whitespace — would
        // otherwise project to a document with no block to put the caret in, leaving every
        // block-level Formatting Action with nothing to act on (INV-076). Capture trims this
        // paragraph off again as the trailing empty it is, so the Round-Trip is unchanged (INV-005).
        if (document.Blocks.Count == 0)
        {
            document.Blocks.Add(new Paragraph { Margin = BodySpacing });
        }
    }

    private static WpfBlock? ProjectBlock(Markdig.Syntax.Block block, string? baseDirectory)
    {
        switch (block)
        {
            case HeadingBlock heading:
            {
                // Styled through the same seam the Set Heading Level Formatting Action uses, so a
                // loaded Heading and a user-made one are identical to Capture (INV-018). Headings are
                // distinguished visually by size only, not FontWeight: an inherited bold weight would
                // make Capture treat every heading run as inline-bold (# **x**).
                var paragraph = new Paragraph();
                HeadingFormatting.ApplyHeading(paragraph, heading.Level);
                AppendInlines(paragraph.Inlines, heading.Inline, baseDirectory);
                return paragraph;
            }

            case ParagraphBlock paragraphBlock:
            {
                var paragraph = new Paragraph { Margin = BodySpacing };
                AppendInlines(paragraph.Inlines, paragraphBlock.Inline, baseDirectory);
                return paragraph;
            }

            case ListBlock listBlock:
                return ProjectList(listBlock, baseDirectory);

            case QuoteBlock quoteBlock:
                return ProjectQuote(quoteBlock, baseDirectory);

            case FencedCodeBlock fenced when MermaidDiagram.IsMermaidLanguage(fenced.Info):
                return MermaidDiagram.CreateDiagramBlock(ExtractCode(fenced));

            case FencedCodeBlock fenced:
                return ProjectCodeBlock(fenced, fenced.Info);

            case CodeBlock codeBlock:
                return ProjectCodeBlock(codeBlock, language: null);

            case ThematicBreakBlock:
                return ProjectThematicBreak();

            case MarkdigTable table:
                return ProjectTable(table, baseDirectory);

            case DefinitionList definitionList:
                return ProjectDefinitionList(definitionList, baseDirectory);

            default:
                return null;
        }
    }

    // A Definition List becomes a Section of flush Definition Terms and indented Definition
    // Descriptions. Its Items are not elements of their own: an Item's boundary is recoverable from
    // where a Term follows a Description, which is all Capture needs to place the blank line that
    // separates one Item from the next (INV-066). Composed through the same seam Toggle Definition List
    // uses, so a loaded Definition List and a user-made one are identical to Capture (INV-018).
    private static WpfBlock ProjectDefinitionList(DefinitionList definitionList, string? baseDirectory)
    {
        var section = new Section();
        DefinitionListFormatting.ApplyList(section);

        foreach (var child in definitionList)
        {
            if (child is not DefinitionItem item)
            {
                continue;
            }

            // A Description may span several blocks, so the Item's blocks are gathered up to the next
            // Term and composed as one Description.
            var description = new List<WpfBlock>();
            foreach (var itemChild in item)
            {
                if (itemChild is DefinitionTerm term)
                {
                    AddDescription(section, description);
                    var paragraph = new Paragraph();
                    DefinitionListFormatting.ApplyTerm(paragraph);
                    AppendInlines(paragraph.Inlines, term.Inline, baseDirectory);
                    section.Blocks.Add(paragraph);
                    continue;
                }

                if (ProjectBlock(itemChild, baseDirectory) is { } projected)
                {
                    description.Add(projected);
                }
            }

            // An Item with a Term and no Description keeps an empty one. That is the shape Toggle
            // Definition List leaves behind until the user types the Description — and the shape a
            // colon alone on a line parses to — so losing it would quietly turn the list back into a
            // paragraph on the next Round-Trip (INV-066).
            if (description.Count == 0 && item.Any(child => child is DefinitionTerm))
            {
                section.Blocks.Add(DefinitionListFormatting.CreateDescription([]));
            }

            AddDescription(section, description);
        }

        if (section.Blocks.Count == 0)
        {
            section.Blocks.Add(new Paragraph());
        }

        return section;

        static void AddDescription(Section section, List<WpfBlock> blocks)
        {
            if (blocks.Count > 0)
            {
                section.Blocks.Add(DefinitionListFormatting.CreateDescription(blocks));
                blocks.Clear();
            }
        }
    }

    // A Markdown List becomes a WPF List whose marker mirrors the source: a bullet (Disc) for an
    // Unordered List, incrementing numbers (Decimal) for an Ordered List, starting at the source's
    // own start number. Each List Item's own blocks are projected in turn, so an item's paragraph —
    // and any nested List — is shown rather than dropped. The one shared List composition, also used
    // by the List Formatting Actions, so Capture treats both identically (INV-018).
    private static WpfBlock ProjectList(ListBlock listBlock, string? baseDirectory)
    {
        var list = new List();
        ListFormatting.ApplyList(list, listBlock.IsOrdered);

        if (listBlock.IsOrdered && int.TryParse(listBlock.OrderedStart, out var start))
        {
            list.StartIndex = start;
        }

        foreach (var child in listBlock)
        {
            if (child is not ListItemBlock itemBlock)
            {
                continue;
            }

            var listItem = new ListItem();
            foreach (var itemChild in itemBlock)
            {
                var projected = ProjectBlock(itemChild, baseDirectory);
                if (projected is not null)
                {
                    listItem.Blocks.Add(projected);
                }
            }

            // A ListItem must hold at least one block to be a valid FlowDocument element.
            if (listItem.Blocks.Count == 0)
            {
                listItem.Blocks.Add(new Paragraph());
            }

            list.ListItems.Add(listItem);
        }

        // A Task List's checkboxes stand in for its bullets, the same rule the List Formatting
        // Actions apply, so a loaded Task List and a user-built one look identical (INV-023).
        ListFormatting.RefreshTaskMarkerStyle(list);
        return list;
    }

    // A block quote becomes a Section with a left rule and muted text, holding the projected child
    // blocks. Composed through the same seam the Toggle Block Quote Formatting Action uses, so a
    // loaded Block Quote and a user-made one are identical to Capture (INV-018); its
    // BlockSemantic.Quote tag lets Capture re-emit the "> " prefix.
    private static WpfBlock ProjectQuote(QuoteBlock quoteBlock, string? baseDirectory)
    {
        var section = new Section();
        QuoteFormatting.ApplyQuote(section);

        foreach (var child in quoteBlock)
        {
            var projected = ProjectBlock(child, baseDirectory);
            if (projected is not null)
            {
                section.Blocks.Add(projected);
            }
        }

        if (section.Blocks.Count == 0)
        {
            section.Blocks.Add(new Paragraph());
        }

        return section;
    }

    // A code block becomes a monospace paragraph whose inline content is the code text (one Run per
    // line, separated by LineBreaks). The CodeBlockRole tag carries the fence language so Capture can
    // re-emit a fenced block; the code itself is read back from the paragraph's inlines, so edits to
    // the code survive a Round-Trip. Its shaded panel is Code Shading, drawn by the CodeShadingAdorner
    // overlay rather than a Background here, so a theme recolor never re-formats the code (INV-017).
    // The formatting itself is shared with the Toggle Code Formatting Action (INV-018).
    private static WpfBlock ProjectCodeBlock(LeafBlock codeBlock, string? language)
    {
        var paragraph = new Paragraph();
        CodeFormatting.ApplyCodeBlock(paragraph, string.IsNullOrEmpty(language) ? null : language);

        var lines = ExtractCode(codeBlock).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            paragraph.Inlines.Add(new Run(lines[i]));
            if (i < lines.Length - 1)
            {
                paragraph.Inlines.Add(new LineBreak());
            }
        }

        return paragraph;
    }

    private static string ExtractCode(LeafBlock codeBlock)
    {
        var lines = codeBlock.Lines;
        var slices = new List<string>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            slices.Add(lines.Lines[i].Slice.ToString());
        }

        return string.Join("\n", slices);
    }

    // A thematic break becomes an empty paragraph drawn as a horizontal rule (a bottom border). The
    // BlockSemantic.ThematicBreak tag lets Capture re-emit "---".
    private static WpfBlock ProjectThematicBreak()
    {
        var paragraph = new Paragraph
        {
            Tag = BlockSemantic.ThematicBreak,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 6, 0, 6),
            BorderBrush = DocumentInk.Rule, // never a palette brush: recoloring a border re-formats (INV-098)
        };
        paragraph.Inlines.Add(new Run(string.Empty));
        return paragraph;
    }

    // A GFM pipe table becomes a WPF Table. The TableRole tag records each column's alignment so
    // Capture can reproduce the delimiter row; the first (header) row is emboldened.
    private static WpfBlock ProjectTable(MarkdigTable table, string? baseDirectory)
    {
        var alignments = table.ColumnDefinitions
            .Select(column => MapAlignment(column.Alignment))
            .ToList();

        var wpfTable = new Table
        {
            Tag = new TableRole(alignments),
            CellSpacing = 0,
            Margin = BodySpacing,
        };
        for (var i = 0; i < alignments.Count; i++)
        {
            wpfTable.Columns.Add(new TableColumn());
        }

        var group = new TableRowGroup();
        foreach (var child in table)
        {
            if (child is not MarkdigTableRow row)
            {
                continue;
            }

            var wpfRow = new TableRow();
            foreach (var cellChild in row)
            {
                if (cellChild is not MarkdigTableCell cell)
                {
                    continue;
                }

                var paragraph = new Paragraph { Margin = new Thickness(0) };
                foreach (var cellBlock in cell)
                {
                    if (cellBlock is ParagraphBlock cellParagraph)
                    {
                        AppendInlines(paragraph.Inlines, cellParagraph.Inline, baseDirectory);
                    }
                }

                // The one shared cell composition, also applied by the Table Formatting Actions, so
                // Capture treats a user-built Table like a loaded one (INV-018).
                wpfRow.Cells.Add(TableEditing.WrapCell(paragraph, row.IsHeader));
            }

            group.Rows.Add(wpfRow);
        }

        wpfTable.RowGroups.Add(group);

        // Every other Body Row takes Row Banding's shade so a wide row can be followed across. It is
        // presentation only — the same seam the Table Formatting Actions re-band through, and nothing
        // Capture reads (INV-068).
        TableEditing.RefreshRowBanding(wpfTable);
        return wpfTable;
    }

    private static ColumnAlignment MapAlignment(MarkdigTableColumnAlign? alignment) => alignment switch
    {
        MarkdigTableColumnAlign.Left => ColumnAlignment.Left,
        MarkdigTableColumnAlign.Center => ColumnAlignment.Center,
        MarkdigTableColumnAlign.Right => ColumnAlignment.Right,
        _ => ColumnAlignment.None,
    };

    private static void AppendInlines(InlineCollection target, ContainerInline? container, string? baseDirectory)
    {
        if (container is null)
        {
            return;
        }

        var afterTaskMarker = false;
        foreach (var inline in container)
        {
            var projected = ProjectInline(inline, baseDirectory);
            if (projected is null)
            {
                continue;
            }

            // A Task Marker owns the space separating its checkbox from the item's text, and Capture
            // re-emits it from the marker ("[ ] "). The source carries that separator on the text as
            // well ("- [ ] todo" leaves the literal " todo"), so it is dropped here rather than shown
            // twice.
            if (afterTaskMarker && projected is Run { Tag: null } run && run.Text.StartsWith(' '))
            {
                run.Text = run.Text[1..];
            }

            target.Add(projected);
            afterTaskMarker = projected is Run { Tag: TaskMarkerRole };
        }
    }

    private static WpfInline? ProjectInline(Markdig.Syntax.Inlines.Inline inline, string? baseDirectory)
    {
        switch (inline)
        {
            case LiteralInline literal:
                return new Run(literal.Content.ToString());

            case CodeInline code:
            {
                // The one shared Code Span formatting, also applied by the Toggle Code Formatting
                // Action, so Capture and the CodeShadingScanner treat both identically (INV-017/018).
                var run = new Run(code.Content);
                CodeFormatting.ApplyCodeSpan(run);
                return run;
            }

            case EmphasisInline emphasis:
                return ProjectEmphasis(emphasis, baseDirectory);

            case MarkdigTaskList task:
                // The one shared Task Marker composition, also used by the List Formatting Actions
                // and Toggle Task Marker, so Capture treats all three identically (INV-018/024).
                return TaskMarkerEditing.CreateMarker(task.Checked);

            // A Video wears the Image's syntax, so it is the Media Source that tells them apart — and it
            // is asked before the Image case, because every Video would otherwise match it (INV-069).
            case LinkInline { IsImage: true } video when VideoSource.IsVideo(video.Url):
                return ProjectVideo(video, baseDirectory);

            case LinkInline { IsImage: true } image:
                return ProjectImage(image, baseDirectory);

            case LinkInline link:
                return ProjectLink(link, baseDirectory);

            case AutolinkInline autolink:
                // A bare URL re-autolinks when rendered, so a plain Run round-trips to the same link.
                return new Run(autolink.Url);

            // The back-reference the parser appends to a Footnote Definition's last block belongs to
            // the Rendered Output, not to the document — it is never shown and never captured (INV-065).
            case FootnoteLink { IsBackLink: true }:
                return null;

            case FootnoteLink reference:
                return FootnoteProjection.CreateReference(
                    FootnoteProjection.LabelOf(reference.Footnote.Label), reference.Footnote.Order);

            case LineBreakInline lineBreak:
                return new LineBreak { Tag = lineBreak.IsHard ? InlineSemantic.HardBreak : null };

            default:
                return null;
        }
    }

    // Composed through the same seams the Insert Link / Insert Image Formatting Actions use, so a
    // loaded Link or Image and a user-inserted one are identical to Capture (INV-018).
    private static WpfInline ProjectLink(LinkInline link, string? baseDirectory)
    {
        var hyperlink = new Hyperlink();
        AppendInlines(hyperlink.Inlines, link, baseDirectory);
        LinkFormatting.ApplyLink(hyperlink, link.Url ?? string.Empty, link.Title);
        return hyperlink;
    }

    // Shown as the picture its Image Source names, or as its alt text when that picture cannot be
    // shown — composed through the same seam Insert Image uses, so Capture treats a loaded Image and
    // a user-inserted one alike (INV-018/031).
    private static WpfInline ProjectImage(LinkInline image, string? baseDirectory) =>
        ImageFormatting.CreateImage(image.Url ?? string.Empty, ExtractText(image), image.Title, baseDirectory);

    // Shown as a Video Player for the video its Media Source names, or as its alt text when that video
    // cannot be played — composed through the same seam Insert Video uses, so Capture treats a loaded
    // Video and a user-inserted one alike (INV-018/069). It is paused: a document does not play at its
    // reader.
    private static WpfInline ProjectVideo(LinkInline video, string? baseDirectory) =>
        VideoFormatting.CreateVideo(video.Url ?? string.Empty, ExtractText(video), video.Title, baseDirectory);

    private static string ExtractText(ContainerInline container)
    {
        var builder = new StringBuilder();
        foreach (var child in container)
        {
            switch (child)
            {
                case LiteralInline literal:
                    builder.Append(literal.Content.ToString());
                    break;
                case ContainerInline nested:
                    builder.Append(ExtractText(nested));
                    break;
            }
        }

        return builder.ToString();
    }

    private static WpfInline ProjectEmphasis(EmphasisInline emphasis, string? baseDirectory)
    {
        Span span = emphasis.DelimiterChar switch
        {
            // Struck through by the same seam the Toggle Strikethrough Formatting Action uses, so a
            // loaded Strikethrough and a user-struck one are identical to Capture — and the action
            // can remove either alike (INV-029).
            '~' => Struck(),
            _ when emphasis.DelimiterCount == 2 => new Bold(),
            _ => new Italic(),
        };

        AppendInlines(span.Inlines, emphasis, baseDirectory);
        return span;

        static Span Struck()
        {
            var span = new Span();
            StrikethroughFormatting.ApplyStrikethrough(span);
            return span;
        }
    }

}
