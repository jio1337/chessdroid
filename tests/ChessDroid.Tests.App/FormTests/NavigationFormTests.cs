namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Moving through a game in the real main window: the status line and last-move highlight of
/// each way of navigating, moves played into the move list, engine lines clicked in the
/// console, Take Back, auto-play, review symbols and the eval graph. Written before the
/// navigation code was moved out of the form.
/// </summary>
[Collection("Form")]
public class NavigationFormTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private const string KingsGambit =
        "[Event \"Test\"]\n[White \"Anderssen\"]\n[Black \"Kieseritzky\"]\n[Result \"1-0\"]\n\n" +
        "1. e4 e5 2. f4 exf4 (2... d5 3. exd5) 3. Bc4 Qh4+ 4. Kf1 1-0\n";

    private static readonly string[] KingsGambitMainLine = { "e4", "e5", "f4", "exf4", "Bc4", "Qh4+", "Kf1" };
    private static readonly string[] LineE4E5Nf3 = { "e4", "e5", "Nf3" };
    private static readonly string[] LineC4E6 = { "c4", "e6" };
    private static readonly string[] AutoPlayStoppers = { "Auto Play", "Previous" };

    // Squares as the board counts them: row 0 = rank 8, col 0 = a-file.
    private static (int, int, int, int) Sq(string uci)
        => (7 - (uci[1] - '1'), uci[0] - 'a', 7 - (uci[3] - '1'), uci[2] - 'a');

    [Fact]
    public void EachWayOfMovingShowsTheMoveItsHighlightAndStatus() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.Click("Next");
        Assert.Equal(("e4", "Move 1"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("e2e4"), d.LastMoveShown);
        Assert.Equal(d.Fen, d.FenBox);
        Assert.Equal("Black to move", d.TurnLabel);
        d.Click("Previous");                                   // back on the start
        Assert.Equal((StartFen, "Start position"), (d.Fen, d.Status));
        Assert.Null(d.LastMoveShown);
        d.Click("Next");

        d.Click("Next"); d.Click("Next"); d.Click("Next");    // 2... exf4
        Assert.Equal(("exf4", "Move 2"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("e5f4"), d.LastMoveShown);

        d.Key(Keys.Down);                                      // the sibling variation 2... d5
        Assert.Equal(("d5", "Move 2 - Variation 2"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("d7d5"), d.LastMoveShown);

        d.Click("Next");                                       // 3. exd5, inside the variation
        Assert.Equal(("exd5", "Move 3 (variation)"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("e4d5"), d.LastMoveShown);

        d.Click("Previous");
        Assert.Equal(("d5", "Move 2 (variation)"), (d.CurrentSan, d.Status));

        d.Key(Keys.Home);
        Assert.Equal((StartFen, "Start position"), (d.Fen, d.Status));
        Assert.Null(d.LastMoveShown);

        d.Click("Previous");                                   // nothing before the start
        Assert.Equal((StartFen, "Start position"), (d.Fen, d.Status));

        d.Key(Keys.End);
        Assert.Equal(("Kf1", "Move 4"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("e1f1"), d.LastMoveShown);

        d.Click("Previous");
        Assert.Equal(("Qh4+", "Move 3"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("d8h4"), d.LastMoveShown);

        d.ClickMoveListRow(4, blackHalf: false);               // the "(2...d5" row
        Assert.Equal(("d5", "Move 2 (variation)"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("d7d5"), d.LastMoveShown);
        d.ClickMoveListRow(0, blackHalf: true);
        Assert.Equal(("e5", "Move 1"), (d.CurrentSan, d.Status));
        Assert.Equal(Sq("e7e5"), d.LastMoveShown);
    });

    [Fact]
    public void AMovePlayedMidGameBecomesAVariationAndTheGameMoveIsFollowed() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.Click("Next"); d.Click("Next");                      // 1... e5
        var rows = d.MoveListRows.ToList();

        d.UserMove("g1f3");
        Assert.Equal("Nf3", d.CurrentSan);
        Assert.Equal(KingsGambitMainLine, d.MainLine());       // the game keeps 2. f4
        Assert.Equal(Sq("g1f3"), d.LastMoveShown);
        Assert.Equal(d.Fen, d.FenBox);
        Assert.Equal("Black to move", d.TurnLabel);
        Assert.NotEqual(rows, d.MoveListRows);                 // the variation is listed

        // Playing the game's own move follows it: no new variation.
        rows = d.MoveListRows.ToList();
        d.Key(Keys.Home);
        d.UserMove("e2e4");
        Assert.Equal("e4", d.CurrentSan);
        Assert.Equal(rows, d.MoveListRows);
        Assert.Equal(0, d.SelectedRow);

        // A different first move doesn't push the real game aside.
        d.Key(Keys.Home);
        d.UserMove("d2d4");
        Assert.Equal(KingsGambitMainLine, d.MainLine());
    });

    [Fact]
    public void AClickedEngineLinePlaysIntoTheMoveListAndAPlayedMovePushesItAside() => FormTestHost.Run(async d =>
    {
        d.ClickConsoleLine("e2e4 e7e5 g1f3");
        Assert.Equal((StartFen, -1), (d.CurrentNodeFen, d.SelectedRow));   // it plays from where it was clicked
        Assert.Equal(LineE4E5Nf3, d.MainLine());
        await FormDriver.WaitUntil(() => d.Status == "Move 2 (variation)" && d.CurrentSan == "Nf3", "the line to play", 10);
        Assert.Equal(Sq("g1f3"), d.LastMoveShown);
        Assert.Equal(d.Fen, d.FenBox);
        Assert.Equal(LineE4E5Nf3, d.MainLine());

        // Clicking the same line again adds nothing.
        d.Key(Keys.Home);
        var rows = d.MoveListRows.ToList();
        d.ClickConsoleLine("e2e4 e7e5 g1f3");
        await FormDriver.WaitUntil(() => d.CurrentSan == "Nf3", "the line to play again", 10);
        Assert.Equal(rows, d.MoveListRows);

        // A move played at the start replaces the engine line as the main line.
        d.Key(Keys.Home);
        d.UserMove("d2d4");
        Assert.Equal("d4", d.MainLine()[0]);
        Assert.Single(d.MainLine());
    });

    // The line plays out with the board in "navigating" mode; a move the user played in the
    // meantime stopped it but was then skipped as if the code had made it: it stayed on the
    // board but never reached the move list, and the next step through the game dropped it.
    [Fact]
    public void AMovePlayedWhileAnEngineLinePlaysIsAddedToTheGame() => FormTestHost.Run(async d =>
    {
        d.ClickConsoleLine("c2c4 e7e5 b1c3 g8f6");
        await FormDriver.WaitUntil(() => d.CurrentSan == "c4", "the line to start", 10);
        d.UserMove("e7e6");
        Assert.Equal("e6", d.CurrentSan);
        Assert.Equal(d.CurrentNodeFen, d.Fen);
        await Task.Delay(1200);                                // the line doesn't carry on
        Assert.Equal("e6", d.CurrentSan);
        Assert.Equal(LineC4E6, d.MainLine());      // it replaces the engine's reply

        d.Click("Previous");
        d.Click("Next");
        Assert.Equal("e6", d.CurrentSan);
    });

    [Fact]
    public void TakeBackRemovesTheMoveFromTheGame() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.Key(Keys.End);
        d.Click("Take Back");
        Assert.Equal("Qh4+", d.CurrentSan);
        Assert.Equal(KingsGambitMainLine.Take(6), d.MainLine());
        Assert.Equal("Move taken back", d.Status);
        Assert.Equal(Sq("d8h4"), d.LastMoveShown);
        Assert.Equal(d.Fen, d.FenBox);
        Assert.Equal("White to move", d.TurnLabel);
        Assert.Equal(2, d.SelectedRow);

        d.PressBackspace();                                    // Backspace does the same
        Assert.Equal("Bc4", d.CurrentSan);
        Assert.Equal(KingsGambitMainLine.Take(5), d.MainLine());
    });

    // The eval graph's point moved with auto-play while the eval bar stood still.
    [Fact]
    public void AutoPlayMovesTheEvalBarWithWhatIsKnownOfEachMove() => FormTestHost.Run(async d =>
    {
        d.ClickImportPgn("[Result \"*\"]\n\n1. e4 { [%cda d=12;b=e7e5;e=+0.35] } e5 { [%cda d=12;b=g1f3;e=+0.40] } " +
                         "2. Qh5 { [%cda d=12;b=b8c6;e=-0.25] } Ke7 { [%cda d=12;b=h5e5;e=Mate in +1] } 3. d3 Nf6 4. Qh4 *\n");
        d.SetMoveEval(5, -1.5);                                // only the graph's number
        var bar = await d.EvalBarDuringAutoPlayAsync(200);
        Assert.Equal(("35", "40", "-25", "M1", "-150"), (bar["e4"], bar["e5"], bar["Qh5"], bar["Ke7"], bar["d3"]));
    });

    // A game nobody analysed: the engine has the time between two steps.
    [EngineFact]
    public void AutoPlayEvaluatesMovesNotAnalysedYet() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(14);
        d.ImportPgn("[Result \"*\"]\n\n1. e4 e5 2. Qh5 Nf6 3. Qxe5+ Be7 4. a3 a6 *\n");   // 2...Nf6 drops a pawn
        var bar = await d.EvalBarDuringAutoPlayAsync(400);
        Assert.True(double.Parse(bar["Qxe5+"], System.Globalization.CultureInfo.InvariantCulture) >
                    double.Parse(bar["Qh5"], System.Globalization.CultureInfo.InvariantCulture), string.Join(" ", bar));
        for (int ply = 1; ply <= 7; ply++) Assert.NotNull(d.MoveEval(ply));   // and the graph has them
        // The move it stopped on ends up with the full depth.
        await FormDriver.WaitUntil(() => d.Status.StartsWith("Analysis complete (depth 14)", StringComparison.Ordinal), "the full depth", 30);
    });

    // Going back over a game after auto-play, only the moves whose search had reached the full
    // depth before the next step were known; the others were searched again.
    [EngineFact]
    public void AfterAutoPlayEveryMoveShowsAtOnceAndReachesTheFullDepth() => FormTestHost.Run(async d =>
    {
        const int Full = 18;
        await d.StartAnalysisEngineAsync(Full);
        d.ImportPgn(KingsGambit);
        await d.EvalBarDuringAutoPlayAsync(200);               // the shortest pause Settings allows
        Assert.True(d.ProvisionalCount >= 4, "too few were cut short: " + d.ProvisionalCount);

        for (int i = 0; i < 6; i++)
        {
            await d.AnalyseAfter(() => d.Click("Previous"));
            Assert.Matches(@"^Analysis complete \(depth \d+\) \(cached\)$", d.Status);
        }
        await FormDriver.WaitUntil(() => d.ProvisionalCount == 0, "the background search", 50);
        for (int i = 0; i < 6; i++)
        {
            await d.AnalyseAfter(() => d.Click("Next"));
            Assert.Equal($"Analysis complete (depth {Full}) (cached)", d.Status);
        }
    });

    [Fact]
    public void AutoPlayWalksToTheEndAndAnArrowKeyStopsIt() => FormTestHost.Run(async d =>
    {
        d.Config.AutoPlayInterval = 50;
        d.ImportPgn(KingsGambit);
        d.Click("Auto Play");
        Assert.Equal("||", d.AutoPlayButton);
        await FormDriver.WaitUntil(() => d.AutoPlayButton == ">>", "auto-play to reach the end", 10);
        Assert.Equal(("Kf1", "Move 4"), (d.CurrentSan, d.Status));

        d.Click("Auto Play");                                  // at the end: nothing to play
        Assert.Equal(">>", d.AutoPlayButton);

        // Clicking it again, or Previous, stops it where it is.
        foreach (var stop in AutoPlayStoppers)
        {
            d.Key(Keys.Home);
            d.Click("Auto Play");
            Assert.Equal("||", d.AutoPlayButton);
            d.Click(stop);
            Assert.Equal(">>", d.AutoPlayButton);
            string at = d.Fen;
            await Task.Delay(300);
            Assert.Equal(at, d.Fen);
        }

        d.Key(Keys.Home);
        d.Click("Auto Play");
        d.Key(Keys.Right);                                     // stops it, one move on
        Assert.Equal(">>", d.AutoPlayButton);
        string san = d.CurrentSan;
        await Task.Delay(300);
        Assert.Equal(san, d.CurrentSan);
    });

    [Fact]
    public void ReviewSymbolsAreDrawnOnTheBoardWhileBrowsing() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.SetReviewSymbol(3, "?!");                            // 2. f4
        d.SetReviewSymbol(1, "!");                             // 1. e4
        d.SetReviewSymbol(7, "??");                            // 4. Kf1
        d.Click("Next");
        Assert.Equal("!", d.BoardAnnotation);
        d.Key(Keys.Home);
        Assert.Equal("", d.BoardAnnotation);                   // nothing on the start position
        d.Key(Keys.End);
        Assert.Equal("??", d.BoardAnnotation);
        Assert.Equal((7, 5), d.BoardAnnotationSquare);         // on f1
        d.Key(Keys.Home);
        d.Click("Next"); d.Click("Next");
        Assert.Equal("", d.BoardAnnotation);
        d.Click("Next");
        Assert.Equal("?!", d.BoardAnnotation);
        Assert.Equal((4, 5), d.BoardAnnotationSquare);         // on f4
        d.Click("Next");
        Assert.Equal("", d.BoardAnnotation);
        d.Click("Previous");
        Assert.Equal("?!", d.BoardAnnotation);
        d.Key(Keys.End);
        Assert.Equal("??", d.BoardAnnotation);
        d.ClickMoveListRow(1, blackHalf: false);
        Assert.Equal("?!", d.BoardAnnotation);
        d.Key(Keys.Home);
        Assert.Equal("", d.BoardAnnotation);
    });

    // The eval graph was the one way of moving that didn't highlight the move it went to.
    [Fact]
    public void ClickingTheEvalGraphGoesToThatMove() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.SetReviewSymbol(4, "??");
        d.ClickEvalGraph(4);                                   // 2... exf4
        Assert.Equal(("exf4", "Move 2"), (d.CurrentSan, d.Status));
        Assert.Equal(1, d.SelectedRow);
        Assert.Equal(d.Fen, d.FenBox);
        Assert.Equal("White to move", d.TurnLabel);
        Assert.Equal("??", d.BoardAnnotation);
        Assert.Equal(Sq("e5f4"), d.LastMoveShown);              // highlighted like any other way there
    });

    [Fact]
    public void CtrlFFlipsAndCtrlNStartsANewGame() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        d.Key(Keys.End);
        Assert.True(d.Key(Keys.F | Keys.Control));
        Assert.True(d.BoardFlipped);
        Assert.True(d.Key(Keys.F | Keys.Control));
        Assert.False(d.BoardFlipped);
        Assert.True(d.Key(Keys.N | Keys.Control));
        Assert.Equal(StartFen, d.Fen);
        Assert.Empty(d.MoveListRows);
    });
}
