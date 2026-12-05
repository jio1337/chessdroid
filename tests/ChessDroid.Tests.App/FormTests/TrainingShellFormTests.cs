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
        Assert.Equal(("♟", "Training"), (d.ButtonText("Training"), d.ToolTipOf("Training")));
        Assert.All(AnalysisSide, f => Assert.True(d.ShownFlag(f), f));
        Assert.True(d.BoardInteractive);

        d.Click("Training");
        Assert.All(AnalysisSide, f => Assert.False(d.ShownFlag(f), f));
        Assert.True(d.TrainingPanelVisible);
        Assert.False(d.BoardInteractive);                      // the menu: nothing to play yet
        Assert.Equal(("⏹", "Stop Training"), (d.ButtonText("Training"), d.ToolTipOf("Training")));

        d.Click("Training");
        Assert.All(AnalysisSide, f => Assert.True(d.ShownFlag(f), f));
        Assert.False(d.TrainingPanelVisible);
        Assert.True(d.BoardInteractive);
        Assert.Equal(("♟", "Training"), (d.ButtonText("Training"), d.ToolTipOf("Training")));
    });

    [Fact]
    public void ClosingTrainingFollowsTheEvalBarAndGraphSettings() => FormTestHost.Run(d =>
    {
        d.Click("Training");
        d.Config.ShowEvalBar = false;
        d.Config.ShowEvalGraph = false;
        d.Click("Training");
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

        d.Click("Training");                                   // back to Training's menu
        Assert.True(d.TrainingOpen);
        Assert.False(d.BoardInteractive);
        Assert.All(ModeButtons, b => Assert.True(d.PanelControl<Button>(b).Enabled, b));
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
