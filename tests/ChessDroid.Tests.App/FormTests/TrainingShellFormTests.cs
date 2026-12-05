using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Training's shell in the real main window: opening and closing it, the analysis side it
/// replaces, the Match panel it takes turns with, its sub-modes and their buttons. Written
/// against the code before the shell moved out of the form, and passing on both. No engine:
/// runs on CI.
/// </summary>
[Collection("Form")]
public sealed class TrainingShellFormTests
{
    private static readonly string[] AnalysisSide = { "analysisOutput", "lblAnalysis", "evalBar", "_evalGraph" };

    private static readonly string[] ModeButtons = { "_btnSqMode", "_btnOpMode", "_btnPuzzleMode", "_btnVisionMode", "_btnDrillMode" };

    // Sub-modes whose buttons always show (Puzzles needs the Puzzles folder, absent on CI).
    public static TheoryData<string, string, string, string> SubModes => new()
    {
        { "_btnSqMode",     "Square Training",  "Start",         "_pnlSquareSettings" },
        { "_btnOpMode",     "Opening Training", "Start",         "_pnlOpeningSettings" },
        { "_btnVisionMode", "Board Vision",     "Start",         "_pnlVisionSettings" },
        { "_btnDrillMode",  "Drills",           "Load position", "_pnlDrillSettings" },
    };

    private static readonly string[] SettingsPanels =
        { "_pnlSquareSettings", "_pnlOpeningSettings", "_pnlPuzzleSettings", "_pnlVisionSettings", "_pnlDrillSettings" };

    private static Color Highlight(FormDriver d) => ThemeService.GetColorScheme(d.Config.Theme ?? "Dark").TextColor;

    [Fact]
    public void OpeningTrainingSwapsTheAnalysisSideForThePanel() => FormTestHost.Run(d =>
    {
        d.LoadFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
        Assert.Equal("Position loaded from FEN", d.Status);
        Assert.Equal(("♟", "Training"), (d.ButtonText("Training"), d.ToolTipOf("Training")));
        Assert.All(AnalysisSide, f => Assert.True(d.ShownFlag(f), f));
        Assert.True(d.BoardInteractive);

        d.Click("Training");
        Assert.All(AnalysisSide, f => Assert.False(d.ShownFlag(f), f));
        Assert.True(d.TrainingPanelVisible);
        Assert.False(d.BoardInteractive);                      // the menu: nothing to play yet
        Assert.Equal(("⏹", "Stop Training"), (d.ButtonText("Training"), d.ToolTipOf("Training")));
        Assert.Equal("", d.Status);

        d.Click("Training");
        Assert.All(AnalysisSide, f => Assert.True(d.ShownFlag(f), f));
        Assert.False(d.TrainingPanelVisible);
        Assert.True(d.BoardInteractive);
        Assert.Equal(("♟", "Training"), (d.ButtonText("Training"), d.ToolTipOf("Training")));
    });

    [Fact]
    public void ClosingTrainingFollowsTheBoardSettings() => FormTestHost.Run(d =>
    {
        d.Click("Training");
        d.Config.ShowEvalBar = false;
        d.Config.ShowEvalGraph = false;
        d.Config.ShowMaterialStrips = false;
        d.Click("Training");
        Assert.False(d.MaterialStripsVisible);
        Assert.False(d.ShownFlag("evalBar"));
        Assert.False(d.ShownFlag("_evalGraph"));
        Assert.True(d.ShownFlag("analysisOutput"));
    });

    [Fact]
    public void TrainingAndTheMatchPanelTakeTurns() => FormTestHost.Run(d =>
    {
        Color normal = d.ButtonBack("Match");
        d.Click("Match");
        Assert.True(d.MatchPanelVisible);
        Assert.Equal(Highlight(d), d.ButtonBack("Match"));

        d.Click("Training");                                   // closes the Match panel
        Assert.False(d.MatchPanelVisible);
        Assert.Equal(normal, d.ButtonBack("Match"));
        d.Click("Training");                                   // and it stays closed
        Assert.False(d.MatchPanelVisible);

        d.Click("Training");
        d.Click("Match");                                      // closes Training
        Assert.False(d.TrainingOpen);
        Assert.True(d.MatchPanelVisible);
        Assert.Equal("Training stopped — opening Engine Match", d.Status);
        Assert.True(d.ShownFlag("analysisOutput"));

        d.Click("Match");
        Assert.False(d.MatchPanelVisible);
        Assert.Equal(normal, d.ButtonBack("Match"));
    });

    [Theory]
    [MemberData(nameof(SubModes))]
    public void EachSubModeShowsItsTitleStartAndSettings(string button, string title, string start, string settings) => FormTestHost.Run(d =>
    {
        d.Click("Training");
        d.PanelControl<Button>(button).PerformClick();
        Assert.Equal(title, d.PanelText("_lblTrainingTitle"));
        Assert.Equal(start, d.PanelText("_btnTrainingStart"));
        foreach (var p in SettingsPanels)
            Assert.Equal(p == settings, d.PanelControl<Control>(p).Visible);
        foreach (var b in ModeButtons)
            Assert.Equal(b == button, d.PanelControl<Button>(b).BackColor == Highlight(d));
    });

    [Fact]
    public void DuringARoundTheOtherModesWait() => FormTestHost.Run(d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PressTrainingStart();
        Assert.True(d.BoardInteractive);
        Assert.All(ModeButtons, b => Assert.False(d.PanelControl<Button>(b).Enabled, b));
        Assert.False(d.Enabled("Previous") || d.Enabled("Next"));   // no moving through a game mid-round
        Assert.False(d.Key(Keys.Left));                        // nor with the keys

        d.Click("Training");                                   // back to Training's menu
        Assert.True(d.TrainingOpen);
        Assert.False(d.BoardInteractive);
        Assert.All(ModeButtons, b => Assert.True(d.PanelControl<Button>(b).Enabled, b));
        Assert.True(d.Enabled("Previous") && d.Enabled("Next"));
    });

    // Match closes Training straight from a round (not through Training's menu): the board
    // comes back as it was, playable, with the user's strips and colours.
    [Fact]
    public void LeavingTrainingMidRoundBringsTheBoardBack() => FormTestHost.Run(d =>
    {
        d.LoadFen("8/8/8/4k3/8/8/4P3/4K3 w - - 0 1");
        string fen = d.Fen;
        d.Click("Flip");
        d.OpenTrainingMode(TrainingSubMode.Vision);
        d.PressTrainingStart();
        Assert.True(d.BoardMonochrome);                        // Board Vision's look
        Assert.False(d.MaterialStripsVisible);

        d.Click("Match");
        Assert.False(d.TrainingOpen);
        Assert.Equal(fen, d.Fen);
        Assert.True(d.BoardFlipped);
        Assert.False(d.BoardMonochrome);
        Assert.True(d.MaterialStripsVisible);
        Assert.False(d.BoardTrainingMode);
        Assert.True(d.Enabled("New Game") && d.Enabled("Previous"));   // no round left behind
    });

    [Fact]
    public void FromARoundsResultsTrainingGoesBackToItsMenu() => FormTestHost.Run(async d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PanelControl<RadioButton>("_rbTrainingEasy").Checked = false;   // Challenge
        d.PanelControl<NumericUpDown>("_numTimeLimit").Value = 1;
        d.PressTrainingStart();
        await FormDriver.WaitUntil(() => d.PanelVisible("_pnlTrainingResult"), "time to run out");

        d.Click("Training");
        Assert.True(d.TrainingOpen);
        Assert.False(d.PanelVisible("_pnlTrainingResult"));
        Assert.True(d.PanelVisible("_pnlTrainingStart"));
    });

    [Fact]
    public void AChess960GameClosesTraining() => FormTestHost.Run(async d =>
    {
        d.Click("Training");
        await d.PickChess960Async(100);
        Assert.False(d.TrainingOpen);
        Assert.True(d.ShownFlag("analysisOutput"));
    });

    [Fact]
    public void AThemeChangeKeepsTheChosenModeHighlighted() => FormTestHost.Run(d =>
    {
        d.Click("Training");
        d.PanelControl<Button>("_btnOpMode").PerformClick();
        d.SetTheme("Light");
        var light = ThemeService.GetColorScheme("Light");
        Assert.Equal(light.TextColor, d.PanelControl<Button>("_btnOpMode").BackColor);
        Assert.Equal(light.ButtonBackColor, d.PanelControl<Button>("_btnSqMode").BackColor);
    });
}
