using System.Globalization;
using System.Diagnostics;
using System.Text.RegularExpressions;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;
using ChessDroid.Modes.Training;
using ChessDroid.Views;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, ITrainingHost
    {
        #region Square Training

        private static readonly Random _trainingRng = new();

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

        // Opening Training state
        private bool _openingRecreatePhase;
        private bool _openingRecreateLocked; // true during flash + restore delay

        private OpeningEntry? _selectedTrainingOpening;
        private int _selectedWatches;
        private readonly List<string> _openingUciMoves = new();
        private readonly List<string> _openingFens = new();
        private int _openingPlayIndex;
        private int _openingWatchesLeft;
        private int _openingRecreateIndex;
        private readonly Dictionary<int, int> _openingPosMistakes = new(); // posIndex → attempt count
        internal System.Windows.Forms.Timer? _openingAutoplayTimer;

        // Opening Training UI refs
        private List<EndgameChapter> _drillChapters = new();
        private string?  _drillsFolder;
        private int     _openingHintsUsed;
        private int     _openingSessionRuns;
        private int     _openingSessionPerfect;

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
            _puzzles.UseFolder(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Puzzles"));

            _drillsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Drills");
            if (EndgameDrillService.HasDrills(_drillsFolder))
            {
                _drillChapters = EndgameDrillService.LoadFromFolder(_drillsFolder);
                if (_trainingPanel._btnDrillMode != null) _trainingPanel._btnDrillMode.Visible = true;
                PopulateDrillStudies();
            }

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
            _trainingPre960Fen = _chess960Active ? boardControl.GetFEN() : null;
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
            // is live (see DrillPracticeAsync's "no StopTraining — we keep the training panel
            // visible" comment). Letting StopTraining run anyway — reachable via BtnMatch_Click
            // or BtnTraining_Click, both of which call it whenever _trainingUiVisible is true —
            // would hide the drill UI and re-enable every button SetDrillControlsEnabled just
            // locked (New Game, mode switchers, etc.) while the bot engine keeps playing
            // underneath, unseen. Block instead; StopBotMode() (the drill's own Stop Practice
            // button, or the general bot toggle) is the only way out of a running drill.
            if (DrillBotActive) { lblStatus.Text = "Stop the drill first"; return; }

            _square.Halt();
            _openingAutoplayTimer?.Stop();
            _puzzles.Halt(hideFinishedButtons: true);
            _vision.Halt();
            _openingRecreatePhase  = false;
            _openingRecreateLocked = false;
            if (_trainingPanel._btnOpHint     != null) _trainingPanel._btnOpHint.Enabled     = false;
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
            _openingAutoplayTimer?.Stop();
            _puzzles.Halt(hideFinishedButtons: false);
            _openingRecreatePhase  = false;
            _openingRecreateLocked = false;
            if (_trainingPanel._btnOpHint     != null) _trainingPanel._btnOpHint.Enabled     = false;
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
            if (_trainingSubMode == TrainingSubMode.Opening) { OpeningTrainingStart();  return; }
            if (_trainingSubMode == TrainingSubMode.Vision)  { _vision.Start();   return; }
            if (_trainingSubMode == TrainingSubMode.Puzzle)
            {
                _puzzles.Start(); return;
            }
            if (_trainingSubMode == TrainingSubMode.Drill) { DrillStart(); return; }

            _square.Start();
        }

        // ── Opening Training ───────────────────────────────────────────────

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
                BeginInvoke(() => SetDrillDescription(_trainingPanel._lblDrillDesc?.Text ?? ""));
        }

        internal void SelectOpeningForTraining()
        {
            string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
            var entries = ChessDroid.Services.OpeningCatalog.Browse(booksFolder);
            using var selDialog = new OpeningExplorerDialog(entries, pgn =>
            {
                // Parse ECO+name from PGN [Opening] tag: "[Opening "ECO — Name"]"
                var match = PgnOpeningHeaderRegex.Match(pgn);
                if (match.Success)
                {
                    string openingTag = match.Groups[1].Value;
                    int dash = openingTag.IndexOf(" — ", StringComparison.Ordinal); // em-dash
                    if (dash >= 0)
                    {
                        string eco = openingTag.Substring(0, dash);
                        string name = openingTag.Substring(dash + 3);
                        _selectedTrainingOpening = entries.FirstOrDefault(e =>
                            e.Eco == eco && e.Name == name) ?? entries.FirstOrDefault(e => e.Eco == eco);
                    }
                }
                if (_selectedTrainingOpening != null && _trainingPanel._lblSelectedOpening != null)
                    _trainingPanel._lblSelectedOpening.Text = $"{_selectedTrainingOpening.Eco}  {_selectedTrainingOpening.Name}";
                if (_trainingPanel._rbOpSelected != null) _trainingPanel._rbOpSelected.Checked = true;
            }, ThemeService.IsDarkTheme(config?.Theme));
            selDialog.ShowDialog(this);
        }

        // Every delayed Opening Training callback (watch->recreate transition, wrong-move
        // flash-restore, end-of-run) used to check only IsDisposed, not whether this
        // opening round was still the active one. Interrupting mid-delay (e.g. clicking
        // Engine Match, which calls StopTraining) let the stale callback still fire and
        // stomp the board/stats of whatever came next. Every one of those callbacks now
        // re-checks this before mutating anything.
        private bool IsOpeningRoundActive() =>
            _trainingUiVisible && _trainingSubMode == TrainingSubMode.Opening && _trainingGameActive;

        private void PrepareOpeningLine(string sanMoves)
        {
            _openingUciMoves.Clear();
            _openingFens.Clear();

            const string startFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
            _openingFens.Add(startFen);

            string savedFen = boardControl.GetFEN();
            bool savedNav = isNavigating;
            isNavigating = true;
            try
            {
                string currentFen = startFen;
                var tokens = FilterSanTokens(sanMoves);

                foreach (var san in tokens)
                {
                    string? uci = PgnImportService.ConvertSanToUci(san, currentFen);
                    if (uci == null) break;

                    boardControl.LoadFEN(currentFen);
                    if (!boardControl.MakeMove(uci)) break;

                    currentFen = boardControl.GetFEN();
                    _openingUciMoves.Add(uci);
                    _openingFens.Add(currentFen);
                }
            }
            finally
            {
                boardControl.LoadFEN(savedFen);
                isNavigating = savedNav;
            }
        }

        private void OpeningTrainingStart()
        {
            OpeningEntry? entry;
            if (_trainingPanel._rbOpRandom?.Checked == true)
            {
                string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
                var all = ChessDroid.Services.OpeningCatalog.Browse(booksFolder);
                if (all.Count == 0) return;
                entry = all[_trainingRng.Next(all.Count)];
            }
            else
            {
                if (_selectedTrainingOpening == null) { SelectOpeningForTraining(); if (_selectedTrainingOpening == null) return; }
                entry = _selectedTrainingOpening;
            }

            StartOpeningRun(entry);
        }

        // "Try Again" (btnTryAgain) calls this directly instead of TrainingShowStartPanel, so
        // retrying actually replays the SAME opening just attempted — previously it just went
        // back to the start panel, and with "Random" selected the next Start click picked a
        // brand-new opening, silently discarding the one the user meant to retry.
        internal void OpeningTrainingRetry()
        {
            if (_selectedTrainingOpening == null) { TrainingShowStartPanel(); return; }
            StartOpeningRun(_selectedTrainingOpening);
        }

        private void StartOpeningRun(OpeningEntry entry)
        {
            PrepareOpeningLine(entry.Moves);
            if (_openingUciMoves.Count == 0)
            {
                MessageBox.Show("Could not parse the opening line.", "Opening Training", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _trainingPreFen = boardControl.GetFEN();
            _trainingPreFlipped = boardControl.IsFlipped;
            _selectedTrainingOpening = entry;
            _selectedWatches = _trainingPanel._rbWatches3?.Checked == true ? 3
                             : _trainingPanel._rbWatches2?.Checked == true ? 2
                             : _trainingPanel._rbWatches1?.Checked == true ? 1 : 0;
            _openingWatchesLeft = _selectedWatches;

            _analysis.Cancel();
            _trainingGameActive = true;
            SetModeSwitchersEnabled(false);

            _trainingPanel._pnlTrainingStart!.Visible = false;
            _trainingPanel._pnlTrainingResult!.Visible = false;
            _trainingPanel._pnlTrainingGame!.Visible = true;

            if (_selectedWatches == 0)
                OpeningTrainingStartRecreate();
            else
                OpeningTrainingStartWatch();
        }

        private void OpeningTrainingStartWatch()
        {
            if (!IsOpeningRoundActive()) return;

            _openingPlayIndex = 0;
            _openingRecreatePhase = false;
            _openingAutoplayTimer?.Stop();

            isNavigating = true;
            boardControl.IsFlipped = false;
            boardControl.LoadFEN(_openingFens[0]);
            isNavigating = false;
            boardControl.ClearTrainingHighlight();

            if (_trainingPanel._lblOpGameStatus != null) _trainingPanel._lblOpGameStatus.Visible = true;
            if (_trainingPanel._lblTrainingTimer != null) _trainingPanel._lblTrainingTimer.Visible = false;

            UpdateOpeningWatchDisplay();
            _openingAutoplayTimer?.Start();
        }

        internal void OpeningAutoplayTimer_Tick(object? sender, EventArgs e)
        {
            if (_openingPlayIndex >= _openingUciMoves.Count)
            {
                _openingAutoplayTimer?.Stop();
                _openingWatchesLeft--;

                if (_openingWatchesLeft > 0)
                    ScheduleInvoke(800, OpeningTrainingStartWatch);
                else
                    ScheduleInvoke(800, OpeningTrainingStartRecreate);
                return;
            }

            string uci = _openingUciMoves[_openingPlayIndex];
            string fen = _openingFens[_openingPlayIndex + 1];
            string preFen = _openingFens[_openingPlayIndex];

            string san = ConvertUciToSan(uci, preFen);

            isNavigating = true;
            boardControl.LoadFEN(fen);
            isNavigating = false;

            if (config?.ShowAnimations == true)
                boardControl.StartAnimation(uci);
            PlayMoveSound(san.Contains('x'), san);

            SetText(_trainingPanel._lblTrainingTarget, san);

            _openingPlayIndex++;
            UpdateOpeningWatchDisplay();
        }

        private void UpdateOpeningWatchDisplay()
        {
            int watchNum = _selectedWatches - _openingWatchesLeft + 1;
            SetText(_trainingPanel._lblTrainingRound, $"Watch  {watchNum} / {_selectedWatches}");
            SetText(_trainingPanel._lblTrainingScore, $"{_selectedTrainingOpening?.Eco}  {PgnImportService.StripMovesFromOpeningName(_selectedTrainingOpening?.Name ?? "")}");
            SetText(_trainingPanel._lblOpGameStatus,  $"Move  {_openingPlayIndex} / {_openingUciMoves.Count}");
            if (_openingPlayIndex == 0) SetText(_trainingPanel._lblTrainingTarget, "…");
        }

        private void OpeningTrainingStartRecreate()
        {
            if (!IsOpeningRoundActive()) return;

            _openingRecreateIndex = 0;
            _openingHintsUsed     = 0;
            _openingPosMistakes.Clear();
            _openingRecreateLocked = false;
            _openingRecreatePhase  = true;
            if (_trainingPanel._btnOpHint != null) _trainingPanel._btnOpHint.Enabled = true;
            boardControl.ClearTrainingHighlight();

            isNavigating = true;
            boardControl.LoadFEN(_openingFens[0]);
            isNavigating = false;

            SetText(_trainingPanel._lblTrainingRound,  "Recreate");
            SetText(_trainingPanel._lblTrainingTarget, "?");
            SetText(_trainingPanel._lblTrainingScore,  $"{_selectedTrainingOpening?.Eco}  {PgnImportService.StripMovesFromOpeningName(_selectedTrainingOpening?.Name ?? "")}");
            SetText(_trainingPanel._lblOpGameStatus,   $"Move  1 / {_openingUciMoves.Count}");
        }

        internal void BtnOpHint_Click(object? sender, EventArgs e)
        {
            if (!_openingRecreatePhase || _openingRecreateLocked) return;
            if (_openingRecreateIndex >= _openingUciMoves.Count) return;
            _openingHintsUsed++;
            string uci = _openingUciMoves[_openingRecreateIndex];
            ShowTrainingHint(uci, _trainingPanel._btnOpHint, () =>
            {
                if (_openingRecreatePhase && !_openingRecreateLocked && _trainingPanel._btnOpHint != null)
                    _trainingPanel._btnOpHint.Enabled = true;
            });
        }

        private void OpeningTrainingValidateMove(string uciMove)
        {
            if (_openingRecreateIndex >= _openingUciMoves.Count || _openingRecreateLocked) return;

            string expected = _openingUciMoves[_openingRecreateIndex];

            if (uciMove == expected)
            {
                _openingRecreateIndex++;
                if (_trainingPanel._btnOpHint != null) _trainingPanel._btnOpHint.Enabled = true;

                if (_openingRecreateIndex >= _openingUciMoves.Count)
                {
                    // Last move — lock briefly then show result
                    _openingRecreateLocked = true;
                    ScheduleInvoke(700, OpeningTrainingEnd);
                }
                else
                {
                    // Correct but not last
                    UpdateOpeningRecreateDisplay();
                }
            }
            else
            {
                // Unreachable in normal play: BoardControl_MoveAttempted now vetoes a wrong
                // recreate-phase move before it ever commits (see RejectOpeningTrainingMove),
                // so MoveMade/this method only ever sees the correct move during recreate
                // phase. Kept as a defensive net rather than deleted outright — if this ever
                // fires, the veto has a gap worth investigating, not something to crash on.
                Debug.WriteLine($"OpeningTrainingValidateMove: unexpected wrong move '{uciMove}' reached post-commit handling (expected '{expected}') — MoveAttempted veto should have caught this.");
            }
        }

        // Called from BoardControl_MoveAttempted when a recreate-phase move is vetoed before
        // it ever reaches the board — so unlike the old post-commit "wrong" handling, there's
        // nothing to revert here, only the mistake count/highlight/lock bookkeeping.
        private void RejectOpeningTrainingMove(int toRow, int toCol)
        {
            _openingPosMistakes[_openingRecreateIndex] =
                _openingPosMistakes.GetValueOrDefault(_openingRecreateIndex) + 1;
            _openingRecreateLocked = true;
            boardControl.SetTrainingHighlight(toRow, toCol, TrainingColors.Error);

            Task.Delay(600).ContinueWith(_ =>
            {
                if (IsDisposed) return;
                Invoke(() =>
                {
                    if (!IsOpeningRoundActive()) return;
                    boardControl.ClearTrainingHighlight();
                    _openingRecreateLocked = false;
                    if (_trainingPanel._btnOpHint != null) _trainingPanel._btnOpHint.Enabled = true;
                });
            });
            UpdateOpeningRecreateDisplay();
        }

        private void UpdateOpeningRecreateDisplay()
        {
            int total = _openingUciMoves.Count;
            int done = _openingRecreateIndex;
            SetText(_trainingPanel._lblOpGameStatus,   $"Move  {Math.Min(done + 1, total)} / {total}    ✗ {_openingPosMistakes.Count}");
            SetText(_trainingPanel._lblTrainingTarget, "?");
        }

        private void OpeningTrainingEnd()
        {
            if (!IsOpeningRoundActive()) return;

            _openingAutoplayTimer?.Stop();
            _openingRecreatePhase = false;
            _openingRecreateLocked = false;
            _trainingGameActive = false;
            if (_trainingPanel._btnOpHint != null) _trainingPanel._btnOpHint.Enabled = false;

            boardControl.ClearTrainingHighlight();
            isNavigating = true;
            boardControl.IsFlipped = _trainingPreFlipped;
            if (_trainingPreFen != null) boardControl.LoadFEN(_trainingPreFen);
            _trainingPreFen = null;
            isNavigating = false;

            int total = _openingUciMoves.Count;
            int wrongPositions = _openingPosMistakes.Count;
            int correct = total - wrongPositions;

            bool isPerfect = wrongPositions == 0 && _openingHintsUsed == 0;
            _openingSessionRuns++;
            if (isPerfect) _openingSessionPerfect++;

            // Persist lifetime stats
            OpeningStats? lifetimeStats = null;
            if (_selectedTrainingOpening != null)
            {
                string key = $"{_selectedTrainingOpening.Eco}|{_selectedTrainingOpening.Name}";
                if (!config.OpeningTrainingStats.TryGetValue(key, out lifetimeStats))
                    lifetimeStats = new OpeningStats();

                lifetimeStats.TotalRuns++;
                if (isPerfect) lifetimeStats.PerfectRuns++;
                lifetimeStats.TotalHintsUsed += _openingHintsUsed;
                int runMistakes = _openingPosMistakes.Values.Sum();
                lifetimeStats.TotalMistakes += runMistakes;
                if (runMistakes < lifetimeStats.BestRunMistakes) lifetimeStats.BestRunMistakes = runMistakes;
                lifetimeStats.LastAttempted = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                config.OpeningTrainingStats[key] = lifetimeStats;
                config.Save();
            }

            if (_trainingPanel._lblTrainingFinalScore != null)
                _trainingPanel._lblTrainingFinalScore.Text = $"{correct} / {total} correct"
                    + (wrongPositions == 0 ? "  —  Perfect!" : "")
                    + (_openingHintsUsed > 0 ? $"  ({_openingHintsUsed} hint{(_openingHintsUsed == 1 ? "" : "s")})" : "");

            if (_trainingPanel._lblTrainingPB != null)
            {
                string openingName = $"{_selectedTrainingOpening?.Eco}  {_selectedTrainingOpening?.Name}";
                string sessionStr  = $"Session: {_openingSessionRuns} run{(_openingSessionRuns == 1 ? "" : "s")} · {_openingSessionPerfect} perfect";
                string lifetimeStr = lifetimeStats != null
                    ? $"All time: {lifetimeStats.TotalRuns} run{(lifetimeStats.TotalRuns == 1 ? "" : "s")} · {lifetimeStats.PerfectRuns} perfect"
                      + (lifetimeStats.BestRunMistakes == 0 ? " · clean ✓" : lifetimeStats.BestRunMistakes < int.MaxValue ? $" · best run: {lifetimeStats.BestRunMistakes} mistake{(lifetimeStats.BestRunMistakes == 1 ? "" : "s")}" : "")
                    : "";
                _trainingPanel._lblTrainingPB.Text = openingName + Environment.NewLine + sessionStr + "  ·  " + lifetimeStr;
            }

            if (_trainingPanel._lblOpMissedMoves != null)
            {
                if (wrongPositions == 0)
                {
                    _trainingPanel._lblOpMissedMoves.Visible = false;
                }
                else
                {
                    var parts = _openingPosMistakes.OrderBy(kv => kv.Key).Select(kv =>
                    {
                        string san = ConvertUciToSan(_openingUciMoves[kv.Key], _openingFens[kv.Key]);
                        int moveNum = kv.Key / 2 + 1;
                        string prefix = kv.Key % 2 == 0 ? $"{moveNum}." : $"{moveNum}…";
                        return $"{prefix}{san} ×{kv.Value}";
                    });
                    _trainingPanel._lblOpMissedMoves.Text = "Missed:  " + string.Join("   ", parts);
                    _trainingPanel._lblOpMissedMoves.Visible = true;
                }
            }

            _trainingPanel._pnlTrainingGame!.Visible = false;
            _trainingPanel._pnlTrainingResult!.Visible = true;

            if (_trainingPanel._lblOpGameStatus != null) _trainingPanel._lblOpGameStatus.Visible = false;
            if (_trainingPanel._lblTrainingTimer != null) _trainingPanel._lblTrainingTimer.Visible = true;

            _ = TriggerAutoAnalysis();
        }

        // ── Puzzle Training ────────────────────────────────────────────────────

        // ── Endgame Drills ─────────────────────────────────────────────────────

        private void SetDrillControlsEnabled(bool enabled)
        {
            if (_trainingPanel._cmbDrillStudy         != null) _trainingPanel._cmbDrillStudy.Enabled         = enabled;
            if (_trainingPanel._cmbDrillChapter       != null) _trainingPanel._cmbDrillChapter.Enabled       = enabled;
            if (_trainingPanel._btnTrainingStart      != null) _trainingPanel._btnTrainingStart.Enabled      = enabled;
            if (_trainingPanel._btnDrillWatchEngines  != null) _trainingPanel._btnDrillWatchEngines.Enabled  = enabled;
            // Lock mode-switcher buttons so the user can't leave drill mode mid-game
            if (_trainingPanel._btnSqMode     != null) _trainingPanel._btnSqMode.Enabled     = enabled;
            if (_trainingPanel._btnOpMode     != null) _trainingPanel._btnOpMode.Enabled     = enabled;
            if (_trainingPanel._btnPuzzleMode != null) _trainingPanel._btnPuzzleMode.Enabled = enabled;
            if (_trainingPanel._btnVisionMode != null) _trainingPanel._btnVisionMode.Enabled = enabled;
            if (_trainingPanel._btnDrillMode  != null) _trainingPanel._btnDrillMode.Enabled  = enabled;
        }

        internal void SetDrillDescription(string text)
        {
            if (_trainingPanel._lblDrillDesc == null || _trainingPanel._pnlDrillSettings == null) return;
            _trainingPanel._lblDrillDesc.Text = text;
            const int baseHeight = 152; // panel height without the description
            const int maxDescHeight = 120; // max visible lines before scrollbar kicks in
            if (string.IsNullOrEmpty(text))
            {
                _trainingPanel._lblDrillDesc.Height = 0;
            }
            else
            {
                int w = Math.Max(_trainingPanel._pnlDrillSettings.ClientSize.Width, 80);
                var sz = TextRenderer.MeasureText(text, _trainingPanel._lblDrillDesc.Font,
                    new Size(w, 9999), TextFormatFlags.WordBreak);
                _trainingPanel._lblDrillDesc.Height = Math.Min(sz.Height + 6, maxDescHeight);
            }
            _trainingPanel._pnlDrillSettings.Height = baseHeight + _trainingPanel._lblDrillDesc.Height;
        }

        private List<EndgameChapter> GetChaptersForStudy(string? study)
            => _drillChapters.Where(c => c.StudyName == study).ToList();

        private void PopulateDrillStudies()
        {
            if (_trainingPanel._cmbDrillStudy == null) return;
            _trainingPanel._cmbDrillStudy.Items.Clear();
            foreach (var name in EndgameDrillService.GetStudyNames(_drillChapters))
                _trainingPanel._cmbDrillStudy.Items.Add(name);
            if (_trainingPanel._cmbDrillStudy.Items.Count > 0) _trainingPanel._cmbDrillStudy.SelectedIndex = 0;
        }

        internal void PopulateDrillChapters()
        {
            if (_trainingPanel._cmbDrillStudy == null || _trainingPanel._cmbDrillChapter == null) return;
            string? study = _trainingPanel._cmbDrillStudy.SelectedItem?.ToString();
            _trainingPanel._cmbDrillChapter.Items.Clear();
            int n = 1;
            foreach (var ch in GetChaptersForStudy(study))
                _trainingPanel._cmbDrillChapter.Items.Add($"Ch.{n++}: {ch.ChapterName}");
            if (_trainingPanel._cmbDrillChapter.Items.Count > 0) _trainingPanel._cmbDrillChapter.SelectedIndex = 0;
        }

        internal EndgameChapter? SelectedDrillChapter()
        {
            if (_trainingPanel._cmbDrillStudy == null || _trainingPanel._cmbDrillChapter == null) return null;
            string? study = _trainingPanel._cmbDrillStudy.SelectedItem?.ToString();
            int idx = _trainingPanel._cmbDrillChapter.SelectedIndex;
            if (idx < 0) return null;
            var chapters = GetChaptersForStudy(study);
            return idx < chapters.Count ? chapters[idx] : null;
        }

        private void DrillStart()
        {
            var chapter = SelectedDrillChapter();
            if (chapter == null) { lblStatus.Text = "Select a position first."; return; }

            StopTraining(backToAnalysisPosition: false);

            boardControl.LoadFEN(chapter.Fen);
            moveTree.Clear(chapter.Fen);
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();

            // Flip board to match the active side
            if (!chapter.WhiteToMove && !boardControl.IsFlipped) boardControl.FlipBoard();
            else if (chapter.WhiteToMove && boardControl.IsFlipped) boardControl.FlipBoard();

            lblStatus.Text = chapter.ChapterName;
            _ = TriggerAutoAnalysis();
        }

        internal async Task DrillPracticeAsync()
        {
            var chapter = SelectedDrillChapter();
            if (chapter == null) { lblStatus.Text = "Select a position first."; return; }

            // Button acts as toggle — stop if already running
            if (BotActive) { StopBotMode(); return; }

            if (!RequireMatchNotRunning("Stop the engine match first")) return;
            if (string.IsNullOrEmpty(config?.SelectedEngine)) { lblStatus.Text = "No engine configured — click ⚙ to set up"; return; }

            var settings = AskBotSettings(drillMode: true);
            if (settings == null) return;
            // User always plays the active side in the drill position
            settings.BotPlaysWhite = !chapter.WhiteToMove;

            // Lock down drill controls — training panel stays visible the whole session
            SetDrillControlsEnabled(false);
            if (_trainingPanel._btnDrillVsBot != null) { _trainingPanel._btnDrillVsBot.Text = "⏹ Stop Practice"; _trainingPanel._btnDrillVsBot.Enabled = true; }

            // Board setup (no StopTraining — we keep the training panel visible)
            CancelClassification();
            _analysis.ClearArrows();
            boardControl.LoadFEN(chapter.Fen);
            moveTree.Clear(chapter.Fen);
            var bot = new BotSession(this, config!, settings, isDrill: true);
            bot.Begin(chapter.Fen);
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

            // Flip board so user plays the active side
            bool userPlaysBlack = settings.BotPlaysWhite;
            if (userPlaysBlack != boardControl.IsFlipped) boardControl.FlipBoard();

            lblStatus.Text = "Starting bot engine...";
            var (error, eloUnsupported) = await bot.StartEngineAsync(chess960: false);
            if (error != null)
            {
                lblStatus.Text = error;
                SetDrillControlsEnabled(true);
                if (_trainingPanel._btnDrillVsBot != null) _trainingPanel._btnDrillVsBot.Text = "⚔ Practice vs Bot";
                return;
            }
            if (eloUnsupported != null) WarnEloUnsupported(eloUnsupported);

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

            string colorLabel = userPlaysBlack ? "Black" : "White";
            lblStatus.Text = $"Drill — {chapter.ChapterName}  |  {bot.DifficultyLabel()}  |  You play {colorLabel}";

            // Bot moves first only if it's their turn in the drill starting position
            bool botMovesFirst = settings.BotPlaysWhite == chapter.WhiteToMove;
            if (botMovesFirst)
                bot.RequestBotMove();
            // No TriggerAutoAnalysis — challenge mode suppresses analysis anyway
        }

        internal async Task DrillWatchEnginesAsync()
        {
            var chapter = SelectedDrillChapter();
            if (chapter == null) { lblStatus.Text = "Select a position first."; return; }

            if (!RequireMatchNotRunning("Stop the engine match first")) return;
            if (!RequireBotModeNotActive("Stop bot mode first")) return;

            string[] availableEngines = Directory.Exists(config?.GetEnginesPath())
                ? Directory.GetFiles(config!.GetEnginesPath(), "*.exe")
                    .Select(Path.GetFileName).Where(f => f != null).Cast<string>().ToArray()
                : Array.Empty<string>();

            if (availableEngines.Length == 0) { lblStatus.Text = "No engines found in Engines folder"; return; }

            using var dlg = new DrillWatchDialog(ThemeService.IsDarkTheme(config?.Theme),
                availableEngines, config?.EngineProfiles ?? new(), config?.SelectedEngine ?? "");
            if (dlg.ShowDialog() != DialogResult.OK) return;

            string enginesPath = config!.GetEnginesPath();
            string whitePath = Path.Combine(enginesPath, dlg.WhiteEngine);
            string blackPath = Path.Combine(enginesPath, dlg.BlackEngine);
            if (!File.Exists(whitePath) || !File.Exists(blackPath))
            { lblStatus.Text = "Engine file not found"; return; }

            // Lock drill controls
            SetDrillControlsEnabled(false);
            _match.BeginWatch();
            var drillWatchController = new TrainingModeController(this);
            drillWatchController.Enter(TrainingSubMode.Drill);
            CurrentModeController = drillWatchController;
            if (_trainingPanel._btnDrillWatchEngines != null) { _trainingPanel._btnDrillWatchEngines.Text = "⏹ Stop Watch"; _trainingPanel._btnDrillWatchEngines.Enabled = true; }

            // Board setup
            boardControl.LoadFEN(chapter.Fen);
            moveTree.Clear(chapter.Fen);
            moveListBox.ClearMoves();
            _analysis.Cache.Clear();
            analysisOutput.Clear();
            evalBar?.Reset();
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();

            // Flip to match active side
            if (!chapter.WhiteToMove && !boardControl.IsFlipped) boardControl.FlipBoard();
            else if (chapter.WhiteToMove && boardControl.IsFlipped) boardControl.FlipBoard();

            await _match.StartWatchAsync(chapter.ChapterName, chapter.Fen, dlg.WhiteEngine, dlg.BlackEngine);
        }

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
