using Shouldly;
using UI.Scrolling;
using Xunit;

namespace UI.Tests.Scrolling;

/// <summary>
/// Tests for the <see cref="SheetWindow"/> (INV-096): the stretch of the Document Sheet the editing surface
/// covers in Page View — what the canvas shows of the Sheet, cut off where the content ends — and the canvas
/// offset that puts a given stretch of the Sheet at the top of the canvas.
/// </summary>
public sealed class SheetWindowTests
{
    private const double Band = 28;

    [Fact]
    public void For_AtTheTopOfTheCanvas_StartsAtTheSheetsTop_BelowTheBand_INV096()
    {
        SheetWindow.For(canvasOffset: 0, viewportHeight: 800, sheetBand: Band, contentHeight: 5000)
            .ShouldBe(new SheetWindow(0, 772));
    }

    [Fact]
    public void For_ScrolledIntoTheMiddle_IsTheWholeViewport_INV096()
    {
        SheetWindow.For(canvasOffset: 2028, viewportHeight: 800, sheetBand: Band, contentHeight: 5000)
            .ShouldBe(new SheetWindow(2000, 800));
    }

    [Fact]
    public void For_NearTheEndOfTheContent_StopsWhereTheContentEnds_INV096()
    {
        SheetWindow.For(canvasOffset: 4528, viewportHeight: 800, sheetBand: Band, contentHeight: 5000)
            .ShouldBe(new SheetWindow(4500, 500));
    }

    [Fact]
    public void For_ShowingOnlyTheFillerBelowTheContent_IsEmpty_AtTheContentsEnd_INV096()
    {
        SheetWindow.For(canvasOffset: 5300, viewportHeight: 800, sheetBand: Band, contentHeight: 5000)
            .ShouldBe(new SheetWindow(5000, 0));
    }

    [Fact]
    public void For_ContentShorterThanTheViewport_IsTheWholeContent_INV096()
    {
        SheetWindow.For(canvasOffset: 0, viewportHeight: 800, sheetBand: Band, contentHeight: 300)
            .ShouldBe(new SheetWindow(0, 300));
    }

    [Fact]
    public void CanvasOffsetFor_PutsThatStretchOfTheSheetAtTheTopOfTheCanvas_INV096()
    {
        var offset = SheetWindow.CanvasOffsetFor(sheetTop: 1234, sheetBand: Band);

        offset.ShouldBe(1262);
        SheetWindow.For(offset, viewportHeight: 800, sheetBand: Band, contentHeight: 5000).Top.ShouldBe(1234);
    }
}
