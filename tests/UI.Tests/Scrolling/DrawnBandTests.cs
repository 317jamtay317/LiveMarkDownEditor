using Shouldly;
using UI.Scrolling;
using Xunit;

namespace UI.Tests.Scrolling;

/// <summary>
/// Tests for the <see cref="DrawnBand"/> an overlay draws on a surface an outer view scrolls (INV-074):
/// the Viewport, found in the surface's own coordinates, widened by one Viewport above and below and held
/// to the surface; and whether a later Viewport is still inside what was drawn.
/// </summary>
public sealed class DrawnBandTests
{
    [Fact]
    public void Visible_ASurfaceScrolledPartWay_IsTheStretchTheViewportShows_INV074()
    {
        // The surface's top sits 1000 above the Viewport's top, so the Viewport shows 1000..1600 of it.
        var visible = DrawnBand.Visible(surfaceTop: -1000, surfaceHeight: 50_000, viewportHeight: 600);

        visible.ShouldBe(new DrawnBand(1000, 1600));
    }

    [Fact]
    public void Visible_ASurfaceShorterThanTheViewport_IsTheWholeSurface_INV074()
    {
        DrawnBand.Visible(surfaceTop: 40, surfaceHeight: 300, viewportHeight: 600).ShouldBe(new DrawnBand(0, 300));
    }

    [Fact]
    public void Visible_ASurfaceScrolledOutOfView_IsEmpty_INV074()
    {
        DrawnBand.Visible(surfaceTop: -5000, surfaceHeight: 1000, viewportHeight: 600).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void ToDraw_WidensTheViewportByOneViewportEachWay_HeldToTheSurface_INV074()
    {
        new DrawnBand(1000, 1600).ToDraw(surfaceHeight: 50_000).ShouldBe(new DrawnBand(400, 2200));
        new DrawnBand(100, 700).ToDraw(surfaceHeight: 1000).ShouldBe(new DrawnBand(0, 1000));
    }

    [Theory]
    [InlineData(1000, 1600, true)]
    [InlineData(400, 1000, true)]
    [InlineData(1600, 2200, true)]
    [InlineData(300, 900, false)]
    [InlineData(1700, 2300, false)]
    public void Covers_SaysWhetherAViewportIsInsideWhatWasDrawn_INV074(double top, double bottom, bool covered)
    {
        new DrawnBand(400, 2200).Covers(new DrawnBand(top, bottom)).ShouldBe(covered);
    }

    [Fact]
    public void Covers_AnEmptyViewport_IsAlwaysCovered_INV074()
    {
        new DrawnBand(400, 2200).Covers(new DrawnBand(0, 0)).ShouldBeTrue();
    }
}
