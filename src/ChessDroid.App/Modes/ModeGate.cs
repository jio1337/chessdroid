namespace ChessDroid.Modes
{
    /// <summary>What is going on right now; several can be active at once (e.g. a drill's bot
    /// game or engine match runs while the Training panel stays open).</summary>
    [Flags]
    internal enum ActiveModes
    {
        None          = 0,
        BotGame       = 1 << 0,
        BotChallenge  = 1 << 1,   // bot game without takebacks / help
        MatchRunning  = 1 << 2,
        TrainingPanel = 1 << 3,
        Reviewing     = 1 << 4,   // game review (move classification) in progress
        TrainingGame  = 1 << 5,   // a puzzle / vision / opening / square round is being played
    }

    /// <summary>The toolbar actions whose availability depends on the mode.</summary>
    internal enum ToolbarAction
    {
        NewGame, FlipBoard, TakeBack, Navigate, AutoPlay, PlayBot, EditPosition,
        LoadFen, ImportPgn, ExportPgn, SaveToLibrary, OpenLibrary, Openings, Analyze,
        Settings, Training, Tournament, Chess960, StartMatch,
    }

    /// <summary>
    /// The one table of which modes block which toolbar actions. An action is available only
    /// if no active mode blocks it. Before this, each mode switched buttons on and off in its
    /// own list, so whichever ran last won: a drill's bot game ending inside the Training
    /// panel re-enabled New Game, Load FEN, Import... under the panel, and a review ending
    /// re-enabled buttons a running mode had disabled.
    /// </summary>
    internal static class ModeGate
    {
        private const ActiveModes Bot = ActiveModes.BotGame;
        private const ActiveModes Match = ActiveModes.MatchRunning;
        private const ActiveModes Training = ActiveModes.TrainingPanel;
        private const ActiveModes Review = ActiveModes.Reviewing;

        /// <summary>The modes in which <paramref name="action"/> is unavailable.</summary>
        internal static ActiveModes BlockedBy(ToolbarAction action) => action switch
        {
            // Replace or edit the game under analysis
            ToolbarAction.NewGame       => Bot | Match | Training | Review,
            ToolbarAction.LoadFen       => Bot | Match | Training | Review,
            ToolbarAction.EditPosition  => Bot | Match | Training | Review,
            ToolbarAction.ImportPgn     => Bot | Match | Training | Review,
            ToolbarAction.OpenLibrary   => Bot | Match | Training | Review,
            ToolbarAction.Openings      => Bot | Match | Training | Review,
            ToolbarAction.Chess960      => Bot | Match | Review,          // closes Training itself
            // Save / export the game while it is still changing
            ToolbarAction.ExportPgn     => Bot | Match | Review,
            ToolbarAction.SaveToLibrary => Bot | Match | Review,
            // Engine use and mode switches
            ToolbarAction.Analyze       => Bot | Match | Training,        // stays on in a review: it stops it
            ToolbarAction.Settings      => Bot | Match | Training | Review,
            ToolbarAction.Training      => Bot | Match | Review,          // the button that closes it stays on
            ToolbarAction.Tournament    => Bot | Match | Review,
            ToolbarAction.PlayBot       => Match | Training | Review,     // stays on in a bot game: it stops it
            ToolbarAction.StartMatch    => Bot | Match | Review,
            // Board controls
            ToolbarAction.TakeBack      => ActiveModes.BotChallenge | Training,   // match: variations only (handler)
            // Browsing moves only waits for a training round, not for the panel itself: a drill's
            // game (Watch engines, Practice vs Bot) is browsed with the panel open.
            ToolbarAction.Navigate      => ActiveModes.TrainingGame,
            ToolbarAction.AutoPlay      => Training,
            ToolbarAction.FlipBoard     => Training,
            _ => ActiveModes.None,
        };

        internal static bool IsEnabled(ToolbarAction action, ActiveModes active)
            => (BlockedBy(action) & active) == 0;
    }
}
