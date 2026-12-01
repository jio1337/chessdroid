namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// After solving the Daily puzzle, its "Analyze" button did nothing: the solved puzzle was
/// cleared (as when loading the next one) before the "Solved" screen showed the button, so
/// the handler found no puzzle. It must close Training and put the puzzle, with its solution,
/// on the analysis board.
/// </summary>
[Collection("Form")]
public class PuzzleAnalyzeTests
{
    // A Lichess puzzle (database is public domain): Black to move, solution f2g3 ... h6c1.
    private const string PuzzleCsv =
        "PuzzleId,FEN,Moves,Rating,RatingDeviation,Popularity,NbPlays,Themes,GameUrl,OpeningTags\n" +
        "00008,r6k/pp2r2p/4Rp1Q/3p4/8/1N1P2R1/PqP2bPP/7K b - - 0 24,f2g3 e6e7 b2b1 b3c1 b1c1 h6c1,1810,76,95,9527,crushing hangingPiece long middlegame,https://lichess.org/787zsVup/black#48,\n";

    [Fact]
    public void AnalyzeAfterSolvingTheDailyPuzzleOpensItOnTheBoard()
    {
        string folder = Path.Combine(Path.GetTempPath(), "chessdroid-puzzles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "puzzles_001.csv"), PuzzleCsv);
        try
        {
            FormTestHost.Run(async d =>
            {
                await d.StartDailyPuzzleAsync(folder);
                await d.SolveCurrentPuzzleAsync();
                Assert.True(d.PuzzleAnalyzeVisible, "the Solved screen shows Analyze");

                d.ClickPuzzleAnalyze();

                Assert.False(d.TrainingOpen);
                Assert.False(d.TrainingPanelVisible);
                // The full solution is in the move list, numbered from the puzzle's position
                // (move 24, Black to move), and the board is at the player's first move.
                Assert.Equal("24...Bxg3", d.MoveListRows[0]);
                Assert.Equal(4, d.MoveListRows.Count);
                Assert.Equal("Bxg3", d.CurrentSan);
            });
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
