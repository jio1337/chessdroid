namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Characterisation tests for the main window, run on the real <see cref="AnalysisBoardForm"/>
/// (no engine). They pin down today's behaviour so the form can be split into smaller pieces
/// (move list, PGN, theming, bot, match, analysis, training) with proof that nothing a user
/// does or sees changed. Expected values were captured from the form before any extraction.
/// </summary>
[Collection("Form")]
public class AnalysisBoardFormTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string Fen960 = "rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1";
    private const string FenStd = "r3k2r/pppppppp/8/8/8/8/PPPPPPPP/R3K2R w KQkq - 0 1";

    private const string KingsGambit =
        "[Event \"Test\"]\n[White \"Anderssen\"]\n[Black \"Kieseritzky\"]\n[Result \"1-0\"]\n\n" +
        "1. e4 e5 2. f4 exf4 (2... d5 3. exd5) 3. Bc4 Qh4+ 4. Kf1 1-0\n";

    private const string Game960 =
        "[Variant \"Chess960\"]\n[FEN \"rbnkbrnq/pppppppp/8/8/8/8/PPPPPPPP/RBNKBRNQ w AFaf - 0 1\"]\n[SetUp \"1\"]\n" +
        "[Result \"*\"]\n\n1. d3 d5 2. Nb3 Nd6 3. g4 c6 4. Qg2 Bc7 5. f4 Nf6 6. Nf3 O-O-O *\n";

    private static readonly string[] OtherButtons =
        { "Previous", "Next", "Take Back", "Play Bot", "Training", "960", "Export PGN", "Save" };

    private static readonly string[] KingsGambitRows =
        { "1. e4 | e5", "2. f4 | exf4", "3. Bc4 | Qh4+", "4. Kf1", "(2...d5", "3. exd5" };

    private static readonly string[] MainLineStart = { "e4", "e5", "f4", "exf4" };

    private static readonly string[] PositionButtons =
        { "New Game", "Load FEN", "Import PGN", "Library", "Openings", "Settings", "Analyze" };

    // Exported PGN without the [Date] line (it is today's date).
    private static string WithoutDate(string pgn)
        => string.Join("\n", pgn.Replace("\r\n", "\n").Split('\n').Where(l => !l.StartsWith("[Date ", StringComparison.Ordinal))).Trim();

    [Fact]
    public void StartsOnTheStandardPositionInAnalysisMode() => FormTestHost.Run(d =>
    {
        Assert.Equal(StartFen, d.Fen);
        Assert.Equal(StartFen, d.FenBox);
        Assert.Equal("White to move", d.TurnLabel);
        Assert.False(d.Is960);
        Assert.False(d.BadgeVisible);
        Assert.Empty(d.MoveListRows);
        foreach (var b in PositionButtons.Concat(OtherButtons))
            Assert.True(d.Enabled(b), b + " should be enabled in analysis");
    });

    [Fact]
    public void ImportedGameFillsTheMoveListWithVariations() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        Assert.Equal("Imported 7 moves from PGN", d.Status);
        Assert.Equal(KingsGambitRows, d.MoveListRows);
        Assert.Equal(StartFen, d.Fen);   // import leaves the board at the start
        Assert.Equal(-1, d.SelectedRow);
    });

    [Fact]
    public void ExportWritesHeadersVariationsAndResult() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        Assert.Equal(
            "[Event \"Test\"]\n[Site \"chessdroid\"]\n[Round \"?\"]\n[White \"Anderssen\"]\n[Black \"Kieseritzky\"]\n[Result \"1-0\"]\n\n" +
            "1. e4 e5 2. f4 exf4 ( 2... d5 3. exd5 ) 3. Bc4 Qh4+ 4. Kf1 1-0",
            WithoutDate(d.ExportPgn()));
    });

    [Fact]
    public void NavigationButtonsAndKeysWalkTheMainLine() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.Click("Next");
        Assert.Equal(("e4", 0), (d.CurrentSan, d.SelectedRow));
        d.Click("Next"); d.Click("Next");
        Assert.Equal(("f4", 1), (d.CurrentSan, d.SelectedRow));
        Assert.True(d.Key(Keys.End));
        Assert.Equal(("Kf1", 3), (d.CurrentSan, d.SelectedRow));
        d.Click("Previous");
        Assert.Equal(("Qh4+", 2), (d.CurrentSan, d.SelectedRow));
        Assert.True(d.Key(Keys.Home));
        Assert.Equal(StartFen, d.Fen);
        Assert.Equal(-1, d.SelectedRow);
    });

    [Fact]
    public void UpAndDownSwitchBetweenVariationsOfTheSameMove() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        for (int i = 0; i < 4; i++) d.Click("Next");          // 2... exf4
        Assert.Equal("exf4", d.CurrentSan);
        d.Key(Keys.Down);
        Assert.Equal("d5", d.CurrentSan);                       // its sibling, the variation
        Assert.Equal(4, d.SelectedRow);                         // the "(2...d5" row
        d.Key(Keys.Up);
        Assert.Equal("exf4", d.CurrentSan);
    });

    [Fact]
    public void ClickingAHalfOfAMoveListRowGoesToThatMove() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.ClickMoveListRow(1, blackHalf: true);
        Assert.Equal(("exf4", 1), (d.CurrentSan, d.SelectedRow));
        d.ClickMoveListRow(1, blackHalf: false);                // same row, other half
        Assert.Equal(("f4", 1), (d.CurrentSan, d.SelectedRow));
        d.ClickMoveListRow(4, blackHalf: false);                // the "(2...d5" variation row
        Assert.Equal(("d5", 4), (d.CurrentSan, d.SelectedRow));
        d.ClickMoveListRow(0, blackHalf: true);
        Assert.Equal(("e5", 0), (d.CurrentSan, d.SelectedRow));
    });

    // With the Training panel open (e.g. browsing a drill's game), arrow keys in the move list
    // went row by row and selected each row's white move, skipping every black move.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArrowKeysInTheMoveListGoMoveByMove(bool trainingPanelOpen) => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        if (trainingPanelOpen) d.Click("Training");
        var seen = new List<string>();
        for (int i = 0; i < 4; i++) { d.PressKeyInMoveList(Keys.Right); seen.Add(d.CurrentSan); }
        Assert.Equal(MainLineStart, seen);
        d.PressKeyInMoveList(Keys.Left);
        Assert.Equal("f4", d.CurrentSan);
        d.PressKeyInMoveList(Keys.Home);
        Assert.Equal(StartFen, d.Fen);
    });

    // A Shift held by whoever is using the computer used to fail the test above at random.
    [Fact]
    public void AHeldShiftDoesNotDisturbTheTestsKeys() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        FormDriver.HoldShift();
        d.PressKeyInMoveList(Keys.Right);
        Assert.Equal("e4", d.CurrentSan);
    });

    [Fact]
    public void LoadFenSetsTheBoardAndPicksTheVariant() => FormTestHost.Run(d =>
    {
        d.LoadFen(Fen960);
        Assert.Equal("Position loaded from FEN", d.Status);
        Assert.Equal("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w AEae - 0 1", d.Fen);
        Assert.True(d.Is960 && d.BoardIs960 && d.BadgeVisible);
        Assert.Contains("b1a1", d.LegalMoves);
        d.LoadFen(FenStd);
        Assert.False(d.Is960 || d.BoardIs960 || d.BadgeVisible);
        Assert.Contains("e1g1", d.LegalMoves);
    });

    [Fact]
    public void Chess960GameImportsAndExportsAsChess960() => FormTestHost.Run(d =>
    {
        d.ImportPgn(Game960);
        Assert.True(d.Is960);
        Assert.Equal("6. Nf3 | O-O-O", d.MoveListRows[^1]);
        Assert.Equal(
            "[Event \"Chess Analysis\"]\n[Site \"chessdroid\"]\n[Round \"?\"]\n[White \"?\"]\n[Black \"?\"]\n[Result \"*\"]\n" +
            "[Variant \"Chess960\"]\n[FEN \"rbnkbrnq/pppppppp/8/8/8/8/PPPPPPPP/RBNKBRNQ w AFaf - 0 1\"]\n[SetUp \"1\"]\n\n" +
            "1. d3 d5 2. Nb3 Nd6 3. g4 c6 4. Qg2 Bc7 5. f4 Nf6 6. Nf3 O-O-O *",
            WithoutDate(d.ExportPgn()));
        d.Click("New Game");
        Assert.Equal("New game started", d.Status);
        Assert.False(d.Is960 || d.BadgeVisible);
        Assert.Empty(d.MoveListRows);
        Assert.Equal(StartFen, d.Fen);
    });

    [Fact]
    public void TrainingGreysOutPositionActionsAndRestoresA960Game() => FormTestHost.Run(d =>
    {
        d.LoadFen(Fen960);
        d.Click("Training");
        Assert.True(d.TrainingOpen);
        Assert.False(d.Is960);                                 // training is standard chess
        foreach (var b in PositionButtons)
            Assert.False(d.Enabled(b), b + " should be disabled while Training is open");
        string before = d.Fen;
        Assert.False(d.Key(Keys.N | Keys.Control));            // Ctrl+N ignored
        Assert.Equal(before, d.Fen);

        d.Click("Training");
        Assert.False(d.TrainingOpen);
        Assert.True(d.Is960 && d.BadgeVisible);
        Assert.Contains("b1a1", d.LegalMoves);
        foreach (var b in PositionButtons)
            Assert.True(d.Enabled(b), b + " should be enabled again");
        Assert.True(d.Key(Keys.N | Keys.Control));             // Ctrl+N works again
        Assert.Equal(StartFen, d.Fen);
    });
}
