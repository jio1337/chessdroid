namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Training's Puzzles (training, rush, gauntlet) in the real main window, against a puzzle
/// database of one known puzzle (so every mode serves it, every time). Written against the
/// code before puzzles moved out of the form, and passing on both. No engine: runs on CI.
/// </summary>
[Collection("Form")]
public sealed class PuzzleFormTests : IDisposable
{
    private static readonly string[] PuzzleSubModes = { "training", "rush", "gauntlet" };
    private static readonly int[] OneSolved = { 1 };

    // A Lichess puzzle (database is public domain): Black's f2g3 starts it, White (the player)
    // answers e6e7, b3c1, h6c1 to Black's b2b1, b1c1.
    private const string PuzzleCsv =
        "PuzzleId,FEN,Moves,Rating,RatingDeviation,Popularity,NbPlays,Themes,GameUrl,OpeningTags\n" +
        "00008,r6k/pp2r2p/4Rp1Q/3p4/8/1N1P2R1/PqP2bPP/7K b - - 0 24,f2g3 e6e7 b2b1 b3c1 b1c1 h6c1,1810,76,95,9527,crushing hangingPiece long middlegame,https://lichess.org/787zsVup/black#48,\n";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "chessdroid-puzzles-" + Guid.NewGuid().ToString("N"));

    public PuzzleFormTests()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "puzzles_001.csv"), PuzzleCsv);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void TrainingCountsCleanAndHelpedSolvesAndShowsTheResultsOnStop() => FormTestHost.Run(async d =>
    {
        string fenBefore = d.Fen;
        await d.StartPuzzlesAsync(_folder, "training");
        Assert.Equal("Puzzle #1  ·  Rating 1810", d.PanelText("_lblPuzzleRating"));
        Assert.False(d.BoardFlipped);                        // the player has White
        Assert.True(d.PanelControl<Button>("_btnPuzzleHint").Enabled);
        Assert.True(d.PanelVisible("_btnPuzzleSkip"));
        Assert.False(d.Enabled("New Game"));                 // a round is on

        await d.SolvePuzzleAsync();
        Assert.StartsWith("✓ Correct!", d.PanelText("_lblPuzzleFeedback"));
        Assert.Equal("✓ 1   ~ 0   ·   100% clean   ·   Streak 1", d.PanelText("_lblPuzzleStats"));
        Assert.Equal("crushing · hangingPiece · long · middlegame", d.PanelText("_lblPuzzleThemes"));

        // Auto-next: the next puzzle comes by itself.
        await FormDriver.WaitUntil(() => d.PanelText("_lblPuzzleRating") == "Puzzle #2  ·  Rating 1810", "the next puzzle");
        await d.WaitForPuzzleTurnAsync();
        string fenAtTurn = d.Fen;
        d.PlayWrongPuzzleMove();
        Assert.Equal("✗ Wrong", d.PanelText("_lblPuzzleFeedback"));
        Assert.Equal(fenAtTurn, d.Fen);                      // the wrong move never lands
        await d.WaitForPuzzleTurnAsync();                    // and the player tries again
        Assert.Equal("", d.PanelText("_lblPuzzleFeedback"));
        await d.SolvePuzzleAsync();
        Assert.Equal("✓ 1   ~ 1   ·   50% clean", d.PanelText("_lblPuzzleStats"));

        d.Click("Training");                                 // Stop: the session's results
        Assert.True(d.PanelVisible("_pnlTrainingResult"));
        Assert.Equal("Solved: 2   ·   50% clean   ·   1 perfect", d.PanelText("_lblTrainingFinalScore"));
        Assert.Equal("Best streak: 1", d.PanelText("_lblTrainingPB"));
        Assert.Equal(fenBefore, d.Fen);                      // the board is back
        Assert.Equal(2, d.Config.PuzzleTrainingTotalAttempted);
        Assert.Equal(1, d.Config.PuzzleTrainingTotalClean);
    });

    [Fact]
    public void HintAndSkipAndTheManualNextButton() => FormTestHost.Run(async d =>
    {
        await d.StartPuzzlesAsync(_folder, "training",
            beforeStart: () => d.PanelControl<CheckBox>("_chkPuzzleAutoNext").Checked = false);

        d.PanelControl<Button>("_btnPuzzleHint").PerformClick();
        Assert.False(d.PanelControl<Button>("_btnPuzzleHint").Enabled);   // until the hint expires
        await d.SolvePuzzleAsync();
        Assert.Equal("✓ 0   ~ 1   ·   0% clean", d.PanelText("_lblPuzzleStats"));   // a hint counts as help
        await FormDriver.WaitUntil(() => d.PanelVisible("_btnPuzzleNext"), "the Next button");
        Assert.True(d.PanelVisible("_btnPuzzleAnalyze"));
        Assert.False(d.PanelVisible("_btnPuzzleSkip"));

        d.PanelControl<Button>("_btnPuzzleNext").PerformClick();
        await d.WaitForPuzzleTurnAsync();
        Assert.Equal("Puzzle #2  ·  Rating 1810", d.PanelText("_lblPuzzleRating"));

        d.PanelControl<Button>("_btnPuzzleSkip").PerformClick();          // skips aren't counted
        Assert.True(d.PanelVisible("_btnPuzzleNext"));
        Assert.Equal("crushing · hangingPiece · long · middlegame", d.PanelText("_lblPuzzleThemes"));
        d.PanelControl<Button>("_btnPuzzleNext").PerformClick();
        await d.WaitForPuzzleTurnAsync();
        Assert.Equal("Puzzle #2  ·  Rating 1810", d.PanelText("_lblPuzzleRating"));
    });

    [Fact]
    public void RushEndsWhenTheTimeRunsOutAndKeepsTheBest() => FormTestHost.Run(async d =>
    {
        string fenBefore = d.Fen;
        await d.StartPuzzlesAsync(_folder, "rush", beforeStart: () => d.SetRushSeconds(6));
        Assert.True(d.PanelVisible("_lblRushTimer"));
        Assert.False(d.PanelVisible("_btnPuzzleSkip"));      // no skipping in a rush
        await d.SolvePuzzleAsync();
        Assert.Equal("Solved: 1   ~ Helped: 0", d.PanelText("_lblPuzzleStats"));

        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the end of the rush");
        Assert.Equal("Puzzles solved: 1  (1 clean)", d.PanelText("_lblTrainingFinalScore"));
        Assert.Equal("New best!  1", d.PanelText("_lblTrainingPB"));
        Assert.Equal(1, d.Config.PuzzleRushBestByMinutes[0]);  // 6 s rounds down to "0 minutes"
        Assert.Equal(fenBefore, d.Fen);
        Assert.True(d.Enabled("New Game") == false);         // still in Training (panel open)

        // Back on the settings screen, its "Best:" line shows the best just set (it used to be stale).
        d.PanelControl<Panel>("_pnlTrainingResult").Controls.OfType<Control>()
            .SelectMany(c => new[] { c }.Concat(c.Controls.OfType<Control>()))
            .OfType<Button>().Single(b => b.Text == "Try Again").PerformClick();
        Assert.Equal("Best: 1 puzzles", d.PanelText("_lblPuzzleSettingsPB"));
    });

    [Fact]
    public void TheThemeAndOpeningFiltersShowInEverySubModeThatUsesThem() => FormTestHost.Run(d =>
    {
        // Rush and Gauntlet apply the theme and opening chosen under Training, so they show
        // them too (they used to be hidden there: a "Mate in 3" picked in Training silently
        // made every Rush puzzle a mate in 3).
        d.OpenPuzzles(_folder);
        d.PanelControl<ComboBox>("_cmbPuzzleTheme").SelectedItem = "Mate in 3";
        d.PanelControl<ComboBox>("_cmbPuzzleOpening").SelectedItem = "Ruy Lopez";
        var settings = d.PanelControl<Panel>("_pnlPuzzleSettings");
        foreach (var subMode in PuzzleSubModes)
        {
            d.ClickPuzzleSubMode(subMode);
            Assert.True(d.PanelVisible("_pnlThemeFilterRow"), subMode);
            Assert.True(d.PanelVisible("_pnlOpeningFilterRow"), subMode);
            Assert.Equal("Mate in 3", d.PanelText("_cmbPuzzleTheme"));
            Assert.Equal("Ruy Lopez", d.PanelText("_cmbPuzzleOpening"));
            // Everything shown fits in the settings area.
            foreach (Control row in settings.Controls)
                if (row.Visible) Assert.True(row.Bottom <= settings.ClientSize.Height, $"{subMode}: {row.Name} {row.Bottom} > {settings.ClientSize.Height}");
        }
        d.ClickPuzzleSubMode("daily");                       // the Daily puzzle isn't filtered
        Assert.False(d.PanelVisible("_pnlThemeFilterRow"));
        Assert.False(d.PanelVisible("_pnlOpeningFilterRow"));
    });

    [Fact]
    public void ResetPersonalBestsResetsOnlyTheSelectedSubMode() => FormTestHost.Run(d =>
    {
        var c = d.Config;
        void Seed()
        {
            c.PuzzleTrainingBestStreak = 7; c.PuzzleTrainingTotalAttempted = 20; c.PuzzleTrainingTotalClean = 15;
            c.PuzzleRushBest = 12; c.PuzzleRushBestByMinutes[3] = 12;
            c.GauntletBestStreak = 5; c.GauntletRecentScores.Clear(); c.GauntletRecentScores.Add(5);
            c.VisionBestStreak = 9;
        }
        var link = d.PanelControl<LinkLabel>("_lnkResetPuzzleBests");
        void ClickReset() => typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(link, new object[] { new LinkLabelLinkClickedEventArgs(link.Links[0]) });
        d.OpenPuzzles(_folder);

        Seed();
        d.ClickPuzzleSubMode("rush");
        Assert.Equal("Reset Rush bests", link.Text);
        ClickReset();
        Assert.Equal(0, c.PuzzleRushBest);
        Assert.Empty(c.PuzzleRushBestByMinutes);
        Assert.Equal(7, c.PuzzleTrainingBestStreak);
        Assert.Equal(5, c.GauntletBestStreak);
        Assert.Equal("", d.PanelText("_lblPuzzleSettingsPB"));

        Seed();
        d.ClickPuzzleSubMode("gauntlet");
        Assert.Equal("Reset Gauntlet bests", link.Text);
        ClickReset();
        Assert.Equal(0, c.GauntletBestStreak);
        Assert.Empty(c.GauntletRecentScores);
        Assert.Equal(12, c.PuzzleRushBest);
        Assert.Equal(7, c.PuzzleTrainingBestStreak);

        Seed();
        d.ClickPuzzleSubMode("training");
        Assert.Equal("Reset Training bests", link.Text);
        ClickReset();
        Assert.Equal(0, c.PuzzleTrainingBestStreak);
        Assert.Equal(0, c.PuzzleTrainingTotalAttempted);
        Assert.Equal(0, c.PuzzleTrainingTotalClean);
        Assert.Equal(12, c.PuzzleRushBest);
        Assert.Equal(5, c.GauntletBestStreak);
        Assert.Equal(9, c.VisionBestStreak);                 // Board Vision has its own reset

        d.ClickPuzzleSubMode("daily");                       // a daily streak counts days, not a best to reset
        Assert.False(d.PanelVisible("_lnkResetPuzzleBests"));
    });

    [Fact]
    public void GauntletEndsOnTheFirstWrongMove() => FormTestHost.Run(async d =>
    {
        await d.StartPuzzlesAsync(_folder, "gauntlet");
        Assert.False(d.PanelVisible("_btnPuzzleHint"));      // no hints
        Assert.False(d.PanelVisible("_btnPuzzleSkip"));      // no skips
        await d.SolvePuzzleAsync();
        Assert.Equal("Streak: 1   Best: 0", d.PanelText("_lblPuzzleStats"));

        await FormDriver.WaitUntil(() => d.PanelText("_lblPuzzleRating") == "Puzzle #2  ·  Rating 1810", "the next puzzle");
        await d.WaitForPuzzleTurnAsync();
        d.PlayWrongPuzzleMove();
        Assert.Equal("✗ Wrong", d.PanelText("_lblPuzzleFeedback"));
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "the end of the gauntlet");
        Assert.Equal("Streak: 1", d.PanelText("_lblTrainingFinalScore"));
        Assert.Equal("New personal best!", d.PanelText("_lblTrainingPB"));
        Assert.Equal(1, d.Config.GauntletBestStreak);
        Assert.Equal(OneSolved, d.Config.GauntletRecentScores);
    });
}
