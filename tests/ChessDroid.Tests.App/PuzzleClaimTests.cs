using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Claims checked against Lichess puzzles (the app's own Puzzles files): each puzzle's
/// position after its setup move, its forced solution as the engine line.
/// </summary>
public class PuzzleClaimTests
{
    private static string Explain(string puzzleFen, string setup, string solution, string eval)
    {
        var s = new GameSession();
        s.LoadFen(puzzleFen);
        s.ExecuteMove(setup);
        string fen = s.GetFen();
        string first = solution.Split(' ')[0];
        return ConsoleOutputFormatter.ComposeMoveLine(first, fen, new List<string> { solution }, eval, eval,
            includeThreats: true, previous: PreviousMove.Of(puzzleFen, setup)).explanation;
    }

    // …Qxa1 Rxa1 Rxb5: the queen goes for a rook, and White's queen comes straight back.
    // That wins a rook; it read "sacrifices queen, captures rook". (Lichess 00gsT)
    [Fact]
    public void MaterialWonBackAtOnceIsNoSacrifice()
    {
        string exp = Explain("1r3rk1/p4pp1/4p2p/1Q2Pn2/1b1P4/4BN2/q4PPP/2R2RK1 w - - 1 19", "c1a1", "a2a1 f1a1 b8b5", "-4.00");
        Assert.DoesNotContain("sacrific", exp);
    }

    // Bxh7+ Kxh7 Qxd5: the bishop goes, the discovered attack takes the queen. (Lichess 00E29)
    [Fact]
    public void ADiscoveredAttackThatWinsTheQueenIsNoBishopSacrifice()
    {
        string exp = Explain("r1bq1rk1/4bppp/p1n5/3P4/Pp6/3B1N2/1B3PPP/R2Q1RK1 b - - 0 17", "d8d5", "d3h7 g8h7 d1d5", "+4.00");
        Assert.DoesNotContain("sacrific", exp);
        Assert.Contains("discovered attack on queen", exp);
    }

    // The exchange sacrifice was read off the board alone: Rxd5 with …exd5 possible. The line
    // never takes the rook (…Qg7), or wins a rook back at once (Rxd3 exd3 Rxe6). (Lichess
    // 00BPh, 00LH7, 00Erm)
    [Theory]
    [InlineData("r4rk1/1b1p1p1p/p2NpQpq/1p6/3R4/P7/1P3PPP/3R2K1 b - - 9 23", "b7d5", "d4d5 h6g7 f6g7", "+2.00")]
    [InlineData("6k1/6Bp/6pP/3q1p2/p2PnQ2/2r5/P5PK/4R3 b - - 1 39", "d5d6", "e1e4 d6f4 e4f4", "+4.00")]
    [InlineData("3r4/6k1/1p1pr1p1/p1p2p2/PnP1p1P1/1P6/3R1PBP/4R1K1 b - - 0 29", "b4d3", "d2d3 e4d3 e1e6 d3d2 g2f3", "+4.00")]
    public void NoExchangeSacrificeWhenTheLineDoesntTakeAndKeepTheRook(string fen, string setup, string solution, string eval)
        => Assert.DoesNotContain("exchange sacrifice", Explain(fen, setup, solution, eval));

    // …Rxf3 gxf3 Qxh2+: the rook is taken and stays taken. (Lichess 000h0)
    [Fact]
    public void ARealExchangeSacrificeIsStillNamed()
    {
        string exp = Explain("5rk1/p5p1/3bpr1p/1Pp4q/3pR3/1P1Q1N2/P4PPP/4R1K1 w - - 4 22", "e4e6",
            "f6f3 g2f3 h5h2 g1f1 h2h3 f1e2 h3e6", "-2.00");
        Assert.Contains("exchange sacrifice", exp);
    }

    // A mating line returned "forced checkmate (mate in N)" before the knight check ran, so
    // smothered mates were never named (0 of 91 puzzles). Lichess 001pC ...Nf2#; 00pER
    // Qg8+ Rxg8 Nf7# (the queen thrown in to block the king's last square).
    [Fact]
    public void ASmotheredMateIsNamed()
        => Assert.Contains("forced checkmate (smothered mate in 1)",
            Explain("r4rk1/pp3ppp/3b4/2p1pPB1/7N/2PP3n/PP4PP/R2Q1RqK w - - 5 18", "f1g1", "h3f2", "Mate in -1"));

    [Fact]
    public void ASmotheredMateAtTheEndOfTheLineIsNamed()
    {
        string exp = Explain("r2q1rk1/4N1bp/p2p2p1/2p3N1/Pp4P1/1Q5P/1P1n1P2/5RK1 b - - 0 21", "g8h8", "b3g8 f8g8 g5f7", "Mate in +2");
        Assert.Contains("sacrifices queen", exp);
        Assert.Contains("forced checkmate (smothered mate in 2)", exp);
    }

    // A defender that still had a colleague was never "removed": Qxc8 Rxc8 Rxd7+ read only
    // "trades queen", though the rook that takes back leaves d7 (Lichess 03f5q, tagged
    // capturingDefender; such puzzles went from 41 to 61 of 115 named).
    [Fact]
    public void TheRecapturingDefenderLeavesItsPost()
        => Assert.Contains("removes defender of knight",
            Explain("3r1r2/pQ1n2k1/1p4p1/4p2p/1P6/5NP1/P1qR2K1/5R2 b - - 2 31", "c2c8", "b7c8 d8c8 d2d7", "+2.00"));

    // ...but the piece has to be taken where it stood: Rxf1 Qe8 Rf8+ (Lichess 04U0h) — the queen
    // left f8 and Rf8+ takes nothing.
    [Fact]
    public void NoRemovalWhenThePieceHasMovedAway()
        => Assert.DoesNotContain("removes defender",
            Explain("r4qk1/pp3rp1/2npN2p/3p4/3P2n1/2P3P1/PPQNP3/R4RK1 b - - 0 20", "f7f1", "a1f1 f8e8 f1f8 e8f8 e6f8", "+2.00"));

    // ...and the capture that follows has to win something itself: 18...Bxc4 b3 Bxb5 Nxb5 is a
    // pawn from the first capture, the knights just trade (Moroni-Casadio, ITA-ch 2026).
    [Fact]
    public void NoRemovalWhenTheFollowUpOnlyTrades()
    {
        const string fen = "r2qrbk1/1pp2p2/3pb1pp/pN2P2n/2P2P2/2N2Q1P/PP3PB1/3RR1K1 b - - 0 18";
        string exp = ConsoleOutputFormatter.ComposeMoveLine("e6c4", fen,
            new List<string> { "e6c4 b2b3 c4b5 c3b5 d8c8 f3b7 c8b7 g2b7" }, "+0.07", "+0.07", includeThreats: true).explanation;
        Assert.DoesNotContain("removes defender", exp);
    }

    // A knight mate in the open is just a mate (Lichess 003IX ...Ng3#).
    [Fact]
    public void AKnightMateInTheOpenIsNotSmothered()
        => Assert.Equal("forced checkmate (mate in 1)",
            Explain("8/3pk3/R7/1R2Pp1p/2PPnKr1/8/8/8 w - - 4 43", "f4f5", "e4g3", "Mate in -1"));

    // 18...Ne2+ Rxe2 Bxh6 gives the knight and takes the bishop back at once: neither
    // "sacrifices knight" nor "gives up knight (Rxe2)" (Annemasse 2026, explanation audit corpus).
    [Fact]
    public void NothingGivenUpWhenItIsWonBackAtOnce()
    {
        const string fen = "1rb2rk1/4ppbp/pp1q2pB/8/P2nB3/R6P/1P3PP1/1NQ1R1K1 b - - 0 18";
        string exp = ConsoleOutputFormatter.ComposeMoveLine("d4e2", fen,
            new List<string> { "d4e2 e1e2 g7h6 c1e1 c8e6 a3d3 d6c7 d3c3" }, "-2.45", "-2.45", includeThreats: true).explanation;
        Assert.DoesNotContain("sacrific", exp);
        Assert.DoesNotContain("gives up", exp);
    }

    // A check or bait drags the guard away and the next move takes what it guarded: Rd7+
    // Kxd7 Qxc5, Rxd7 Qxd7 Qxa8+. Deflection was only ever named when it allowed mate.
    // (Lichess 00AoZ, 0068B)
    [Theory]
    [InlineData("8/1R6/p1pk4/6bp/1QP5/P7/KP6/3r2q1 b - - 2 44", "g1c5", "b7d7 d6d7 b4c5", "+2.00", "deflects king from defending queen")]
    [InlineData("r1q3k1/4bppp/pp2pn2/4B3/8/2N2Q2/PPPR1PPP/6K1 b - - 0 18", "f6d7", "d2d7 c8d7 f3a8", "+4.00", "deflects queen from defending rook")]
    public void ADeflectionThatWinsMaterialIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // Ra6+ Ke5 Rxf6: the king steps aside but still guards f6, so nothing was deflected.
    // (Lichess 00Bot)
    [Fact]
    public void AGuardThatStillGuardsIsNotDeflected()
        => Assert.DoesNotContain("deflect", Explain("8/5p2/p3kP2/8/5r2/R1P5/4P3/4K3 b - - 2 52", "f4f6", "a3a6 e6e5 a6f6", "+4.00"));
}
