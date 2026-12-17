using ChessDroid.Services;
using ChessDroid.Tests.App.FormTests;

namespace ChessDroid.Tests.App;

/// <summary>Zugzwang: which positions get the extra search, and what its answer says.</summary>
public class ZugzwangTests
{
    // …Kg4 leaves White without a good move (Lichess 0H0zr).
    private const string Squeeze = "8/8/2p1p3/1p2P1k1/pPpPK3/P1P5/8/8 b - - 0 1";
    private const string SqueezeLine = "g5g4 e4e3 g4g3 e3e2 g3g2 e2e3";

    private static List<Zugzwang.Candidate> Candidates(string fen, string pv, string eval) => Zugzwang.Candidates(fen, pv, eval).ToList();

    [Fact]
    public void AWinningLineIsCheckedAfterItsFirstThreeMovesWithTheTurnPassed()
    {
        var found = Candidates(Squeeze, SqueezeLine, "-2.10");
        Assert.Equal("0 2 4", string.Join(' ', found.Select(c => c.Info.Ply)));
        Assert.All(found, c => Assert.Equal("White", c.Info.Side));
        // After …Kg4 it's White's turn; the search asks about Black's.
        Assert.Equal("8/8/2p1p3/1p2P3/pPpPK1k1/P1P5/8/8 b - - 0 1", found[0].PassFen);
    }

    [Theory]
    [InlineData(Squeeze, SqueezeLine, "-0.50")]                                                              // not winning
    [InlineData("rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 2", "g1f3 b8c6 f1b5", "+3.00")]   // not an ending
    [InlineData("8/8/8/8/8/3k4/1R6/R3K3 w - - 0 1", "a1a3", "+9.00")]                                        // a check can't be passed
    [InlineData(Squeeze, "", "-2.10")]
    public void NothingIsSearchedWhenItCantBeZugzwang(string fen, string pv, string eval) => Assert.Empty(Candidates(fen, pv, eval));

    [Fact]
    public void ALosingPositionIsCheckedItself()
    {
        var found = Assert.Single(Candidates("8/8/2p1p3/1p2P3/pPpPK1k1/P1P5/8/8 w - - 0 1", "e4e3 g4g3", "-4.00"));
        Assert.Equal(("White", -1), (found.Info.Side, found.Info.Ply));
        Assert.Equal("White is in zugzwang: any move loses, and passing would save the game", Zugzwang.Note(found.Info));
    }

    [Theory]
    [InlineData("+0.00", true)]
    [InlineData("-0.90", true)]
    [InlineData("-1.50", false)] // Black wins anyway
    [InlineData("Mate in -12", false)]
    [InlineData("", false)]
    public void ItIsZugzwangOnlyWhenPassingWouldSaveTheGame(string passEval, bool expected)
        => Assert.Equal(expected, Zugzwang.Confirmed(Candidates(Squeeze, SqueezeLine, "-2.10")[0], passEval));

    [Theory]
    [InlineData(0, "takes the opposition", "puts White in zugzwang, takes the opposition")]
    [InlineData(0, "winning position", "puts White in zugzwang")]
    [InlineData(0, "", "puts White in zugzwang")]
    [InlineData(4, "recaptures knight", "recaptures knight, then White is in zugzwang (Ke4)")]
    [InlineData(-1, "losing position", "losing position")]
    public void TheMoveSaysIt(int ply, string explanation, string expected)
        => Assert.Equal(expected, Zugzwang.Explain(explanation, new Zugzwang.Info(ply, "White", "Ke4")));
}

[Collection("Form")]
public class ZugzwangFormTests
{
    [EngineFact]
    public void ZugzwangIsFoundAfterTheLinesAreShown() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(15);
        await d.AnalyseAfter(() => d.LoadFen("8/8/2p1p3/1p2P1k1/pPpPK3/P1P5/8/8 b - - 0 1"));
        await FormDriver.WaitUntil(() => d.AnalysisText.Contains("puts White in zugzwang"), "the zugzwang", 15);
        await d.AnalyseAfter(() => d.UserMove("g5g4"));
        await FormDriver.WaitUntil(() => d.AnalysisText.Contains("White is in zugzwang"), "the zugzwang of the side to move", 15);
    });
}
