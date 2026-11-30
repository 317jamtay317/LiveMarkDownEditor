using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Shouldly;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Wysiwyg;

/// <summary>
/// Tests for <see cref="DocumentInk"/>: the fixed, translucent colors the Visual Document draws its rules
/// and Row Banding in, so a theme change never re-formats it (INV-098).
/// </summary>
public sealed class DocumentInkTests
{
    private static readonly Color LightPaper = Color.FromRgb(0xFF, 0xFF, 0xFF);
    private static readonly Color DarkPaper = Color.FromRgb(0x1E, 0x1E, 0x22);

    private static readonly MarkdownToFlowDocumentProjector Projector = new();

    [Fact]
    public void Inks_AreFrozen_SoNoThemeChangeCanReachThem_INV098()
    {
        StaThread.Run(() =>
        {
            DocumentInk.Rule.IsFrozen.ShouldBeTrue();
            DocumentInk.RowBand.IsFrozen.ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData(true, 0xE2, 0xE4, 0xE8)]  // the light palette's BorderBrush over its paper
    [InlineData(false, 0x2E, 0x2E, 0x34)] // the dark palette's BorderBrush over its paper
    public void Rule_OverEachPalettesPaper_ReadsAsThatPalettesBorder_INV098(bool light, byte r, byte g, byte b)
    {
        StaThread.Run(() =>
        {
            var seen = Over(DocumentInk.Rule.Color, light ? LightPaper : DarkPaper);

            ShouldBeClose(seen, Color.FromRgb(r, g, b));
        });
    }

    [Theory]
    [InlineData(true, 0xF0)]  // the light palette's #0F000000 band over white
    [InlineData(false, 0x2F)] // the dark palette's #14FFFFFF band over its paper
    public void RowBand_OverEachPalettesPaper_ReadsAsThatPalettesBand_INV098(bool light, byte gray)
    {
        StaThread.Run(() =>
        {
            var paper = light ? LightPaper : DarkPaper;
            var seen = Over(DocumentInk.RowBand.Color, paper);
            var expected = light
                ? Color.FromRgb(gray, gray, gray)
                : Color.FromRgb(gray, gray, (byte)(gray + (paper.B - paper.R)));

            ShouldBeClose(seen, expected);
        });
    }

    [Fact]
    public void Project_EveryBorderAndBackground_IsDocumentInk_INV098()
    {
        StaThread.Run(() =>
        {
            var document = Projector.Project(
                "> quoted\n\n---\n\n| a | b |\n|---|---|\n| 1 | 2 |\n| 3 | 4 |\n| 5 | 6 |\n\n" +
                "text[^1]\n\n[^1]: the note");

            var inked = 0;
            foreach (var element in Descendants(document))
            {
                foreach (var property in new[] { Block.BorderBrushProperty, TextElement.BackgroundProperty })
                {
                    var value = element.ReadLocalValue(property);
                    if (value == DependencyProperty.UnsetValue)
                    {
                        continue;
                    }

                    // A palette reference would follow the theme, and recoloring a border or a
                    // background re-formats every element holding it.
                    value.ShouldBeAssignableTo<Brush>($"{element.GetType().Name}.{property.Name}");
                    ((Brush)value).IsFrozen.ShouldBeTrue($"{element.GetType().Name}.{property.Name}");
                    inked++;
                }
            }

            // The quote's rule, the thematic break, every cell's border, a banded row, the footnotes' divider.
            inked.ShouldBeGreaterThan(10);
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static Color Over(Color ink, Color paper)
    {
        var alpha = ink.A / 255d;
        byte Blend(byte top, byte bottom) => (byte)Math.Round((top * alpha) + (bottom * (1 - alpha)));
        return Color.FromRgb(Blend(ink.R, paper.R), Blend(ink.G, paper.G), Blend(ink.B, paper.B));
    }

    // Within a few levels per channel: indistinguishable on screen.
    private static void ShouldBeClose(Color actual, Color expected)
    {
        Math.Abs(actual.R - expected.R).ShouldBeLessThanOrEqualTo(4, $"R of {actual} vs {expected}");
        Math.Abs(actual.G - expected.G).ShouldBeLessThanOrEqualTo(4, $"G of {actual} vs {expected}");
        Math.Abs(actual.B - expected.B).ShouldBeLessThanOrEqualTo(4, $"B of {actual} vs {expected}");
    }
}
