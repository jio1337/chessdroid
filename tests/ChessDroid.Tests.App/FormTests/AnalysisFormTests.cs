namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Position analysis and game review (Analyze) in the real main window against Stockfish 18
/// at a fixed depth (skipped where the engine is absent, e.g. CI). Written against the code
/// before the analysis was moved out of the form, and passing on both.
/// </summary>
[Collection("Form")]
public class AnalysisFormTests
{
    // Blackburne Shilling: 5.Nxf7?? loses to 5...Qxg2, and the game ends 7...Nf3#.
    private const string ShillingGame = "1. e4 e5 2. Nf3 Nc6 3. Bc4 Nd4 4. Nxe5 Qg5 5. Nxf7 Qxg2 6. Rf1 Qxe4+ 7. Be2 Nf3# 0-1";
    // Out of every book: White to move, a quiet middlegame.
    private const string MateInOne = "7k/6pp/8/8/8/8/8/R5K1 w - - 0 1";   // Ra8#
    private const string Middlegame = "r1bq1rk1/pp3ppp/2n1pn2/3p4/1bPP4/2N1PN2/PP3PPP/R2QKB1R w KQ - 0 8";
    // Black two pawns down; 1.Nxd5 Rxd5 is a knight trade. The material alone (Black still two
    // pawns down after ...Rxd5) made it "wins knight".
    private const string TwoPawnsDownBeforeNxd5 = "3r1rk1/ppp2p2/8/3n4/8/2N5/PPP2PPP/4RRK1 w - - 0 1";

    // With no engine set up, every load or move still started a search: a moment later the
    // status read "Analyzing..." (and, after retries, "Engine not running"), replacing what had
    // just happened. Form tests checking the status raced that 150 ms debounce and failed on
    // slow machines (CI). The book still shows: it needs no engine.
    [Fact]
    public void WithoutAnEngineTheStatusKeepsWhatHappenedAndTheBookStillShows() => FormTestHost.Run(async d =>
    {
        d.LoadFen(Middlegame);
        await Task.Delay(800);                                   // well past the debounce
        Assert.Equal("Position loaded from FEN", d.Status);

        d.Click("New Game");
        d.UserMove("e2e4");
        await Task.Delay(800);
        Assert.DoesNotContain("Analyzing", d.Status);
        Assert.DoesNotContain("Engine not running", d.Status);
        Assert.Contains("Opening:", d.AnalysisText);             // 1.e4: the book's opening name
    });

    [Fact]
    public void TheStartingPositionIsInTheBookNotOutOfIt() => FormTestHost.Run(async d =>
    {
        d.Click("New Game");
        await FormDriver.WaitUntil(() => d.AnalysisText.Contains("Book:"), "the book moves", 5);
        Assert.DoesNotContain("Out of book", d.AnalysisText);
    });

    // Only the search is skipped without an engine: a PGN's saved analysis still shows.
    private const string GameWithSavedAnalysis =
        "[Event \"Review\"]\n[Result \"*\"]\n\n1. e4 e5 2. Qh5 Nc6 { [%cda d=12;b=g1f3;e=+0.40] } *\n";

    [Fact]
    public void WithoutAnEngineAPgnsSavedAnalysisStillShows() => FormTestHost.Run(c => c.EngineDepth = 12, async d =>
    {
        d.ClickImportPgn(GameWithSavedAnalysis);
        for (int i = 0; i < 4; i++) d.Click("Next");              // after 2...Nc6
        await FormDriver.WaitUntil(() => d.Status == "Analysis complete (depth 12) (cached)", "the saved lines", 5);
        Assert.Contains("Nf3", d.AnalysisText);
    });

    [Fact]
    public void TheConsoleIsToldWhatTheMoveIntoThePositionCaptured() => FormTestHost.Run(d =>
    {
        d.LoadFen(TwoPawnsDownBeforeNxd5);
        Assert.Null(d.PreviousMoveForBoard);                     // a loaded position: no move into it
        d.UserMove("c3d5");
        Assert.Equal("d5", d.PreviousMoveForBoard!.CapturedOn);  // Nxd5 took the knight
        d.UserMove("d8d5");
        Assert.Equal("d5", d.PreviousMoveForBoard!.CapturedOn);  // ...Rxd5 took it back
        d.UserMove("g2g3");
        Assert.Null(d.PreviousMoveForBoard!.CapturedOn);         // a quiet move
        d.Click("Previous");
        Assert.Equal("d5", d.PreviousMoveForBoard!.CapturedOn);
        d.Click("Previous");
        Assert.Equal("d5", d.PreviousMoveForBoard!.CapturedOn);
        d.Click("Previous");
        Assert.Null(d.PreviousMoveForBoard);
    });

    [EngineFact]
    public void TakingBackAKnightReadsAsARecaptureWhateverTheMaterial() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(10);
        await d.AnalyseAfter(() => d.LoadFen(TwoPawnsDownBeforeNxd5));
        await d.AnalyseAfter(() => d.UserMove("c3d5"));
        Assert.Contains("recaptures knight", d.AnalysisText);
        Assert.DoesNotContain("wins knight", d.AnalysisText);
    });

    [EngineFact]
    public void APositionGetsItsLinesArrowAndEvalAndRevisitingItUsesTheCache() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(10);
        Assert.Equal("Analysis complete (depth 10)", d.Status);
        Assert.NotEmpty(d.BookArrows);                       // the start position is in the book:
        Assert.Empty(d.EngineArrows);                        // book arrows instead of the engine's

        await d.AnalyseAfter(() => d.LoadFen(Middlegame));
        Assert.Equal("Analysis complete (depth 10)", d.Status);
        Assert.Empty(d.BookArrows);
        Assert.Single(d.EngineArrows);                       // one arrow: the best line's first move
        Assert.NotEqual("0", d.EvalBar);
        Assert.Contains("Opening: Out of book", d.AnalysisText);
        Assert.Matches(@"(?m)^[+-]\d+\.\d\d \S", d.AnalysisText);   // the best line, e.g. "-3.78 c5 b6 ..."

        await d.AnalyseAfter(() => d.UserMove(d.EngineArrows[0]));
        Assert.Equal("Analysis complete (depth 10)", d.Status);
        await d.AnalyseAfter(() => Assert.True(d.Key(Keys.Left)));
        Assert.Equal("Analysis complete (depth 10) (cached)", d.Status);
    });

    [EngineFact]
    public void DisplaySettingsKeepTheAnalysedPositionsButAnotherDepthAnalysesAgain() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(10);
        await d.AnalyseAfter(() => d.LoadFen(Middlegame));
        await d.AnalyseAfter(() => d.UserMove(d.EngineArrows[0]));

        // Arrows, threats, explanations and play style change how a result is shown, not the result.
        await d.ApplySettingsAsync(c =>
        {
            ((ComboBox)c("cmbArrowCount")).SelectedIndex = 3;
            ((CheckBox)c("chkThreatArrows")).Checked = true;
            ((CheckBox)c("chkShowExplanations")).Checked = !((CheckBox)c("chkShowExplanations")).Checked;
            ((TrackBar)c("trkAggressiveness")).Value = 80;
        });
        await d.AnalyseAfter(() => Assert.True(d.Key(Keys.Left)));
        Assert.Equal("Analysis complete (depth 10) (cached)", d.Status);
        Assert.Equal(3, d.EngineArrows.Count);               // shown with the new settings

        await d.ApplySettingsAsync(c => ((NumericUpDown)c("numEngineDepth")).Value = 12);
        await d.AnalyseAfter(() => Assert.True(d.Key(Keys.Right)));
        Assert.Equal("Analysis complete (depth 12)", d.Status);
    });

    // With no engine running, its empty answer was read as "no legal moves": every analysed
    // position said "Stalemate — Draw". Real mates and stalemates are found without the engine.
    [Fact]
    public void WithNoEngineRunningAPositionIsNotCalledStalemate() => FormTestHost.Run(async d =>
    {
        d.LoadFen(Middlegame);
        await Task.Delay(800);                                 // past the analysis debounce
        // No search is started without an engine, so the status keeps what happened (it used
        // to become "Engine not running" after failed restarts).
        Assert.Equal("Position loaded from FEN", d.Status);
        Assert.DoesNotContain("Stalemate", d.AnalysisText, StringComparison.Ordinal);

        d.LoadFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1");          // a real stalemate
        await FormDriver.WaitUntil(() => d.Status == "Stalemate — Draw", "the stalemate", 5);
        Assert.Contains("Stalemate — Draw", d.AnalysisText, StringComparison.Ordinal);
    });

    [Fact]
    public void SavingSettingsAgainKeepsTheMoveListAbleToDraw() => FormTestHost.Run(async d =>
    {
        // A console font other than the list's designer font (Consolas 10), saved twice: the
        // second Save made an equal font, which the list ignored while the one it kept was disposed.
        await d.ApplySettingsAsync(c => { });
        d.Config.ConsoleFontSize = 12;
        await d.ApplySettingsAsync(c => { });
        await d.ApplySettingsAsync(c => { });
        await Task.Delay(300);                               // the old font is disposed after a BeginInvoke
        Assert.True(d.MoveListFontUsable);
    });

    [EngineFact]
    public void MateAndStalemateAreRecognisedWithoutTheEngine() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(10);
        await d.AnalyseAfter(() => d.LoadFen("R6k/6pp/8/8/8/8/8/6K1 b - - 1 1"));   // Ra8#
        Assert.Equal("Checkmate — White wins", d.Status);
        Assert.Equal("M1", d.EvalBar);
        Assert.Empty(d.EngineArrows);
        Assert.Empty(d.BookArrows);                          // not the start position's

        await d.AnalyseAfter(() => d.LoadFen(MateInOne));
        Assert.Single(d.EngineArrows);
        await d.AnalyseAfter(() => d.UserMove("a1a8"));
        await d.AnalyseAfter(() => Assert.True(d.Key(Keys.Left)));
        Assert.Single(d.EngineArrows);                       // Ra8
        await d.AnalyseAfter(() => Assert.True(d.Key(Keys.Right)));
        Assert.Equal("Checkmate — White wins", d.Status);
        Assert.Empty(d.EngineArrows);                        // not Ra8's arrow from the position before

        await d.AnalyseAfter(() => d.LoadFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1"));    // stalemate
        Assert.Equal("Stalemate — Draw", d.Status);
        Assert.Equal("0", d.EvalBar);
    });

    [EngineFact]
    public void AnalyzeReviewsTheGameAndMarksTheBlunder() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(8);
        d.ImportPgn(ShillingGame);
        await d.StartReview(8);
        Assert.False(d.ReviewRunning);
        Assert.Matches(@"^Game review — White \d+[.,]\d% {2}Black \d+[.,]\d%$", d.Status);
        Assert.Equal("??", d.ReviewSymbol(9));               // 5.Nxf7??
        Assert.Contains("Game Review", d.AnalysisText);
        Assert.Contains("5. Nxf7??", d.AnalysisText);         // a key moment

        // The review is kept: its evals feed the analysis of the positions it went through.
        await d.AnalyseAfter(() => d.ClickMoveListRow(4, blackHalf: false));   // 5.Nxf7
        Assert.EndsWith("(cached)", d.Status);
    });

    // Reviewed at a lower depth than Settings', the game kept its symbols and colours, but the
    // first move visited emptied the cache and every position was searched again.
    [EngineFact]
    public void AReviewAtALowerDepthThanSettingsStillShowsItsLinesOnEveryMove() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(10);
        d.ImportPgn(ShillingGame);
        await d.StartReview(6);
        for (int row = 5; row >= 1; row--)
        {
            await d.AnalyseAfter(() => d.ClickMoveListRow(row, blackHalf: false));
            Assert.Equal("Analysis complete (depth 6) (cached)", d.Status);
        }
        // The other way round: a position off the review doesn't cost the review its lines.
        await d.AnalyseAfter(() => d.UserMove("a2a3"));
        Assert.Equal("Analysis complete (depth 10)", d.Status);
        await d.AnalyseAfter(() => d.ClickMoveListRow(4, blackHalf: false));
        Assert.Equal("Analysis complete (depth 6) (cached)", d.Status);
    });

    // 5.Nxf7?? isn't one of the top lines, so it gets a line of its own. The review already
    // analysed the position after it: no search for what is known.
    [EngineFact]
    public void AReviewedGamesOwnMoveNeedsNoSearch() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(8);
        d.ImportPgn(ShillingGame);
        await d.StartReview(8);
        d.StopAnalysisEngineProcess();
        await d.AnalyseAfter(() => d.ClickMoveListRow(3, blackHalf: true));   // 4...Qg5, before 5.Nxf7
        Assert.EndsWith("(cached)", d.Status);
        Assert.Matches(@"Game move:.*\n?.*Nxf7 Qxg2", d.AnalysisText);
    });

    [EngineFact]
    public void AfterAnalyzeLiveModeShowsAReviewedPositionFromTheReview() => FormTestHost.Run(async d =>
    {
        d.Config.ContinuousAnalysis = true;
        await d.StartAnalysisEngineAsync(8);
        d.ImportPgn(ShillingGame);
        await d.StartReview(8);
        d.ClickMoveListRow(4, blackHalf: false);             // 5.Nxf7: the review's lines, no live search
        await FormDriver.WaitUntil(() => d.Status == "Analysis complete (depth 8) (cached)", "the review's lines");
    });

    [EngineFact]
    public void TheAnalyzeButtonStopsARunningReview() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(8);
        d.ImportPgn(ShillingGame);
        await d.ClickAnalyzeAsync(18);                      // deep enough to still be running
        Assert.Equal("Stop", d.ButtonText("Analyze"));
        Assert.True(d.Enabled("Analyze"));
        Assert.False(d.Enabled("Import PGN"));               // the rest stays locked meanwhile

        d.Click("Analyze");
        await FormDriver.WaitUntil(() => !d.ReviewRunning, "the review to stop");
        Assert.Equal("Classification cancelled", d.Status);
        Assert.Equal("Analyze", d.ButtonText("Analyze"));
        Assert.True(d.Enabled("Import PGN"));
        Assert.Null(d.ReviewSymbol(9));
    });

    [EngineFact]
    public void AnalyzeCanBeCancelled() => FormTestHost.Run(async d =>
    {
        await d.StartAnalysisEngineAsync(8);
        d.ImportPgn(ShillingGame);
        var review = d.StartReview(18);
        await Task.Delay(300);
        Assert.True(d.ReviewRunning);
        d.CancelReview();
        await review;
        Assert.False(d.ReviewRunning);
        Assert.Equal("Classification cancelled", d.Status);
        Assert.Null(d.ReviewSymbol(9));
    });

    [EngineFact]
    public void BrowsingDuringAnalyzeLeavesNoArrowsOfAnotherPosition() => FormTestHost.Run(async d =>
    {
        d.Config.ShowThreatArrows = true;
        await d.StartAnalysisEngineAsync(10);
        await d.AnalyseAfter(() => d.LoadFen(Middlegame));
        await d.AnalyseAfter(() => d.UserMove(d.EngineArrows[0]));
        Assert.Single(d.EngineArrows);
        string fenWithArrows = d.Fen;

        var review = d.StartReview(16);                      // long enough to browse while it runs
        await Task.Delay(300);
        Assert.True(d.ReviewRunning);
        Assert.True(d.Key(Keys.Left));                       // back to the position before that move
        await Task.Delay(500);
        Assert.NotEqual(fenWithArrows, d.Fen);
        Assert.Empty(d.EngineArrows);                        // the arrows were the other position's
        Assert.Empty(d.ThreatArrows);
        Assert.Empty(d.BookArrows);

        d.CancelReview();
        await review;
    });

    [EngineFact]
    public void BrowsingRightAfterStartingAnalyzeInLiveModeLeavesNoArrowsOfAnotherPosition() => FormTestHost.Run(async d =>
    {
        d.Config.ContinuousAnalysis = true;                  // "go infinite" lines, live
        await d.StartAnalysisEngineAsync(10);
        d.LoadFen(Middlegame);
        await FormDriver.WaitUntil(() => d.EngineArrows.Count == 1, "the live arrow");
        string played = d.EngineArrows[0];
        d.UserMove(played);
        await FormDriver.WaitUntil(() => d.EngineArrows.Count == 1 && d.EngineArrows[0] != played, "Black's live arrow");
        await Task.Delay(400);                               // the live search is deep in a depth

        var review = d.StartReview(16);                      // stops the live search
        Assert.True(d.Key(Keys.Left));                       // and the user steps back at once
        await Task.Delay(800);
        Assert.Empty(d.EngineArrows);                        // the live search's last update was the other position's

        d.CancelReview();
        await review;
    });
}
