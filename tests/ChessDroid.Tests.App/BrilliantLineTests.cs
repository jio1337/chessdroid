using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Brilliant ("!!") was judged from the board alone: a piece taking something smaller where
/// it can be taken back. Material the line wins straight back was never given: …Qxa1 Rxa1
/// Rxb5 read "BRILLIANT sacrifices queen" though it takes the queen back and a rook with it.
/// </summary>
public class BrilliantLineTests
{
    // Lichess puzzle 00gsT after Rc1-a1: the queen Ra1 attacks takes the rook first.
    private const string AfterRa1 = "1r3rk1/p4pp1/4p2p/1Q2Pn2/1b1P4/4BN2/q4PPP/R4RK1 b - - 2 19";

    [Fact]
    public void AQueenWonBackAtOnceIsNoBrilliantSacrifice()
    {
        var line = new List<string> { "a2a1 f1a1 b8b5 a1a7 f5d6" };
        Assert.False(ConsoleOutputFormatter.IsBrilliantMove(AfterRa1, "a2a1", -5.54, null, line).isBrilliant);
    }

    // Araujo–Sargsyan (Euro 960 2026) 23...Qxa1 Rxa1 Bxc2 Kxc2: rook and queen for queen and
    // bishop. The recapture on c2 counts too — Black is +2, not +5, and still nothing given.
    [Fact]
    public void RecapturesOnTheWinBackSquareAreCounted()
    {
        const string fen = "3k4/4pp1p/3p4/p1p3r1/3bP3/1b1P1BP1/qPQK3P/R3R3 b - - 1 23";
        var line = new List<string> { "a2a1 e1a1 b3c2 d2c2 g5g6 a1a5" };
        Assert.Equal(2, LineMaterialOutcome.NetOnceSettled("a2a1", fen, line));
        Assert.False(ConsoleOutputFormatter.IsBrilliantMove(fen, "a2a1", -0.61, null, line).isBrilliant);
    }

    // Garcia–Lumachi (ITA-ch 2026) 21.Nxf7 Kxf7 Bf3: the knight stays given — still "!!".
    [Fact]
    public void ARealSacrificeStaysBrilliant()
    {
        const string fen = "r1b2rk1/4ppb1/p1p3pp/q1PnP1NB/1pQ5/1P6/P2B1PPP/1NR2RK1 w - - 0 21";
        var line = new List<string> { "g5f7 g8f7 h5f3 c8e6 a2a3 a8b8" };
        Assert.True(ConsoleOutputFormatter.IsBrilliantMove(fen, "g5f7", 1.60, null, line).isBrilliant);
    }

    // Game Review judges with the engine's line after the move: 23...Qxa1 was "!! Brilliant".
    [Fact]
    public void GameReviewUsesTheLineAfterTheMove()
    {
        const string fen = "3k4/4pp1p/3p4/p1p3r1/3bP3/1b1P1BP1/qPQK3P/R3R3 b - - 1 23";
        var (quality, symbol, _) = MoveClassificationService.ClassifyMove(fen, "a2a1", "Qxa1", isWhiteMove: false,
            bestMove: "a2a1", "-0.59", new List<string> { "-0.59" }, "-0.61", null, afterPv: "e1a1 b3c2 d2c2 g5g6 a1a5");
        Assert.NotEqual(MoveQualityAnalyzer.MoveQuality.Brilliant, quality);
        Assert.NotEqual("!!", symbol);
    }

    private static string AsShown(string fen, string line, string eval)
    {
        var pvs = new List<string> { line };
        string move = line.Split(' ')[0];
        var (brilliant, text) = ConsoleOutputFormatter.IsBrilliantMove(fen, move,
            double.Parse(eval, System.Globalization.CultureInfo.InvariantCulture), null, pvs);
        Assert.True(brilliant);
        return ConsoleOutputFormatter.ComposeMoveLine(move, fen, pvs, eval, eval, includeThreats: true,
            overrideExplanation: text).explanation;
    }

    // Found in live testing: "BRILLIANT sacrifices queen for decisive advantage" hid the decoy.
    // The sacrifice keeps its "!!" and says what it's for.
    [Fact]
    public void ABrilliantSacrificeNamesTheTacticItServes()
        => Assert.Equal("sacrifices queen, decoys queen to g5", AsShown(
            "r2qk3/5p1r/p1p1p3/1p1pP1N1/P1nP2Pn/2P3B1/2P2P2/R1QR2K1 b q - 0 21",
            "d8g5 c1g5 h4f3 g1g2 f3g5 d1h1 e8d7 g3f4 h7h1 a1h1", "-2.93"));

    // 21.Nxf7 again: no named tactic in the line, so the plain text stays.
    [Fact]
    public void ABrilliantSacrificeWithoutANamedTacticKeepsItsText()
        => Assert.StartsWith("sacrifices knight for ", AsShown(
            "r1b2rk1/4ppb1/p1p3pp/q1PnP1NB/1pQ5/1P6/P2B1PPP/1NR2RK1 w - - 0 21",
            "g5f7 g8f7 h5f3 c8e6 a2a3 a8b8", "+1.60"));
}
