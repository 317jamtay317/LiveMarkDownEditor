using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for the <see cref="FileQuery"/> Go to File matches by (INV-092): each space-separated part is a
/// subsequence of the path, in order and without regard to capitals; a blank query matches nothing; and a
/// match records whether it fell within the File's own name and how many characters it skipped.
/// </summary>
public sealed class FileQueryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Match_ABlankQuery_MatchesNothing_INV092(string? text)
    {
        new FileQuery(text).IsBlank.ShouldBeTrue();
        new FileQuery(text).Match("docs/a.md").ShouldBeNull();
    }

    [Theory]
    [InlineData("ulang", "docs/domain/UbiquitousLanguage.md")]
    [InlineData("ULANG", "docs/domain/UbiquitousLanguage.md")]
    [InlineData("dom ubi", "docs/domain/UbiquitousLanguage.md")]
    [InlineData("readme", "README.md")]
    public void Match_EachPartInOrder_Matches_INV092(string text, string path)
    {
        new FileQuery(text).Match(path).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("gnalu", "docs/domain/UbiquitousLanguage.md")]
    [InlineData("ubi zzz", "docs/domain/UbiquitousLanguage.md")]
    [InlineData("x", "docs/a.md")]
    public void Match_APartThatIsNotASubsequence_MatchesNothing_INV092(string text, string path)
    {
        new FileQuery(text).Match(path).ShouldBeNull();
    }

    [Fact]
    public void Match_WithinTheFilesOwnName_SaysSo_INV092()
    {
        new FileQuery("lang").Match("docs/domain/UbiquitousLanguage.md")!.Value.InName.ShouldBeTrue();
        new FileQuery("dom").Match("docs/domain/UbiquitousLanguage.md")!.Value.InName.ShouldBeFalse();
    }

    [Fact]
    public void Match_CountsTheCharactersItSkipped_InTheTightestPlace_INV092()
    {
        // "inv" lies whole in "Invariants", so nothing is skipped, though an earlier "i...n...v" exists.
        new FileQuery("inv").Match("index/notes/Invariants.md")!.Value.Skipped.ShouldBe(0);
        new FileQuery("ivr").Match("Invariants.md")!.Value.Skipped.ShouldBe(2);
    }

    [Fact]
    public void Text_IsTheQueryAsTyped_INV092()
    {
        new FileQuery(" dom  ubi ").Text.ShouldBe(" dom  ubi ");
    }
}
