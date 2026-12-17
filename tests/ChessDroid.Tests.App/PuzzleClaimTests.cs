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

    // Master-game lines: a pawn won through a recapture is a pawn break (Mackenzie–Englisch,
    // …c5 dxc5 fxe5), and a deflection that costs more than it wins isn't one (Bird–Mackenzie,
    // Qxe5 dxe5 Bxc5: the queen for a pawn and a bishop).
    [Theory]
    [InlineData("2k1r3/1pp1b1pp/p1p2p2/3rP3/3P1P2/4B2R/PP4PP/2R3K1 b - - 0 20", "c6c5 d4c5 f6e5 f4f5 h7h6 c5c6 d5a5 a2a3", "-0.21", "-0.21")]
    [InlineData("1r1q1rk1/1bp1n1pp/3p4/2bPpp2/1p2Q3/1B1PBN2/1PP2PPP/R3K2R w KQ f6 0 16", "e4e5 d6e5 e3c5 e7g6 c5f8 b7d5 b3d5 d8d5", "-4.06", "-0.11")]
    public void NoDeflectionForAPawnBreakOrALosingTrade(string fen, string line, string eval, string bestEval)
        => Assert.DoesNotContain("deflect", ConsoleOutputFormatter.ComposeMoveLine(line.Split(' ')[0], fen,
            new List<string> { line }, eval, bestEval, includeThreats: true).explanation);

    // Ra6+ Ke5 Rxf6: the king steps aside but still guards f6, so nothing was deflected.
    // (Lichess 00Bot)
    [Fact]
    public void AGuardThatStillGuardsIsNotDeflected()
        => Assert.DoesNotContain("deflect", Explain("8/5p2/p3kP2/8/5r2/R1P5/4P3/4K3 b - - 2 52", "f4f6", "a3a6 e6e5 a6f6", "+4.00"));

    // An x-ray was read off the board alone; the line never takes the piece behind: Qxh6 Qd3+
    // Ka2, or Qxe4 Nxf3 Qxf3 (the knight, not the queen). (Lichess 0ARY8, 04UcL)
    [Theory]
    [InlineData("1rr3k1/6n1/2pQ3p/1p1pPPp1/p5R1/P1N1q3/1P6/1K3R2 b - - 1 33", "c8d8", "d6h6 e3d3 b1a2", "+2.00")]
    [InlineData("1k1rr3/ppp2p1p/8/3pn1p1/1qP1n3/1P2PN1P/P1Q1BPP1/R4K1R b - - 1 18", "d5c4", "c2e4 e5f3 e4f3", "+2.00")]
    public void NoXRayWhenTheLineDoesntTakeThePieceBehind(string fen, string setup, string solution, string eval)
        => Assert.DoesNotContain("x-ray", Explain(fen, setup, solution, eval));

    // Re4 through the d-pawn at the queen; …d3 clears the rank and Rxc4 takes her. (Lichess 07jRF)
    [Fact]
    public void AnXRayTheLineCashesInIsStillNamed()
        => Assert.Contains("x-ray attack on queen", Explain("3r1rk1/4Rp1p/p3R1pQ/1p1p4/2q5/P1P2P2/1P4KP/8 b - - 9 31", "d5d4", "e6e4 d4d3 e4c4", "+2.00"));

    // A rook or queen mating along the home rank, the king walled in by its own unattacked
    // pieces, is named (Lichess 00Bg4). Qh7+ Kf8 Qh8# on the same rank is not one: g7 is
    // covered by the queen, not blocked (Lichess 002p5).
    [Fact]
    public void ABackRankMateIsNamed()
        => Assert.Contains("forced checkmate (back-rank mate in 2)",
            Explain("3r2k1/1q3ppp/p2rp3/Qp1B4/7P/P4P2/1PP3P1/1K1R3R b - - 0 21", "d6d5", "a5d8 d5d8 d1d8", "Mate in +2"));

    [Fact]
    public void AMateOnTheBackRankThroughOurOwnCoverIsNotBackRank()
    {
        string exp = Explain("r1bqr1k1/pp1nbpp1/2p2n2/6P1/2BP4/P7/1PQNNPP1/R3K2R b KQ - 0 13", "f6d5", "c2h7 g8f8 h7h8", "Mate in +2");
        Assert.Contains("forced checkmate (mate in 2)", exp);
        Assert.DoesNotContain("back-rank", exp);
    }

    // A mating line returned "forced checkmate" before the double/discovered check ran, so
    // Nf6# never said "double check" (Lichess 01z4c), nor f7# "discovered check" (02THe).
    [Theory]
    [InlineData("3QN1k1/1p3pb1/2r1p1p1/3pP3/3P3p/1B5P/PP3KP1/2r2n2 b - - 5 31", "c6c8", "e8f6", "double check, forced checkmate (mate in 1)")]
    [InlineData("3rrR1k/8/p4P1p/1p2BB1b/1P3P2/2PP4/p1NK4/8 b - - 1 36", "e8f8", "f6f7", "discovered check, forced checkmate (mate in 1)")]
    public void AMatingDoubleOrDiscoveredCheckIsNamed(string fen, string setup, string solution, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, "Mate in +1"));

    // A pin whose pinning piece the pinned one takes at a loss was dropped as "the piece is
    // taken": Bb5 against the queen pinned to its king, …Qxb5 Qxb5+ (Lichess 00ZeT).
    [Fact]
    public void APinThePinnedPieceBreaksAtALossIsNamed()
        => Assert.Contains("pins queen to king (absolute)",
            Explain("1Q1k4/4r3/2q4p/2p1pp1P/2Bb4/1P6/P6K/4R3 b - - 4 43", "d8d7", "c4b5 c6b5 b8b5", "+4.00"));

    // Attacking a piece already pinned to its king, which can't step away: …Bh6 Kb1 Bxf4
    // (Lichess 00dWq).
    [Fact]
    public void AttackingAPinnedPieceTheLineWinsIsNamed()
        => Assert.Contains("wins pinned queen",
            Explain("2r1kb2/5p1p/p3p3/1p2P1Q1/1Pq5/P1p3P1/2P4P/2KR1R2 w - - 0 28", "g5f4", "f8h6 c1b1 h6f4", "-2.00"));

    // Master-game lines: a recapture that happens to line up on a pawn pins nothing worth
    // saying (MacDonnell–Mackenzie, …Qxd5), and a pinned piece traded off isn't won
    // (…Bb4 O-O-O Bxd2+ Nxd2).
    [Theory]
    [InlineData("r4rk1/p2q3p/1bp1p1p1/1p1BP3/1P3P2/P2Q4/1B4PP/3R1R1K b - - 0 26", "d7d5 d3c2 d5a2 c2c1 a8d8 d1d6 b6c7 c1c3", "+0.42", "-0.20", "pins")]
    [InlineData("r3kbnr/pp1n1pp1/2p1p2p/q6P/3P4/3Q1NN1/PPPB1PP1/R3K2R b KQkq - 0 12", "f8b4 e1c1 b4d2 f3d2 a5a2 g3e4 g8f6 e4d6", "+0.17", "+0.17", "pinned")]
    public void NoPinClaimForARecaptureOrATrade(string fen, string line, string eval, string bestEval, string word)
        => Assert.DoesNotContain(word, ConsoleOutputFormatter.ComposeMoveLine(line.Split(' ')[0], fen,
            new List<string> { line }, eval, bestEval, includeThreats: true).explanation);

    // A queen hit by Bg5 has nowhere to go: the squares behind it on the bishop's diagonal looked
    // free while it still stood in the way, and taking the bishop dropped the claim (…Qxg5
    // Qxg5). (Lichess 009FP)
    [Fact]
    public void ATrappedQueenThatTakesAtALossIsNamed()
        => Assert.Contains("traps queen",
            Explain("r1b1k1nr/ppp2pbp/3ppqp1/8/2BnP3/N2P2QP/PPP2PP1/R1B1K2R b KQkq - 4 9", "e6e5", "c1g5 f6g5 g3g5", "+2.00"));

    // A king with no squares is in check, not trapped: Qh5+ read "traps king". (Lichess 00qJM)
    [Fact]
    public void AKingIsNeverTrapped()
        => Assert.DoesNotContain("traps king", Explain("2R5/p4ppk/1p6/6Q1/8/7P/q4PPK/4r3 b - - 0 35", "a2e6", "g5h5 e6h6 h5f7", "+4.00"));

    // Master-game lines: a rook "trapped" on g6 and a queen "won" on h3 that the line never
    // takes (…Qd1+ Kh4 Qe1+; Rh2 Ne8 Qd7 Qg3+).
    [Theory]
    [InlineData("6k1/p5p1/4b1r1/4B1P1/3P1QK1/2P4p/PR6/7q w - - 0 48", "g4h5 h1d1 h5h4 d1e1 b2f2 e6a2 h4h5 e1d1", "+0.00", "+0.00", "traps")]
    [InlineData("r5k1/1p3pp1/1PnQ1n2/pB4p1/3pP1P1/3P1P1q/2rN1R2/R5K1 w - - 0 27", "f2h2 f6e8 d6d7 h3g3 h2g2 g3d6 b5c6 d6c6", "-0.49", "+0.00", "undefended")]
    public void NoTrapOrUndefendedPieceTheLineDoesntWin(string fen, string line, string eval, string bestEval, string word)
        => Assert.DoesNotContain(word, ConsoleOutputFormatter.ComposeMoveLine(line.Split(' ')[0], fen,
            new List<string> { line }, eval, bestEval, includeThreats: true).explanation);

    // A promotion down the line was never named: the forcing move that makes way for it
    // (Rxg7 Kxg7 e1=Q, Lichess 01CxB), the pawn that runs through (h6 Kc6 h7 Kxd7 h8=Q, 018Iz).
    [Theory]
    [InlineData("4k3/R5R1/5pKp/1Pp3r1/8/6P1/4p2P/8 w - - 3 53", "g6f6", "g5g7 f6g7 e2e1q", "-4.00", "lets e-pawn promote")]
    [InlineData("8/3P4/8/1kP2pbP/8/5K2/8/8 b - - 0 51", "b5c5", "h5h6 c5c6 h6h7 c6d7 h7h8q", "+4.00", "h-pawn promotes in 3")]
    public void APromotionDownTheLineIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // Master-game lines: a promoted piece taken at once is no promotion (Carlsen–Aronian, e6 …
    // e8=R Qxe8).
    [Fact]
    public void NoPromotionClaimForALostPiece()
        => Assert.DoesNotContain("promot", ConsoleOutputFormatter.ComposeMoveLine("e5e6",
            "3r1bk1/q4p1n/6p1/3NP2p/1p1P4/1P4PP/P1rB2Q1/3R1R1K w - - 0 33",
            new List<string> { "e5e6 a7a8 e6e7 d8d5 e7e8r a8e8 g2d5 f8e7" }, "+2.51", "+2.51", includeThreats: true).explanation);

    // A king move while the pawn promotes later anyway doesn't cause it (Belkadi–Petrosian, …Kh3 …
    // g1=Q+): "then g-pawn promotes" says what follows, not "lets" or "promotes in".
    [Fact]
    public void AMoveThatDoesntCauseThePromotionGetsNoCreditForIt()
    {
        string exp = ConsoleOutputFormatter.ComposeMoveLine("g4h3", "8/7p/p6P/4B3/P5kn/6p1/8/5K2 b - - 0 67",
            new List<string> { "g4h3 e5c3 g3g2 f1f2 h3h2 f2e3 g2g1q e3e4" }, "-12.09", "-12.09", includeThreats: true).explanation;
        Assert.Contains("then g-pawn promotes (g1=Q", exp);
        Assert.DoesNotContain("lets", exp);
        Assert.DoesNotContain("promotes in", exp);
    }

    // Interference was never named: a check drives a piece onto the line between its own
    // defender and what it guards, and the next move takes there. Rh5+ Ke6 Rxh6+ (Lichess
    // 01RXs); …Bb4+ Bd2 Nxd3+ (09jLi).
    [Theory]
    [InlineData("8/8/3r3p/p1P1k3/4pp2/PPKp4/6PR/8 b - - 0 40", "d3d2", "h2h5 e5e6 h5h6", "+4.00", "forces interference (king blocks rook's defence)")]
    [InlineData("N1b4r/pp1k1ppp/4p3/2b1n3/2Pp2Pq/3B4/PP3P1P/R1BQK2R w KQ - 0 14", "c1f4", "c5b4 f4d2 e5d3 e1e2 d3b2", "-4.00", "forces interference (bishop blocks queen's defence)")]
    public void InterferenceIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // A free developing move that happens to block a defence interferes with nothing: dxe5 Be7
    // exf6 (Lichess 01i25).
    [Fact]
    public void AnUnforcedBlockIsNoInterference()
        => Assert.DoesNotContain("interference", Explain("r2q1rk1/pbp2ppp/1pnbpn2/3pN3/3P4/2P1P1B1/PP1NBPPP/R2QK2R b KQ - 3 9", "c6e5", "d4e5 d6e7 e5f6", "+2.00"));

    private static (string explanation, string threats) Line(string fen, string line, string eval, string bestEval)
    {
        var (exp, thr, _) = ConsoleOutputFormatter.ComposeMoveLine(line.Split(' ')[0], fen, new List<string> { line }, eval, bestEval, includeThreats: true);
        return (exp, thr);
    }

    // The threats column judged gains from the board alone: 2.Nf3 "wins pawn on e5", and a rook
    // "trapped" on g6 the line never takes. Not taken in the line, a piece is attacked, not won.
    [Fact]
    public void AThreatTheLineDoesntCashInIsAnAttackNotAWin()
    {
        var (_, nf3) = Line("rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2", "g1f3 b8c6 f1b5 g8f6 e1g1 f6e4 f1e1 e4d6", "+0.38", "+0.38");
        Assert.DoesNotContain("wins pawn on e5", nf3);
        var (_, kh5) = Line("6k1/p5p1/4b1r1/4B1P1/3P1QK1/2P4p/PR6/7q w - - 0 48", "g4h5 h1d1 h5h4 d1e1 b2f2 e6a2 h4h5 e1d1", "+0.00", "+0.00");
        Assert.DoesNotContain("trapped", kh5);
        Assert.Contains("attacks rook on g6", kh5);
    }

    // …but a piece the explanation finds won, wherever it went, keeps its threat: Rh2 Na6 Qd6
    // Qxh2+ Qxh2 traps the queen on h3.
    [Fact]
    public void AThreatTheExplanationBacksStands()
    {
        var (exp, thr) = Line("5rk1/1pQ2pp1/1P3n2/p5p1/1nBpP1P1/3P1P1q/2rN1R2/R5K1 w - - 0 29", "f2h2 b4a6 c7d6 h3h2 d6h2 a6c5 h2e5 f6d7", "+3.54", "+3.54");
        Assert.Contains("traps queen", exp);
        Assert.Contains("queen on h3 is trapped", thr);
    }

    // Every named mate Lichess tags, from a puzzle tagged with it: the six its tagger defines
    // (Anastasia's, hook, Arabian, Boden's, double-bishop, dovetail) by its exact rules, the
    // others (Opera, Pillsbury's, swallow's tail, epaulette, corner, Morphy's) from its
    // descriptions. All read plain "forced checkmate (mate in N)".
    [Theory]
    [InlineData("4r3/1k6/pp3r2/1b2P2p/3R1p2/P1R2P2/1P4PP/6K1 w - - 0 35", "e5f6", "e8e1 g1f2 e1f1", "Mate in -2", "forced checkmate (Opera mate in 2)")] // 000Zo
    [InlineData("r6r/1pNk1ppp/2np4/b3p3/4P1b1/N1Q5/P4PPP/R3KB1R w KQ - 3 18", "c7a8", "a5c3", "Mate in -1", "forced checkmate (Boden's mate in 1)")] // 001gi
    [InlineData("5r1k/pp4pp/5p2/1BbQp1r1/6K1/7P/1PP3P1/3R3R w - - 2 26", "g4h4", "c5f2 g2g3 f2g3", "Mate in -2", "forced checkmate (Morphy's mate in 2)")] // 001om
    [InlineData("7k/p4R1p/3p3r/2pN1n2/2PbBBb1/3P2P1/P3r3/5R1K w - - 1 28", "f4h6", "f5g3", "Mate in -1", "forced checkmate (corner mate in 1)")] // 002Q2
    [InlineData("6k1/p4pp1/1p5p/4b3/4B3/4P1P1/PpR2PKP/3r4 b - - 1 30", "b2b1q", "c2c8 d1d8 c8d8", "Mate in +2", "forced checkmate (Pillsbury's mate in 2)")] // 0071N
    [InlineData("3rk3/5p1r/p2Np1p1/3bP3/P2n4/8/1P3RPP/5RK1 b - - 4 25", "e8e7", "f2f7 h7f7 f1f7", "Mate in +2", "forced checkmate (hook mate in 2)")] // 009IO
    [InlineData("Q5k1/5q2/p2p4/b1p1pr2/P7/6P1/4KP1R/8 b - - 3 38", "g8g7", "a8h8 g7g6 h8h6", "Mate in +2", "forced checkmate (swallow's tail mate in 2)")] // 00CtS
    [InlineData("rnbk3r/pppp1Bpp/8/5p2/4p3/2PP4/P1P2PPP/R1B1K2R b KQ - 0 13", "h8f8", "c1g5", "Mate in +1", "forced checkmate (double-bishop mate in 1)")] // 00FjB
    [InlineData("5bk1/2R4p/6p1/8/2b1NP1P/4P1K1/r7/8 b - - 2 45", "c4d3", "e4f6 g8h8 c7h7", "Mate in +2", "forced checkmate (Arabian mate in 2)")] // 00H8a
    [InlineData("2r4k/5p2/4pNp1/6Pp/q6P/7r/2PQ4/1RKN4 w - - 2 37", "d2b4", "c8c2", "Mate in -1", "forced checkmate (epaulette mate in 1)")] // 00LWX
    [InlineData("8/2rkb3/1p6/6P1/5q2/3R4/Q1P1K3/8 b - - 4 37", "d7c6", "a2d5", "Mate in +1", "forced checkmate (dovetail mate in 1)")] // 00j1r
    [InlineData("r4r1k/1pp1NppR/3p4/p3n3/4P3/1PPP2P1/1P1K2P1/3R4 b - - 0 22", "h8h7", "d1h1", "Mate in +1", "forced checkmate (Anastasia's mate in 1)")] // 01J5O
    public void NamedMatesAreNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // A zwischenzug was only named when the in-between move was a check. Lichess's rule: the
    // opponent has just captured, and the line plays a forcing move before taking back with a
    // recapture that was there all along. Mackenzie–Bird 1885, 4.Nxd4 a6 5.Ba4 exd4 (the bishop
    // attacked first). Castling first and recapturing later (Mackenzie–Bird 1878, 6.O-O … cxd4)
    // is just a recapture put off.
    [Theory]
    [InlineData("r1bqkbnr/pppp1ppp/8/1B2p3/3NP3/8/PPPP1PPP/RNBQK2R b KQkq - 0 4", "n", "a7a6 b5a4 e5d4 e1g1 f8c5 d2d3 c7c6 b1d2", "+1.11", "+0.69", true)]
    [InlineData("rn1qkbnr/pb1p1ppp/1p2p3/8/3pP3/2PB3N/PP3PPP/RNBQK2R w KQkq - 0 6", "P", "e1g1 b8c6 c3d4 c6d4 b1c3 d4c6 c1f4 a7a6", "-0.30", "+0.46", false)]
    public void AZwischenzugBeforeARecaptureIsNamed(string fen, string captured, string line, string eval, string bestEval, bool named)
    {
        string exp = ConsoleOutputFormatter.ComposeMoveLine(line.Split(' ')[0], fen, new List<string> { line }, eval, bestEval,
            includeThreats: true, previous: new PreviousMove("d4", captured[0])).explanation;
        if (named) Assert.Contains("zwischenzug (before recapturing knight)", exp);
        else Assert.DoesNotContain("zwischenzug", exp);
    }

    // A decoy was only a king lured into check by a sacrifice. A queen lured onto a fork square
    // (…Qxg5 Qxg5 Nf3+ … Nxg5, Lichess 00Kq4) and a king drawn out by an even trade and forked
    // (…Rxc2 Kxc2 Ne3+ … Nxd1, 00Rmm) are decoys too.
    [Theory]
    [InlineData("r2qk3/5p1r/p1p1p3/1p1pP1p1/P1nP2Pn/2P2NB1/2P2P2/R1QR2K1 w q - 1 21", "f3g5", "d8g5 c1g5 h4f3 g1g2 f3g5", "-2.00", "decoys queen to g5")]
    [InlineData("2rr2k1/5ppp/p7/1p1nP3/1B1P1PP1/PK5P/4R3/3R4 w - - 4 30", "e2c2", "c8c2 b3c2 d5e3 c2d3 e3d1", "-2.00", "decoys king to c2")]
    public void ALureThatWinsMaterialIsADecoy(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // Rxf8+ Kxf8 Rf1+ Ke7: rooks traded and a check, nothing won by it.
    [Fact]
    public void ATradeFollowedByACheckIsNoDecoy()
        => Assert.DoesNotContain("decoy", ConsoleOutputFormatter.ComposeMoveLine("f1f8", "5rk1/8/8/8/8/8/8/3R1RK1 w - - 0 1",
            new List<string> { "f1f8 g8f8 d1f1 f8e7 f1e1" }, "+5.00", "+5.00", includeThreats: true).explanation);

    // Skewers were judged from the board: these two read "deflects king…" and "winning position".
    // (Lichess 04711 Rd8+ Ke7 Rxg8; 02xCt Ra1+ Kd2 Rd1+ Ke3 Rxd5)
    [Theory]
    [InlineData("5kr1/5p2/4p3/pp5R/6P1/P2R2KP/1r6/8 b - - 1 37", "b5b4", "d3d8 f8e7 d8g8", "+4.00", "skewers king, winning rook")]
    [InlineData("2R5/8/p7/3n3R/4p2P/1k6/r1p2P2/2K5 w - - 4 51", "h5d5", "a2a1 c1d2 a1d1 d2e3 d1d5", "-4.00", "sets up skewer (wins rook)")]
    public void ASkewerTheLinePlaysOutIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // Rh8+ Kd7 Rxc8 Kxc8 only trades rooks (011jz); Qf4 … Qxe4 wins the bishop in front, not the
    // pawn behind it (00WbE).
    [Theory]
    [InlineData("2rrk3/p1p2p2/1p3P2/2p1P1PR/7p/1P6/P5P1/6K1 b - - 0 32", "d8d5", "h5h8 e8d7 h8c8 d7c8 e5e6", "+2.00")]
    [InlineData("5rk1/2pp1q1p/n5p1/pp1PP3/3PB1PP/P2Q1p2/5P2/R5K1 w - - 0 25", "d3b5", "f7f4 b5d7 f4e4", "-4.00")]
    public void NoSkewerWhenTheLineWinsNothingByIt(string fen, string setup, string solution, string eval)
        => Assert.DoesNotContain("skewer", Explain(fen, setup, solution, eval));

    // …Bb5 Qa3 Bxf1 Rxf1 (Club04, Biel 2026): the rook costs the bishop.
    [Fact]
    public void ASkewerThatCostsTheBishopWinsTheExchange()
        => Assert.Contains("skewers queen, winning the exchange", ConsoleOutputFormatter.ComposeMoveLine("d7b5",
            "2rq1rk1/pp1b1pbp/3pp1p1/2P5/1P1nPN2/3QN2P/P2B1PP1/2R2RK1 b - - 0 21",
            new List<string> { "d7b5 d3a3 b5f1 c1f1 d6c5 f1d1" }, "-3.68", "-3.68", includeThreats: true).explanation);

    // Discovered attacks were judged from the board: a target still defended after the move went
    // unnamed (022HT Nxd4 Bxd4 Bxg4, 06ATY dxe6 Qf6 Qxd8), and so did one that comes a forcing move
    // later (00yPS Qc8+ Kg7 f6+ Kxf6 Qxg4, 00Y6y Nf1+ Kg1 Ng3+ Kf2 Nxe2).
    [Theory]
    [InlineData("r3k2r/ppp1qppp/2np4/2b1p3/2P1P1b1/3P1N2/PP2BPPP/R1BQK2R b KQkq - 2 8", "c6d4", "f3d4 c5d4 e2g4", "+2.00", "discovered attack on bishop")]
    [InlineData("3r1rk1/ppp2qbp/2n1p1p1/3PPp2/2B1p3/1P2B2P/P1PQ1PP1/1K1R3R b - - 0 16", "c6e5", "d5e6 f7f6 d2d8", "+4.00", "discovered attack on rook")]
    [InlineData("5k2/p3pp2/7p/2Qp1P2/6B1/6q1/2K5/8 b - - 2 43", "g3g4", "c5c8 f8g7 f5f6 g7f6 c8g4", "+4.00", "sets up discovered attack (wins queen)")]
    [InlineData("5k2/5pp1/8/1p2N3/1P6/7P/3nR1P1/2r3K1 w - - 1 48", "g1h2", "d2f1 h2g1 f1g3 g1f2 g3e2", "-2.00", "sets up discovered check (wins rook)")]
    public void ADiscoveryTheLinePlaysOutIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // …Nh4 uncovers the queen's line to d7, but nothing is won there. (011N0)
    [Theory]
    [InlineData("r5k1/p1pN1p2/1p1b2p1/3p1n2/3P4/2P3Pq/P2Q1P1P/1R2R1K1 w - - 3 23", "e1e2", "f5h4 d7f6 g8g7", "-2.00")]
    public void NoDiscoveredAttackWhenTheLineWinsNothingByIt(string fen, string setup, string solution, string eval)
        => Assert.DoesNotContain("discovered", Explain(fen, setup, solution, eval));

    // Nf7+ Kg8 Nxg5+ forks king and rook; the check it uncovers later comes after that. (00GBX)
    [Theory]
    [InlineData("r6k/pp2n1pp/2nN4/4p1Br/1PB5/2P4b/P3Nb1P/R2R3K b - - 1 22", "h5g5", "d6f7 h8g8 f7g5", "+2.00")]
    public void AForkStaysAForkWhenItUncoversACheckLater(string fen, string setup, string solution, string eval)
    {
        string exp = Explain(fen, setup, solution, eval);
        Assert.Equal("forks king and rook, then discovered check (Nxg5+)", exp);
    }

    // …Bxf4+ exf4 Rxd3 (Perrin–Mackenzie 1874): the rook on d3 was due to be retaken anyway.
    [Fact]
    public void AZwischenzugIsntRenamedADiscoveredAttack()
    {
        const string before = "3r1rk1/2p3pp/pp1bp1q1/5p2/1PP1bP2/P2RP2P/1BQ3PK/R5N1 b - - 0 25";
        string exp = ConsoleOutputFormatter.ComposeMoveLine("d6f4", before,
            new List<string> { "d6f4 e3f4 d8d3 c2f2 f8d8 b2e5 d3d2 g1e2" }, "-4.84", "-4.84", includeThreats: true).explanation;
        Assert.Contains("zwischenzug", exp);
    }

    // "gives check" is about this move: "sets up discovered check" doesn't already say it.
    [Fact]
    public void ALaterDiscoveredCheckDoesntHideThisMovesCheck()
    {
        const string fen = "rnbqk1nr/p1pp1ppp/8/1p2P3/2B4b/2N2N2/PPPP3p/R1BQ1R1K w kq b6 0 10";
        var line = ConsoleOutputFormatter.ComposeMoveLine("c4f7", fen,
            new List<string> { "c4f7 e8f7 f3h4 g8f6 d2d4 c8b7 d4d5 h8f8" }, "+4.89", "+4.89", includeThreats: true);
        Assert.Contains("sets up discovered check (wins bishop)", line.explanation);
        Assert.Contains("gives check", line.threatsText);
    }

    // Nd5 Nxd5 cxd5 Bxd5 drops a pawn: the knights come off. It could read "gives up knight (Nxd5)".
    [Fact]
    public void ATradedKnightIsntGivenUp()
        => Assert.Null(LineMaterialOutcome.DescribeGivenUp("c3d5",
            "3r1rk1/1bp1b1pp/pp2pnq1/4np2/1PP5/P1N1P2P/1BQ1BPP1/R4RNK w - - 0 19",
            new List<string> { "c3d5 f6d5 c4d5 b7d5 g1f3 e7d6 b2e5 d6e5" }));

    // Forks were judged from the board: these went unnamed, or read "deflects king…" and "double
    // attack: check and wins material". The forked queen may take the forker at a loss (0A3ME Bc4+
    // Qxc4 Nxc4), and the fork may come a forcing move later (06Vhm, 03zt3 Bb5 Qxb5 Nc7+, 047oD).
    // (Lichess 04HmU, 02YjH, 0A3ME, 06Vhm, 03zt3, 047oD)
    [Theory]
    [InlineData("4Qb2/6k1/3BBq1p/p1pP4/P7/4n2P/6PK/8 w - - 1 38", "d6g3", "e3f1 h2g1 f1g3", "-4.00", "forks king and bishop")]
    [InlineData("r2qkb1r/pQ2pppp/3p4/8/3n4/6PP/PP3P2/RN2R1K1 b kq - 0 14", "d4c2", "b7c6 d8d7 c6a8 d7d8 a8c6", "+2.00", "forks king and rook")]
    [InlineData("r7/pp2pkbp/2n3p1/2p5/8/2P1B3/q1PNBPPP/1R1R2K1 b - - 0 16", "g7c3", "e2c4 a2c4 d2c4", "+2.00", "forks king and queen")]
    [InlineData("6k1/2p1n2p/1bn3p1/3p2Pb/2p1p2q/2Q1P3/1B3PBN/5NK1 b - - 1 25", "e7f5", "c3h8 g8f7 h8f6 f7e8 f6c6", "+4.00", "sets up fork (wins knight)")]
    [InlineData("r2qk2r/pp2bp2/3p1n1p/2pNp1p1/2B1P3/3PBP2/PPPQ1P1K/5R2 b kq - 1 13", "d8d7", "c4b5 d7b5 d5c7 e8f8 c7b5", "+2.00", "sets up fork (wins queen)")]
    [InlineData("r3k2r/pppb1ppp/2n1pn2/8/QbPPq3/2N1B3/PP2NPPP/R3KB1R w KQkq - 9 9", "a2a3", "c6d4 a4b4 d4c2 e1d2 c2b4 c3e4 f6e4", "-2.00", "sets up fork (wins queen)")]
    public void AForkTheLineCashesInIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // Qxe8+ Qxe8 Rxe8+: the rook was free and the queens come off; the check on king and queen
    // forks nothing. (043zc)
    [Theory]
    [InlineData("r5k1/1p1q1pp1/p6p/2PP4/4Q3/8/5PPP/4R1K1 b - - 0 25", "a8e8", "e4e8 d7e8 e1e8", "+4.00")]
    public void AQueenTradeWithCheckIsNoFork(string fen, string setup, string solution, string eval)
        => Assert.DoesNotContain("fork", Explain(fen, setup, solution, eval));

    // A capture's point went unsaid when lesser claims had filled the slots: …Nxe4 Bxd8 Nxd2 read
    // "creates threat on queen" (a refuted "hangs queen" took a slot), Bxa3 Rxb1+ Qxb1 too.
    // (Lichess 09DEx, 0C15U)
    [Theory]
    [InlineData("r2q1rk1/b1pn1ppp/p2p1n2/3P2B1/3PN3/5N2/P4PPP/1R1Q1RK1 w - - 3 18", "d1d2", "f6e4 g5d8 e4d2", "-4.00", "removes defender of queen")]
    [InlineData("1n1q1rk1/2p2ppp/3b4/1r2p3/4Q3/P3PP2/1B4PP/1R2K1NR b K - 1 15", "d6a3", "b2a3 b5b1 e4b1", "+2.00", "wins bishop")]
    public void TakingAPieceIsSaid(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // En passant later in the line is named when it's part of the play: the double step answered
    // our check (Bd3+ f5 exf6+), or the capture checks (Qe5+ f4 exf3+). (Lichess 01ZrS, 01MsO)
    [Theory]
    [InlineData("3R4/1br1npp1/1p2p1k1/p3P1pN/P1B3P1/1P5P/5P2/6K1 b - - 2 31", "e7c6", "c4d3 f7f5 e5f6 g6f7 d8h8", "+2.00", "then takes en passant with discovered check (exf6+)")]
    [InlineData("5rk1/2p3b1/3pq3/P4rp1/1PP1p1Q1/4B2P/5P1K/2R2R2 w - - 0 36", "e3g5", "e6e5 f2f4 e4f3", "-4.00", "then takes en passant with discovered check (exf3+)")]
    public void AForcedEnPassantLaterIsNamed(string fen, string setup, string solution, string eval, string claim)
        => Assert.Contains(claim, Explain(fen, setup, solution, eval));

    // 9.Kh1 d5 exd6: Black chose the double step; the en passant isn't the point of Kh1
    // (Mackenzie–Smith 1871).
    [Fact]
    public void AnEnPassantTheOpponentChoseIsNotNamed()
        => Assert.DoesNotContain("en passant", ConsoleOutputFormatter.ComposeMoveLine("g1h1",
            "rnbqk1nr/pppp1ppp/8/4P3/2B4b/2N2N2/PPPP3p/R1BQ1RK1 w kq - 0 9",
            new List<string> { "g1h1 d7d5 e5d6 c7d6 d1e2 h4e7 f3g5 g8f6" }, "+2.60", "+2.60", includeThreats: true).explanation);

    // A quiet move whose piece goes on to make the tactic. Nc4 Rhh8 Nb6+ Kb7 Nxc8: the knight
    // it moved forks king and rook (Lichess 01QsE). Qf6 Kf8 Qh8+ Ke7 Qxc8: the queen it moved
    // skewers king and rook (04Qju). Bd5 Kg8 Re1+ Kh8 Rxd1: the bishop's move opens the e-file
    // for a discovered check (04Czu). Before, all three were named only by their first move.
    [Theory]
    [InlineData("k1r5/P1p5/3p1p1r/3Pp2p/4P3/8/3N2PP/R5K1 b - - 1 35", "c7c6", "d2c4 h6h8 c4b6 a8b7 b6c8", "+4.00", "sets up fork (wins rook)")]
    [InlineData("b4rk1/P4p1p/3bp1p1/1qn5/2pB3Q/8/1P4PP/R3R1K1 b - - 3 31", "f8c8", "h4f6 g8f8 f6h8 f8e7 h8c8", "+2.00", "sets up skewer (wins rook)")]
    [InlineData("5rk1/p5bp/4R1p1/2p3B1/P1PpB3/6P1/6KP/3r4 b - - 4 40", "g8f7", "e4d5 f7g8 e6e1 g8h8 e1d1", "+2.00", "sets up discovered check (wins rook)")]
    public void AQuietMoveThatSetsUpATacticNamesIt(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // …Kd8 Ne3 Bg4+ Kf2 Bxd1: Bg4+ wins the queen whether or not the king moves first, so it
    // isn't the point of …Kd8.
    [Fact]
    public void ATacticThatWasThereAnywayIsNotCreditedToTheQuietMove()
        => Assert.DoesNotContain("skewer", ConsoleOutputFormatter.ComposeMoveLine("e8d8",
            "rnb1k1nr/ppp1qp2/8/1B1P3p/3b1pNP/5K2/PPPP2P1/RNBQ3R b kq - 0 10",
            new List<string> { "e8d8 g4e3 c8g4 f3f2 g4d1 b1a3 d1g4 a3c4" }, "-7.54", "-7.54", includeThreats: true).explanation);

    // After a quiet move only the next move counts, and only if the reply took nothing.
    // Qe2 Rxf3 Qxf3 Kxh7 Qd3+: the check two moves on has nothing to do with Qe2. Na4 Nxe5 Nxe5:
    // what follows comes from Black's capture. …Nb5 Bxh8 Nxc3: the knight forks queen and rook,
    // but only after White has taken a rook.
    [Theory]
    [InlineData("c2e2", "r2q1r1k/pp1bn1pB/1b2p2p/n1p5/8/B1N2N2/P1Q2PPP/3R1RK1 w - - 0 18", "c2e2 f8f3 e2f3 h8h7 f3d3 e7f5 d3d7 f5d4", "+0.28")]
    [InlineData("c3a4", "2bqnrk1/1r2ppbp/2np2p1/4P3/1p5B/2N2N2/PP2BPPP/R2QR1K1 w - - 0 15", "c3a4 c6e5 f3e5 g7e5 e2a6 b7c7 e1e5 c8a6", "-0.53")]
    [InlineData("d6b5", "qr3rkb/p1p2p1p/2bnpBp1/3p4/1P1P1PP1/2P1N2N/Q3P2P/1RK2R1B b - - 0 13", "d6b5 f6h8 b5c3 a2b2 c3b1 h8f6 c6a4 b2b1", "+2.20")]
    public void NoSetupBeyondAQuietMovesNextMoveOrAfterACapturingReply(string move, string fen, string line, string eval)
        => Assert.DoesNotContain("sets up", ConsoleOutputFormatter.ComposeMoveLine(move, fen,
            new List<string> { line }, eval, eval, includeThreats: true).explanation);

    // Why the move is safe: the piece that would take it is pinned to its king. Qxg6, and the
    // f7-pawn can't take back past Bb3 (Lichess 00Knu); Qf8, and the bishop on g7 can't take
    // past Rf7 (00kZO).
    [Theory]
    [InlineData("r2q1rk1/p3bpp1/2pp1nb1/4p1Q1/8/1B3N1P/PPP3P1/R1B2RK1 b - - 0 18", "f6e4", "g5g6 d8b6 g1h2", "pinned pawn on f7 can't take back")]
    [InlineData("3Q4/4rRbk/p1qp2p1/1p2r2p/2p1P1bP/6N1/PP4P1/1B3R1K b - - 11 37", "c6d7", "d8f8 e7f7 f1f7 d7f7 f8f7", "pinned bishop on g7 can't take")]
    public void APinnedPieceThatCantTakeIsNamed(string fen, string setup, string solution, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, "+2.00"));

    // Without the bishop on b3 the f7-pawn isn't pinned, so nothing explains Qxg6 that way.
    [Fact]
    public void NoPinnedPieceClaimWhenThePieceIsntPinned()
        => Assert.DoesNotContain("can't take", Explain("r2q1rk1/p3bpp1/2pp1nb1/4p1Q1/8/5N1P/PPP3P1/R1B2RK1 b - - 0 18", "f6e4", "g5g6 d8b6 g1h2", "+2.00"));

    // A pin a move later that wins the pinned piece. Rxd5 Rxd5 Bb3 Kf8 Bxd5: the bishop pins the
    // rook to the king and takes it (Lichess 00W5B). …Rd2+ Kc1 Rc8 Rd1 Rcxc2+: the rook pins the
    // knight and takes it (00x5X).
    [Theory]
    [InlineData("1r4k1/p5pp/5p2/2Rb4/1P4P1/P2r4/3P3P/3B1RK1 b - - 3 34", "d3d2", "c5d5 d2d5 d1b3 g8f8 b3d5", "+2.00", "sets up pin (wins rook)")]
    [InlineData("7r/Bp1k1ppp/b7/4P3/1b1N4/8/PP3rPP/R2K3R w - - 0 19", "d4c2", "f2d2 d1c1 h8c8 h1d1 c8c2", "-4.00", "sets up pin (wins knight)")]
    public void APinLaterInTheLineIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // …Rb2 Rh3 Ree2: the bishop on g2 was pinned before …Ree2, so that's no new pin.
    [Fact]
    public void APinThatWasThereAlreadyIsNotSetUp()
        => Assert.DoesNotContain("sets up pin", ConsoleOutputFormatter.ComposeMoveLine("e2b2",
            "8/1p5R/5k2/p1p3p1/P1P1p1P1/1P6/4r1BK/4r3 b - - 0 33",
            new List<string> { "e2b2 h7h3 e1e2 h2g1 e2g2 g1f1 g2f2 f1e1" }, "-11.67", "-11.67", includeThreats: true).explanation);

    // A deflection now: the taker leaves what it guarded. h6+ Kxh6 Rxf8 (Lichess 03VQT) was hidden by
    // "advances passed pawn"; Re1+ Kxe1 Qxe3+ (07hJ5) only said "decoy sacrifice"; …Qxa6 Rxa6 c1=Q
    // (05qKk) takes the rook off the promotion square.
    [Theory]
    [InlineData("6r1/1pp3k1/3p4/p2Pp1pP/2P1n1P1/P7/1P4K1/5R2 b - - 0 36", "g8f8", "h5h6 g7h6 f1f8", "+2.00", "deflects king from defending rook")]
    [InlineData("7Q/4kpp1/p1p1p3/P1q2b2/2B5/3PRPp1/1PP1K1P1/r7 w - - 0 29", "h8g7", "a1e1 e2e1 c5e3", "-4.00", "decoy sacrifice (rook), deflects king from defending rook")]
    [InlineData("k7/b1p2p2/Qnn5/1R1r1N1p/8/3q1NP1/2p3PK/R7 w - - 4 33", "b5d5", "d3a6 a1a6 c2c1q", "-2.00", "deflects rook from guarding c1")]
    public void ADeflectionTheLinePlaysOutIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // …and one a move later: h4+ Kf5 g4+ Kxg4 Qxf6 (Lichess 00TLz).
    [Fact]
    public void ADeflectionLaterInTheLineIsNamed()
        => Assert.Contains("sets up deflection (wins queen)",
            Explain("8/p3Q2p/6p1/4p1k1/5q2/8/Pr4PP/6K1 b - - 1 36", "f4f6", "h2h4 g5f5 g2g4 f5g4 e7f6", "+2.00"));

    // R1e7+ Qxe7 Rxe7+ Kxe7 Nxc6+ also deflects the king, but the fork says more (Lichess 01l3i).
    [Fact]
    public void ALaterForkIsNamedBeforeADeflection()
    {
        string exp = Explain("r3R3/Q1pk1p2/1pbp4/6qp/3N4/7P/PPP5/1K2R3 b - - 0 32", "a8a7", "e1e7 g5e7 e8e7 d7e7 d4c6 e7d7 c6a7", "+2.00");
        Assert.Contains("sets up fork (wins rook)", exp);
        Assert.DoesNotContain("deflection", exp);
    }

    // What the first move does for the mate: Qg8+ Rxg8 Nf7# takes the rook off f7 (Lichess 08Xtt);
    // …Qxf2+ Rxf2 Rxe1+ takes it off e1 (02cVl).
    [Theory]
    [InlineData("r2q1r1k/1b1np1bp/p1npQ1p1/1p4N1/3P4/1B5P/PP3PP1/RNBR2K1 b - - 2 15", "c6d4", "e6g8 f8g8 g5f7", "Mate in +2", "deflects rook from guarding f7, forced checkmate")]
    [InlineData("2k1rr2/1ppb4/1pnp1q2/3Q2p1/PP1N4/2P3Pp/4RPBP/4R1K1 w - - 0 23", "g2h1", "f6f2 e2f2 e8e1 f2f1 e1f1", "Mate in -3", "deflects rook from defending rook, forced checkmate")]
    public void ADeflectionThatMatesIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // Qg6+ Kh8 Qxh6#: the king just steps aside, off a pawn. Not worth the words. (Lichess 08jRp)
    [Fact]
    public void AKingSteppingAsideInAMateIsNoDeflection()
        => Assert.DoesNotContain("deflects", Explain("r4rk1/1pp1N3/3p3p/3Pq1p1/2P1Qp2/P6P/4BPPK/8 b - - 3 25", "g8g7", "e4g6 g7h8 g6h6", "Mate in +2"));

    // The moved piece gives check and the piece that would take it is pinned: …Nf3+, the g2-pawn pinned
    // by the queen on f2 (Lichess 0Aehj), Nd6# with the d7-rook pinned by the queen (0CJLB).
    [Theory]
    [InlineData("5bk1/8/6Pp/4Q1n1/3Pp2N/2P3P1/PP3qPK/8 w - - 4 38", "h4f5", "g5f3 h2h3 f3e5", "-4.00", "pinned pawn on g2 can't take")]
    [InlineData("3qkbnr/p2r1ppp/2Q1p3/1NPpP3/8/2P1B3/P4PK1/1R3R2 b k - 0 19", "g8e7", "b5d6", "Mate in +1", "forced checkmate (smothered mate in 1), pinned rook on d7 can't take")]
    public void APinnedPieceThatCantTakeACheckIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // …Rxe3 Qxe3 Bc5 Qxc5 Rxc5: the pinned queen takes the bishop and is lost for it. (Lichess 05cFH)
    [Fact]
    public void AQueenPinnedLaterThatTakesThePinnerIsNamed()
        => Assert.Contains("sets up pin (wins queen for bishop)",
            Explain("2r3k1/p4ppp/3b4/3pr3/8/3QB1Pq/PPP2P1P/R4RK1 w - - 4 22", "f2f4", "e5e3 d3e3 d6c5 e3c5 c8c5", "-4.00"));

    // …Bg5 pins the queen itself: the pin isn't announced a second time. (Lichess 0C8g0)
    [Fact]
    public void APinMadeNowIsNotAlsoSetUp()
    {
        string exp = Explain("r1bq1k1r/pp3p2/2nN1bpp/2P1p3/3p4/4P3/PPPQ1PPP/2KR1BNR w - - 2 12", "e3d4", "f6g5 f2f4 g5f4 d2f4 e5f4", "-4.00");
        Assert.Contains("pins queen to king", exp);
        Assert.DoesNotContain("sets up pin", exp);
    }

    // A promotion the line gets to with another pawn than the one just moved: Bh5 Nc6 h8=Q (Lichess
    // 0948g), Kxf5 Kc2 h7 b3 h8=Q (05eon). The move isn't what promotes it, so "then".
    [Theory]
    [InlineData("1n2B3/p6P/3kp3/8/5PK1/8/8/4r3 b - - 0 39", "e1h1", "e8h5 b8c6 h7h8q", "then h-pawn promotes (h8=Q)")]
    [InlineData("8/5p2/7P/5PK1/1p6/2k5/8/1b6 b - - 0 57", "b1f5", "g5f5 c3c2 h6h7 b4b3 h7h8q", "wins bishop, then h-pawn promotes (h8=Q)")]
    public void APromotionLaterInTheLineIsNamed(string fen, string setup, string solution, string expected)
    {
        string exp = Explain(fen, setup, solution, "+4.00");
        Assert.Contains(expected, exp);
        Assert.DoesNotContain("winning position", exp);
    }

    // The same line on a move the engine rates losing: a promotion doesn't make it good.
    [Fact]
    public void NoLaterPromotionOnALosingMove()
        => Assert.DoesNotContain("promot", Explain("1n2B3/p6P/3kp3/8/5PK1/8/8/4r3 b - - 0 39", "e1h1", "e8h5 b8c6 h7h8q", "-4.00"));

    // Rf8+ Kb7 h8=Q Rxh8 Rxh8: the new queen is taken, for a rook. (Lichess 09Xyb)
    [Fact]
    public void APromotionThatCostsThemAPieceSaysWhatItWins()
        => Assert.Contains("then promotion wins rook (h8=Q)",
            Explain("8/pkb2R1P/1p2K3/1P5r/2P5/8/8/8 b - - 2 42", "b7c8", "f7f8 c8b7 h7h8q h5h8 f8h8", "+4.00"));

    // …b5 runs all the way, five moves. (Lichess 0Bfet)
    [Fact]
    public void APawnThatRunsThroughIsFollowedToTheEnd()
        => Assert.Contains("b-pawn promotes in 5",
            Explain("8/8/1p6/8/2k1K3/4P3/8/8 w - - 1 51", "e4f5", "b6b5 e3e4 b5b4 e4e5 b4b3 e5e6 b3b2 e6e7 b2b1q", "-4.00"));

    // …Kxd3 e5 … e8=Q d1=Q: both promote, so it decides nothing. (Lichess 03Gtc)
    [Fact]
    public void ARaceBothSidesWinIsNotAnnounced()
        => Assert.DoesNotContain("promot",
            Explain("8/8/8/2p5/2PpP2P/1PbPkP2/6K1/8 w - - 1 60", "h4h5", "e3d3 e4e5 d3c2 e5e6 d4d3 e6e7 d3d2 e7e8q d2d1q", "-2.00"));

    // Mates: by the promotion itself (Rg8+ Rxg8 hxg8=Q#, Lichess 06mur) or with a pawn that
    // promotes on the way (…g1=Q+ Kxh3 Qg3#, 08yCD).
    [Theory]
    [InlineData("5r1k/2p4P/8/8/3P4/3BPr2/pqP1KPR1/6R1 b - - 5 41", "a2a1q", "g2g8 f8g8 h7g8q", "Mate in +2", "forced checkmate (mate in 2), h-pawn promotes with mate")]
    [InlineData("Q7/5R2/8/8/5p2/7p/5kp1/7K w - - 0 46", "h1h2", "g2g1q h2h3 g1g3", "Mate in -2", "forced checkmate (mate in 2), g-pawn promotes")]
    public void APromotionInAMateIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Equal(expected, Explain(fen, setup, solution, eval));

    // A trap is judged from the line, wherever the trapped piece stands: …Bc2 Qa2 Rxa2 (Lichess 07HLm)
    // was too far from the bishop's square to be looked at. …Bc5 Qxc5 Qxc5 (02A3t) also pins the f2-pawn,
    // which hid the queen.
    [Theory]
    [InlineData("1q4k1/n3bpp1/P1n1p2p/2NpPb2/Q2P1N2/2P1BP2/1r4PP/R4BK1 w - - 7 37", "c5b7", "f5c2 a4a2 b2a2", "-2.00", "traps queen")]
    [InlineData("2q2bk1/4Q2p/p5p1/1p3pB1/8/5N1P/PP3PP1/6K1 w - - 1 30", "e7a7", "f8c5 a7c5 c8c5", "-2.00", "traps queen")]
    public void ATrappedPieceTheLineWinsIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // A trap one move later: …Nxe4 dxe4 c4 Bxc4 bxc4 (Lichess 01zU8), or a chase, Bg5 Qg6 Nh4 h6 Nxg6:
    // the queen is hit, and trapped where it goes (00YeV).
    [Theory]
    [InlineData("6k1/3bnppp/p4n2/1pp5/8/1BNP1N2/PPP2PPP/6K1 w - - 0 19", "c3e4", "f6e4 d3e4 c5c4 b3c4 b5c4", "-2.00", "sets up trap (wins bishop)")]
    [InlineData("r2qr1k1/ppp2ppp/2nbp3/5b2/3P4/2P1BN2/P1PQBPPP/3R1RK1 b - - 7 11", "d8f6", "e3g5 f6g6 f3h4 h7h6 h4g6", "+4.00", "sets up trap (wins queen)")]
    public void ATrapLaterInTheLineIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // …Bxf3 gxf3 Nxe5 takes the knight that guarded e5: it only read "trades knight". (Lichess 04iGH)
    [Fact]
    public void TakingThePawnsDefenderIsNamed()
        => Assert.Contains("removes defender of pawn on e5", Explain("5rk1/rpp1qpp1/p1n1n2p/4P2b/P1B5/2P2N1P/1PQN1PP1/3RR1K1 w - - 5 18", "d2e4", "h5f3 g2f3 c6e5", "-2.00"));

    // The pawn isn't the point when the line has something better: Rxd6+ Rxd6 Bxe5+ decoys the rook into
    // a fork (Lichess 0CCUd), …Nxf1+ already wins a rook, and Qxb6 axb6 exd4 only takes a pawn back.
    [Fact]
    public void ADefendedPawnDoesntHideTheRealPoint()
    {
        string decoy = Explain("7r/2r2p2/pR1b1k1p/2pPpPpQ/6P1/2B1P3/q6P/3R2K1 b - - 2 26", "c7d7", "b6d6 d7d6 c3e5 f6e7 e5d6", "+4.00");
        Assert.Contains("decoys rook to d6", decoy);
        Assert.DoesNotContain("removes defender", decoy);

        string Line(string fen, string line, string eval, PreviousMove? previous = null) => ConsoleOutputFormatter.ComposeMoveLine(
            line.Split(' ')[0], fen, new List<string> { line }, eval, eval, includeThreats: true, previous: previous).explanation;
        string rook = Line("5r2/1p4kp/8/p1p3p1/P1P1p1P1/1PR1n2B/3r1P1K/4NR2 b - - 0 1", "e3f1 h3f1 d2f2 f1g2 f2e2 c3c2 e2e1", "-6.02");
        Assert.Contains("wins rook", rook);
        Assert.DoesNotContain("removes defender", rook);

        string back = Line("r3kb1r/pp1b1ppp/1qn1pn2/3p2B1/3p4/1QP1PN2/PP1NBPPP/R3K2R w KQkq - 0 1", "b3b6 a7b6 e3d4 f8d6 g5f6 g7f6 g2g3 e8e7", "+0.06",
            PreviousMove.Of("r3kb1r/pp1b1ppp/1qn1pn2/2pp2B1/3P4/1QP1PN2/PP1NBPPP/R3K2R b KQkq - 0 1", "c5d4"));
        Assert.Contains("recapturing pawn", back);
        Assert.DoesNotContain("removes defender", back);
    }

    // X-ray support: their piece takes back from between our second attacker and the square, and ours
    // takes through it. Qxc8+ Rxc8 Rxc8+ (Lichess 060KH), …Rxc2 Rxc2 Rxc2 (05qZH), and in a mate,
    // …Qxf1+ Rxf1 Rxf1# (0BKEZ).
    [Theory]
    [InlineData("2r3k1/2r1q1p1/Q3p2p/1p1pNp2/3Pb3/P1P1P1PP/1R4P1/2R3K1 b - - 0 34", "c7c3", "a6c8 c3c8 c1c8", "+4.00", "x-ray support through rook")]
    [InlineData("2r1q1k1/3b1p1p/p4Qp1/3P4/P3P3/2p2R2/1rB3PP/R5K1 w - - 4 34", "f3c3", "b2c2 c3c2 c8c2", "-2.00", "x-ray support through rook")]
    [InlineData("2kr1r2/pp3pQ1/2p1p2p/3pP3/6P1/5R1P/PPP1q3/1K3R2 w - - 4 24", "f3f7", "e2f1 f7f1 f8f1", "Mate in -2", "forced checkmate (back-rank mate in 2), x-ray support through rook")]
    public void XRaySupportIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // Rxd8+ Rxd8 Rxd8+ with the other rook on a8: it takes back from the side, so this is just two
    // attackers against one defender.
    [Fact]
    public void AnOrdinaryExchangeIsNoXRay()
        => Assert.DoesNotContain("x-ray", ConsoleOutputFormatter.ComposeMoveLine("d2d8", "r2r2k1/5ppp/8/8/8/8/3R1PPP/3R2K1 w - - 0 1",
            new List<string> { "d2d8 a8d8 d1d8" }, "+5.00", "+5.00", includeThreats: true).explanation);

    // Our piece lands on the line between a piece and the queen that guards it: …Re4 Nd4 Rxh4 (Lichess
    // 01mvq), Be4+ Kh8 Rxe6 (01GCT).
    [Theory]
    [InlineData("4r1k1/pp3ppp/1q4b1/1Nb3B1/2Q5/2P4P/PP3PP1/R5K1 w - - 1 24", "g5h4", "e8e4 b5d4 e4h4", "-4.00", "forks queen and bishop, cuts queen off from bishop")]
    [InlineData("5r1k/6p1/R3bn1p/8/1P6/P2PqB2/1B2P2P/6RK b - - 0 30", "h8h7", "f3e4 h7h8 a6e6", "+2.00", "cuts queen off from bishop")]
    public void CuttingADefendersLineIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // Clearance: the move leaves a square its own queen or rook needs next. …Ng3+ hxg3 Qh5# (Lichess
    // 00Yy4), Qxc5 dxc5 Rxd8 (08Eu6), …Qh3+ Ke2 Rg2 (04Az3).
    [Theory]
    [InlineData("r7/pp4kp/6p1/2P2q1n/1PBb1p2/P4P2/3B2PP/2Q1R1K1 w - - 1 28", "g1h1", "h5g3 h2g3 f5h5", "Mate in -2", "sacrifices knight, clears h5 for queen, forced checkmate")]
    [InlineData("3r4/1p3kp1/p2p1p2/2q4p/3Q4/P1P2P1P/1P3K2/3R4 b - - 4 34", "f7e6", "d4c5 d6c5 d1d8", "+4.00", "trades queen, clears d-file for rook")]
    [InlineData("4r1k1/1p3pp1/p5r1/2P4p/4P3/P2PQNq1/8/R3RK2 w - - 2 32", "e3f2", "g3h3 f1e2 g6g2 e2e3 g2f2", "-4.00", "sets up pin (wins queen), clears g-file for rook")]
    public void ClearingTheWayIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // Rh8+ Kxh8 Qh7# is a decoy: the rook leaving h7 is part of it. (Lichess 03iZt)
    [Fact]
    public void ADecoyIsNotAlsoAClearance()
        => Assert.DoesNotContain("clears", Explain("r2q1rk1/ppp3pR/2np2Q1/8/8/2P2NB1/PP3KP1/1Bb5 b - - 0 18", "d8f6", "h7h8 g8h8 g6h7", "Mate in +2"));

    // In a mate the king is drawn onto a square even when the rook takes something there: Rxf8+ Kxf8 Qf7#
    // (Lichess 05hMr) is no sacrifice, but still a decoy; one move later, Rc8+ Kh7 Rh8+ Kxh8 (09Ouj).
    [Theory]
    [InlineData("4r1k1/p2b2p1/1p1Np1Qp/3p4/3Pp3/P1P4P/3q2PK/5R2 b - - 0 38", "e8f8", "f1f8 g8f8 g6f7", "Mate in +2", "decoys king to f8, forced checkmate (mate in 2)")]
    [InlineData("6k1/pp4p1/4p1p1/3p2q1/1P4r1/P7/1BR4P/5Q1K b - - 3 29", "g5e3", "c2c8 g8h7 c8h8 h7h8 f1f8 h8h7 f8g7", "Mate in +4", "forced checkmate (mate in 4), decoys king to h8")]
    public void AKingDrawnIntoAMateIsADecoy(string fen, string setup, string solution, string eval, string expected)
        => Assert.Equal(expected, Explain(fen, setup, solution, eval));

    // A guessed zwischenzug answered first and was thrown out afterwards, so these only read "sacrifices
    // bishop" (Bg7+ Kxg7 Qg5+, Lichess 08BEi; …Bxh2+ Kxh2 Qh4+, 06gYP) or lost the decoy (…Rg5+ Qxg5
    // Nf3+ … Nxg5, 0CIhX). The piece given is named.
    [Theory]
    [InlineData("r2q1rk1/pbp1bp2/1p1ppn1B/8/3P4/2PB4/P1PQ1PPP/R4RK1 b - - 2 14", "g8h8", "h6g7 h8g7 d2g5", "+2.00", "decoy sacrifice (bishop)")]
    [InlineData("r2qk2r/pp3ppp/2nbp3/3pN3/Q2Pn3/2P5/PP2bPPP/RNB1R1K1 w kq - 0 11", "e5c6", "d6h2 g1h2 d8h4", "-4.00", "decoy sacrifice (bishop), captures pawn")]
    [InlineData("rq2k3/1p3pp1/p3p3/2PNn2r/1P6/P5QP/2P2P2/3RR1K1 w q - 0 23", "g3g7", "h5g5 g7g5 e5f3 g1g2 f3g5", "-2.00", "decoys queen to g5")]
    public void ADecoyTheLinePlaysOutBeatsAGuess(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // A king drawn into a skewer, the piece standing behind it: Qxf6+ Kxf6 Bh4+ Ke5 Bxe7 (Lichess 02YYe).
    [Fact]
    public void AKingDrawnIntoASkewerIsADecoy()
        => Assert.Contains("decoys king to f6, sets up skewer (wins rook)", Explain("8/1p2rk2/p3q3/7p/5Q2/P5BP/1P4PK/8 b - - 1 38", "e6f6", "f4f6 f7f6 g3h4 f6e5 h4e7", "+4.00"));

    // gxf6+ takes en passant: a pawn for a pawn, nothing is given.
    [Fact]
    public void EnPassantIsNoDecoySacrifice()
        => Assert.DoesNotContain("decoy", ConsoleOutputFormatter.ComposeMoveLine("g5f6", "8/2p1k2p/1p4p1/1P1P1pP1/2P1B1b1/4Bp1r/4p3/4N1K1 w - f6 0 1",
            new List<string> { "g5f6 e7f6 e3d4 f6e7 c4c5 b6c5 d4c5 e7d7" }, "-1.25", "-1.25", includeThreats: true).explanation);

    // A double or discovered check later in a mating line, or giving the mate, is named: Nh6+ in a
    // smothered mate (Lichess 01bxA), …Qxh2+ Kxh2 hxg3# (0CKzc), …Rxg2+ Kh1 Rg7# (091zO), and the en
    // passant capture that mates, Bxe4+ f5 exf6# (06udd).
    [Theory]
    [InlineData("5rk1/p5pp/8/6N1/2Q5/8/Pq3P1P/1b3RK1 b - - 3 30", "g8h8", "g5f7 h8g8 f7h6 g8h8 c4g8 f8g8 h6f7", "Mate in +4", "forced checkmate (smothered mate in 4), then double check (Nh6+)")]
    [InlineData("2k3r1/1pp5/p3N2r/3P4/2P1p2p/P4pPq/1P3P1P/R3Q1RK w - - 4 34", "e6f4", "h3h2 h1h2 h4g3", "Mate in -2", "decoy sacrifice (queen), forced checkmate (mate in 2), mates with double check (hxg3#)")]
    [InlineData("6r1/1k2B2p/p7/1p3B2/P7/5b2/1P3PPP/5RK1 w - - 0 28", "f5e6", "g8g2 g1h1 g2g7", "Mate in -2", "forced checkmate (Pillsbury's mate in 2), mates with discovered check (Rg7#)")]
    [InlineData("R7/5pbk/4p2p/3pP1p1/4R3/3B2P1/1r3P1P/6K1 b - - 0 33", "d5e4", "d3e4 f7f5 e5f6", "Mate in +2", "forced checkmate (mate in 2), then takes en passant with discovered check (exf6#)")]
    public void ARevealedCheckInAMatingLineIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Equal(expected, Explain(fen, setup, solution, eval));

    // Outside a mate too. It used to say only "winning position" (Rd6+ f6 Rxf6+ Kg7 Rxc6+, Lichess 00vUf),
    // and to call a double check a discovered one (fxg6+, 01A5W).
    [Theory]
    [InlineData("3R4/p4pkp/2p5/6p1/1P1B4/r3PP2/2r3PP/5K2 b - - 6 31", "g7g6", "d8d6 f7f6 d6f6 g6g7 f6c6", "+4.00", "sets up discovered check (Rxc6+)")]
    [InlineData("4r1k1/pp3p2/3p1Ppq/5P2/4r3/6RP/PP3Q2/6RK b - - 2 39", "e4e2", "g3g6 f7g6 f6f7 g8f7 f5g6 f7e7 f2e2", "+4.00", "sets up double check (wins rook)")]
    public void ARevealedCheckLaterIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // c5+ opens the bishop's line to the king and the queen on d6 is taken next: it read "discovered
    // attack on knight" (Lichess 02zyG).
    [Fact]
    public void ADiscoveredCheckComesBeforeADiscoveredAttack()
        => Assert.Contains("discovered check, wins queen", Explain("r4rk1/ppp3pp/1bnq1p2/1B2p3/2P5/1QP1nN2/PP3PPP/R4RK1 b - - 0 14", "e3f1", "c4c5 g8h8 c5d6", "+2.00"));

    // A check that comes later doesn't cover what this move threatens: Qg4 g6 fxg6 … gxf7+ (Lichess 06VoP).
    [Fact]
    public void ALaterCheckKeepsThisMovesThreat()
    {
        var s = new GameSession();
        s.LoadFen("2r2rk1/5pp1/p1qp3p/4pP1N/1p6/1P4PK/PP5P/R2Q4 b - - 4 31");
        s.ExecuteMove("f8d8");
        var line = ConsoleOutputFormatter.ComposeMoveLine("d1g4", s.GetFen(), new List<string> { "d1g4 g7g6 f5g6 d6d5 g6f7" }, "+2.00", "+2.00", includeThreats: true);
        Assert.Contains("then double check (gxf7+)", line.explanation);
        Assert.Contains("threatens checkmate on g7", line.threatsText);
    }

    // Castling with check reveals nothing (O-O-O+, Lichess 035YV), and a line the mover is losing isn't
    // praised for a check on the way (…Qc6 Ng6 bxc4 b3 cxb3+).
    [Fact]
    public void NoRevealedCheckForCastlingOrALosingLine()
    {
        Assert.DoesNotContain("discovered", Explain("r1bk3r/1p3ppp/p7/2b5/P7/4Bp2/1P3PPP/R3KB1R b KQ - 1 14", "h8e8", "e1c1 c8d7 e3c5", "+2.00"));
        Assert.DoesNotContain("discovered", ConsoleOutputFormatter.ComposeMoveLine("a8c6", "qr1k1rbN/2pp4/p3n2p/1p6/2P2p2/3P1N2/PP1BPP1P/QRK4B b B - 0 13", new List<string> { "a8c6 h8g6 b5c4 b2b3 c4b3 a1c3 f8e8 c3c6" }, "+2.66", "+2.66", includeThreats: true).explanation);
    }

    // Mates Lichess names by where the pieces stand: 00qX2, 01VvX, 034yb, 01DhL (the queen mates),
    // 02tYt, 0AG5m. Corner (03TE2) and Morphy's (0CFPo) no longer need the king in the corner.
    [Theory]
    [InlineData("1r2r2k/Q1R4p/4q1p1/4Bb2/8/8/PP3PPP/3R2K1 b - - 0 28", "e6e5", "c7h7 h8g8 a7f7", "Mate in +2", "forced checkmate (triangle mate in 2)")]
    [InlineData("5rk1/pp1b1Npp/3p2r1/8/PnN5/8/5RP1/5RK1 b - - 1 26", "d7a4", "f7h6 g7h6 f2f8 g8g7 f1f7", "Mate in +3", "forced checkmate (blind swine mate in 3)")]
    [InlineData("3r1r1k/p1p2p1P/4p1p1/4P3/2n4Q/P3BK2/q5P1/nR6 b - - 2 26", "c4e3", "h4f6 h8h7 b1h1 h7g8 h1h8", "Mate in +3", "forced checkmate (kill box mate in 3)")]
    [InlineData("1r4k1/2q3p1/p3R2p/b2p4/1rpP3N/6P1/1PQ1RPP1/6K1 b - - 0 31", "b4b2", "e6e8 b8e8 e2e8 g8f7 c2g6", "Mate in +3", "forced checkmate (kill box mate in 3)")]
    [InlineData("2k5/1RR3pp/2p5/p1N1p2n/P7/1P5P/2nr4/3r1NK1 b - - 6 28", "c8d8", "c5e6 d8e8 c7e7", "Mate in +2", "forced checkmate (Vuković mate in 2)")]
    [InlineData("5rk1/2p3pp/Q3b3/4p3/P7/2P1q2P/4B1P1/R2R1K2 w - - 0 26", "e2f3", "f8f3 g2f3 e6h3", "Mate in -2", "forced checkmate (Balestra mate in 2)")]
    [InlineData("r4br1/pp1kp3/2p1N2n/3n4/7q/5Q2/P4PP1/3RRK2 b - - 1 30", "h6g4", "d1d5 c6d5 f3d5 d7e8 e6c7", "Mate in +3", "forced checkmate (corner mate in 3)")]
    [InlineData("r3kb1r/1b3ppp/2N1pn2/1N6/8/4B3/PPP2PPP/3RK2R b Kkq - 0 12", "b7c6", "b5c7 e8e7 e3c5", "Mate in +2", "forced checkmate (Morphy's mate in 2)")]
    public void AMateWithANameIsNamed(string fen, string setup, string solution, string eval, string expected)
        => Assert.Contains(expected, Explain(fen, setup, solution, eval));

    // Nf6# with nothing confining the king along a file or rank was called a corner mate (Lichess 00SMl).
    [Fact]
    public void AKnightMateWithoutAConfiningRookIsNoCornerMate()
        => Assert.Equal("forced checkmate (mate in 1)", Explain("r4rk1/ppp2pn1/2np4/q2N4/3PP3/5P2/PPP5/1K1R1B1R b - - 2 18", "c6b4", "d5f6", "Mate in +1"));
}
