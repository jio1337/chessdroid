using ChessDroid.Services;

namespace ChessDroid.Tests;

/// <summary>
/// EloCalculator feeds Tournament mode's rating updates and had zero test coverage before this.
/// Pins down the standard FIDE logistic expected-score formula and both K-factor variants against
/// known reference values, plus the equal-strength (0.5 expected) and format-sign edge cases.
/// </summary>
public class EloCalculatorTests
{
    [Theory]
    [InlineData(1500, 1500, 0.5)]
    [InlineData(1600, 1400, 0.7597)]
    [InlineData(1400, 1600, 0.2403)]
    [InlineData(2000, 2000, 0.5)]
    public void ExpectedScore_MatchesStandardLogisticFormula(int myElo, int opponentElo, double expected)
        => Assert.Equal(expected, EloCalculator.ExpectedScore(myElo, opponentElo), 4);

    // FIDE K-factor from each player's own rating: 20 below 2400, 10 from 2400 (was a flat 10,
    // which halved every club player's change in the review's "Elo change" line).
    [Theory]
    [InlineData(1500, 1500, 1.0, 10)]   // win as equal: K=20 * (1 - 0.5) = 10
    [InlineData(1500, 1500, 0.0, -10)]  // loss as equal
    [InlineData(1500, 1500, 0.5, 0)]    // draw as equal: no change
    [InlineData(1600, 1400, 1.0, 5)]    // expected winner wins: 20 * 0.2403 = 4.8
    [InlineData(1400, 1600, 1.0, 15)]   // underdog wins: 20 * 0.7597 = 15.2
    [InlineData(2500, 2500, 1.0, 5)]    // 2400+: K=10
    [InlineData(2399, 2399, 1.0, 10)]   // just below the boundary: K=20
    [InlineData(2400, 2400, 1.0, 5)]    // at the boundary: K=10
    public void EloChange_UsesFideKFactorByRating(int myElo, int opponentElo, double score, int expectedDelta)
        => Assert.Equal(expectedDelta, EloCalculator.EloChange(myElo, opponentElo, score));

    [Fact]
    public void EachPlayerUsesTheirOwnKFactor()
    {
        // 2450 (K=10) loses to 2350 (K=20): the lower-rated winner gains twice what the loser drops.
        Assert.Equal(-6, EloCalculator.EloChange(2450, 2350, 0.0));
        Assert.Equal(13, EloCalculator.EloChange(2350, 2450, 1.0));
    }

    [Theory]
    [InlineData(1500, 1500, 1.0, 16)]   // win as equal: K=32 * (1 - 0.5) = 16
    [InlineData(1500, 1500, 0.0, -16)]  // loss as equal: K=32 * (0 - 0.5) = -16
    [InlineData(1500, 1500, 0.5, 0)]    // draw as equal: no change
    public void EloChangeChessdroid_UsesLargerKFactorOfThirtyTwo(int myElo, int opponentElo, double score, int expectedDelta)
        => Assert.Equal(expectedDelta, EloCalculator.EloChangeChessdroid(myElo, opponentElo, score));

    [Fact]
    public void EloChangeChessdroid_MovesFasterThanFideVariant_ForSameInputs()
    {
        int fide = EloCalculator.EloChange(2400, 2600, 1.0);
        int chessdroid = EloCalculator.EloChangeChessdroid(2400, 2600, 1.0);
        Assert.True(chessdroid > fide);
    }

    [Theory]
    [InlineData(5, "+5")]
    [InlineData(0, "+0")]
    [InlineData(-5, "-5")]
    public void FormatDelta_PrefixesNonNegativeWithPlus(int delta, string expected)
        => Assert.Equal(expected, EloCalculator.FormatDelta(delta));
}
