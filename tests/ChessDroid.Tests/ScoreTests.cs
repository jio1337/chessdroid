using ChessDroid.Models;

namespace ChessDroid.Tests;

/// <summary>
/// Locks in Score's ToString() format before it replaces the 3 copy-pasted format blocks
/// in ChessEngineService (CHESSDROID_AUDIT.md §5.1) — each produced byte-identical output to
/// these cases (verified by reading all 3 before writing this struct), so any future change
/// to Score's formatting that drifts from these strings is a visible regression, not just a
/// refactor. Deliberately scoped to the producers only: Phase 5 found the 5 separate string
/// PARSERS downstream disagree on what a mate score means NUMERICALLY (flat ±100 vs.
/// distance-scaled vs. sort-dominant ±100000 vs. exact-preserved) — consolidating those was
/// out of scope for this slice, so Score has no numeric conversion beyond Cp/Mate themselves.
/// </summary>
public class ScoreTests
{
    [Theory]
    [InlineData(35, "+0.35")]
    [InlineData(-120, "-1.20")]
    [InlineData(0, "+0.00")]
    [InlineData(933, "+9.33")]
    public void FromCentipawns_FormatsLikeTheOriginalThreeCopies(int cp, string expected)
        => Assert.Equal(expected, Score.FromCentipawns(cp).ToString());

    [Theory]
    [InlineData(3, "Mate in +3")]
    [InlineData(-3, "Mate in -3")]
    [InlineData(0, "Mate in 0")]
    public void FromMate_FormatsLikeTheOriginalThreeCopies(int mateIn, string expected)
        => Assert.Equal(expected, Score.FromMate(mateIn).ToString());

    [Theory]
    [InlineData("+0.35", 35, null)]
    [InlineData("-1.20", -120, null)]
    [InlineData("0.00", 0, null)]
    [InlineData(" +9.33 ", 933, null)]
    [InlineData("Mate in +3", null, 3)]
    [InlineData("Mate in -3", null, -3)]
    [InlineData("Mate in 0", null, 0)]
    [InlineData("#5", null, 5)]
    [InlineData("#-2", null, -2)]
    [InlineData("M4", null, 4)]
    [InlineData("+M4", null, 4)]
    [InlineData("-M4", null, -4)]
    public void TryParse_ReadsEveryFormTheAppWrites(string text, int? cp, int? mate)
    {
        Assert.True(Score.TryParse(text, out var score));
        Assert.Equal(cp, score.Cp);
        Assert.Equal(mate, score.Mate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Mate in x")]
    [InlineData("book")]
    public void TryParse_RejectsWhatIsNoScore(string? text)
        => Assert.False(Score.TryParse(text, out _));

    [Theory]
    [InlineData(35)]
    [InlineData(-120)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(31999)]
    public void TryParse_RoundTripsToString(int cp)
    {
        Assert.True(Score.TryParse(Score.FromCentipawns(cp).ToString(), out var back));
        Assert.Equal(cp, back.Cp);
        Assert.Equal(cp / 100.0, back.Pawns);
    }
}
