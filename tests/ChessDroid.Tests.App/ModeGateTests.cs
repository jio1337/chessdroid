using ChessDroid.Modes;
using static ChessDroid.Modes.ToolbarAction;

namespace ChessDroid.Tests.App;

/// <summary>
/// The toolbar's mode rules (Modes/ModeGate.cs). Each mode used to switch buttons on and
/// off in its own list, so whichever ran last won: a drill's bot game or engine match
/// ending inside the Training panel re-enabled New Game, Load FEN, Import... under the
/// panel. The single-mode expectations below are those old lists, copied verbatim
/// (SetBotControlsEnabled, SetMatchControlsEnabled, SetTrainingButtonsEnabled,
/// SetClassifyControlsEnabled), so the refactor provably changes nothing for one mode.
/// </summary>
public class ModeGateTests
{
    private static readonly ToolbarAction[] All = Enum.GetValues<ToolbarAction>();

    private static void AssertDisabledExactly(ActiveModes modes, params ToolbarAction[] disabled)
    {
        foreach (var action in All)
            Assert.True(ModeGate.IsEnabled(action, modes) == !disabled.Contains(action),
                $"{action} in {modes}: expected {(disabled.Contains(action) ? "disabled" : "enabled")}");
    }

    [Fact]
    public void AnalysisEnablesEverything() => AssertDisabledExactly(ActiveModes.None);

    [Fact]
    public void BotGameMatchesTheOldBotList()
        => AssertDisabledExactly(ActiveModes.BotGame,
            NewGame, LoadFen, EditPosition, ImportPgn, ExportPgn, SaveToLibrary, OpenLibrary,
            Openings, Analyze, Settings, Training, Tournament, StartMatch, Chess960);

    [Fact]
    public void ChallengeBotGameAlsoBlocksTakeBack()
        => AssertDisabledExactly(ActiveModes.BotGame | ActiveModes.BotChallenge,
            NewGame, LoadFen, EditPosition, ImportPgn, ExportPgn, SaveToLibrary, OpenLibrary,
            Openings, Analyze, Settings, Training, Tournament, StartMatch, Chess960, TakeBack);

    [Fact]
    public void MatchMatchesTheOldMatchList()
        // Old list + StartMatch, which a running match hides anyway (Stop shows instead).
        => AssertDisabledExactly(ActiveModes.MatchRunning,
            NewGame, LoadFen, EditPosition, PlayBot, ImportPgn, ExportPgn, SaveToLibrary,
            OpenLibrary, Openings, Analyze, Settings, Training, Tournament, Chess960, StartMatch);

    [Fact]
    public void TrainingPanelMatchesTheOldTrainingListExceptBrowsing()
        // Browsing moves stays allowed with the panel open (a drill's game is browsed there);
        // blocking it sent the arrow keys to the list, which moved row by row, skipping black.
        => AssertDisabledExactly(ActiveModes.TrainingPanel,
            NewGame, FlipBoard, TakeBack, AutoPlay, PlayBot, EditPosition, Settings,
            LoadFen, ImportPgn, OpenLibrary, Openings, Analyze);

    [Fact]
    public void ATrainingRoundBlocksBrowsing()
        => AssertDisabledExactly(ActiveModes.TrainingGame, Navigate);

    [Fact]
    public void ReviewMatchesTheOldReviewListPlusThe960Browser()
        // Old list + Chess960: the browser loads a new game, which a running review must not
        // have pulled out from under it (the other position-replacing actions were blocked).
        // Analyze stays on: during a review it is the button that stops it.
        => AssertDisabledExactly(ActiveModes.Reviewing,
            NewGame, LoadFen, EditPosition, ImportPgn, ExportPgn, SaveToLibrary, OpenLibrary,
            Openings, Settings, Training, Tournament, PlayBot, StartMatch, Chess960);

    [Fact]
    public void OverlappingModesBlockEverythingTheirPartsBlock()
    {
        var single = new[] { ActiveModes.BotGame, ActiveModes.BotChallenge, ActiveModes.MatchRunning,
                             ActiveModes.TrainingPanel, ActiveModes.Reviewing, ActiveModes.TrainingGame };
        for (int mask = 0; mask < 1 << single.Length; mask++)
        {
            var combo = ActiveModes.None;
            for (int i = 0; i < single.Length; i++) if ((mask & (1 << i)) != 0) combo |= single[i];
            foreach (var action in All)
                Assert.Equal(single.Where(m => (combo & m) != 0).All(m => ModeGate.IsEnabled(action, m)),
                             ModeGate.IsEnabled(action, combo));
        }
    }

    [Fact]
    public void DrillBotGameEndingInsideTrainingKeepsTheTrainingRestrictions()
    {
        // During the drill: bot game (always challenge) inside the open Training panel.
        var during = ActiveModes.BotGame | ActiveModes.BotChallenge | ActiveModes.TrainingPanel;
        // After it ends the panel is still open: the old bot list re-enabled all of these.
        var after = ActiveModes.TrainingPanel;
        foreach (var action in new[] { NewGame, LoadFen, ImportPgn, OpenLibrary, Openings, Settings, Analyze })
        {
            Assert.False(ModeGate.IsEnabled(action, during));
            Assert.False(ModeGate.IsEnabled(action, after));
        }
    }
}
