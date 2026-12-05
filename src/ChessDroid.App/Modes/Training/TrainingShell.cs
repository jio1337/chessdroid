using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>What Training's shell needs from the window, beyond what its modes need.</summary>
    internal interface ITrainingShellHost : ITrainingHost
    {
        bool Chess960 { get; }
        void SetChess960Mode(bool on);
        void ClearArrows();
        /// <summary>
        /// The analysis side shown (console, its label, the eval bar and graph as set, the
        /// Match panel if open) or hidden for Training's panel.
        /// </summary>
        void ShowAnalysisSide(bool show);
        /// <summary>The Training button as Stop (open) or Training (closed).</summary>
        void ShowTrainingButton(bool open);
        /// <summary>Closes the Match panel, if open (they take turns).</summary>
        void CloseMatchPanel();
        /// <summary>The material strips as the user set them.</summary>
        void ShowMaterialStripsAsSet();
        void ApplyModeGating();
        bool DrillWatchActive { get; }
        bool DrillBotActive { get; }
        /// <summary>Stops Drill Watch Engines' match (its end brings the drill back).</summary>
        void StopWatch();
        /// <summary>The window can run posted work (its handle exists).</summary>
        bool CanPost { get; }
    }

    /// <summary>
    /// Training's shell: opening and closing it, which sub-mode is chosen, starting a round
    /// and getting the board back after it. The sub-modes are their own controllers.
    /// </summary>
    internal sealed class TrainingShell
    {
        private readonly ITrainingShellHost host;
        private readonly SquareController _square;
        private readonly VisionController _vision;
        private readonly OpeningController _opening;
        private readonly PuzzleController _puzzles;
        private readonly DrillController _drills;

        /// <summary>Training's panel is open.</summary>
        public bool IsOpen { get; private set; }

        private bool _roundActive;
        /// <summary>A training round is being played. Setting it refreshes the toolbar (ModeGate).</summary>
        public bool RoundActive
        {
            get => _roundActive;
            private set { _roundActive = value; host.ApplyModeGating(); }
        }

        /// <summary>Which sub-mode (Square/Opening/Puzzle/Vision/Drill) is chosen.</summary>
        public TrainingSubMode SubMode { get; private set; } = TrainingSubMode.Square;

        // The board before a round (put back after it).
        private string? _preFen;
        private bool _preFlipped;
        // The analysis position when Training opened, if the board was in Chess960 mode
        // (saved in that mode, so its castling rook files survive). Training is standard
        // chess; leaving it back to the analysis board restores both the mode and this
        // position, which otherwise came back with standard castling rules.
        private string? _pre960Fen;

        public TrainingShell(ITrainingShellHost host, SquareController square, VisionController vision,
            OpeningController opening, PuzzleController puzzles, DrillController drills)
        {
            this.host = host;
            _square = square;
            _vision = vision;
            _opening = opening;
            _puzzles = puzzles;
            _drills = drills;
        }

        private TrainingPanel Panel => host.Panel;

        /// <summary>The Training button: opens Training, or from inside it goes back or closes.</summary>
        public void Toggle()
        {
            if (IsOpen)
            {
                if (_puzzles.HasTrainingResults)
                    _puzzles.ShowTrainingResults();
                // During a round, or on its results: back to Training's menu (it used to close
                // Training). From the menu, Training closes. The drills' bot and engine games
                // keep their own way out (Stop).
                else if (!Panel._pnlTrainingStart!.Visible && !host.DrillWatchActive && !host.DrillBotActive)
                    ShowStartPanel();
                else
                    Stop();
            }
            else
            {
                // Mutually exclusive with Match panel
                host.CloseMatchPanel();
                Open();
            }
        }

        private void Open()
        {
            var board = host.Board;
            // Saved first: filling the drill list below can put a drill on the board.
            _pre960Fen = host.Chess960 ? board.GetFEN() : null;

            _puzzles.UseFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Puzzles"));

            _drills.UseFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Drills"));

            host.CancelAnalysis();
            host.SetStatus("");

            // Analysis-mode arrows (engine best-move / book moves) belong to Analysis mode's
            // display, not Training's — without this, arrows from whatever was on the board
            // before Training opened stayed visible the whole time the panel was open (e.g.
            // browsing Drills chapters), since TriggerAutoAnalysis's own new suppression below
            // only stops FUTURE analysis from drawing MORE arrows, not the ones already drawn.
            host.ClearArrows();

            // Training is standard chess (puzzles, openings, drills expect e1g1 castling);
            // in Chess960 mode the board would send king-takes-rook (e1h1) instead.
            host.SetChess960Mode(false);

            IsOpen = true;
            host.ShowAnalysisSide(false);
            Panel.Visible = true;
            Panel.BringToFront();
            board.InteractionEnabled = false;
            ShowStartPanel();

            host.ShowTrainingButton(open: true);
            host.ApplyModeGating();
        }

        /// <param name="backToAnalysisPosition">False when the caller loads a different
        /// (standard) position straight after, e.g. a puzzle's Analyze button or a drill:
        /// the pre-Training Chess960 position and mode are then not brought back.</param>
        public void Stop(bool backToAnalysisPosition = true)
        {
            // Drill Watch Engines runs via the match controller independently of the training
            // timers below — stopping it here (same path as the "Stop Watch" button and
            // StartRound's guard) is required or the engines keep playing after the training
            // panel closes. The match's end does the rest of the cleanup (DrillWatchActive,
            // matchRunning) once the match actually stops.
            if (host.DrillWatchActive) { host.StopWatch(); return; }

            // Drill vs Bot deliberately keeps the training panel visible while the bot game
            // is live (see IDrillHost.PreparePractice: the training panel stays visible). Letting Stop run anyway — reachable via the Match button
            // or the Training button, both of which call it whenever Training is open —
            // would hide the drill UI and re-enable every button the drill just
            // locked (New Game, mode switchers, etc.) while the bot engine keeps playing
            // underneath, unseen. Block instead; StopBotMode() (the drill's own Stop Practice
            // button, or the general bot toggle) is the only way out of a running drill.
            if (host.DrillBotActive) { host.SetStatus("Stop the drill first"); return; }

            var board = host.Board;
            var config = host.Config;
            _square.Halt();
            _opening.Halt();
            _puzzles.Halt(hideFinishedButtons: true);
            _vision.Halt();
            if (Panel._btnVisionNext    != null) Panel._btnVisionNext.Visible    = false;
            if (Panel._pnlVisionGame != null) Panel._pnlVisionGame.Visible = false;
            board.MonochromeMode  = config?.MonochromeBoard == true;
            board.HideCoordinates = config?.ShowCoordinates == false;   // the user's setting (was always shown)
            host.ShowMaterialStripsAsSet();

            if (RoundActive)
            {
                board.ClearTrainingHighlight();
                board.TrainingMode = false;
                RestoreBoard();
            }

            string? pre960 = _pre960Fen;
            _pre960Fen = null;
            if (pre960 != null && backToAnalysisPosition)
            {
                host.SetChess960Mode(true);
                board.LoadFEN(pre960);
            }

            IsOpen = false;
            Panel.Visible = false;
            Panel.SendToBack();
            host.ShowAnalysisSide(true);

            board.InteractionEnabled = true;
            host.ShowTrainingButton(open: false);
            host.ApplyModeGating();
            SetSwitchersEnabled(true);

            host.AnalyzeBoard();
        }

        /// <summary>After a round: the board as it was before it, as the user set it up.</summary>
        public void RestoreBoard()
        {
            var board = host.Board;
            // Square's Challenge hides the coordinates and Board Vision the material strips
            // too; the analysis board comes back as the user set it up (it used to stay
            // without them until Training closed).
            board.HideCoordinates = host.Config?.ShowCoordinates == false;
            host.ShowMaterialStripsAsSet();
            board.IsFlipped = _preFlipped;
            if (_preFen != null) board.LoadFEN(_preFen);
            _preFen     = null;
            RoundActive = false;
        }

        /// <summary>A round starts: the board is kept to come back to, the mode buttons wait.</summary>
        public void BeginRound()
        {
            var board = host.Board;
            _preFen     = board.GetFEN();
            _preFlipped = board.IsFlipped;
            RoundActive = true;
            SetSwitchersEnabled(false);
        }

        /// <summary>The board before the round back, the board's mode left as it is.</summary>
        public void RestoreBoardKeepMode()
        {
            var board = host.Board;
            board.IsFlipped = _preFlipped;
            if (_preFen != null) board.LoadFEN(_preFen);
            _preFen     = null;
            RoundActive = false;
        }

        private void SetSwitchersEnabled(bool enabled)
        {
            if (Panel._btnSqMode     != null) Panel._btnSqMode.Enabled     = enabled;
            if (Panel._btnOpMode     != null) Panel._btnOpMode.Enabled     = enabled;
            if (Panel._btnPuzzleMode != null) Panel._btnPuzzleMode.Enabled = enabled;
            if (Panel._btnVisionMode != null) Panel._btnVisionMode.Enabled = enabled;
            if (Panel._btnDrillMode  != null) Panel._btnDrillMode.Enabled  = enabled;
        }

        /// <summary>Training's menu (a round in progress is left).</summary>
        public void ShowStartPanel()
        {
            _square.Halt();
            _vision.Halt();
            _opening.Halt();
            _puzzles.Halt(hideFinishedButtons: false);
            if (Panel._pnlVisionGame != null) Panel._pnlVisionGame.Visible = false;

            var board = host.Board;
            if (RoundActive)
            {
                board.ClearTrainingHighlight();
                board.TrainingMode = false;
                board.MonochromeMode = false;
                RestoreBoard();
            }

            SetSwitchersEnabled(true);

            if (Panel._lblOpGameStatus != null) Panel._lblOpGameStatus.Visible = false;
            if (Panel._lblTrainingTimer != null) Panel._lblTrainingTimer.Visible = true;

            Panel._pnlTrainingStart!.Visible = true;
            Panel._pnlTrainingGame!.Visible = false;
            Panel._pnlPuzzleGame!.Visible = false;
            Panel._pnlVisionGame!.Visible = false;
            Panel._pnlTrainingResult!.Visible = false;
            board.InteractionEnabled = false;

            // Its "Best:" line shows the best the round may just have set (it was only
            // refreshed on switching mode or options, so "Try Again" showed the old one).
            if (SubMode == TrainingSubMode.Square)      _square.UpdatePBLabel();
            else if (SubMode == TrainingSubMode.Vision) _vision.UpdatePBLabel();
            else if (SubMode == TrainingSubMode.Puzzle) _puzzles.SetSubMode(_puzzles.SubMode);
        }

        /// <summary>Start (or Load position for Drills): the chosen sub-mode's round.</summary>
        public void StartRound()
        {
            host.Board.InteractionEnabled = true;
            if (host.DrillWatchActive) { host.StopWatch(); return; }
            if (SubMode == TrainingSubMode.Opening) { _opening.Start();  return; }
            if (SubMode == TrainingSubMode.Vision)  { _vision.Start();   return; }
            if (SubMode == TrainingSubMode.Puzzle)
            {
                _puzzles.Start(); return;
            }
            if (SubMode == TrainingSubMode.Drill) { _drills.Start(); return; }

            _square.Start();
        }

        /// <summary>A sub-mode chosen: its title, settings, highlighted button and Start label.</summary>
        public void SetMode(TrainingSubMode mode)
        {
            SubMode = mode;
            if (Panel._lblTrainingTitle != null)
                Panel._lblTrainingTitle.Text = mode switch
                {
                    TrainingSubMode.Opening => "Opening Training",
                    TrainingSubMode.Puzzle  => "Puzzle Training",
                    TrainingSubMode.Vision  => "Board Vision",
                    TrainingSubMode.Drill   => "Drills",
                    _                       => "Square Training"
                };
            if (Panel._pnlSquareSettings  != null) Panel._pnlSquareSettings.Visible  = mode == TrainingSubMode.Square;
            if (Panel._pnlOpeningSettings != null) Panel._pnlOpeningSettings.Visible = mode == TrainingSubMode.Opening;
            if (Panel._pnlPuzzleSettings  != null) Panel._pnlPuzzleSettings.Visible  = mode == TrainingSubMode.Puzzle;
            if (Panel._pnlVisionSettings  != null) Panel._pnlVisionSettings.Visible  = mode == TrainingSubMode.Vision;
            if (Panel._pnlDrillSettings   != null) Panel._pnlDrillSettings.Visible   = mode == TrainingSubMode.Drill;
            host.Highlight(Panel._btnSqMode,     mode == TrainingSubMode.Square);
            host.Highlight(Panel._btnOpMode,     mode == TrainingSubMode.Opening);
            host.Highlight(Panel._btnPuzzleMode, mode == TrainingSubMode.Puzzle);
            host.Highlight(Panel._btnVisionMode, mode == TrainingSubMode.Vision);
            host.Highlight(Panel._btnDrillMode,  mode == TrainingSubMode.Drill);
            if (Panel._btnTrainingStart != null)
                Panel._btnTrainingStart.Text = mode == TrainingSubMode.Drill ? "Load position" : "Start";
            if (mode == TrainingSubMode.Square) _square.UpdatePBLabel();
            if (mode == TrainingSubMode.Puzzle) _puzzles.SetSubMode(_puzzles.SubMode);
            if (mode == TrainingSubMode.Vision) _vision.UpdatePBLabel();
            // Re-measure description height now that the panel has its real width
            if (mode == TrainingSubMode.Drill && host.CanPost)
                host.Post(() => _drills.RefreshDescription());
        }

        /// <summary>The panel in the current theme, its highlights re-applied.</summary>
        public void ApplyTheme()
        {
            if (Panel == null) return;
            Theming.Apply(Panel, ThemeService.GetColorScheme(host.Config?.Theme ?? "Dark"));
            // Re-apply mode + sub-mode + rush time button highlights with current theme
            SetMode(SubMode);
            _puzzles.RefreshHighlights();
            _vision.RefreshHighlights();
        }
    }
}
