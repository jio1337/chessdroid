using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;
using ChessDroid.Modes.Training;
using ChessDroid.Views;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IDrillHost
    {
        #region Square Training

        private bool _trainingUiVisible;
        // A training round is being played. Setting it refreshes the toolbar (ModeGate).
        private bool _trainingGameActiveValue;
        internal bool _trainingGameActive
        {
            get => _trainingGameActiveValue;
            set { _trainingGameActiveValue = value; ApplyModeGating(); }
        }
        private string? _trainingPreFen;
        // The analysis position when Training opened, if the board was in Chess960 mode
        // (saved in that mode, so its castling rook files survive). Training is standard
        // chess; leaving it back to the analysis board restores both the mode and this
        // position, which otherwise came back with standard castling rules.
        private string? _trainingPre960Fen;
        private bool _trainingPreFlipped;
        // Square training and Board Vision (Modes/Training/SquareController.cs, VisionController.cs).
        internal readonly SquareController _square;
        internal readonly VisionController _vision;

        internal TrainingPanel _trainingPanel = null!;

        // Which training sub-mode (Square/Opening/Puzzle/Vision/Drill) is currently selected.
        internal TrainingSubMode _trainingSubMode = TrainingSubMode.Square;

        // Opening training (Modes/Training/OpeningController.cs).
        internal readonly OpeningController _opening;

        // Training's Drills (Modes/Training/DrillController.cs).
        internal readonly DrillController _drills;

        // Training's Puzzles (Modes/Training/PuzzleController.cs).
        internal readonly PuzzleController _puzzles;


        // ── BtnTraining_Click (replaces the old ShowDialog version) ──────────

        private void BtnTraining_Click(object? sender, EventArgs e)
        {
            if (_trainingUiVisible)
            {
                if (_puzzles.HasTrainingResults)
                    _puzzles.ShowTrainingResults();
                // During a round, or on its results: back to Training's menu (it used to close
                // Training). From the menu, Training closes. The drills' bot and engine games
                // keep their own way out (StopTraining).
                else if (!_trainingPanel._pnlTrainingStart!.Visible && !DrillWatchActive && !DrillBotActive)
                    TrainingShowStartPanel();
                else
                    StopTraining();
            }
            else
            {
                // Mutually exclusive with Match panel
                if (_matchPanelActive)
                {
                    _matchPanelActive = false;
                    grpEngineMatch.Visible = false;
                    HighlightButton(btnMatch, false);
                }
                StartTrainingUI();
            }
        }

        private void StartTrainingUI()
        {
            // Saved first: filling the drill list below can put a drill on the board.
            _trainingPre960Fen = _chess960Active ? boardControl.GetFEN() : null;

            _puzzles.UseFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Puzzles"));

            _drills.UseFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Drills"));

            _analysis.Cancel();
            lblStatus.Text = "";

            // Analysis-mode arrows (engine best-move / book moves) belong to Analysis mode's
            // display, not Training's — without this, arrows from whatever was on the board
            // before Training opened stayed visible the whole time the panel was open (e.g.
            // browsing Drills chapters), since TriggerAutoAnalysis's own new suppression below
            // only stops FUTURE analysis from drawing MORE arrows, not the ones already drawn.
            _analysis.ClearArrows();

            // Training is standard chess (puzzles, openings, drills expect e1g1 castling);
            // in Chess960 mode the board would send king-takes-rook (e1h1) instead.
            SetChess960Mode(false);

            _trainingUiVisible = true;
            analysisOutput.Visible = false;
            grpEngineMatch.Visible = false;
            lblAnalysis.Visible = false;
            evalBar.Visible = false;
            if (_evalGraph != null) _evalGraph.Visible = false;
            _trainingPanel!.Visible = true;
            _trainingPanel.BringToFront();
            boardControl.InteractionEnabled = false;
            TrainingShowStartPanel();

            btnTraining.Text = "⏹";
            toolTip.SetToolTip(btnTraining, "Stop Training");
            ApplyModeGating();
        }

        /// <param name="backToAnalysisPosition">False when the caller loads a different
        /// (standard) position straight after, e.g. a puzzle's Analyze button or a drill:
        /// the pre-Training Chess960 position and mode are then not brought back.</param>
        internal void StopTraining(bool backToAnalysisPosition = true)
        {
            // Drill Watch Engines runs via the match controller independently of the training
            // timers below — stopping it here (same path as the "Stop Watch" button and
            // TrainingStartRound's guard) is required or the engines keep playing after
            // the training panel closes. MatchService_OnMatchEnded does the rest of the
            // cleanup (DrillWatchActive, matchRunning) once the match actually stops.
            if (DrillWatchActive) { StopEngineMatch(); return; }

            // Drill vs Bot deliberately keeps the training panel visible while the bot game
            // is live (see DrillController.PracticeAsync's "no StopTraining — we keep the training panel
            // visible" comment). Letting StopTraining run anyway — reachable via BtnMatch_Click
            // or BtnTraining_Click, both of which call it whenever _trainingUiVisible is true —
            // would hide the drill UI and re-enable every button the drill just
            // locked (New Game, mode switchers, etc.) while the bot engine keeps playing
            // underneath, unseen. Block instead; StopBotMode() (the drill's own Stop Practice
            // button, or the general bot toggle) is the only way out of a running drill.
            if (DrillBotActive) { lblStatus.Text = "Stop the drill first"; return; }

            _square.Halt();
            _opening.Halt();
            _puzzles.Halt(hideFinishedButtons: true);
            _vision.Halt();
            if (_trainingPanel._btnVisionNext    != null) _trainingPanel._btnVisionNext.Visible    = false;
            if (_trainingPanel._pnlVisionGame != null) _trainingPanel._pnlVisionGame.Visible = false;
            boardControl.MonochromeMode  = config?.MonochromeBoard == true;
            boardControl.HideCoordinates = config?.ShowCoordinates == false;   // the user's setting (was always shown)
            bool showStrips = config?.ShowMaterialStrips != false;
            _materialTop.Visible    = showStrips;
            _materialBottom.Visible = showStrips;

            if (_trainingGameActive)
            {
                boardControl.ClearTrainingHighlight();
                boardControl.TrainingMode = false;
                RestoreBoardAfterTraining();
            }

            string? pre960 = _trainingPre960Fen;
            _trainingPre960Fen = null;
            if (pre960 != null && backToAnalysisPosition)
            {
                SetChess960Mode(true);
                boardControl.LoadFEN(pre960);
            }

            _trainingUiVisible = false;
            _trainingPanel!.Visible = false;
            _trainingPanel.SendToBack();
            analysisOutput.Visible = true;
            grpEngineMatch.Visible = _matchPanelActive;
            lblAnalysis.Visible = true;
            evalBar.Visible = config?.ShowEvalBar != false;
            if (_evalGraph != null) _evalGraph.Visible = config?.ShowEvalGraph ?? true;

            boardControl.InteractionEnabled = true;
            btnTraining.Text = "♟";
            toolTip.SetToolTip(btnTraining, "Training");
            ApplyModeGating();
            SetModeSwitchersEnabled(true);

            _ = TriggerAutoAnalysis();
        }

        /// <summary>
        /// Thin IModeController wrapper around StopTraining — see Modes/IModeController.cs.
        /// <see cref="Enter"/> is purely additive bookkeeping, same spirit as BotModeController's
        /// non-interface Enter: Training has 6 separate places that start "a game/drill is
        /// active" (TrainingStartRound dispatches Square/Opening/Vision/Puzzle; Drill vs Bot and
        /// Drill Watch Engines are started independently, bypassing TrainingStartRound
        /// entirely). This records which one, so CurrentModeController's type now tells you
        /// training is active at all 6 of those entry points, not just the first 4 — nothing
        /// reads ActiveSubMode today, so this changes no existing control flow.
        /// </summary>
        private sealed class TrainingModeController : Modes.IModeController
        {
            private readonly AnalysisBoardForm _form;
            public TrainingSubMode? ActiveSubMode { get; private set; }
            public TrainingModeController(AnalysisBoardForm form) => _form = form;
            public void Enter(TrainingSubMode subMode) => ActiveSubMode = subMode;
            public void ExitMode() => _form.StopTraining();
        }

        private void RestoreBoardAfterTraining()
        {
            // Square's Challenge hides the coordinates and Board Vision the material strips
            // too; the analysis board comes back as the user set it up (it used to stay
            // without them until Training closed).
            boardControl.HideCoordinates = config?.ShowCoordinates == false;
            bool showStrips = config?.ShowMaterialStrips != false;
            _materialTop.Visible    = showStrips;
            _materialBottom.Visible = showStrips;
            boardControl.IsFlipped = _trainingPreFlipped;
            if (_trainingPreFen != null) boardControl.LoadFEN(_trainingPreFen);
            _trainingPreFen     = null;
            _trainingGameActive = false;
            if (CurrentModeController is TrainingModeController) CurrentModeController = null;
        }

        private void SetModeSwitchersEnabled(bool enabled)
        {
            if (_trainingPanel._btnSqMode     != null) _trainingPanel._btnSqMode.Enabled     = enabled;
            if (_trainingPanel._btnOpMode     != null) _trainingPanel._btnOpMode.Enabled     = enabled;
            if (_trainingPanel._btnPuzzleMode != null) _trainingPanel._btnPuzzleMode.Enabled = enabled;
            if (_trainingPanel._btnVisionMode != null) _trainingPanel._btnVisionMode.Enabled = enabled;
            if (_trainingPanel._btnDrillMode  != null) _trainingPanel._btnDrillMode.Enabled  = enabled;
        }

        internal void TrainingShowStartPanel()
        {
            _square.Halt();
            _vision.Halt();
            _opening.Halt();
            _puzzles.Halt(hideFinishedButtons: false);
            if (_trainingPanel._pnlVisionGame != null) _trainingPanel._pnlVisionGame.Visible = false;

            if (_trainingGameActive)
            {
                boardControl.ClearTrainingHighlight();
                boardControl.TrainingMode = false;
                boardControl.MonochromeMode = false;
                RestoreBoardAfterTraining();
            }

            SetModeSwitchersEnabled(true);

            if (_trainingPanel._lblOpGameStatus != null) _trainingPanel._lblOpGameStatus.Visible = false;
            if (_trainingPanel._lblTrainingTimer != null) _trainingPanel._lblTrainingTimer.Visible = true;

            _trainingPanel._pnlTrainingStart!.Visible = true;
            _trainingPanel._pnlTrainingGame!.Visible = false;
            _trainingPanel._pnlPuzzleGame!.Visible = false;
            _trainingPanel._pnlVisionGame!.Visible = false;
            _trainingPanel._pnlTrainingResult!.Visible = false;
            boardControl.InteractionEnabled = false;

            // Its "Best:" line shows the best the round may just have set (it was only
            // refreshed on switching mode or options, so "Try Again" showed the old one).
            if (_trainingSubMode == TrainingSubMode.Square)      _square.UpdatePBLabel();
            else if (_trainingSubMode == TrainingSubMode.Vision) _vision.UpdatePBLabel();
            else if (_trainingSubMode == TrainingSubMode.Puzzle) _puzzles.SetSubMode(_puzzles.SubMode);
        }

        internal void TrainingStartRound()
        {
            boardControl.InteractionEnabled = true;
            if (DrillWatchActive) { StopEngineMatch(); return; }
            var trainingController = new TrainingModeController(this);
            trainingController.Enter(_trainingSubMode);
            CurrentModeController = trainingController;
            if (_trainingSubMode == TrainingSubMode.Opening) { _opening.Start();  return; }
            if (_trainingSubMode == TrainingSubMode.Vision)  { _vision.Start();   return; }
            if (_trainingSubMode == TrainingSubMode.Puzzle)
            {
                _puzzles.Start(); return;
            }
            if (_trainingSubMode == TrainingSubMode.Drill) { _drills.Start(); return; }

            _square.Start();
        }

        internal void SetTrainingMode(TrainingSubMode mode)
        {
            _trainingSubMode = mode;
            if (_trainingPanel._lblTrainingTitle != null)
                _trainingPanel._lblTrainingTitle.Text = mode switch
                {
                    TrainingSubMode.Opening => "Opening Training",
                    TrainingSubMode.Puzzle  => "Puzzle Training",
                    TrainingSubMode.Vision  => "Board Vision",
                    TrainingSubMode.Drill   => "Drills",
                    _                       => "Square Training"
                };
            if (_trainingPanel._pnlSquareSettings  != null) _trainingPanel._pnlSquareSettings.Visible  = mode == TrainingSubMode.Square;
            if (_trainingPanel._pnlOpeningSettings != null) _trainingPanel._pnlOpeningSettings.Visible = mode == TrainingSubMode.Opening;
            if (_trainingPanel._pnlPuzzleSettings  != null) _trainingPanel._pnlPuzzleSettings.Visible  = mode == TrainingSubMode.Puzzle;
            if (_trainingPanel._pnlVisionSettings  != null) _trainingPanel._pnlVisionSettings.Visible  = mode == TrainingSubMode.Vision;
            if (_trainingPanel._pnlDrillSettings   != null) _trainingPanel._pnlDrillSettings.Visible   = mode == TrainingSubMode.Drill;
            HighlightButton(_trainingPanel._btnSqMode,     mode == TrainingSubMode.Square);
            HighlightButton(_trainingPanel._btnOpMode,     mode == TrainingSubMode.Opening);
            HighlightButton(_trainingPanel._btnPuzzleMode, mode == TrainingSubMode.Puzzle);
            HighlightButton(_trainingPanel._btnVisionMode, mode == TrainingSubMode.Vision);
            HighlightButton(_trainingPanel._btnDrillMode,  mode == TrainingSubMode.Drill);
            if (_trainingPanel._btnTrainingStart != null)
                _trainingPanel._btnTrainingStart.Text = mode == TrainingSubMode.Drill ? "Load position" : "Start";
            if (mode == TrainingSubMode.Square) _square.UpdatePBLabel();
            if (mode == TrainingSubMode.Puzzle) _puzzles.SetSubMode(_puzzles.SubMode);
            if (mode == TrainingSubMode.Vision) _vision.UpdatePBLabel();
            // Re-measure description height now that the panel has its real width
            if (mode == TrainingSubMode.Drill && IsHandleCreated)
                BeginInvoke(() => _drills.RefreshDescription());
        }

        // ── Puzzle Training ────────────────────────────────────────────────────

        // ── Training helpers ───────────────────────────────────────────────────

        private void ScheduleInvoke(int delayMs, Action action)
        {
            Task.Delay(delayMs).ContinueWith(_ => { if (!IsDisposed) Invoke(action); });
        }

        private void HighlightButton(Button? btn, bool active)
        {
            if (btn == null) return;
            var scheme = ThemeService.GetColorScheme(config?.Theme ?? "Dark");
            btn.BackColor = active ? scheme.TextColor : scheme.ButtonBackColor;
            btn.ForeColor = active ? scheme.FormBackColor : scheme.ButtonForeColor;
        }

        private static void SetText(Label? lbl, string text)  { if (lbl != null) lbl.Text = text; }

        private void ShowTrainingHint(string uci, Button? hintButton, Action? onExpire = null)
        {
            if (hintButton != null) hintButton.Enabled = false;
            var (fromRow, fromCol, _, _) = AnalysisController.UciToSquares(uci);
            boardControl.SetTrainingHighlight(fromRow, fromCol, TrainingColors.Hint);
            Task.Delay(1500).ContinueWith(_ =>
            {
                if (!IsDisposed) Invoke(() =>
                {
                    boardControl.ClearTrainingHighlight();
                    onExpire?.Invoke();
                });
            });
        }

        // ── What Training's controllers use of the window ─────────────────────
        AppConfig? ITrainingHost.Config => config;
        ChessBoardControl ITrainingHost.Board => boardControl;
        TrainingPanel ITrainingHost.Panel => _trainingPanel;
        bool ITrainingHost.IsShown(TrainingSubMode mode) => _trainingUiVisible && _trainingSubMode == mode;
        bool ITrainingHost.RoundActive => _trainingGameActive;
        void ITrainingHost.RunNow(Action action) { if (!IsDisposed) Invoke(action); }
        void ITrainingHost.CancelAnalysis() => _analysis.Cancel();
        void ITrainingHost.AnalyzeBoard() => _ = TriggerAutoAnalysis();
        void ITrainingHost.HideMaterialStrips()
        {
            _materialTop.Visible    = false;
            _materialBottom.Visible = false;
        }
        void ITrainingHost.SetStatus(string text) => lblStatus.Text = text;
        void ITrainingHost.SetNavigating(bool on) => isNavigating = on;
        bool ITrainingHost.IsNavigating => isNavigating;
        IWin32Window ITrainingHost.Window => this;
        void ITrainingHost.PlayMoveSound(bool isCapture, string san) => PlayMoveSound(isCapture, san);
        string ITrainingHost.ToSan(string uciMove, string fenBefore) => ConvertUciToSan(uciMove, fenBefore);
        void ITrainingHost.After(int delayMs, Action action) => ScheduleInvoke(delayMs, action);
        void ITrainingHost.Post(Action action) => BeginInvoke(action);
        void ITrainingHost.BeginRound()
        {
            _trainingPreFen     = boardControl.GetFEN();
            _trainingPreFlipped = boardControl.IsFlipped;
            _trainingGameActive = true;
            SetModeSwitchersEnabled(false);
        }
        void ITrainingHost.RestoreBoard() => RestoreBoardAfterTraining();
        void ITrainingHost.RestoreBoardKeepMode()
        {
            boardControl.IsFlipped = _trainingPreFlipped;
            if (_trainingPreFen != null) boardControl.LoadFEN(_trainingPreFen);
            _trainingPreFen    = null;
            _trainingGameActive = false;
        }
        void ITrainingHost.ShowHint(string uci, Button? button, Action? onExpire) => ShowTrainingHint(uci, button, onExpire);
        void ITrainingHost.Highlight(Button? button, bool active) => HighlightButton(button, active);

        // ── IDrillHost ──
        bool IDrillHost.DrillsSelected => _trainingSubMode == TrainingSubMode.Drill;
        bool IDrillHost.BotActive => BotActive;
        void IDrillHost.StopBot() => StopBotMode();
        bool IDrillHost.MatchIdle(string message) => RequireMatchNotRunning(message);
        bool IDrillHost.BotIdle(string message) => RequireBotModeNotActive(message);
        BotSettings? IDrillHost.AskBotSettings() => AskBotSettings(drillMode: true);
        void IDrillHost.WarnEloUnsupported(string engineName) => WarnEloUnsupported(engineName);
        void IDrillHost.LeaveTraining() => StopTraining(backToAnalysisPosition: false);

        void IDrillHost.ShowPosition(string fen)
        {
            boardControl.LoadFEN(fen);
            moveTree.Clear(fen);
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();
        }

        BotSession IDrillHost.PreparePractice(string fen, BotSettings settings)
        {
            // Board setup (no StopTraining — we keep the training panel visible)
            CancelClassification();
            _analysis.ClearArrows();
            boardControl.LoadFEN(fen);
            moveTree.Clear(fen);
            var bot = new BotSession(this, config!, settings, isDrill: true);
            bot.Begin(fen);
            moveListBox.ClearMoves();
            _analysis.Cache.Clear();
            _analysis.Review = null;
            _analysis.ReviewLookup = null;
            consoleFormatter?.SetActiveClassification(null);
            analysisOutput.Clear();
            evalBar?.Reset();
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();
            return bot;
        }

        void IDrillHost.BeginPractice(BotSession bot)
        {
            _bot = bot;
            var drillBotController = new TrainingModeController(this);
            drillBotController.Enter(TrainingSubMode.Drill);
            CurrentModeController = drillBotController;
            btnPlayBot.Text = "⏹";
            toolTip.SetToolTip(btnPlayBot, "Stop Bot");
            boardControl.InteractionEnabled = true;
            ApplyModeGating();

            // Always challenge mode for drills — no eval bar, no engine lines, no hints
            ApplyChallengeMode();
        }

        void IDrillHost.BeginWatch()
        {
            _match.BeginWatch();
            var drillWatchController = new TrainingModeController(this);
            drillWatchController.Enter(TrainingSubMode.Drill);
            CurrentModeController = drillWatchController;
        }

        void IDrillHost.PrepareWatch(string fen)
        {
            boardControl.LoadFEN(fen);
            moveTree.Clear(fen);
            moveListBox.ClearMoves();
            _analysis.Cache.Clear();
            analysisOutput.Clear();
            evalBar?.Reset();
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();
        }

        Task IDrillHost.StartWatchAsync(string name, string fen, string whiteEngine, string blackEngine)
            => _match.StartWatchAsync(name, fen, whiteEngine, blackEngine);

        internal void ApplyTrainingTheme()
        {
            if (_trainingPanel == null) return;
            Theming.Apply(_trainingPanel, ThemeService.GetColorScheme(config?.Theme ?? "Dark"));
            // Re-apply mode + sub-mode + rush time button highlights with current theme
            SetTrainingMode(_trainingSubMode);
            _puzzles.RefreshHighlights();
            _vision.RefreshHighlights();
        }

        #endregion
    }
}
