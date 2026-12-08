namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Training's Square training (find the named square) and Board Vision (is it light or dark)
/// in the real main window. Written against the code before they moved out of the form, and
/// passing on both. No engine: runs on CI.
/// </summary>
[Collection("Form")]
public sealed class SquareVisionFormTests
{
    [Fact]
    public void SquareTrainingScoresARoundAndKeepsThePersonalBest() => FormTestHost.Run(async d =>
    {
        string fenBefore = d.Fen;
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PanelControl<NumericUpDown>("_numQuestions").Value = 5;
        d.PressTrainingStart();

        Assert.True(d.BoardTrainingMode);
        Assert.False(d.BoardFlipped);                        // White's view (the default)
        Assert.Equal("8/8/8/8/8/8/8/8", d.Fen.Split(' ')[0]); // an empty board
        Assert.False(d.MaterialStripsVisible);               // (they showed every piece captured)
        Assert.False(d.Enabled("New Game"));
        Assert.Equal("Question  1  /  5", d.PanelText("_lblTrainingRound"));
        var (row, col) = d.SquareTarget;
        Assert.Equal($"{(char)('a' + col)}{8 - row}", d.PanelText("_lblTrainingTarget"));

        d.AnswerSquare(right: true);
        Assert.Equal("1 ✓     0 ✗", d.PanelText("_lblTrainingScore"));
        await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingRound") == "Question  2  /  5", "question 2");
        d.AnswerSquare(right: false);
        Assert.Equal("1 ✓     1 ✗", d.PanelText("_lblTrainingScore"));
        d.AnswerSquare(right: true);                         // ignored while the answer is shown
        Assert.Equal("1 ✓     1 ✗", d.PanelText("_lblTrainingScore"));
        for (int q = 3; q <= 5; q++)
        {
            await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingRound") == $"Question  {q}  /  5", "question " + q);
            d.AnswerSquare(right: true);
        }

        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the results");
        Assert.Matches(@"^4 / 5 correct  ·  \d+[.,]\ds$", d.PanelText("_lblTrainingFinalScore"));
        Assert.Matches(@"^New personal best!  PB \(Easy-White\): 4/5 in \d+[.,]\ds$", d.PanelText("_lblTrainingPB"));
        Assert.Equal(4, d.Config.TrainingPersonalBests["Easy-White"].BestCorrect);
        Assert.False(d.BoardTrainingMode);
        Assert.Equal(fenBefore, d.Fen);                      // the board is back
        Assert.True(d.MaterialStripsVisible);

        PressResultButton(d, "Try Again");
        Assert.True(d.PanelVisible("_pnlTrainingStart"));
    });

    [Fact]
    public void SquareTrainingChallengeAsBlackHidesTheCoordinatesAndEndsOnTime() => FormTestHost.Run(async d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PanelControl<RadioButton>("_rbTrainingBlack").Checked = true;
        d.PanelControl<RadioButton>("_rbTrainingEasy").Checked = false;   // Challenge
        d.PanelControl<NumericUpDown>("_numTimeLimit").Value = 1;
        d.PressTrainingStart();

        Assert.True(d.BoardFlipped);                         // Black's view
        Assert.True(d.BoardCoordinatesHidden);               // Challenge: no coordinates
        await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingTimer").EndsWith("s remaining", StringComparison.Ordinal), "the countdown");
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "time to run out");
        Assert.Matches(@"^0 / 10 correct  ·  1[.,]\ds$", d.PanelText("_lblTrainingFinalScore"));
        Assert.Matches(@"^PB \(Challenge-Black\)|^New personal best!  PB \(Challenge-Black\)", d.PanelText("_lblTrainingPB"));
    });

    [Fact]
    public void VisionTrainingCountsAnswersAndCanWaitForNext() => FormTestHost.Run(async d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Vision);
        d.PanelControl<CheckBox>("_chkVisionAutoNext").Checked = false;
        d.PressTrainingStart();

        Assert.True(d.BoardMonochrome);
        Assert.True(d.BoardCoordinatesHidden);
        Assert.False(d.MaterialStripsVisible);
        Assert.Equal($"Is  {d.VisionSquare}  light or dark?", d.PanelText("_lblVisionQuestion"));
        Assert.False(d.PanelVisible("_lblVisionTimer"));     // no clock in Training

        string sq = d.VisionSquare;
        d.AnswerVision(right: true);
        Assert.StartsWith($"{sq} — ", d.PanelText("_lblVisionQuestion"));
        Assert.EndsWith(" ✓", d.PanelText("_lblVisionQuestion"));
        Assert.Equal("✓ 1   ✗ 0   Streak: 1", d.PanelText("_lblVisionScore"));
        Assert.False(d.PanelControl<Button>("_btnVisionLight").Enabled);
        Assert.True(d.PanelVisible("_btnVisionNext"));       // auto-next is off

        d.PanelControl<Button>("_btnVisionNext").PerformClick();
        Assert.True(d.PanelControl<Button>("_btnVisionLight").Enabled);
        d.AnswerVision(right: false);
        Assert.EndsWith("  ✗", d.PanelText("_lblVisionQuestion"));
        Assert.Equal("✓ 1   ✗ 1   Streak: 0", d.PanelText("_lblVisionScore"));

        d.PanelControl<CheckBox>("_chkVisionAutoNext").Checked = true;
        d.PanelControl<Button>("_btnVisionNext").PerformClick();
        d.AnswerVision(right: true);
        await FormDriver.WaitUntil(() => d.PanelText("_lblVisionQuestion").StartsWith("Is ", StringComparison.Ordinal), "the next question");

        d.Click("Training");                                 // Stop: the board is itself again
        Assert.False(d.BoardMonochrome);
        Assert.False(d.BoardCoordinatesHidden);
        Assert.True(d.MaterialStripsVisible);
        await Task.CompletedTask;
    });

    [Fact]
    public void VisionSurvivalEndsWhenTheLivesRunOut() => FormTestHost.Run(async d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Vision);
        d.PanelControl<Button>("_btnVisionSubSurvival").PerformClick();
        d.PressTrainingStart();
        Assert.Equal("♥ ♥ ♥", d.PanelText("_lblVisionLives"));
        Assert.True(d.PanelVisible("_lblVisionTimer"));

        d.AnswerVision(right: true);
        for (int lives = 2; lives >= 0; lives--)
        {
            await FormDriver.WaitUntil(() => d.PanelText("_lblVisionQuestion").StartsWith("Is ", StringComparison.Ordinal), "the next question");
            d.AnswerVision(right: false);
            Assert.Equal(lives switch { 2 => "♥ ♥", 1 => "♥", _ => "✗" }, d.PanelText("_lblVisionLives"));
        }
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the end of the run");
        Assert.Equal("✓ 1 correct   Best streak: 1", d.PanelText("_lblTrainingFinalScore"));
        Assert.Equal(1, d.Config.TrainingPersonalBests["Vision-Survival"].BestCorrect);
        Assert.Equal(1, d.Config.VisionBestStreak);
    });

    [Fact]
    public void VisionTimedEndsWhenTheClockRunsOutAndATimeoutCountsAsWrong() => FormTestHost.Run(async d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Vision);
        d.PanelControl<Button>("_btnVisionSubTimed").PerformClick();
        d.PanelControl<Button>("_visionTimeBtn3").PerformClick();          // 3 s per question
        d.SetVisionTimedSeconds(5);
        d.PressTrainingStart();
        Assert.Equal("⏱ 0:05", d.PanelText("_lblVisionGlobalTimer"));
        Assert.Equal("⏱ 3", d.PanelText("_lblVisionTimer"));

        await FormDriver.WaitUntil(() => d.PanelText("_lblVisionQuestion").EndsWith('⏱'), "the question to time out");
        Assert.Equal("✓ 0   ✗ 1   Streak: 0", d.PanelText("_lblVisionScore"));
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the end of the run");
        Assert.Equal("✓ 0 correct   ✗ 1 wrong", d.PanelText("_lblTrainingFinalScore"));
        Assert.Equal("Best streak: 0", d.PanelText("_lblTrainingPB"));
    });

    [Fact]
    public void TheTimersAreDrawnInTheThemesTextColour() => FormTestHost.Run(async d =>
    {
        // Square training's clock was drawn in the system's control-text black (unreadable on a
        // dark theme) and Board Vision's in plain white (unreadable on a light one).
        d.SetTheme("Dark");
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PressTrainingStart();
        await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingTimer").EndsWith('s'), "the clock");
        Assert.Equal(ThemeColour("Dark"), d.PanelControl<Label>("_lblTrainingTimer").ForeColor);
        d.Click("Training");

        d.SetTheme("Light");                                 // Stop left us on Training's menu
        d.PanelControl<Button>("_btnVisionMode").PerformClick();
        d.PanelControl<Button>("_btnVisionSubTimed").PerformClick();
        d.PanelControl<Button>("_visionTimeBtn10").PerformClick();
        d.PressTrainingStart();
        Assert.Equal("⏱ 10", d.PanelText("_lblVisionTimer"));
        Assert.Equal(ThemeColour("Light"), d.PanelControl<Label>("_lblVisionTimer").ForeColor);
        Assert.Equal(ThemeColour("Light"), d.PanelControl<Label>("_lblVisionGlobalTimer").ForeColor);
    });

    [Fact]
    public void TryAgainShowsTheBestJustSet() => FormTestHost.Run(async d =>
    {
        // The settings screen's "Best:" line was only refreshed on switching mode or options,
        // so after a new best "Try Again" showed the old one.
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PanelControl<NumericUpDown>("_numQuestions").Value = 5;
        d.PressTrainingStart();
        for (int q = 1; q <= 5; q++)
        {
            await FormDriver.WaitUntil(() => d.PanelText("_lblTrainingRound") == $"Question  {q}  /  5", "question " + q);
            d.AnswerSquare(right: true);
        }
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the results");
        PressResultButton(d, "Try Again");
        Assert.Matches(@"^Best: 5/5 correct  ·  \d+[.,]\ds$", d.PanelText("_lblSquareSettingsPB"));

        d.PanelControl<Button>("_btnVisionMode").PerformClick();
        d.PanelControl<Button>("_btnVisionSubSurvival").PerformClick();
        d.PressTrainingStart();
        d.AnswerVision(right: true);
        for (int i = 0; i < 3; i++)
        {
            await FormDriver.WaitUntil(() => d.PanelText("_lblVisionQuestion").StartsWith("Is ", StringComparison.Ordinal), "the next question");
            d.AnswerVision(right: false);
        }
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the end of the run");
        PressResultButton(d, "Try Again");
        Assert.Equal("Best: 1 correct", d.PanelText("_lblVisionSettingsPB"));
    });

    [Fact]
    public void AfterARoundTheBoardShowsItsCoordinatesAndMaterialAgain() => FormTestHost.Run(async d =>
    {
        // Square's Challenge and Board Vision hide the coordinates (Vision the material strips
        // too); the analysis board came back after the round without them, until Training closed.
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PanelControl<RadioButton>("_rbTrainingEasy").Checked = false;   // Challenge
        d.PanelControl<NumericUpDown>("_numTimeLimit").Value = 1;
        d.PressTrainingStart();
        Assert.True(d.BoardCoordinatesHidden);
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "time to run out");
        Assert.False(d.BoardCoordinatesHidden);
        PressResultButton(d, "Try Again");

        d.PanelControl<Button>("_btnVisionMode").PerformClick();
        d.PanelControl<Button>("_btnVisionSubSurvival").PerformClick();
        d.PressTrainingStart();
        for (int i = 0; i < 3; i++)
        {
            await FormDriver.WaitUntil(() => d.PanelText("_lblVisionQuestion").StartsWith("Is ", StringComparison.Ordinal), "the next question");
            d.AnswerVision(right: false);
        }
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the end of the run");
        PressResultButton(d, "Try Again");
        Assert.False(d.BoardMonochrome);
        Assert.False(d.BoardCoordinatesHidden);
        Assert.True(d.MaterialStripsVisible);

        // Closing Training keeps the user's own "no coordinates" setting.
        d.Config.ShowCoordinates = false;
        d.Click("Training");
        Assert.True(d.BoardCoordinatesHidden);
    });

    [Fact]
    public void StopDuringARoundGoesBackToTheTrainingMenuAndFromThereCloses() => FormTestHost.Run(async d =>
    {
        // Stop (the Training button) used to close Training from inside a round; it now goes
        // back to Training's menu, and from the menu closes Training.
        string fenBefore = d.Fen;
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PressTrainingStart();
        Assert.True(d.BoardTrainingMode);
        d.Click("Training");
        Assert.True(d.TrainingOpen);
        Assert.True(d.PanelVisible("_pnlTrainingStart"));
        Assert.False(d.BoardTrainingMode);
        Assert.Equal(fenBefore, d.Fen);
        Assert.True(d.PanelControl<Button>("_btnVisionMode").Enabled);   // the mode buttons are free again

        // A Board Vision run stopped right after an answer: its next question (due a moment
        // later) must not start the run's clock again behind the menu.
        d.PanelControl<Button>("_btnVisionMode").PerformClick();
        d.PanelControl<Button>("_btnVisionSubSurvival").PerformClick();
        d.PressTrainingStart();
        d.AnswerVision(right: false);
        d.Click("Training");
        Assert.True(d.PanelVisible("_pnlTrainingStart"));
        string timerAfterStop = d.PanelText("_lblVisionTimer");
        await Task.Delay(2500);                              // past the next question and a clock tick
        Assert.True(d.PanelVisible("_pnlTrainingStart"));
        Assert.False(d.PanelVisible("_pnlTrainingResult"));
        Assert.Equal(timerAfterStop, d.PanelText("_lblVisionTimer"));
        Assert.False(d.BoardMonochrome);

        d.Click("Training");                                 // from the menu: Training closes
        Assert.False(d.TrainingOpen);
        Assert.Equal(fenBefore, d.Fen);
    });

    private static Color ThemeColour(string theme) => ChessDroid.Services.ThemeService.GetColorScheme(theme).TextColor;

    private static void PressResultButton(FormDriver d, string text)
        => d.PanelControl<Panel>("_pnlTrainingResult").Controls.OfType<Control>()
            .SelectMany(c => new[] { c }.Concat(c.Controls.OfType<Control>()))
            .OfType<Button>().Single(b => b.Text == text).PerformClick();
}
