using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// Claims the move explainer made that the position didn't support, found by auditing
/// MovesExplanation against the explanation corpus (33,372 engine lines).
/// </summary>
public class ExplainerClaimTests
{
    private static string Explain(string fen, string uci, string eval = "+0.50", params string[] pv)
        => MovesExplanation.GenerateMoveExplanation(uci, fen,
            new List<string> { pv.Length > 0 ? string.Join(' ', pv) : uci }, eval);

    // ------------------------------------------------------------ pawn weaknesses

    [Fact]
    public void APawnThatWasAlreadyIsolatedIsNotCreatedIsolated()
    {
        // Bxc6: the d7 pawn had no c- or e-pawn neighbours before the capture either.
        string exp = Explain("4k3/3p4/2n5/1B6/8/8/8/4K3 w - - 0 1", "b5c6");
        Assert.DoesNotContain("isolated", exp);
    }

    [Fact]
    public void ACaptureThatLeavesANeighbourAloneCreatesAnIsolatedPawn()
    {
        // Rxc7 takes the d7 pawn's only neighbour.
        string exp = Explain("4k3/2pp4/8/8/8/8/8/2R1K3 w - - 0 1", "c1c7");
        Assert.Contains("creates isolated d-pawn for opponent", exp);
    }

    [Fact]
    public void PawnsThatWereAlreadyDoubledAreNotCreatedDoubled()
    {
        // Rxd6 next to c7/c6, doubled long before this move.
        string exp = Explain("4k3/2p5/2pn4/8/8/8/8/3RK3 w - - 0 1", "d1d6");
        Assert.DoesNotContain("doubled", exp);
    }

    [Fact]
    public void APawnRecaptureInTheLineDoublesThePawns()
    {
        // Bxc6 bxc6: the recapture leaves c7 and c6 on one file.
        string exp = Explain("4k3/1ppp4/2n5/1B6/8/8/8/4K3 w - - 0 1", "b5c6", "+0.50", "b5c6", "b7c6");
        Assert.Contains("creates doubled c-pawns for opponent", exp);
    }

    // ------------------------------------------------------------ en passant threat

    [Fact]
    public void AnEnPassantChanceIsGoneOnceAnotherMoveIsPlayed()
    {
        // exd6 e.p. was possible, but White plays Ke2: the right expires with that move.
        string fen = "4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1";
        var (_, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("e1e2", fen,
            new List<string> { "e1e2" }, "+0.50", "+0.50", includeThreats: true);
        Assert.DoesNotContain("en passant", threats);
    }

    // ------------------------------------------------------------ back rank

    [Fact]
    public void ACheckTheRookIsSimplyTakenOnIsNoBackRankThreat()
    {
        // 18...Rd1+ is met by Rxd1.
        string exp = Explain("3q1rk1/2pb1ppp/3r4/p3p1b1/Pp2P3/1B2N3/1PP1QPPP/R2R2K1 b - - 0 18", "d6d1", "+0.52",
            "d6d1", "a1d1");
        Assert.DoesNotContain("back rank", exp);
    }

    [Fact]
    public void ARookOnTheBackRankThatThreatensMateIsABackRankThreat()
    {
        // Ra8 behind its own knight: any knight move is a discovered mate.
        string exp = Explain("3N2k1/5ppp/8/8/8/8/5PPP/R5K1 w - - 0 1", "a1a8", "+5.00");
        Assert.Contains("back rank mate threat", exp);
    }

    // ------------------------------------------------------------ Greek Gift

    [Fact]
    public void BxH2CheckTheKingCannotTakeIsNoGreekGift()
    {
        // 23...Bxh2+: the queen on d6 covers h2, so Kxh2 is illegal — the bishop just wins a pawn.
        string exp = Explain("r1b3k1/pp5p/3qp1p1/4b3/3NQ3/4B3/PP4PP/R5K1 b - - 0 23", "e5h2", "-1.10",
            "e5h2", "g1h1", "h2e5");
        Assert.DoesNotContain("Greek Gift", exp);
    }

    [Fact]
    public void BxH7CheckTheKingCanTakeIsAGreekGift()
    {
        string exp = Explain("rnbq1rk1/pppn1ppp/4p3/3pP3/1b1P4/2NB1N2/PPP2PPP/R1BQK2R w KQ - 0 1", "d3h7", "+0.50");
        Assert.Contains("Greek Gift", exp);
    }

    // ------------------------------------------------------------ desperado

    [Fact]
    public void APawnTakingARookIsNotADesperado()
    {
        // The d4 pawn is attacked by the queen and can't move on; dxe5 simply wins a rook.
        string exp = Explain("4k3/8/3q4/4r3/3P4/8/8/4K3 w - - 0 1", "d4e5", "+3.00");
        Assert.DoesNotContain("desperado", exp);
    }

    // ------------------------------------------------------------ Chess960 castling

    [Theory]
    [InlineData("nrbqkbrn/pppppppp/8/8/8/8/PPPPPPPP/1RK2BRN w GBgb - 0 1", "c1b1", "castles queenside")]
    [InlineData("1r4k1/5ppp/8/8/8/8/5PPP/1RK2R2 w FBfb - 0 1", "c1f1", "castles kingside")]
    [InlineData("1rk2r2/5ppp/8/8/8/8/5PPP/6K1 b fb - 0 1", "c8f8", "castles kingside")]
    public void Chess960CastlingIsCastlingNotWinningARook(string fen, string uci, string expected)
    {
        Assert.Equal(expected + ", activates rook", Explain(fen, uci));
        var (shown, _, _) = ConsoleOutputFormatter.ComposeMoveLine(uci, fen, new List<string> { uci }, "+0.10", "+0.10", includeThreats: false);
        Assert.DoesNotContain("rook,", shown.Replace("activates rook", ""));
        Assert.DoesNotContain("wins", shown);
    }

    // ------------------------------------------------------------ en passant capture

    [Fact]
    public void AnEnPassantCaptureIsACapture()
    {
        string exp = Explain("4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1", "e5d6");
        Assert.Contains("takes en passant", exp);
    }

    [Fact]
    public void TheConsoleNamesEnPassant()
    {
        // 12.exf6 e.p. Nxf6: the line evens the material, and the console used to say "trades pawn".
        string fen = "r1bq1rk1/1pp1b1pp/p1n5/3pPp2/B3n3/2PQBN2/PP1N1PPP/R4RK1 w - f6 0 12";
        var (shown, _, _) = ConsoleOutputFormatter.ComposeMoveLine("e5f6", fen,
            new List<string> { "e5f6 e4f6 a1e1 g8h8 e3g5 f6g8" }, "+0.95", "+0.95", includeThreats: false);
        Assert.StartsWith("takes en passant", shown);
    }

    // ------------------------------------------------------------ live-test follow-ups

    [Fact]
    public void Chess960CastlingInTheLineIsNotARookWon()
    {
        // O-O-O (king c1 takes its rook on b1), then Black wins the a1 bishop: the line's
        // material read "loses bishop for rook", counting the castling as a rook captured.
        string fen = "brknnbqr/ppppp1pp/8/5p2/8/4N3/PPPPPPPP/BRK1NBQR w BHbh f6 0 2";
        string pv = "c1b1 g8a2 d2d4 a2a1 c1d2 a1b2 e1d3 b2d4";
        var (shown, _, _) = ConsoleOutputFormatter.ComposeMoveLine("c1b1", fen, new List<string> { pv },
            "-5.07", "-0.50", includeThreats: false);
        Assert.DoesNotContain("rook", shown.Replace("activates rook", ""));
    }

    [Fact]
    public void ACaptureWithCheckThatIsTakenBackControlsNothing()
    {
        // 18...Rxd1+ 19.Rxd1: the rook is traded off, so it doesn't "control the center".
        string fen = "3q1rk1/2pb1ppp/3r4/p3p1b1/Pp2P3/1B2N3/1PP1QPPP/R2R2K1 b - - 0 18";
        string pv = "d6d1 a1d1 g5e3 e2e3 d8e8";
        var (shown, _, _) = ConsoleOutputFormatter.ComposeMoveLine("d6d1", fen, new List<string> { pv },
            "+0.59", "+0.40", includeThreats: false);
        Assert.Equal("trades rook", shown);
    }

    // ------------------------------------------------------------ recapture wording

    [Fact]
    public void TakingBackARookThatTookAPawnWinsIt()
    {
        // 49...Rxg5 took a pawn; 50.Bxg5+ takes the rook: won, not recaptured.
        string fen = "6r1/5R2/2p2B2/pb1p1kr1/3P4/8/5K2/8 w - - 0 50";
        string wording = ConsoleOutputFormatter.RecaptureWording("discovered check, wins rook", "f6g5", fen,
            new PreviousMove("g5", 'P'));
        Assert.Equal("discovered check, wins rook", wording);
    }

    // ------------------------------------------------------------ zwischenzug

    // 1...Bxf3 took a knight; 2.Qd5+ checks first and takes the bishop back next move.
    private const string AfterBxf3 = "6k1/6pp/8/8/8/5b2/5PPP/3Q2K1 w - - 0 1";
    private const string QdFiveLine = "d1d5 g8h8 d5f3";

    private static string Shown(string fen, string uci, string pv, PreviousMove? previous, string eval = "+0.50")
        => ConsoleOutputFormatter.ComposeMoveLine(uci, fen, new List<string> { pv }, eval, eval,
            includeThreats: false, previous: previous).explanation;

    [Fact]
    public void ACheckBeforeTakingBackWhatWasJustCapturedIsAZwischenzug()
        => Assert.Contains("zwischenzug (check before recapturing bishop)",
            Shown(AfterBxf3, "d1d5", QdFiveLine, new PreviousMove("f3")));

    [Fact]
    public void WithoutACaptureJustBeforeItIsTakingNotRecapturing()
    {
        Assert.Contains("zwischenzug (check before taking bishop)", Shown(AfterBxf3, "d1d5", QdFiveLine, new PreviousMove(CapturedOn: null)));
        Assert.Contains("zwischenzug (check before taking bishop)", Shown(AfterBxf3, "d1d5", QdFiveLine, null));
    }

    [Fact]
    public void ACheckWhoseLineNeverTakesIsNoZwischenzug()
        => Assert.DoesNotContain("zwischenzug",
            Shown(AfterBxf3, "d1d5", "d1d5 g8h8 d5d8", new PreviousMove("f3")));

    [Theory]
    // 14.Re1+ (Mackenzie–Hosmer): neither f6 (guarded by the d6 queen) nor f7 (guarded by the
    // king) could be taken before the check; the check is what wins them — …Be6 blocks the
    // queen off f6, …Kd7 leaves f7 (found in live testing). It used to read "check before
    // recapturing rook".
    [InlineData("f1e1 c8e6 g7f6 h8g8")]
    [InlineData("f1e1 e8d7 g7f7 d7c6")]
    public void ACheckThatMakesTheCaptureWorkIsNoZwischenzug(string pv)
    {
        string fen = "r1b1k2r/1pp2pQp/p2q1b2/8/8/1P6/1PP2PPP/RNB2RK1 w kq - 0 14";
        Assert.DoesNotContain("zwischenzug", Shown(fen, "f1e1", pv, new PreviousMove(CapturedOn: null), "+5.12"));
    }

    // ------------------------------------------------------------ pins

    [Fact]
    public void APieceThatCanSimplyTakeThePinnerIsNotPinned()
    {
        // Bg5 against Bf6 and Kd8: Bxg5.
        Assert.DoesNotContain("pins", Explain("3k4/8/5b2/8/8/8/8/2B1K3 w - - 0 1", "c1g5", "+0.00"));
    }

    [Fact]
    public void AQueenPinnedByADefendedRookIsPinned()
    {
        // 24...Rh5 pins Qh3 to Kh1: Qxh5 Qxh5 would give the queen for a rook.
        string exp = Explain("5rk1/pp3qpp/2pB4/3b1r2/8/2P4Q/PP1NR1P1/R6K b - - 0 24", "f5h5", "-4.62");
        Assert.Contains("pins queen to king (absolute)", exp);
    }

    [Theory]
    [InlineData("8/8/8/k2p4/8/8/8/4K2R w - - 0 1", "h1h5")]   // on the rank: …d4 is illegal
    [InlineData("8/5k2/8/3p4/8/8/8/1B2K3 w - - 0 1", "b1a2")]  // on the diagonal behind it
    public void APawnThatCannotAdvanceIsPinned(string fen, string uci)
        => Assert.Contains("pins pawn to king (absolute)", Explain(fen, uci, "+0.00"));

    [Fact]
    public void APawnInFrontOfARookIsNotWorthCallingPinned()
        => Assert.DoesNotContain("pins pawn", Explain("8/8/8/r2p4/8/8/8/4K2R w - - 0 1", "h1h5", "+0.00"));

    [Fact]
    public void TheThreatListDoesNotPinAPieceThatTakesThePinner()
    {
        // 15.Bg5: the f6 bishop can take it (Bxg5), so it's neither pinned nor x-rayed to Kd8.
        string fen = "r1bk3r/1pp2pQp/p2q1b2/8/8/1P6/1PP2PPP/RNB1R1K1 w - - 0 15";
        string pv = "c1g5 c8e6 g7h8 d8d7 h8f6 a8g8";
        var (shown, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("c1g5", fen,
            new List<string> { pv }, "+7.88", "+7.88", includeThreats: true);
        Assert.DoesNotContain("pins", threats);
        Assert.DoesNotContain("pins", shown);
        Assert.DoesNotContain("x-ray", shown);
    }

    // ------------------------------------------------------------ removal of the defender

    [Fact]
    public void ADefenderTakenIsNoTacticIfThePieceItGuardedJustMoves()
    {
        // 1.Qxa1 takes the queen that guarded Rb2, but …Re2 walks away (found in live testing).
        string exp = Explain("6k1/5pp1/8/8/8/7K/1r6/q3Q3 w - - 0 1", "e1a1", "+0.00", "e1a1", "b2e2", "a1a8", "g8h7");
        Assert.DoesNotContain("removes defender", exp);
    }

    [Fact]
    public void ADefenderTakenSoTheLineWinsWhatItGuardedIsRemovalOfTheDefender()
    {
        // 34...Bxd4 (MacDonnell–Mackenzie): the d4 rook guarded the d2 bishop; Rf1 Rxd2 wins it.
        string exp = Explain("6k1/p6p/1b2p1p1/1p1pPq2/1P1R1P2/P4RQ1/2rB2PP/7K b - - 0 34", "b6d4", "-4.10",
            "b6d4", "f3f1", "c2d2", "g3h4");
        Assert.Contains("removes defender of bishop", exp);
    }

    // ------------------------------------------------------------ smothered mate

    [Fact]
    public void AKnightCheckTheQueenCanTakeIsNoSmotheredMate()
        => Assert.DoesNotContain("smothered", Explain("6rk/6pp/8/6N1/8/8/8/K4q2 w - - 0 1", "g5f7"));

    // ------------------------------------------------------------ overloading

    [Fact]
    public void TheKingIsNotAPieceToOverloadADefenderOf()
        => Assert.DoesNotContain("defending king",
            Explain("rnb1kn1r/ppp1qp2/7p/2bP2p1/2B2p2/2NQ1N2/PPP3PP/R1B1R1K1 w kq - 0 14", "c1e3", "-2.00"));

    // ------------------------------------------------------------ promotion threat

    [Fact]
    public void ABlockedPawnDoesNotThreatenPromotion()
    {
        // 21.exd7: the knight on d8 blocks, and nothing on c8/e8 to take.
        string exp = Explain("r2n1rk1/p1ppb2p/1p2Pp1q/8/2P1bp2/PPN2N1P/5PP1/R1BQ1RK1 w - - 0 21", "e6d7", "+2.57");
        Assert.DoesNotContain("threatens promotion", exp);
    }

    [Fact]
    public void AFreePawnOnTheSeventhThreatensPromotion()
        => Assert.Contains("threatens promotion", Explain("4k3/8/1P6/8/8/8/8/4K3 w - - 0 1", "b6b7", "+5.00"));

    [Fact]
    public void TheThreatListKnowsABlockedPawnCannotPromote()
    {
        // 21...d2+: the knight on d1 blocks, and the only capture square holds the king.
        string fen = "2bq1rk1/p4pp1/2p4p/2P3b1/Q7/3pP1P1/PP3PB1/3NK2R b K - 0 21";
        var (_, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("d3d2", fen,
            new List<string> { "d3d2 e1e2" }, "-0.84", "-0.84", includeThreats: true);
        Assert.DoesNotContain("promotion", threats);
    }

    // ------------------------------------------------------------ promotion piece

    [Fact]
    public void TheNewQueenIsWhatGetsAnalysed()
    {
        // e8=Q+ checks the h5 king and hits the b8 knight.
        string exp = Explain("1n6/4P3/8/7k/8/8/8/4K3 w - - 0 1", "e7e8q", "+9.00");
        Assert.Contains("promotes to Q", exp);
        Assert.Contains("forks king and knight", exp);
    }

    // ------------------------------------------------------------ perpetual check

    [Fact]
    public void ALineOfRepeatedChecksIsAPerpetual()
    {
        // Qe8+ Kh7 Qh5+ Kg8 Qe8+ …: Black's queen and rook can't stop it.
        string fen = "6k1/5pp1/8/8/8/7K/1r6/q3Q3 w - - 0 1";
        string pv = "e1e8 g8h7 e8h5 h7g8 h5e8 g8h7 e8h5 h7g8";
        Assert.StartsWith("perpetual check", Explain(fen, "e1e8", "0.00", pv.Split(' ')));
    }

    // ------------------------------------------------------------ mate wording

    [Theory]
    [InlineData("6k1/5ppp/8/8/8/8/5PPP/1r4K1 b - - 0 1", "b1b8", "Mate in -3", "forced checkmate (mate in 3)")]
    [InlineData("6k1/5ppp/8/8/8/8/5PPP/1R4K1 b - - 0 1", "g8h8", "Mate in +2", "can't avoid checkmate (mate in 2)")]
    public void MateCountsHaveNoSign(string fen, string uci, string eval, string expected)
        => Assert.Equal(expected, Explain(fen, uci, eval));

    // ------------------------------------------------------------ positional wording

    [Theory]
    [InlineData("4k3/8/8/8/8/8/3N4/4K3 w - - 0 1", "d2e4")]   // Ne4: a knight on a central square
    [InlineData("4k3/8/8/8/8/8/8/4KN2 w - - 0 1", "f1e3")]    // Ne3
    [InlineData("4k3/8/8/8/8/8/8/4KB2 w - - 0 1", "f1c4")]    // Bc4
    public void AMinorPieceOnAMiddleSquareIsNotCalledCentralized(string fen, string uci)
        => Assert.DoesNotContain("centralizes", Explain(fen, uci));

    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", "b1c3")]
    [InlineData("rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 2", "f1c4")]
    [InlineData("rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 1 2", "b8c6")]
    public void DevelopmentIsJustDevelops(string fen, string uci)
    {
        string exp = Explain(fen, uci);
        Assert.Matches(@"(^|, )develops(,|$)", exp);
        Assert.DoesNotContain("good square", exp);
    }

    [Fact]
    public void APieceLeavingTheOpponentsBackRankDoesNotDevelop()
    {
        // Chigorin-Rubinstein, Karlsbad 1907, 64.Bd7: White's bishop leaving e8.
        Assert.DoesNotContain("develops", Explain("4B3/8/1p4n1/p3P1k1/P3Kp1p/1P6/8/8 w - - 0 64",
            "e8d7", "-5.51", "e8d7", "f4f3", "e4e3", "g6e5", "d7c8", "f3f2", "e3f2", "e5f4"));
    }

    // ------------------------------------------------------------ opening principles

    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", "e2e4")]
    [InlineData("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1", "e7e5")]
    public void ACentralPawnInTheFirstMovesIsAnOpeningPrinciple(string fen, string uci)
        => Assert.Contains("strong opening principle", Explain(fen, uci));

    [Fact]
    public void AQueenOnTheCentralPawnSquaresIsNoOpeningPrinciple()
    {
        // BBC 1.0 - Micro-Max 4.8, CCRL Blitz 2020, 46.Qd4: the queen goes d2-d4.
        Assert.DoesNotContain("opening principle", Explain("6k1/4bp2/8/4Pp1p/8/1P6/PBKQ1P1q/8 w - - 0 46",
            "d2d4", "+0.38", "d2d4", "g8f8", "b2c1", "h2g2"));
    }

    [Fact]
    public void ACentralPawnLateInTheGameIsNoOpeningPrinciple()
        => Assert.DoesNotContain("opening principle", Explain("4k3/8/8/8/8/8/4P3/4K3 w - - 0 30", "e2e4"));

    // ------------------------------------------------------------ connected pawns

    [Theory]
    [InlineData("6k1/6pp/8/8/8/8/8/6K1 b - - 0 1", "h7h6")]          // g7-h7 side by side, then a chain
    [InlineData("4k3/8/8/8/8/8/PP6/4K3 w - - 0 1", "a2a3")]          // a2-b2: already connected
    [InlineData("4k3/8/8/8/8/1P6/P7/4K3 w - - 0 1", "a2a4")]         // a2 defended b3; on a4, b3 defends it
    public void PawnsThatWereAlreadyConnectedAreNotCreatedConnected(string fen, string uci)
        => Assert.DoesNotContain("connected pawns", Explain(fen, uci));

    [Fact]
    public void APawnThatJoinsALonePawnCreatesConnectedPawns()
    {
        // a2-a3: the b4 pawn had no neighbour within a rank; now a3 defends it.
        Assert.Contains("creates connected pawns", Explain("4k3/8/8/8/1P6/8/P7/4K3 w - - 0 1", "a2a3"));
    }

    // ------------------------------------------------------------ central control

    [Fact]
    public void APieceThatAlreadyEyedTheCentreDoesNotNowControlIt()
    {
        // Gukesh-Sindarov, WCC 2026 game 4, 34.Qa8+: from b7 the queen already hit d5 and e4.
        Assert.DoesNotContain("controls center", Explain("5k2/1Q4pp/p4q2/Pp6/8/6PP/5P2/6K1 w - - 0 34",
            "b7a8", "+0.00", "b7a8", "f8f7", "a8b7", "f7g8"));
    }

    [Fact]
    public void AKnightComingToTheCentreControlsIt()
        => Assert.Contains("controls center", Explain("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", "b1c3"));

    // ------------------------------------------------------------ piece activity

    [Fact]
    public void APieceThatLosesMobilityDoesNotMaximizeItsActivity()
    {
        // Godena-Moroni, ITA-ch 2026, 40...Ra6: the rook had more squares on a4 than on a6.
        Assert.DoesNotContain("activates", Explain("8/5pkp/6p1/1R6/r7/7P/5PK1/8 b - - 0 40",
            "a4a6", "-0.16", "a4a6", "b5b3", "h7h6"));
    }

    [Fact]
    public void ARookLeavingItsCornerGainsActivity()
        => Assert.Contains("activates rook", Explain("4k3/8/8/8/8/8/P7/R5K1 w - - 0 1", "a1f1"));

    // ------------------------------------------------------------ king safety

    [Fact]
    public void AKingWalkingUpInAQueenlessEndingIsNotKingSafety()
    {
        // Gukesh-Sindarov, WCC 2026 game 8, 38.Kf3 in a bishop ending.
        Assert.DoesNotContain("king safety", Explain("8/p5kp/3b2p1/3B1p2/Pp3P2/1P5P/4K3/8 w - - 0 38",
            "e2f3", "-0.11", "e2f3", "d6e7", "f3g3"));
    }

    // ------------------------------------------------------------ pins that already existed

    [Theory]
    [InlineData("r2r2k1/p3pp1p/1qn1b1p1/1p1NP1P1/2p4P/2P5/PP2QPB1/R2R2K1 b - - 0 20", "b6c5")]       // WCC 2026 g5, 20...Qc5: b6 was on the f2-g1 diagonal
    [InlineData("3r4/4kp1R/4p1pP/1p2P1P1/2p2P2/2P3K1/1P6/8 w - - 0 38", "h7g7")]                      // WCC 2026 g5, 38.Rg7: h7 already pinned f7
    [InlineData("r1bq1rk1/ppp1bppp/3p1n2/n3p3/P1B1P3/2NP1N2/1PP2PPP/R1BQ1RK1 w - - 0 8", "c4a2")]     // ITA-ch 2026, 8.Ba2: c4 already pinned f7
    public void APinThatAlreadyExistedIsNotMadeByTheMove(string fen, string uci)
        => Assert.DoesNotContain("pins", Explain(fen, uci));

    // ------------------------------------------------------------ long diagonal

    [Theory]
    [InlineData("3r1k1r/pbp2pp1/1pn5/7p/2P1N3/P3P3/4BPPP/bQB3K1 b - - 0 19", "a1f6")]   // CCRL Micro-Max - Amelia, 19...Bf6 from a1
    [InlineData("4r1k1/8/8/3R1K2/P4PP1/1Pb5/8/8 b - - 0 54", "c3b2")]                  // Carlsen-So, Tata Steel 2018, 54...Bb2 from c3
    public void ABishopAlreadyOnTheLongDiagonalDoesNotNowControlIt(string fen, string uci)
        => Assert.DoesNotContain("long diagonal", Explain(fen, uci));

    [Fact]
    public void AFianchettoedBishopControlsTheLongDiagonal()
        => Assert.Contains("bishop controls long diagonal",
            Explain("rnbqkbnr/pppppppp/8/8/8/6P1/PPPPPP1P/RNBQKBNR w KQkq - 0 1", "f1g2"));

    // ------------------------------------------------------------ defences

    [Fact]
    public void TakingAnAttackerInAQueenlessEndingIsNotKingSafety()
    {
        // Freda - Brainless, CCRL Blitz 2024, 56...Kxg7: the king takes the bishop in a rook ending.
        string fen = "7R/5kB1/rnn1p2p/8/8/6K1/8/8 b - - 0 56";
        var (_, _, defenses) = ConsoleOutputFormatter.ComposeMoveLine("f7g7", fen,
            new List<string> { "f7g7 h8e8 a6a3 g3h2" }, "-6.97", "-6.97", includeThreats: true);
        Assert.DoesNotContain("king safety", defenses);
    }

    [Fact]
    public void AMateThatWasAlreadyThereIsNotThreatenedByTheMove()
    {
        // Haughton-Mackenzie 1871, 29...Kf8: ...Bg4 was already mate; the king move doesn't threaten it.
        string fen = "4k3/5p1p/1B6/8/5P2/1B3K1b/P3r1rP/5R2 b - - 0 29";
        var (_, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("e8f8", fen,
            new List<string> { "e8f8 b6f2 e2d2 b3c4" }, "-2.42", "Mate in -1", includeThreats: true);
        Assert.DoesNotContain("checkmate", threats);
    }

    [Fact]
    public void APawnCannotMateByMovingDiagonallyToAnEmptySquare()
    {
        // Club game, FIDE World Amateur Ch 2026: the mate scan found ...axb1=Q# with nothing on b1
        // to take (Stockfish: no mate in one here), so the threat list claimed "checkmate on b1".
        var board = ChessDroid.Models.ChessBoard.FromFEN("1k4r1/1p3R2/2p2p2/5P2/R6P/8/p5r1/7K b - - 0 34");
        var threats = new List<ThreatDetection.Threat>();
        ThreatDetection.DetectMateInOneThreat(board, movingPlayerIsWhite: false, threats);
        Assert.Empty(threats);
    }

    // ------------------------------------------------------------ fianchetto

    [Theory]
    [InlineData("4rrk1/pp2qpbp/2np2p1/2p5/4P1b1/2PPB1N1/PP1Q3P/1K2RR1B w - - 5 22", "h1g2")]      // Pavlidou-Lazavik, Euro 960 2026: a knight on g3, no pawn
    [InlineData("r1bqkb1r/2pp1ppp/p1n5/1p2p3/3Pn3/1B3N2/PPP2PPP/RNBQ1RK1 b kq - 0 7", "c8b7")]  // Mackenzie-Hosmer 1874, 7...Bb7 after ...b5
    public void ABishopOnB2OrG2WithoutThePawnInFrontIsNoFianchetto(string fen, string uci)
        => Assert.DoesNotContain("fianchetto", Explain(fen, uci));

    [Fact]
    public void ABishopBehindAPawnOnB3IsFianchettoed()
        // Antunes-Mamedov, Euro 960 2026, 8.Bb2 from a1 behind b3.
        => Assert.Contains("fianchettoes bishop on b2",
            Explain("b1rn1rkb/p2pqp1p/1pn1p1p1/2p5/4P3/1PPPN1P1/P3QP1P/BNR1K1RB w CG - 0 8", "a1b2"));

    // ------------------------------------------------------------ luft

    [Fact]
    public void AKingThatCanStillCastleHasNoLuftToMake()
    {
        // Nainys-Lupulescu, Euro 960 2026, 1.b4: the king starts on c1, but nothing is castled.
        Assert.DoesNotContain("luft", Explain("qrknbrnb/pppppppp/8/8/8/8/PPPPPPPP/QRKNBRNB w KQkq - 0 1", "b2b4"));
    }

    [Fact]
    public void H3ForACastledKingIsLuft()
        => Assert.Contains("creates luft for king",
            Explain("r1bq1rk1/pppp1ppp/2n2n2/2b1p3/2B1P3/2NP1N2/PPP2PPP/R1BQ1RK1 w - - 0 7", "h2h3"));
}
