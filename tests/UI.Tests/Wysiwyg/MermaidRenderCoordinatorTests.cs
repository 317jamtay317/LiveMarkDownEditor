using System.Windows.Documents;
using Shouldly;
using UI.Controls;
using UI.Tests.TestDoubles;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Wysiwyg;

/// <summary>
/// Tests for how the <see cref="MermaidRenderCoordinator"/> renders a Mermaid Diagram as it nears the
/// Viewport (INV-047): a diagram far away waits with its source fallback, nearing it renders it once, and
/// a picture already rendered in the theme fills at once wherever the diagram is.
/// </summary>
public sealed class MermaidRenderCoordinatorTests
{
    [Fact]
    public void RenderAll_RendersOnlyTheDiagramsNearTheViewport_INV047()
    {
        StaThread.Run(() =>
        {
            var (document, near, far) = TwoDiagrams();
            var renderer = new FakeMermaidImageRenderer();

            new MermaidRenderCoordinator().RenderAll(document, renderer, dark: false, view => view == near);

            renderer.Calls.Select(call => call.Source).ShouldBe(["graph TD; A-->B"]);
            near.Rendered.ShouldNotBeNull();
            far.Rendered.ShouldBeNull();
        });
    }

    [Fact]
    public void RenderNear_RendersAWaitingDiagram_OnceItNearsTheViewport_INV047()
    {
        StaThread.Run(() =>
        {
            var (document, near, far) = TwoDiagrams();
            var renderer = new FakeMermaidImageRenderer();
            var coordinator = new MermaidRenderCoordinator();
            coordinator.RenderAll(document, renderer, dark: false, view => view == near);

            coordinator.RenderNear(_ => true);
            coordinator.RenderNear(_ => true);

            renderer.Calls.Select(call => call.Source).ShouldBe(["graph TD; A-->B", "graph TD; C-->D"]);
            far.Rendered.ShouldNotBeNull();
        });
    }

    [Fact]
    public void RenderAll_ACachedPicture_FillsAFarDiagramAtOnce_INV047()
    {
        StaThread.Run(() =>
        {
            var coordinator = new MermaidRenderCoordinator();
            var renderer = new FakeMermaidImageRenderer();
            var (first, _, _) = TwoDiagrams();
            coordinator.RenderAll(first, renderer, dark: false, _ => true);
            renderer.Calls.Clear();

            var (second, near, far) = TwoDiagrams();
            coordinator.RenderAll(second, renderer, dark: false, _ => false);

            renderer.Calls.ShouldBeEmpty();
            near.Rendered.ShouldNotBeNull();
            far.Rendered.ShouldNotBeNull();
        });
    }

    [Fact]
    public void RenderAll_WithoutAPlaceToMeasure_RendersEveryDiagram_INV047()
    {
        StaThread.Run(() =>
        {
            var (document, _, _) = TwoDiagrams();
            var renderer = new FakeMermaidImageRenderer();

            new MermaidRenderCoordinator().RenderAll(document, renderer, dark: false);

            renderer.Calls.Count.ShouldBe(2);
        });
    }

    private static (FlowDocument Document, MermaidDiagramView Near, MermaidDiagramView Far) TwoDiagrams()
    {
        var document = new MarkdownToFlowDocumentProjector().Project(
            "```mermaid\ngraph TD; A-->B\n```\n\ntext\n\n```mermaid\ngraph TD; C-->D\n```");
        var views = document.Blocks.OfType<BlockUIContainer>().Select(block => (MermaidDiagramView)block.Child).ToList();
        return (document, views[0], views[1]);
    }
}
