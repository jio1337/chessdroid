using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>What an engine match keeps of its judge's search, and the lines taken from a next position.</summary>
public class DepthLinesTests
{
    private static CachedAnalysis? Collect(bool whiteToMove, bool ended, params string[] infos)
    {
        var lines = new ChessEngineService.DepthLines(whiteToMove);
        foreach (string info in infos) lines.Add(UciInfoLineParser.ParsePvLine(info, whiteToMove));
        if (ended) lines.Complete();
        return lines.Deepest;
    }

    private static readonly string[] TwoDepths =
    {
        "info depth 1 multipv 1 score cp 20 wdl 60 900 40 pv e2e4",
        "info depth 1 multipv 2 score cp 10 wdl 50 900 50 pv d2d4",
        "info depth 2 multipv 1 score cp 30 wdl 70 900 30 pv g1f3 d7d5",
        "info depth 1 multipv 2 score cp 10 wdl 50 900 50 pv d2d4",      // the finished depth's, repeated
        "info depth 2 multipv 2 score cp 35 wdl 80 900 20 pv c2c4 e7e5",
    };

    [Fact]
    public void TheDeepestFullDepthIsKeptBestLineFirst()
    {
        var a = Collect(whiteToMove: true, ended: true, TwoDepths)!;
        Assert.Equal((2, "c2c4", "+0.35", 2, 80), (a.Depth, a.BestMove, a.Evaluation, a.PVs.Count, a.WDL!.Win));
    }

    [Fact]
    public void BlackToMoveKeepsWhitesView()
    {
        var a = Collect(whiteToMove: false, ended: true, TwoDepths)!;
        Assert.Equal(("c2c4", "-0.35", 20, 80), (a.BestMove, a.Evaluation, a.WDL!.Win, a.WDL.Loss));
    }

    // Stopped for the next move, the search leaves a depth half done.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHalfDoneDepthIsNotKept(bool ended)
        => Assert.Equal(1, Collect(whiteToMove: true, ended, TwoDepths[..3])!.Depth);

    [Theory]
    [InlineData(true, "+0.50", "+0.50")]
    [InlineData(true, "Mate in +2", "Mate in +3")]     // White mates: one move further away
    [InlineData(true, "Mate in -2", "Mate in -2")]     // White gets mated: Black's count is the same
    [InlineData(false, "Mate in -2", "Mate in -3")]
    [InlineData(false, "Mate in +2", "Mate in +2")]
    [InlineData(true, "Mate in 0", "Mate in +1")]      // the move mates
    [InlineData(false, "Mate in 0", "Mate in -1")]
    public void AMovesLineComesFromTheNextPosition(bool whiteMoved, string after, string expected)
    {
        var next = new CachedAnalysis { Evaluation = after, PVs = { "e7e5 g1f3" } };
        Assert.Equal(("e2e4 e7e5 g1f3", expected), AnalysisController.LineThrough("e2e4", whiteMoved, next));
    }
}
