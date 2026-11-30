using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using WpfList = System.Windows.Documents.List;
using WpfTable = System.Windows.Documents.Table;

namespace UI.Wysiwyg;

/// <summary>
/// The inline half of Capture: a block's Inlines — runs, emphasis, code, links, images, videos and
/// breaks — written back as canonical Markdown (INV-004, INV-005).
/// </summary>
public sealed partial class FlowDocumentToMarkdownCapturer
{
    private readonly record struct Segment(
        string Text, bool Bold, bool Italic, bool Strike, bool Code, bool IsBreak, bool Verbatim)
    {
        public bool SameFormatting(Segment other) =>
            !IsBreak && !other.IsBreak && !Verbatim && !other.Verbatim &&
            Bold == other.Bold && Italic == other.Italic && Strike == other.Strike && Code == other.Code;
    }

    private static string CaptureInlines(InlineCollection inlines, bool suppressBold = false)
    {
        var segments = new List<Segment>();
        foreach (var inline in inlines)
        {
            Flatten(inline, segments);
        }

        if (suppressBold)
        {
            segments = segments
                .Select(segment => segment.Verbatim || segment.IsBreak ? segment : segment with { Bold = false })
                .ToList();
        }

        var merged = Merge(segments);

        var builder = new StringBuilder();
        foreach (var segment in merged)
        {
            builder.Append(Emit(segment));
        }

        return builder.ToString();
    }

    private static void Flatten(Inline inline, List<Segment> segments)
    {
        switch (inline)
        {
            // An Image, whichever way it is being shown: as its picture (an InlineUIContainer) or as
            // its alt text (a Run). Both carry the same ImageRole, so both re-emit the Image Source
            // their author wrote rather than the absolute path it resolved to (INV-031).
            case InlineUIContainer { Tag: ImageRole picture }:
                segments.Add(Verbatim(EmitImage(picture)));
                break;

            case Run { Tag: ImageRole image }:
                segments.Add(Verbatim(EmitImage(image)));
                break;

            // A Video, whichever way it is being shown: as its Video Player (an InlineUIContainer) or as
            // its alt text (a Run). It re-emits the Image syntax it was authored with, and the Media
            // Source its author wrote — whether it is playing, paused, or half-scrubbed, because none of
            // that is content (INV-069).
            case InlineUIContainer { Tag: VideoRole playing }:
                segments.Add(Verbatim(EmitVideo(playing)));
                break;

            case Run { Tag: VideoRole video }:
                segments.Add(Verbatim(EmitVideo(video)));
                break;

            // A Footnote Reference shows a Footnote Number but is captured from its Footnote Label, so a
            // Footnote is never renumbered into the user's document (INV-065). The number is the Run's
            // whole text; anything the user typed against it is their content, and is kept.
            case Run { Tag: FootnoteReferenceRole reference } cited:
                segments.Add(Verbatim("[^" + reference.Label + "]"));
                AddTyped(TextBeyondDigits(cited.Text), segments);
                break;

            // A Footnote Definition's Footnote Number is presentation: it emits nothing at all, so the
            // number can never reach the Markdown Document (INV-065).
            case Run { Tag: FootnoteNumberRole } numbered:
                AddTyped(TextBeyondMarker(numbered.Text), segments);
                break;

            case Run { Tag: TaskMarkerRole task } marker:
            {
                // The marker owns the separator (the Projector strips the one the source carried on
                // the following text), so it emits its own trailing space: "- [ ] todo".
                segments.Add(Verbatim(task.Checked ? "[x] " : "[ ] "));

                // A Task Marker's Run is ordinary editable text, and the caret legitimately sits
                // inside it — a new task item's marker is its only inline, so WPF normalises the
                // caret into it and the first thing typed lands there. That text is the item's
                // content, not the marker, and emitting the marker from its role alone would drop
                // it silently: it would show on screen and never reach the Markdown.
                var typed = TextBeyondGlyph(marker.Text);
                if (typed.Length > 0)
                {
                    segments.Add(new Segment(typed, false, false, false, false, false, Verbatim: false));
                }

                break;
            }

            case Run run when run.Text.Length > 0:
                segments.Add(new Segment(
                    run.Text,
                    Bold: run.FontWeight.ToOpenTypeWeight() >= FontWeights.Bold.ToOpenTypeWeight(),
                    Italic: run.FontStyle == FontStyles.Italic,
                    Strike: HasStrikethrough(run),
                    Code: HasRole(run, InlineSemantic.Code),
                    IsBreak: false,
                    Verbatim: false));
                break;

            case Hyperlink link:
                segments.Add(Verbatim(EmitLink(link)));
                break;

            case LineBreak lineBreak:
                var hard = lineBreak.Tag is InlineSemantic.HardBreak;
                segments.Add(new Segment(hard ? "\\\n" : "\n", false, false, false, false, IsBreak: true, Verbatim: false));
                break;

            case Span span:
                foreach (var child in span.Inlines)
                {
                    Flatten(child, segments);
                }

                break;
        }
    }

    private static Segment Verbatim(string text) => new(text, false, false, false, false, false, Verbatim: true);

    // Text a user typed into a presentation-only Run — a Footnote Reference's or Footnote Number's — is
    // their content, and is captured as ordinary prose rather than swallowed by the marker.
    private static void AddTyped(string typed, List<Segment> segments)
    {
        if (typed.Length > 0)
        {
            segments.Add(new Segment(typed, false, false, false, false, false, Verbatim: false));
        }
    }

    // Whatever a Footnote Reference's Run holds beyond the Footnote Number it shows.
    private static string TextBeyondDigits(string text) => text.TrimStart(Digits);

    // Whatever a Footnote Definition's marker Run holds beyond the "N. " it shows.
    private static string TextBeyondMarker(string text)
    {
        var rest = text.TrimStart(Digits);
        rest = rest.StartsWith('.') ? rest[1..] : rest;
        return rest.StartsWith(' ') ? rest[1..] : rest;
    }

    private static readonly char[] Digits = ['0', '1', '2', '3', '4', '5', '6', '7', '8', '9'];

    // Whatever a Task Marker's Run holds beyond its checkbox glyph and the single space that
    // separates it from the item's text — that is, text the user typed into the marker's Run.
    private static string TextBeyondGlyph(string markerText)
    {
        var rest = markerText.Length > 0 && markerText[0] is TaskMarkerEditing.UncheckedGlyphChar
            or TaskMarkerEditing.CheckedGlyphChar
            ? markerText[1..]
            : markerText;

        return rest.StartsWith(' ') ? rest[1..] : rest;
    }

    private static string EmitLink(Hyperlink link)
    {
        var inner = CaptureInlines(link.Inlines);
        var role = link.Tag as LinkRole;
        var url = role?.Url ?? link.NavigateUri?.ToString() ?? string.Empty;
        return "[" + inner + "](" + url + TitleSuffix(role?.Title) + ")";
    }

    private static string EmitImage(ImageRole image) =>
        "![" + image.Alt + "](" + image.Url + TitleSuffix(image.Title) + ")";

    // A Video is written with the Image's own syntax, so it is emitted with it (INV-069).
    private static string EmitVideo(VideoRole video) =>
        "![" + video.Alt + "](" + video.Url + TitleSuffix(video.Title) + ")";

    private static string TitleSuffix(string? title) =>
        string.IsNullOrEmpty(title) ? string.Empty : " \"" + title + "\"";

    private static List<Segment> Merge(List<Segment> segments)
    {
        var merged = new List<Segment>();
        foreach (var segment in segments)
        {
            if (merged.Count > 0 && merged[^1].SameFormatting(segment))
            {
                merged[^1] = merged[^1] with { Text = merged[^1].Text + segment.Text };
            }
            else
            {
                merged.Add(segment);
            }
        }

        return merged;
    }

    private static string Emit(Segment segment)
    {
        if (segment.Verbatim || segment.IsBreak)
        {
            return segment.Text;
        }

        if (segment.Code)
        {
            // Unlike emphasis, a Code Span can legitimately be nothing but whitespace, so a blank one
            // keeps the backticks it came in with rather than dissolving into a bare space.
            return Hug(segment.Text, "`", "`", whenBlank: "`" + segment.Text + "`");
        }

        var prefix = (segment.Strike ? "~~" : string.Empty)
            + (segment.Bold ? "**" : string.Empty)
            + (segment.Italic ? "*" : string.Empty);
        var suffix = (segment.Italic ? "*" : string.Empty)
            + (segment.Bold ? "**" : string.Empty)
            + (segment.Strike ? "~~" : string.Empty);

        // Whitespace alone carries no emphasis, and `~~ ~~` would be nonsense.
        return prefix.Length == 0 ? segment.Text : Hug(segment.Text, prefix, suffix, whenBlank: segment.Text);
    }

    // A delimiter must hug its text: `**bold **` and `~~struck ~~` do not close in Markdown, because a
    // closing delimiter preceded by whitespace is not right-flanking, and `` `fast `now `` shades the
    // separator as code and leaves the next word butted against it. A user selecting a word by
    // double-click or Ctrl+Shift+Right takes its trailing space with it, so the surrounding whitespace
    // is hoisted outside the delimiters rather than emitted inside them — otherwise the Markdown would
    // say "literal tildes" where the Visual Document says "struck through" (INV-018).
    private static string Hug(string text, string prefix, string suffix, string whenBlank)
    {
        var core = text.AsSpan().Trim(WhitespaceChars);
        if (core.Length == 0)
        {
            return whenBlank;
        }

        var leadingLength = text.Length - text.AsSpan().TrimStart(WhitespaceChars).Length;
        return text[..leadingLength] + prefix + core.ToString() + suffix + text[(leadingLength + core.Length)..];
    }

    // The whitespace a delimiter must not sit against. Newlines included: a segment can
    // span a soft line break, and a delimiter left against one closes no better than against a space.
    private static readonly char[] WhitespaceChars = [' ', '\t', '\r', '\n'];

    private static string InlineText(InlineCollection inlines)
    {
        var builder = new StringBuilder();
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run run:
                    builder.Append(run.Text);
                    break;
                case LineBreak:
                    builder.Append('\n');
                    break;
            }
        }

        return builder.ToString();
    }

    private static bool HasStrikethrough(Inline inline)
    {
        for (DependencyObject? node = inline; node is TextElement element; node = element.Parent)
        {
            if (element is Inline { TextDecorations.Count: > 0 } styled
                && styled.TextDecorations.Any(decoration => decoration.Location == TextDecorationLocation.Strikethrough))
            {
                return true;
            }

            if (element.Tag is InlineSemantic.Strikethrough)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasRole(Inline inline, InlineSemantic role)
    {
        for (DependencyObject? node = inline; node is TextElement element; node = element.Parent)
        {
            if (element.Tag is InlineSemantic tag && tag == role)
            {
                return true;
            }
        }

        return false;
    }
}
