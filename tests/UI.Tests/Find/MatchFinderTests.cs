using Shouldly;
using UI.Find;
using Xunit;

namespace UI.Tests.Find;

/// <summary>
/// Tests for <see cref="MatchFinder"/>: the pure text search behind Find. It locates every
/// occurrence of a query in a text snapshot — in order, case-insensitively, and never overlapping —
/// and computes wrap-around movement between Matches for Find Next / Find Previous (INV-016).
/// </summary>
public sealed class MatchFinderTests
{
    [Theory]
    [InlineData(0, 3, 0, 1)]   // only the first Match, [0,2), reaches into [0,3]
    [InlineData(1, 9, 0, 3)]   // the first ends past 1, the third starts before 9
    [InlineData(5, 6, 1, 1)]   // [5,6] falls inside the second Match, [4,6)
    [InlineData(6, 7, 1, 1)]   // a span touching the second Match's end still reaches it
    [InlineData(7, 7, 2, 0)]   // between the second and third Matches: nothing
    [InlineData(20, 30, 3, 0)] // past every Match: nothing
    public void Within_ASpanOfTheText_IsTheRunOfMatchesReachingIt_INV097(
        int from, int to, int expectedFirst, int expectedCount)
    {
        Match[] matches = [new(0, 2), new(4, 2), new(8, 2)];

        var slice = MatchFinder.Within(matches, from, to);

        slice.First.ShouldBe(expectedFirst);
        slice.Count.ShouldBe(expectedCount);
    }

    [Fact]
    public void FindMatches_ManyMatchesInALongText_ComparesCharacterByCharacter_INV097()
    {
        // About two megabytes holding a hundred thousand Matches ("Paragraph" has two). A culture-aware
        // comparison pays for each Match afresh — seconds here; character by character, milliseconds.
        // The em dash matters: real prose is not pure ASCII, and pure ASCII takes a fast path that hides
        // the cost of a culture-aware comparison.
        var text = string.Concat(Enumerable.Repeat("Paragraph text — with a word or two in it. ", 50_000));
        MatchFinder.FindMatches(text, "zz"); // warm up the code paths before timing

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var matches = MatchFinder.FindMatches(text, "p");
        stopwatch.Stop();

        matches.Count.ShouldBe(100_000);
        stopwatch.ElapsedMilliseconds.ShouldBeLessThan(200);
    }

    [Fact]
    public void Within_NoMatches_IsEmpty_INV097()
    {
        MatchFinder.Within([], 0, 100).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void FindMatches_EmptyQuery_FindsNothing()
    {
        MatchFinder.FindMatches("some text", string.Empty).ShouldBeEmpty();
    }

    [Fact]
    public void FindMatches_NullText_FindsNothing()
    {
        MatchFinder.FindMatches(null, "text").ShouldBeEmpty();
    }

    [Fact]
    public void FindMatches_FindsEveryOccurrence_InDocumentOrder()
    {
        var matches = MatchFinder.FindMatches("ababab", "ab");

        matches.Select(m => m.Start).ShouldBe([0, 2, 4]);
        matches.ShouldAllBe(m => m.Length == 2);
    }

    [Fact]
    public void FindMatches_IsCaseInsensitive()
    {
        var matches = MatchFinder.FindMatches("Hello hello HELLO", "hello");

        matches.Select(m => m.Start).ShouldBe([0, 6, 12]);
    }

    [Fact]
    public void FindMatches_DoesNotOverlap()
    {
        // "aaaa" contains "aa" starting at 0, 1, and 2, but non-overlapping search yields only 0 and 2.
        var matches = MatchFinder.FindMatches("aaaa", "aa");

        matches.Select(m => m.Start).ShouldBe([0, 2]);
    }

    [Fact]
    public void FindMatches_NoOccurrence_FindsNothing()
    {
        MatchFinder.FindMatches("the quick brown fox", "cat").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, 1, 3, 1)]
    [InlineData(2, 1, 3, 0)]  // forward past the end wraps to the first
    [InlineData(0, -1, 3, 2)] // backward past the start wraps to the last
    [InlineData(1, -1, 3, 0)]
    public void Advance_WrapsAroundTheEnds(int index, int delta, int count, int expected)
    {
        MatchFinder.Advance(index, delta, count).ShouldBe(expected);
    }

    [Fact]
    public void Advance_WithNoMatches_IsNone()
    {
        // With nothing to move between, the Current Match index is "none" (-1).
        MatchFinder.Advance(index: -1, delta: 1, count: 0).ShouldBe(-1);
    }
}
