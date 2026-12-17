using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>The "Endgame:" section: which ending it is, and facts that are true of this very position.</summary>
public class EndgameAnalysisTests
{
    private static string Notes(string fen, string? eval = null)
        => string.Join(" ; ", EndgameAnalysis.Describe(fen, eval)?.Notes ?? Array.Empty<string>());

    [Theory]
    [InlineData("8/5pk1/8/2K2Q2/8/8/8/8 w - - 0 1", "queen against pawn")]
    [InlineData("8/8/5p2/2pkp1p1/1p4P1/1P1PK3/r1P1RP2/8 w - - 0 1", "rook ending, 5 pawns each")]
    [InlineData("8/b7/B3k3/4pp2/8/5K2/8/8 w - - 0 1", "opposite-coloured bishops, Black two pawns up")]
    [InlineData("2kr4/p5pp/2p5/4P1N1/1pK5/2b1P3/P4PPP/2R5 b - - 0 25", "rook and knight against rook and bishop, White a pawn up")]
    [InlineData("8/8/4N2k/4B1pp/1p6/1P4PP/P4K2/3r4 w - - 0 47", "bishop and knight against rook, pawns 4–3")]
    [InlineData("8/8/5p1p/5ppk/8/4P1P1/5PK1/8 w - - 0 58", "pawn ending, Black a pawn up")]
    public void TheEndingIsNamed(string fen, string title)
        => Assert.Equal(title, EndgameAnalysis.Describe(fen, null)?.Title);

    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1")]
    [InlineData("2r5/1p3p2/1q2p1k1/p2pPpPp/2r2P2/P1PR1Q2/1P1R2KP/8 b - - 3 33")] // queens with rooks
    public void AMiddlegameHasNoEndgameSection(string fen) => Assert.Null(EndgameAnalysis.Describe(fen, null));

    // King and pawn against king is solved: the textbook positions, for both colours.
    [Theory]
    [InlineData("8/3k4/8/8/3PK3/8/8/8 w - - 0 1", "White wins: the king gets in front of the pawn ; the move decides: with Black to move, it would be a draw")]
    [InlineData("8/8/3k4/3P4/3K4/8/8/8 b - - 0 1", "draw: Black's king stays in front of the pawn")]
    [InlineData("8/8/2p5/8/2k5/8/2K5/8 w - - 0 73", "Black wins: the king is on a key square (b4, c4, d4)")]
    [InlineData("8/k7/8/8/8/8/7P/K7 b - - 0 1", "White wins: the pawn can't be caught, it promotes in 5 moves")]
    [InlineData("8/7k/8/8/6KP/8/8/8 w - - 0 1", "draw: Black's king holds h8, or shuts White's in front of the pawn")]
    public void KingAndPawnIsSolved(string fen, string expected) => Assert.Equal(expected, Notes(fen));

    [Fact]
    public void TheKingAndPawnTableIsTheSameForBothSidesOfTheBoard()
    {
        int wins = 0;
        foreach (bool white in new[] { true, false })
            for (int wk = 0; wk < 64; wk++)
                for (int bk = 0; bk < 64; bk++)
                    for (int p = 8; p < 56; p++)
                    {
                        bool? result = KpkTable.Wins(white, wk, bk, p);
                        Assert.Equal(result, KpkTable.Wins(white, wk ^ 7, bk ^ 7, p ^ 7));
                        if (result == true) wins++;
                    }
        Assert.Equal(222564, wins); // twice 111,282, the known count for pawns on the a- to d-files
    }

    [Theory]
    [InlineData("4K3/2k1P3/8/8/8/3R4/4r3/8 w - - 0 1", "+5.00", "Lucena position: White wins with the bridge, the rook goes to the 4th rank to block the side checks")]
    [InlineData("4k3/1R6/r7/4PK2/8/8/8/8 b - - 0 1", "+0.20", "Philidor position: Black draws, keeping the rook on the 6th rank until the pawn gets there, then checking from behind")]
    [InlineData("4R3/8/K7/1P2r3/5k2/8/8/8 b - - 2 65", "+5.00", "Black's king is cut off from the pawn by the rook on the e-file, 4 files away")]
    [InlineData("7k/8/8/7P/5K2/8/2B5/8 w - - 0 1", "+0.10", "wrong bishop: it doesn't cover h8; Black's king is there: draw")]
    [InlineData("KQ6/8/8/8/8/8/5pk1/8 w - - 0 1", "+0.00", "draw: on the f-file the pawn is saved by stalemate, and White's king is too far away")]
    [InlineData("8/8/8/8/8/5K2/5N1B/4k3 w - - 0 1", "+9.00", "White mates in 33 moves at most, only in a corner of the bishop's colour (a1 or h8)")]
    [InlineData("8/8/8/3k4/8/3KNN2/8/8 w - - 0 1", "+0.00", "draw: two knights can't force mate")]
    public void AKnownPositionIsCalledByItsName(string fen, string eval, string expected) => Assert.Equal(expected, Notes(fen, eval));

    [Theory]
    [InlineData("7K/8/k1P5/7p/8/8/8/8 w - - 0 1", "Black's h-pawn can't be caught: it promotes in 4 moves")]
    [InlineData("8/8/6k1/pp1p4/2p2PKp/P1P4P/1P6/8 b - - 4 45", "White has the opposition, but Black still has a pawn move to hand it back")]
    [InlineData("8/8/2p1p3/1p2P3/pPpPK1k1/P1P5/8/8 w - - 0 1", "Black has the opposition: White's king has to give way")] // d5 only drops the pawn
    [InlineData("8/b7/B3k3/4pp2/8/5K2/8/8 w - - 0 1", "two pawns up may not be enough: White blocks on the light squares, which Black's bishop can't touch")]
    [InlineData("8/8/R7/6p1/6k1/p7/r7/6K1 w - - 0 68", "Black has an outside passed a-pawn, 2 steps from promotion, its rook stuck in front of it and White's behind it")]
    [InlineData("8/2prrk2/1pR3p1/p7/P2Pp1KP/4P3/5P2/2R5 b - - 0 37", "pawn majority: White 3–2 on the kingside, Black 3–2 on the queenside")]
    public void WhatMattersInThePositionIsSaid(string fen, string expected) => Assert.Contains(expected, Notes(fen));

    // Who wins is the engine's call: no "Lucena, White wins" or "Philidor, Black draws" against its evaluation.
    [Theory]
    [InlineData("4K3/2k1P3/8/8/8/3R4/4r3/8 w - - 0 1", "+0.00", "Lucena")]
    [InlineData("4k3/1R6/r7/4PK2/8/8/8/8 b - - 0 1", "+6.00", "Philidor")]
    [InlineData("8/b7/B3k3/4pp2/8/5K2/8/8 w - - 0 1", "-7.00", "may not be enough")]
    public void AClaimTheEngineContradictsIsLeftOut(string fen, string eval, string claim) => Assert.DoesNotContain(claim, Notes(fen, eval));

    // A lone passed pawn far from promotion is plain to see: that kind of line got the old section removed.
    [Fact]
    public void ThePlainlyVisibleIsNotSaid()
        => Assert.Equal("", Notes("8/3k1p2/7R/p7/P7/3PK3/r7/8 w - - 0 51"));

    [Fact]
    public void TheSectionFollowsItsSetting()
    {
        const string fen = "8/3k4/8/8/3PK3/8/8/8 w - - 0 1";
        string Show(AppConfig config)
        {
            Exception? failure = null; string text = "";
            var thread = new Thread(() =>
            {
                try
                {
                    using var box = new RichTextBox();
                    var formatter = new ConsoleOutputFormatter(box, config, MovesExplanation.GenerateMoveExplanation);
                    formatter.DisplayLiveLines(fen, "+1.80", new List<string> { "e4d5 d7e7" }, new List<string> { "+1.80" }, null, 20);
                    text = box.Text;
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
            Assert.Null(failure);
            return text;
        }
        Assert.Contains("Endgame: pawn ending, White a pawn up", Show(new AppConfig()));
        Assert.DoesNotContain("Endgame:", Show(new AppConfig { ShowEndgameAnalysis = false }));
        Assert.DoesNotContain("Endgame:", Show(new AppConfig { ShowExplanations = false }));
    }
}
