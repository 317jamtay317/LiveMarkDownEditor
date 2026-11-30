using Shouldly;
using UI.Controls;
using Xunit;

namespace UI.Tests.Controls;

/// <summary>
/// Tests for <see cref="LineNumberColumn"/>: the Editor Gutter's Line Number column is always wide enough
/// for the widest Line Number it shows, and it grows rather than jittering as the user scrolls past a
/// power of ten.
/// </summary>
public sealed class LineNumberColumnTests
{
    [Fact]
    public void Width_Initially_IsTheMinimum()
    {
        new LineNumberColumn(minimumWidth: 28d).Width.ShouldBe(28d);
    }

    [Fact]
    public void Fit_ANumberNarrowerThanTheColumn_ChangesNothing()
    {
        var column = new LineNumberColumn(minimumWidth: 28d);

        column.Fit(numberWidth: 16d).ShouldBeFalse();

        column.Width.ShouldBe(28d);
    }

    [Fact]
    public void Fit_ANumberWiderThanTheColumn_WidensItToHoldTheNumberAndItsInset()
    {
        var column = new LineNumberColumn(minimumWidth: 28d);

        // Line 2921 in the editor's font is 32.3 wide: the old fixed 28 cut its first digit off.
        column.Fit(numberWidth: 32.3d).ShouldBeTrue();

        column.Width.ShouldBe(32.3d + LineNumberColumn.Inset);
    }

    [Fact]
    public void Fit_ANarrowerNumberAfterAWideOne_KeepsTheWiderColumn()
    {
        var column = new LineNumberColumn(minimumWidth: 28d);
        column.Fit(numberWidth: 40d);

        // Scrolling back above line 1000 does not shrink the column, so the Sheet does not shift.
        column.Fit(numberWidth: 16d).ShouldBeFalse();

        column.Width.ShouldBe(40d + LineNumberColumn.Inset);
    }

    [Fact]
    public void Reset_ReturnsToTheMinimum()
    {
        var column = new LineNumberColumn(minimumWidth: 28d);
        column.Fit(numberWidth: 40d);

        column.Reset();

        column.Width.ShouldBe(28d);
    }
}
