using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// A rook taking back a minor piece was called an "exchange sacrifice (rook for minor piece)"
/// even when nothing was given up: White's Nxd5 has just taken Black's knight, Black recaptures
/// Rxd5, and White's Qxd5 would only lose the queen to ...cxd5. The detector ran its exchange
/// count on the board after the move, where the "captured piece" on d5 is Black's own rook.
/// </summary>
public class ExchangeSacrificeTests
{
    private static string Explain(string fen, string move, string eval) =>
        MovesExplanation.GenerateMoveExplanation(move, fen, new List<string> { move }, eval);

    [Theory]
    // ...Rxd5: White's queen could take the rook, but ...cxd5 wins the queen.
    [InlineData("3r2k1/pp3ppp/2p5/3N4/8/8/PPP2PPP/3Q2K1 b - - 0 1", "d8d5")]
    // ...Rxd5: White's Rxd5 would only trade rooks, Black's queen on d8 takes back.
    [InlineData("3q2k1/pp1r1ppp/8/3N4/8/8/PPP2PPP/3R2K1 b - - 0 1", "d7d5")]
    public void ARecaptureThatGivesNothingUpIsNotAnExchangeSacrifice(string fen, string move)
    {
        string text = Explain(fen, move, "-0.10");
        Assert.DoesNotContain("exchange sacrifice", text);
    }

    // The console said "sacrifices rook" for a rook given for two minor pieces: it saw the rook
    // taken and stopped there, without the line taking back on the same square.
    [Theory]
    // Petrosian–Antoshin, URS-ch 1957: 35.Rxf2 Bxf2 Qxf2.
    [InlineData("5rk1/5p1p/6p1/8/2qPP3/2B1bR2/4NnPP/5Q1K w - - 0 35",
        "f3f2 e3f2 f1f2 f7f5 e4e5 f8a8 f2e1 a8a3 d4d5 c4d5 h2h3 a3b3 e2d4 b3b8 e5e6 d5e4 e1a1", "+2.76")]
    // 11.Rxf2 Nxf2 Kxf2 (CCRL Blitz).
    [InlineData("r1bqk2r/1pp2ppp/p1np4/4p3/PP2P1n1/2PP1N2/B2N1bPP/R1BQ1RK1 w kq - 0 11",
        "f1f2 g4f2 g1f2 e8g8 d2f1 g8h8 f1e3 c6e7 f2g1 d8e8 f3h4 c8e6 h2h3 e7g6 h4g6 h7g6 c1d2 f7f5 a2e6", "+2.29")]
    // 14...Rxc6 Nxc6 bxc6 (German Amateur Ch).
    [InlineData("2r1k2r/pp3ppp/2B1pn2/q2pN3/1b1PbPP1/2N1B2P/PPPQ4/R3K1R1 b Qk - 0 14",
        "c8c6 e5c6 b7c6 a2a3 e4g6 a1c1 b4c3 d2c3 a5c7 e3d2 f6e4 c3e3 e8g8 d2b4 f8e8 g1g2 c7d8", "+0.14")]
    public void ARookForTwoMinorPiecesIsNotASacrifice(string fen, string pv, string eval)
    {
        string move = pv.Split(' ')[0];
        var (text, _, _) = ConsoleOutputFormatter.ComposeMoveLine(move, fen, new List<string> { pv }, eval, eval, includeThreats: true);
        Assert.DoesNotContain("sacrific", text);
    }

    [Theory]
    // ...Rxd5 Rxd5: the rook for the knight, and the engine says Black is fine.
    [InlineData("3r2k1/ppp2ppp/8/3N4/8/8/PPP2PPP/3R2K1 b - - 0 1", "d8d5", "-0.10")]
    // 27...Rxe4 fxe4 (Nxe4 to follow): the exchange for a pawn, SEE -1 (a real game; it used to be
    // excused by a "-1 tolerance" that only made sense while SEE was broken).
    [InlineData("1b1rrkn1/pp3pp1/2p2n1R/5P2/3PN3/3BBP2/PP5P/6RK b - - 0 27", "e8e4", "-3.55")]
    public void ARookGivenForAMinorPieceIsStillAnExchangeSacrifice(string fen, string move, string eval)
    {
        string text = Explain(fen, move, eval);
        Assert.Contains("exchange sacrifice (rook for minor piece)", text);
    }
}
