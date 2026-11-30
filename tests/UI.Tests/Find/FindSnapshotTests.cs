using System.Diagnostics;
using System.Text;
using Shouldly;
using UI.Find;
using UI.Tests.Wysiwyg;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Find;

/// <summary>
/// Tests for <see cref="FindSnapshot"/>: the Visual Document's text read once, searched again for each
/// query, with every Match resolved in one forward pass (INV-097).
/// </summary>
public sealed class FindSnapshotTests
{
    private static readonly MarkdownToFlowDocumentProjector Projector = new();

    [Fact]
    public void Scan_SameSnapshotDifferentQueries_FindsEachQuerysMatches_INV097()
    {
        StaThread.Run(() =>
        {
            var snapshot = FindSnapshot.Of(Projector.Project("alpha beta alpha gamma"));

            snapshot.Scan("alpha").Count.ShouldBe(2);
            snapshot.Scan("gamma").Count.ShouldBe(1);
            snapshot.Scan("delta").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Describes_TheDocumentItWasReadFrom_INV097()
    {
        StaThread.Run(() =>
        {
            var document = Projector.Project("alpha");
            var snapshot = FindSnapshot.Of(document);

            snapshot.Describes(document).ShouldBeTrue();
            snapshot.Describes(Projector.Project("alpha")).ShouldBeFalse();
        });
    }

    [Fact]
    public void Scan_MatchesEndingAndStartingAtRunBoundaries_ResolveExactly_INV097()
    {
        StaThread.Run(() =>
        {
            // "ab" ends the bold run and the next "ab" starts the plain run right after it.
            var snapshot = FindSnapshot.Of(Projector.Project("x**ab**ab*ab*y"));

            var matches = snapshot.Scan("ab");

            matches.Count.ShouldBe(3);
            matches.ShouldAllBe(match => match.Text == "ab");
            matches[0].Start.CompareTo(matches[1].Start).ShouldBe(-1);
            matches[1].Start.CompareTo(matches[2].Start).ShouldBe(-1);
        });
    }

    [Fact]
    public void RangeOf_EachMatch_IsTheRangeAOnePassScanResolves_INV097()
    {
        StaThread.Run(() =>
        {
            var snapshot = FindSnapshot.Of(Projector.Project("x**ab**ab*ab*y\n\nab and *ab*"));

            var matches = snapshot.Find("ab");
            var scanned = snapshot.Scan("ab");

            matches.Count.ShouldBe(scanned.Count);
            for (var index = 0; index < matches.Count; index++)
            {
                var range = snapshot.RangeOf(matches[index]).ShouldNotBeNull();
                range.Text.ShouldBe("ab");
                range.Start.CompareTo(scanned[index].Start).ShouldBe(0);
                range.End.CompareTo(scanned[index].End).ShouldBe(0);
            }
        });
    }

    [Fact]
    public void OffsetOf_AMatchsStart_IsWhereTheMatchStartsInTheSnapshot_INV097()
    {
        StaThread.Run(() =>
        {
            var snapshot = FindSnapshot.Of(Projector.Project("first **bold** line\n\nsecond bold line"));

            foreach (var match in snapshot.Find("bold"))
            {
                var range = snapshot.RangeOf(match).ShouldNotBeNull();
                snapshot.OffsetOf(range.Start).ShouldBe(match.Start);
            }
        });
    }

    [Fact]
    public void Find_ManyMatches_ResolvesNoPositions_INV097()
    {
        StaThread.Run(() =>
        {
            var source = new StringBuilder();
            for (var paragraph = 0; paragraph < 6000; paragraph++)
            {
                source.Append("pa **pb** pc\n\n");
            }

            var snapshot = FindSnapshot.Of(Projector.Project(source.ToString()));
            snapshot.Find("zz"); // warm up the code paths before timing

            var stopwatch = Stopwatch.StartNew();
            var matches = snapshot.Find("p");
            stopwatch.Stop();

            // Finding is a text search alone; positions are resolved only for the Matches drawn.
            matches.Count.ShouldBe(18000);
            stopwatch.ElapsedMilliseconds.ShouldBeLessThan(300);
        });
    }

    [Fact]
    public void Scan_ManyMatchesOverManyRuns_ResolvesInOnePass_INV097()
    {
        StaThread.Run(() =>
        {
            // Fifty-four thousand runs, and six thousand Matches all near the end: resolving each Match
            // by scanning the runs from the top walks some fifty thousand runs per Match — seconds — while
            // one forward pass walks them once.
            var source = new StringBuilder();
            for (var paragraph = 0; paragraph < 16000; paragraph++)
            {
                source.Append("xa **xb** xc\n\n");
            }

            for (var paragraph = 0; paragraph < 2000; paragraph++)
            {
                source.Append("pa **pb** pc\n\n");
            }

            var snapshot = FindSnapshot.Of(Projector.Project(source.ToString()));
            snapshot.Scan("zz"); // warm up the code paths before timing

            var stopwatch = Stopwatch.StartNew();
            var matches = snapshot.Scan("p");
            stopwatch.Stop();

            matches.Count.ShouldBe(6000);
            stopwatch.ElapsedMilliseconds.ShouldBeLessThan(1500);
        });
    }
}
