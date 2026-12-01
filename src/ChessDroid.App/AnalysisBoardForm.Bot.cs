using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IBotHost
    {
        #region Bot Mode

        // The game against the bot (Modes/BotSession.cs); null when none is being played.
        private BotSession? _bot;
        private bool BotActive => _bot != null;
        // A drill's Practice vs Bot is running (it keeps the Training panel open).
        private bool DrillBotActive => _bot?.IsDrill == true;

        private async void BtnPlayBot_Click(object? sender, EventArgs e)
        {
            if (BotActive) { StopBotMode(); return; }
            if (!RequireMatchNotRunning("Stop the engine match first")) return;
            if (string.IsNullOrEmpty(config?.SelectedEngine))
            {
                lblStatus.Text = "No engine configured — click ⚙ to set up";
                return;
            }

            var settings = AskBotSettings();
            if (settings == null) return;

            var controller = new BotModeController(this);
            CurrentModeController = controller;
            await controller.Enter(settings, resetBoard: true);
        }

        /// <summary>The Play vs Bot dialog; null when cancelled.</summary>
        private BotSettings? AskBotSettings(IWin32Window? owner = null, bool drillMode = false)
        {
            string[] availableEngines = Directory.Exists(config.GetEnginesPath())
                ? Directory.GetFiles(config.GetEnginesPath(), "*.exe").Select(Path.GetFileName).Where(f => f != null).Cast<string>().ToArray()
                : Array.Empty<string>();
            using var dialog = new BotSettingsDialog(ThemeService.IsDarkTheme(config?.Theme),
                availableEngines, config?.EngineProfiles ?? new(), config?.SelectedEngine ?? "", drillMode);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Settings : null;
        }

        // Called by BtnPlayBot_Click (resetBoard=true) and Chess960 browser (resetBoard=false).
        internal async Task StartBotEngineAsync(BotSettings settings, bool resetBoard)
        {
            CancelClassification();
            autoAnalysisCts?.Cancel();

            var bot = new BotSession(this, config!, settings, isDrill: false);
            _bot = bot;
            if (CurrentModeController is not BotModeController) CurrentModeController = new BotModeController(this);
            ApplyModeGating();
            boardControl.ClearEngineArrows();
            boardControl.ClearBookArrows();
            _bookArrowsActive = false;

            if (resetBoard)
            {
                // Chess960: a new bot game starts from this game's 960 position, not standard chess.
                string startFen = GameStartFen();
                boardControl.LoadFEN(startFen);
                ResetPositionState(startFen);
                _currentClassification = null;
                _classificationLookup = null;
                consoleFormatter?.SetActiveClassification(null);
            }

            bot.Begin(boardControl.GetFEN());

            bool userPlaysBlack = settings.BotPlaysWhite;
            if (userPlaysBlack != boardControl.IsFlipped)
                boardControl.FlipBoard();

            lblStatus.Text = "Starting bot engine...";
            var (error, eloUnsupported) = await bot.StartEngineAsync(_chess960Active);
            if (error != null)
            {
                lblStatus.Text = error;
                _bot = null;
                ApplyModeGating();
                return;
            }
            if (eloUnsupported != null) WarnEloUnsupported(eloUnsupported);

            btnPlayBot.Text = "⏹";
            toolTip.SetToolTip(btnPlayBot, "Stop Bot");
            boardControl.InteractionEnabled = true;

            if (settings.ChallengeMode) ApplyChallengeMode();

            string diffLabel  = bot.DifficultyLabel();
            string colorLabel = userPlaysBlack ? "Black" : "White";
            string typeLabel  = settings.ChallengeMode ? "Challenge" : "Friendly";
            analysisOutput.AppendText($"Bot Mode: You play {colorLabel}\n");
            analysisOutput.AppendText($"Difficulty: {diffLabel}  |  {typeLabel}\n\n");
            lblStatus.Text = $"Bot mode — {diffLabel}";

            if (settings.BotPlaysWhite)
                bot.RequestBotMove();
            else
                _ = TriggerAutoAnalysis();
        }

        private static void WarnEloUnsupported(string engineName)
            => MessageBox.Show(
                $"{engineName} doesn't support Elo targeting (UCI_LimitStrength).\n" +
                "The engine will play at full strength regardless of the Elo setting.",
                "Elo Targeting Not Supported",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);

        // ── IBotHost: how the bot game shows on this window ─────────────────
        string IBotHost.Fen => boardControl.GetFEN();
        void IBotHost.SetStatus(string text) => lblStatus.Text = text;
        void IBotHost.SetBoardInteraction(bool enabled) => boardControl.InteractionEnabled = enabled;
        void IBotHost.BotMoved() => _ = TriggerAutoAnalysis();

        void IBotHost.PlayBotMove(string uciMove, string? eval)
        {
            isNavigating = true;
            try
            {
                string fenBeforeMove = moveTree.CurrentNode.FEN;
                boardControl.MakeMove(uciMove);
                string san = ConvertUciToSan(uciMove, fenBeforeMove);
                if (config?.ShowAnimations == true)
                    boardControl.StartAnimation(uciMove);
                PlayMoveSound(san.Contains('x'), san);
                moveTree.AddMove(uciMove, san, boardControl.GetFEN());

                UpdateMoveList();
                UpdateFenDisplay();
                UpdateTurnLabel();

                if (!string.IsNullOrEmpty(eval))
                    UpdateEvalBar(eval);
            }
            finally
            {
                isNavigating = false;
            }
        }

        void IBotHost.BotGameOver(string result, bool checkmate)
        {
            bool drill = DrillBotActive;
            _bot = null;

            analysisOutput.AppendText($"\n{result}\n");
            if (checkmate) boardControl.TriggerParticles();
            PlayGameEndSound();
            boardControl.InteractionEnabled = false;
            btnPlayBot.Text = "♞";
            toolTip.SetToolTip(btnPlayBot, "Play vs Bot");
            ApplyModeGating();

            if (drill)
                FinishDrillPractice();
            else
                RestoreChallengeSnapshot();
            lblStatus.Text = result;
        }

        /// <summary>
        /// IModeController wrapper for Bot mode — the one mode with an achievable clean
        /// Enter/Exit pair (see Modes/IModeController.cs for why Match/Training don't get
        /// one). Enter isn't on the shared interface since it needs the already-resolved
        /// BotSettingsDialog result as a parameter, which Match/Training can't supply
        /// uniformly; it lives here as a Bot-specific method instead.
        /// </summary>
        private sealed class BotModeController : Modes.IModeController
        {
            private readonly AnalysisBoardForm _form;
            public BotModeController(AnalysisBoardForm form) => _form = form;
            public Task Enter(BotSettings settings, bool resetBoard) => _form.StartBotEngineAsync(settings, resetBoard);
            public void ExitMode() => _form.StopBotMode();
        }

        private void StopBotMode()
        {
            bool drill = DrillBotActive;
            _bot?.Stop();
            _bot = null;
            if (CurrentModeController is BotModeController) CurrentModeController = null;

            btnPlayBot.Text = "♞";
            toolTip.SetToolTip(btnPlayBot, "Play vs Bot");
            ApplyModeGating();
            boardControl.InteractionEnabled = true;

            if (drill)
            {
                FinishDrillPractice();
                lblStatus.Text = "Drill stopped";
            }
            else
            {
                RestoreChallengeSnapshot();
            }
        }

        /// <summary>A drill's Practice vs Bot has ended or been stopped: back to the drill panel.</summary>
        private void FinishDrillPractice()
        {
            RestoreChallengeSnapshot(triggerAnalysis: false);
            SetDrillControlsEnabled(true);
            if (_trainingPanel._btnDrillVsBot != null) _trainingPanel._btnDrillVsBot.Text = "⚔ Practice vs Bot";
            if (CurrentModeController is TrainingModeController) CurrentModeController = null;
        }

        private void RestoreChallengeSnapshot(bool triggerAnalysis = true)
        {
            if (_challengeSnapshot == null) return;
            config?.CopyFrom(_challengeSnapshot);
            _challengeSnapshot = null;
            ApplyTheme();
            ApplyConsoleFont();
            LeftPanel_Resize(leftPanel, EventArgs.Empty);
            evalBar?.Reset();
            if (triggerAnalysis)
            {
                lblStatus.Text = "Bot mode stopped — analysis restored";
                _ = TriggerAutoAnalysis();
            }
        }

        private void ApplyChallengeMode()
        {
            if (config == null) return;
            _challengeSnapshot = new AppConfig();
            _challengeSnapshot.CopyFrom(config);

            config.ShowBestLine = false;
            config.ShowSecondLine = false;
            config.ShowThirdLine = false;
            config.ShowEngineArrows = false;
            config.ShowEvalBar = false;
            LeftPanel_Resize(leftPanel, EventArgs.Empty);
            config.ShowTacticalAnalysis = false;
            config.ShowPositionalAnalysis = false;
            config.ShowEndgameAnalysis = false;
            config.ShowOpeningPrinciples = false;
            config.ShowThreats = false;
            config.ShowWDL = false;
            config.PlayStyleEnabled = false;
            config.ShowOpeningName = false;
            config.ShowMoveQuality = false;
            config.ContinuousAnalysis = false;
            config.ShowBookMoves = false;

            boardControl.ClearEngineArrows();
            evalBar?.Reset();
            analysisOutput.Clear();
        }

        #endregion
    }
}
