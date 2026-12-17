using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>What a move is for, when nothing better explains it, instead of a bare "winning position".</summary>
public class LinePurposeTests
{
    private static (string explanation, string threats, string defenses) Line(string fen, string pv, string eval, string? best = null)
        => ConsoleOutputFormatter.ComposeMoveLine(pv.Split(' ')[0], fen, new List<string> { pv }, eval, best ?? eval, includeThreats: true);

    private static string Explain(string fen, string pv, string eval) => Line(fen, pv, eval).explanation;

    // The engine lines and evaluations of real games (the master-game audit) and Lichess puzzles.
    [Theory]
    [InlineData("8/p7/Pp6/1Pp5/2P1K3/8/6k1/8 w - - 0 1", "e4d5 g2f3 d5c6 f3e4 c6b7 e4d4 b7a7", "+5.00", "king goes for pawn on a7")]
    [InlineData("8/8/8/4K1p1/6Pp/6kP/8/8 b - - 0 1", "g3g2 e5e4 g2h3 e4f3 h3h2", "-45.18", "king goes for pawn on h3")]
    [InlineData("8/2k5/1p3p1p/pP1KpP1P/P5P1/8/8/8 b - - 0 1", "c7d7 g4g5 f6g5 d5e5 d7e7 f5f6 e7f8", "+0.00", "takes the opposition")]
    [InlineData("5k2/8/1p3P1p/pP4pP/P3K3/8/8/8 w - - 0 1", "e4e5 f8f7 e5f5 f7f8", "+0.00", "king supports f-pawn")]
    [InlineData("8/B7/3kb3/8/8/1p1K4/6p1/8 b - - 0 1", "d6d5 a7d4 d5c6 d3e4", "-20.08", "centralizes king")]
    [InlineData("1r6/5p1p/6p1/1Pk2p2/8/2N1P1P1/5PKP/8 w - - 0 1", "c3e2 b8b5 g2f3 b5b2 e2f4", "-2.55", "knight heads for f4")]
    [InlineData("r3k2r/pppqbppp/2n3n1/3p1b2/3P4/P1NBBN1P/1PP1QPP1/R3K2R b KQkq - 0 1", "g6h4 f3h4 f5d3 e2d3 e7h4", "+0.18", "offers knight trade")]
    [InlineData("r1bqkb1r/1p3ppp/p1n1pn2/2p5/3P4/1B2PN2/PP3PPP/RNBQ1RK1 w kq - 0 1", "d1e2 c5d4 f1d1 f8e7", "+0.21", "makes way for Rd1")]
    [InlineData("rn1q1rk1/pb1pbppp/1pp1pn2/8/2PP4/5NP1/PP2PPBP/RNBQR1K1 w - - 0 1", "f3d2 d7d5 e2e4 f6e4", "+0.51", "prepares e4")]
    [InlineData("r1b2rk1/p3bppp/1p2p3/2pq4/4N3/3PB1Q1/PPP2PPP/R4RK1 b - - 0 1", "g8h8 a2a4 c8b7 a4a5", "-0.22", "king leaves the g-file")]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/5N2/PPPPPPPP/RNBQKB1R b KQkq - 0 1", "e7e6 d2d4 g8f6 c2c4", "+0.33", "lets bishop out")]
    [InlineData("4q1k1/p5pp/8/Pp1p1p2/1PpP1P1P/5P1K/2rB1Q2/8 w - - 0 1", "a5a6 c4c3 f2e1 e8e1", "-47.01", "stops a-pawn")]
    public void AMoveSaysWhatItIsFor(string fen, string pv, string eval, string expected)
        => Assert.Equal(expected, Explain(fen, pv, eval));

    // What the line wins further on, named with its move. A label that fits any move keeps its place.
    [Theory]
    [InlineData("8/6p1/5nkp/4Q3/4p3/6P1/6KP/8 w - - 0 1", "e5e7 e4e3 e7e6 e3e2 e6e2 g6f7 g3g4 g7g6", "+6.16", "then wins pawn (Qxe2)")]
    [InlineData("5r2/p4npk/1p2Q2p/3P1N2/2P5/6P1/1r3PKP/8 w - - 0 1", "e6e1 g7g6 e1c3 g6f5 c3b2 f8c8 b2e2 h7g8", "+4.30", "queen heads for c3, then wins rook (Qxb2)")]
    [InlineData("5k2/5p2/1p1r4/p2B2Q1/2PK3p/8/r5PP/8 w - - 0 1", "g5e5 d6d7 e5h8 f8e7 h8h4 e7e8 h4g5 d7e7", "+4.96", "controls center, then wins pawn (Qxh4+)")]
    public void WhatTheLineWinsLaterIsSaid(string fen, string pv, string eval, string expected)
        => Assert.Equal(expected, Explain(fen, pv, eval));

    // a5 c5 bxc5 … Nxc5 … axb7 Nxb7: pawns come off on both sides, nothing is won.
    [Fact]
    public void AGainTheLineGivesBackIsNotClaimed()
        => Assert.DoesNotContain("wins", Explain("r4rk1/pp1nq3/2p1bp2/4p1pp/PP2P3/2QNP1PP/2P3B1/R4RK1 w - - 0 1",
            "a4a5 c6c5 b4c5 a8c8 a5a6 d7c5 a6b7 c5b7", "-0.22"));

    // …Qe5 Rc3 Nf5 Qxh7+ Kxh7: the queen had just taken a rook there.
    [Fact]
    public void AQueenGivenForARookIsNotAQueenWon()
        => Assert.DoesNotContain("wins queen (", Explain("8/6kr/1p6/p2q2p1/P4pPn/5P1Q/4NK2/2R5 b - - 0 1",
            "d5e5 c1c3 h4f5 h3h7 g7h7 g4f5 h7g8 c3d3", "-4.40"));

    // "winning position" next to a defence says nothing: the defence stands alone.
    [Fact]
    public void TheStandingGoesWhenAThreatOrDefenceExplainsTheMove()
    {
        var (explanation, _, defenses) = Line("rnbqkb1r/pp2pppp/2p2n2/8/3PN3/8/PPP2PPP/R1BQKBNR w KQkq - 0 1",
            "e4g3 h7h5 h2h4 c6c5 g1f3 c8g4 c2c3 c5d4", "+0.04");
        Assert.Equal("", explanation);
        Assert.Equal("saves knight", defenses);
    }

    // A mistake keeps its standing: that's what is wrong with it.
    [Fact]
    public void AMistakeKeepsItsStanding()
        => Assert.Equal("losing position", Line("1r6/5p1p/6p1/1Pk2p2/8/2N1P1P1/5PKP/8 w - - 0 1",
            "c3e2 b8b5 g2f3 b5b2 e2f4", "-2.55", best: "+1.00").explanation);

    [Fact]
    public void TheOnlyLegalMoveIsCalledThat()
        => Assert.Equal("only legal move", Explain("1r5k/8/8/8/8/8/8/K7 w - - 0 1", "a1a2 h8g7", "-9.00"));
}
