using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Training's Opening training (watch an opening play itself, then recreate it move by
/// move) in the real main window. Written against the code before it moved out of the
/// form, and passing on both. No engine: runs on CI.
/// </summary>
[Collection("Form")]
public sealed class OpeningTrainingFormTests
{
    private static readonly OpeningEntry Italian = new("C50", "Italian Game", "1. e4 e5 2. Nf3 Nc6 3. Bc4");
    private static readonly string[] ItalianLine = { "e2e4", "e7e5", "g1f3", "b8c6", "f1c4" };
    private const string StartPlacement = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR";
    // The analysis board's position before Training: 1.d4 (not the opening's start).
    private const string AfterD4 = "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - 0 1";

    private static string Placement(FormDriver d) => d.Fen.Split(' ')[0];

    [Fact]
    public void ALongOpeningNameFitsAboveTheMoveCount() => FormTestHost.Run(async d =>
    {
        // A name that wraps used to be cut: its label kept one line's height.
        var longName = Italian with { Name = "Italian Game: Two Knights Defense, Fried Liver Attack, Lolli Variation" };
        d.OpenOpeningTraining(longName, watches: 0);
        d.PressTrainingStart();

        var title = d.PanelControl<Label>("_lblTrainingScore");
        Assert.Equal($"C50  {longName.Name}", title.Text);
        var needed = TextRenderer.MeasureText(title.Text, title.Font, new Size(title.ClientSize.Width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        Assert.True(needed.Height > 32, "the name should wrap at this width");
        Assert.True(needed.Height <= title.ClientSize.Height, $"needs {needed.Height}px, has {title.ClientSize.Height}px");
        await Task.CompletedTask;
    });

    [Fact]
    public void RecreatingCountsTheMissedMovesAndKeepsTheStats() => FormTestHost.Run(async d =>
    {
        d.LoadFen(AfterD4);
        string fenBefore = d.Fen;
        d.OpenOpeningTraining(Italian, watches: 0);
        d.PressTrainingStart();

        Assert.True(d.PanelVisible("_pnlTrainingGame"));
        Assert.Equal("Recreate", d.PanelText("_lblTrainingRound"));
        Assert.Equal("?", d.PanelText("_lblTrainingTarget"));
        Assert.Equal("C50  Italian Game", d.PanelText("_lblTrainingScore"));
        Assert.Equal("Move  1 / 5", d.PanelText("_lblOpGameStatus"));
        Assert.Equal(StartPlacement, Placement(d));
        Assert.False(d.Enabled("New Game"));
        Assert.True(d.PanelControl<Button>("_btnOpHint").Enabled);

        d.UserMove("d2d4");                                   // wrong: not played
        Assert.Equal(StartPlacement, Placement(d));
        Assert.Equal("Move  1 / 5    ✗ 1", d.PanelText("_lblOpGameStatus"));
        d.UserMove("d2d4");                                   // ignored while it flashes
        await d.WaitForOpeningUnlockAsync();
        d.UserMove("d2d4");                                   // a second try at the same move
        Assert.Equal("Move  1 / 5    ✗ 1", d.PanelText("_lblOpGameStatus"));
        await d.WaitForOpeningUnlockAsync();

        d.UserMove("e2e4");
        Assert.Equal("Move  2 / 5    ✗ 1", d.PanelText("_lblOpGameStatus"));
        Assert.Equal(0, d.MoveCount);                        // recreated moves stay out of the move list
        Assert.Equal("?", d.PanelText("_lblTrainingTarget"));
        d.UserMove("e7e5");
        d.UserMove("g1f3");
        d.UserMove("g8f6");                                   // wrong (Black's)
        Assert.Equal("Move  4 / 5    ✗ 2", d.PanelText("_lblOpGameStatus"));
        await d.WaitForOpeningUnlockAsync();
        d.UserMove("b8c6");
        d.UserMove("f1c4");

        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the results");
        Assert.Equal("3 / 5 correct", d.PanelText("_lblTrainingFinalScore"));
        Assert.Equal("Missed:  1.e4 ×2   2…Nc6 ×1", d.PanelText("_lblOpMissedMoves"));
        Assert.True(d.PanelVisible("_lblOpMissedMoves"));
        Assert.Equal("C50  Italian Game" + Environment.NewLine
                     + "Session: 1 run · 0 perfect  ·  All time: 1 run · 0 perfect · best run: 3 mistakes",
                     d.PanelText("_lblTrainingPB"));
        var stats = d.Config.OpeningTrainingStats["C50|Italian Game"];
        Assert.Equal(1, stats.TotalRuns);
        Assert.Equal(0, stats.PerfectRuns);
        Assert.Equal(3, stats.TotalMistakes);
        Assert.Equal(0, stats.TotalHintsUsed);
        Assert.Equal(3, stats.BestRunMistakes);
        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), stats.LastAttempted);
        Assert.False(d.PanelControl<Button>("_btnOpHint").Enabled);
        Assert.Equal(fenBefore, d.Fen);                      // the board is back
        d.Click("Training");                                  // Training's menu
        d.Click("Training");                                  // closes Training
        Assert.False(d.TrainingOpen);
        Assert.True(d.Enabled("New Game"));
        Assert.Equal(0, d.MoveCount);
    });

    [Fact]
    public void AHintShowsTheMoveAndTryAgainReplaysTheSameOpening() => FormTestHost.Run(async d =>
    {
        d.OpenOpeningTraining(Italian, watches: 0);
        d.PressTrainingStart();

        var hint = d.PanelControl<Button>("_btnOpHint");
        d.ClickOpeningHint();
        Assert.False(hint.Enabled);                          // until the highlight fades
        await FormDriver.WaitUntil(() => hint.Enabled, "the hint to fade", 5);
        foreach (var move in ItalianLine) d.UserMove(move);

        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the results");
        Assert.Equal("5 / 5 correct  —  Perfect!  (1 hint)", d.PanelText("_lblTrainingFinalScore"));
        Assert.False(d.PanelVisible("_lblOpMissedMoves"));
        Assert.EndsWith("Session: 1 run · 0 perfect  ·  All time: 1 run · 0 perfect · clean ✓", d.PanelText("_lblTrainingPB"));

        PressResultButton(d, "Try Again");                   // the same opening again
        Assert.Equal("Recreate", d.PanelText("_lblTrainingRound"));
        Assert.Equal("Move  1 / 5", d.PanelText("_lblOpGameStatus"));
        Assert.Equal(StartPlacement, Placement(d));
        foreach (var move in ItalianLine) d.UserMove(move);

        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the second results");
        Assert.Equal("5 / 5 correct  —  Perfect!", d.PanelText("_lblTrainingFinalScore"));
        Assert.EndsWith("Session: 2 runs · 1 perfect  ·  All time: 2 runs · 1 perfect · clean ✓", d.PanelText("_lblTrainingPB"));
        Assert.Equal(1, d.Config.OpeningTrainingStats["C50|Italian Game"].TotalHintsUsed);
    });

    [Fact]
    public void TheOpeningPlaysItselfBeforeItIsRecreated() => FormTestHost.Run(async d =>
    {
        d.OpenOpeningTraining(Italian, watches: 1);
        d.PressTrainingStart();

        Assert.Equal("Watch  1 / 1", d.PanelText("_lblTrainingRound"));
        Assert.Equal("Move  0 / 5", d.PanelText("_lblOpGameStatus"));
        Assert.Equal("…", d.PanelText("_lblTrainingTarget"));
        Assert.True(d.PanelVisible("_lblOpGameStatus"));
        Assert.False(d.PanelVisible("_lblTrainingTimer"));
        Assert.Equal(StartPlacement, Placement(d));

        await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingTarget") == "e4", "the first move", 5);
        Assert.Equal("Move  1 / 5", d.PanelText("_lblOpGameStatus"));
        Assert.Equal("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR", Placement(d));

        await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingRound") == "Recreate", "the recreate phase", 15);
        Assert.Equal("Move  1 / 5", d.PanelText("_lblOpGameStatus"));
        Assert.Equal("?", d.PanelText("_lblTrainingTarget"));
        Assert.Equal(StartPlacement, Placement(d));
        d.UserMove("e2e4");
        Assert.Equal("Move  2 / 5    ✗ 0", d.PanelText("_lblOpGameStatus"));
    });

    [Fact]
    public void LeavingARunStopsItAndTheBoardPlaysNormallyAgain() => FormTestHost.Run(async d =>
    {
        d.LoadFen(AfterD4);
        string fenBefore = d.Fen;
        d.OpenOpeningTraining(Italian, watches: 2);
        d.PressTrainingStart();
        await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingTarget") == "e4", "the first move", 5);

        d.Click("Training");                                  // back to Training's menu
        Assert.True(d.PanelVisible("_pnlTrainingStart"));
        Assert.Equal(fenBefore, d.Fen);
        await Task.Delay(1500);                               // the autoplay stopped
        Assert.Equal(fenBefore, d.Fen);

        d.PanelControl<RadioButton>("_rbWatchesNone").Checked = true;
        d.PressTrainingStart();
        d.UserMove("d2d4");                                   // wrong, flashing...
        d.Click("Training");                                  // ...and left
        Assert.Equal(fenBefore, d.Fen);
        await Task.Delay(1000);
        Assert.Equal(fenBefore, d.Fen);

        d.Click("Training");                                  // Training closes
        Assert.False(d.TrainingOpen);
        d.UserMove("d7d5");                                   // an ordinary move again
        Assert.Equal(1, d.MoveCount);
        Assert.Equal("rnbqkbnr/ppp1pppp/8/3p4/3P4/8/PPP1PPPP/RNBQKBNR", Placement(d));
    });

    [Fact]
    public void ARunLeftMidPauseDoesNotReachIntoTheNextRun() => FormTestHost.Run(async d =>
    {
        d.OpenOpeningTraining(Italian, watches: 0);

        // Left during a wrong move's flash: its end must not unlock the next run's flash.
        d.PressTrainingStart();
        d.UserMove("d2d4");
        d.Click("Training");
        d.PressTrainingStart();
        await Task.Delay(400);
        d.UserMove("d2d4");                                   // flashes until ~600 ms from now
        await Task.Delay(300);                                // the left run's flash ended meanwhile
        Assert.True(d.OpeningRecreateLocked);
        await d.WaitForOpeningUnlockAsync();

        // Left in the pause after the last move: its results must not end the next run.
        d.Click("Training");
        d.PressTrainingStart();
        foreach (var move in ItalianLine) d.UserMove(move);
        d.Click("Training");
        d.PressTrainingStart();
        await Task.Delay(1200);
        Assert.True(d.PanelVisible("_pnlTrainingGame"));
        Assert.Equal("Move  1 / 5", d.PanelText("_lblOpGameStatus"));
        d.UserMove("e2e4");
        Assert.Equal("Move  2 / 5    ✗ 0", d.PanelText("_lblOpGameStatus"));
    });

    [Fact]
    public void SelectedTrainsThePickedOpeningNotTheLastRandomOne() => FormTestHost.Run(d =>
    {
        d.OpenOpeningTraining(Italian, watches: 0);          // Italian picked with Choose…
        d.PanelControl<RadioButton>("_rbOpRandom").Checked = true;
        d.PressTrainingStart();                               // a random opening's run
        d.Click("Training");                                  // back to the menu

        d.PanelControl<RadioButton>("_rbOpSelected").Checked = true;
        d.PressTrainingStart();
        Assert.Equal(Italian, d.TrainingOpening);
        Assert.Equal("C50  Italian Game", d.PanelText("_lblTrainingScore"));
        return Task.CompletedTask;
    });

    [Fact]
    public void SelectedWithNothingPickedOpensTheExplorerEvenAfterARandomRun() => FormTestHost.Run(d =>
    {
        d.OpenOpeningTraining(null, watches: 0);
        d.PressTrainingStart();                               // a random opening's run
        d.Click("Training");                                  // back to the menu
        d.PanelControl<RadioButton>("_rbOpSelected").Checked = true;

        // The explorer is modal: close it (nothing chosen) from inside its loop.
        bool explorerShown = false;
        using var closer = new System.Windows.Forms.Timer { Interval = 200 };
        closer.Tick += (_, _) =>
        {
            var dlg = Application.OpenForms.OfType<OpeningExplorerDialog>().FirstOrDefault();
            if (dlg == null) return;
            explorerShown = true;
            dlg.Close();
        };
        closer.Start();
        d.PressTrainingStart();
        closer.Stop();

        Assert.True(explorerShown);
        Assert.True(d.PanelVisible("_pnlTrainingStart"));    // no run without a choice
        return Task.CompletedTask;
    });

    [Fact]
    public void TheLabelUnderOpeningFollowsRandomAndSelected() => FormTestHost.Run(d =>
    {
        const string RandomText = "(random opening each round)";
        d.OpenOpeningTraining(null, watches: 0);
        var random = d.PanelControl<RadioButton>("_rbOpRandom");
        var selected = d.PanelControl<RadioButton>("_rbOpSelected");
        Assert.Equal(RandomText, d.PanelText("_lblSelectedOpening"));

        selected.Checked = true;                              // nothing picked yet
        Assert.Equal("(choose an opening)", d.PanelText("_lblSelectedOpening"));
        random.Checked = true;
        Assert.Equal(RandomText, d.PanelText("_lblSelectedOpening"));

        d.PickOpening(Italian);
        Assert.Equal("C50  Italian Game", d.PanelText("_lblSelectedOpening"));
        random.Checked = true;
        Assert.Equal(RandomText, d.PanelText("_lblSelectedOpening"));
        selected.Checked = true;                              // the pick is still there
        Assert.Equal("C50  Italian Game", d.PanelText("_lblSelectedOpening"));
        return Task.CompletedTask;
    });

    [Fact]
    public void RandomPicksAnOpeningFromTheCatalog() => FormTestHost.Run(d =>
    {
        d.OpenOpeningTraining(null, watches: 0);
        Assert.Equal("(random opening each round)", d.PanelText("_lblSelectedOpening"));
        d.PressTrainingStart();

        var opening = d.TrainingOpening;
        Assert.NotNull(opening);
        Assert.Equal($"{opening!.Eco}  {PgnImportService.StripMovesFromOpeningName(opening.Name)}",
                     d.PanelText("_lblTrainingScore"));
        Assert.Equal("Recreate", d.PanelText("_lblTrainingRound"));
        Assert.Matches(@"^Move  1 / \d+$", d.PanelText("_lblOpGameStatus"));
        return Task.CompletedTask;
    });

    private static void PressResultButton(FormDriver d, string text)
        => d.PanelControl<Panel>("_pnlTrainingResult").Controls.OfType<Control>()
            .SelectMany(c => new[] { c }.Concat(c.Controls.OfType<Control>()))
            .OfType<Button>().Single(b => b.Text == text).PerformClick();
}
