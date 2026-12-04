using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid
{
    /// <summary>
    /// Offline analysis board form with interactive chess board, move list, and engine analysis.
    /// Provides a complete analysis experience without needing internet connection.
    /// Supports variations/alternative lines through a move tree structure.
    /// </summary>
    public partial class AnalysisBoardForm : Form
    {

        // The position's analysis and the game review (Modes/AnalysisController.cs).
        internal readonly AnalysisController _analysis;

        // Auto-analysis
        // Moving through the game, auto-play, clicked engine lines (Modes/NavigationController.cs).
        internal readonly Modes.NavigationController _nav;

        // Services
        private ChessEngineService? engineService;
        private ConsoleOutputFormatter? consoleFormatter;
        private PolyglotBookService? openingBookService;
        internal AppConfig config;

        // Game state - move tree for variations support
        internal MoveTree moveTree = null!;
        internal bool isNavigating;

        // Review symbols ("!!", "?!", "??"…) are read from the review at draw time (MoveListView).
        // They used to be copied onto the rows once, so any rebuild of the list (e.g. starting a
        // variation) dropped them — "Kc3?!" turned plain white.
        internal static string? ReviewSymbolFor(IReadOnlyDictionary<MoveNode, MoveReviewResult>? lookup, MoveNode? node)
            => node != null && lookup != null && lookup.TryGetValue(node, out var r) && !string.IsNullOrEmpty(r.Symbol)
                ? r.Symbol : null;

        // Engine match and drill Watch Engines (Modes/MatchController.cs).
        private readonly MatchController _match;
        private bool matchRunning => _match.Running;
        // A drill's Watch Engines game is running (it keeps the Training panel open).
        internal bool DrillWatchActive => _match.Watching;
        /// <summary>Stops the engine match or Watch Engines game being played.</summary>
        internal void StopEngineMatch() => _match.Stop();

        // A random Chess960 series gets a new position every 2 games (each played with both colours).
        // Always-visible sign that the board plays Chess960 rules (next to "White to move");
        // shown/hidden only by SetChess960Mode, the single switch for the mode.
        private readonly Label lblChess960Badge = new()
        {
            Text = "Chess960", AutoSize = true, Visible = false,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = Color.White, BackColor = Color.FromArgb(0, 137, 123),
            Padding = new Padding(4, 1, 4, 1)
        };
        // Overlay labels on top/bottom material strips showing engine name + ELO during a match
        private Label _lblBlackEngineInfo = null!;
        private Label _lblWhiteEngineInfo = null!;

        /// <summary>See AppMode.cs for what this does and doesn't cover.</summary>
        private AppMode CurrentAppMode =>
            BotActive      ? AppMode.Bot :
            matchRunning   ? AppMode.Match :
            _trainingGameActive ? AppMode.Training :
            AppMode.Analysis;

        /// <summary>
        /// CHESSDROID_AUDIT.md §4: the 4 entry points that gate on CurrentAppMode (Edit
        /// Position, Import PGN, Open Library, Open Opening Explorer) were each their own
        /// copy of "if (CurrentAppMode != AppMode.Analysis) { lblStatus.Text = ...; return; }"
        /// — textually identical except the message, with no self-heal-vs-hard-block
        /// distinction to preserve (all 4 are hard-block). This is the one shared gate they
        /// all go through now; a caller still writes `if (!RequireAnalysisMode("...")) return;`
        /// so the early-return shape at each call site is unchanged.
        /// </summary>
        // The main line's final position when a PGN was imported (its [Result] holds while
        // the game still ends there); null when the game didn't come from a PGN.
        private string? _importedFinalFen;

        /// <summary>Every mode active right now (they can overlap, e.g. a drill's bot game
        /// inside the Training panel).</summary>
        private Modes.ActiveModes CurrentActiveModes()
        {
            var m = Modes.ActiveModes.None;
            if (BotActive) m |= Modes.ActiveModes.BotGame;
            if (_bot?.Settings.ChallengeMode == true) m |= Modes.ActiveModes.BotChallenge;
            if (matchRunning) m |= Modes.ActiveModes.MatchRunning;
            if (_trainingUiVisible) m |= Modes.ActiveModes.TrainingPanel;
            if (_analysis.Reviewing) m |= Modes.ActiveModes.Reviewing;
            if (_trainingGameActive) m |= Modes.ActiveModes.TrainingGame;
            return m;
        }

        /// <summary>
        /// Sets every mode-dependent toolbar button from <see cref="Modes.ModeGate"/> and the
        /// modes active now. Call it after changing any mode flag. Replaces the per-mode
        /// button lists (bot, match, training, review), which overwrote each other.
        /// </summary>
        private void ApplyModeGating()
        {
            var active = CurrentActiveModes();
            foreach (var (button, action) in new (Button, Modes.ToolbarAction)[]
            {
                (btnNewGame,       Modes.ToolbarAction.NewGame),
                (btnFlipBoard,     Modes.ToolbarAction.FlipBoard),
                (btnTakeBack,      Modes.ToolbarAction.TakeBack),
                (btnPrevMove,      Modes.ToolbarAction.Navigate),
                (btnNextMove,      Modes.ToolbarAction.Navigate),
                (btnAutoPlay,      Modes.ToolbarAction.AutoPlay),
                (btnPlayBot,       Modes.ToolbarAction.PlayBot),
                (btnEditPosition,  Modes.ToolbarAction.EditPosition),
                (btnLoadFen,       Modes.ToolbarAction.LoadFen),
                (btnImportPgn,     Modes.ToolbarAction.ImportPgn),
                (btnExportPgn,     Modes.ToolbarAction.ExportPgn),
                (btnSaveToLibrary, Modes.ToolbarAction.SaveToLibrary),
                (btnOpenLibrary,   Modes.ToolbarAction.OpenLibrary),
                (btnOpenings,      Modes.ToolbarAction.Openings),
                (btnClassifyMoves, Modes.ToolbarAction.Analyze),
                (btnSettings,      Modes.ToolbarAction.Settings),
                (btnTraining,      Modes.ToolbarAction.Training),
                (btnTournament,    Modes.ToolbarAction.Tournament),
                (btnChess960,      Modes.ToolbarAction.Chess960),
                (grpEngineMatch.btnStartMatch,    Modes.ToolbarAction.StartMatch),
            })
                button.Enabled = Modes.ModeGate.IsEnabled(action, active);

            // During a review the Analyze button stops it (as Play Bot stops a bot game).
            btnClassifyMoves.Text = _analysis.Reviewing ? "Stop" : "Analyze";
        }

        private bool RequireAnalysisMode(string blockedMessage)
        {
            if (CurrentAppMode == AppMode.Analysis) return true;
            lblStatus.Text = blockedMessage;
            return false;
        }

        /// <summary>
        /// CHESSDROID_AUDIT.md §4, second slice: 7 entry points (Chess960, Bot, Match,
        /// Tournament, Stats, and 2 Drill start points) each had their own copy of
        /// "if (matchRunning) { lblStatus.Text = ...; return; }" — not folded into
        /// RequireAnalysisMode above, because these deliberately allow entry while Bot or
        /// Training is active (self-heal/separate guards handle those) and only block
        /// specifically on a running engine Match, unlike RequireAnalysisMode's 4 sites
        /// which block on any active mode.
        /// </summary>
        private bool RequireMatchNotRunning(string blockedMessage)
        {
            if (!matchRunning) return true;
            lblStatus.Text = blockedMessage;
            return false;
        }

        /// <summary>
        /// CHESSDROID_AUDIT.md §4, third slice: BtnStartMatch_Click and
        /// the drill's Watch Engines each had their own copy of "if (bot game active) {
        /// lblStatus.Text = "Stop bot mode first"; return; }" — a smaller duplicated family
        /// than RequireAnalysisMode/RequireMatchNotRunning (2 sites, not 4 or 7), same shape
        /// and same zero-behavior-change consolidation. Not merged into either of those: this
        /// one blocks only on Bot mode specifically, not Match or the full CurrentAppMode.
        /// </summary>
        private bool RequireBotModeNotActive(string blockedMessage)
        {
            if (!BotActive) return true;
            lblStatus.Text = blockedMessage;
            return false;
        }

        /// <summary>See Modes/IModeController.cs for scope and why this is Exit-only.</summary>
        private Modes.IModeController? CurrentModeController;

        private bool _chess960Active;
        private bool _matchPanelActive;
        private AppConfig? _challengeSnapshot; // non-null while challenge mode is active

        [DllImport("user32.dll")] private static extern IntPtr GetFocus();

        // The window's layout and the toolbar's piece-set and board-colour pickers (Views/).
        internal readonly Views.BoardLayout _layout;
        private Views.BoardStylePickers? _pickers;

        private readonly AudioService _audioService = new();

        // Console font (managed here to allow proper disposal on change)
        private Font _consoleFont = new Font("Consolas", 10f);

        // Game library
        private GameLibraryService? _libraryService;
        private Dictionary<string, string> _pgnHeaders = new();
        private string _libraryGameId = "";

        private EvalGraphControl? _evalGraph;

        public AnalysisBoardForm(AppConfig config, ChessEngineService? sharedEngineService = null)
        {
            this.config = config;
            this.engineService = sharedEngineService ?? new ChessEngineService(config);
            _analysis = new AnalysisController(this);
            _puzzles = new Modes.Training.PuzzleController(this);
            _square = new Modes.Training.SquareController(this);
            _vision = new Modes.Training.VisionController(this);
            _opening = new Modes.Training.OpeningController(this);
            _drills = new Modes.Training.DrillController(this);
            _nav = new Modes.NavigationController(this);
            // Before the designer code: its splitters already report moves.
            _layout = new Views.BoardLayout(config, LayoutParts);

            InitializeComponent();
            AssignThemeRoles();
            _match = new MatchController(this);
            boardControl.AnimationCompleted += (_, _) => _match.AnimationCompleted();

            // Engine info labels — overlay right side of material strips during engine matches
            var infoLabelFont = new Font("Consolas", 8F);
            // Player labels — overlay the right side of the material strips: engine name + Elo in
            // engine matches, the PGN's White/Black (+ Elo) for a loaded game.
            _lblBlackEngineInfo = new Label
            {
                Visible = false, AutoSize = false, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleRight,
                Font = infoLabelFont, BackColor = Color.Transparent
            };
            _lblWhiteEngineInfo = new Label
            {
                Visible = false, AutoSize = false, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleRight,
                Font = infoLabelFont, BackColor = Color.Transparent
            };
            leftPanel.Controls.Add(_lblBlackEngineInfo);
            leftPanel.Controls.Add(_lblWhiteEngineInfo);
            _lblBlackEngineInfo.BringToFront();
            _lblWhiteEngineInfo.BringToFront();

            _evalGraph = new EvalGraphControl { Dock = DockStyle.Top, Height = 65, Name = "evalGraph" };
            _evalGraph.MoveNodeSelected += _nav.GoToGraphPoint;
            rightPanel.Controls.Add(_evalGraph);
            // z-order: lblAnalysis(top) → evalGraph → grpEngineMatch → analysisOutput(fill)
            rightPanel.Controls.SetChildIndex(_evalGraph, rightPanel.Controls.IndexOf(grpEngineMatch));
            grpEngineMatch.Visible = false; // hidden until user toggles ⚔ Match button

            ApplyTheme();
            boardControl.SetSquareColors(
                ColorTranslator.FromHtml(config.LightSquareColor),
                ColorTranslator.FromHtml(config.DarkSquareColor));
            boardControl.MonochromeMode  = config.MonochromeBoard;
            boardControl.ShowSquareLabels = config.ShowSquareLabels;
            boardControl.HideCoordinates  = !config.ShowCoordinates;
            boardControl.ShowLastMoveHighlight = config.ShowLastMoveHighlight;
            boardControl.ShowLegalMoves = config.ShowLegalMoves;
            boardControl.MovementMode = config.MovementMode;
            boardControl.AnimationDurationMs = config.AnimationDurationMs;
            ApplyBoardFxFromConfig();
            InitializeSounds();
            InitializeServices();
            InitializeMatchControls();
            _pickers = new Views.BoardStylePickers(config, cmbPieces, cmbBoardColor, boardControl, _materialTop, _materialBottom);
            _pickers.ListPieceSets();
            _pickers.ListBoardColors();

            // Initialize move tree with starting position
            moveTree = new MoveTree(boardControl.GetFEN());

            // Shown fires after the form is fully laid out — set splitter positions then
            this.Shown += async (s, e) =>
            {
                outerSplit.Panel1MinSize = 200;
                outerSplit.Panel2MinSize = 280;
                splitRightPanels.Panel1MinSize = 80;
                splitRightPanels.Panel2MinSize = 200;
                _layout.ApplyPanelLayout(config?.PanelLayout ?? "BMA");

                pnlBoardControls.Height = 148;
                _layout.ArrangeBoard();
                _layout.ArrangeToolbar(_chess960Active);
                this.MinimumSize = this.Size;
                _trainingPanel = new TrainingPanel(this);
                rightPanel.Controls.Add(_trainingPanel);

                toolTip.SetToolTip(btnNewGame, "New Game (standard chess; use 960 for a Chess960 game)");
                toolTip.SetToolTip(btnChess960, "Chess 960 — Position Browser");

                await InitializeEngineAsync();
            };

            this.FormClosing += AnalysisBoardForm_FormClosing;
        }

        // Stockfish exits cleanly on stdin EOF, but other bundled UCI engines (and any
        // hung/unresponsive process) may not — none of engineService/the bot engine/
        // the match engines were ever disposed on close, leaving orphaned engine processes
        // behind after the app exits.
        private void AnalysisBoardForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (_analysis.ReviewRunning)
            {
                if (MessageBox.Show("Game review is still in progress. Exit anyway?",
                        "Classifying Moves", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }

            // A running Classify Moves review awaits engineService calls on this same
            // process; cancel it first so it doesn't race the dispose calls below.
            CancelClassification();

            consoleFormatter?.Dispose();
            openingBookService?.Dispose();
            engineService?.Dispose();
            _bot?.Dispose();
            _analysis.Dispose();
            _match.Dispose();
        }

        private async Task InitializeEngineAsync()
        {
            if (string.IsNullOrEmpty(config?.SelectedEngine))
            {
                lblStatus.Text = "No engine configured - click ⚙ to set up";
                return;
            }

            try
            {
                lblStatus.Text = "Starting engine...";
                // Build full path: Engines folder + selected engine filename
                string enginePath = Path.Combine(config.GetEnginesPath(), config.SelectedEngine);
                await engineService!.InitializeAsync(enginePath);
                lblStatus.Text = "Engine ready";
                _ = TriggerAutoAnalysis();
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Engine failed: {ex.Message}";
                Debug.WriteLine($"Engine init failed: {ex}");
            }
        }

        private void ApplyTheme()
        {
            var scheme = ThemeService.GetColorScheme(config?.Theme ?? "Dark");
            bool isDarkMode = ThemeService.IsDarkTheme(config?.Theme);

            // The whole window in one pass (Views/Theming.cs); roles set in AssignThemeRoles.
            Theming.Apply(this, scheme);

            // Engine info overlay labels
            Color infoLabelColor = isDarkMode ? Color.FromArgb(200, 200, 200) : Color.FromArgb(70, 70, 70);
            _lblBlackEngineInfo.ForeColor = infoLabelColor;
            _lblWhiteEngineInfo.ForeColor = infoLabelColor;

            // Material strips text color
            Color stripTextColor = isDarkMode ? Color.FromArgb(200, 200, 200) : Color.FromArgb(70, 70, 70);
            _materialTop?.SetTextColor(stripTextColor);
            _materialBottom?.SetTextColor(stripTextColor);
            _materialTop?.SetDarkMode(isDarkMode);
            _materialBottom?.SetDarkMode(isDarkMode);

            // Update FEN display
            UpdateFenDisplay();

            if (_evalGraph != null) _evalGraph.Visible = config?.ShowEvalGraph ?? true;
            RefreshEvalGraph();
            ApplyConsoleFont();
            ApplyTrainingTheme();
        }

        /// <summary>The controls whose colours differ from their type's (see Views/Theming.cs).</summary>
        private void AssignThemeRoles()
        {
            Theming.SetRole(lblStatus, ThemeRole.StatusText);
            Theming.SetRole(cmbPieces, ThemeRole.ButtonSurface);
            Theming.SetRole(cmbBoardColor, ThemeRole.ButtonSurface);
            Theming.SetRole(lblChess960Badge, ThemeRole.Untouched);   // fixed teal badge
        }

        private void ApplyConsoleFont()
        {
            string family = config?.ConsoleFontFamily ?? "Consolas";
            float size = config?.ConsoleFontSize ?? 10.0f;

            // Unchanged: keep it. A control ignores a new font equal to the one it has, so it
            // would keep drawing with the old one, which is disposed below (the move list then
            // fell back to plain text: no review symbols or colours after Settings was saved).
            // (Compared after creating it: a family that isn't installed comes back substituted.)
            var newFont = new Font(family, size);
            Font? oldFont = null;
            if (newFont.Equals(_consoleFont))
                newFont.Dispose();
            else
            {
                oldFont = _consoleFont;
                _consoleFont = newFont;
            }

            analysisOutput.Font = _consoleFont;
            moveListBox.ApplyFont(_consoleFont);
            if (oldFont == null) return;

            // Defer disposal so any in-flight WM_DRAWITEM messages finish before the font is freed.
            // If the handle doesn't exist yet (startup), dispose immediately — no draw messages possible.
            if (IsHandleCreated)
                BeginInvoke(() => oldFont?.Dispose());
            else
                oldFont?.Dispose();
        }

        private void InitializeSounds()
        {
            _audioService.Initialize(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Audio"));
        }

        private void PlayMoveSound(bool isCapture, string san)
        {
            _audioService.PlayMoveSound(isCapture, san, config.SoundEffectsEnabled);
        }

        private void PlayGameEndSound()
        {
            _audioService.PlayGameEndSound(config.SoundEffectsEnabled);
        }

        private void InitializeServices()
        {
            ExplanationFormatter.LoadFromConfig(config);

            // Initialize console formatter for analysis output
            consoleFormatter = new ConsoleOutputFormatter(
                analysisOutput,
                config,
                MovesExplanation.GenerateMoveExplanation);
            consoleFormatter.OnSeeLineClicked  += _nav.InsertLine;
            consoleFormatter.CurrentNodeProvider = () => moveTree.CurrentNode; // review step links
            consoleFormatter.OnNavigateToNode  += node =>
            {
                moveListBox.ActivateNode(node);
            };
            consoleFormatter.OnShowGameReview  += () =>
            {
                if (_analysis.Review != null)
                    consoleFormatter.DisplayClassificationSummary(_analysis.Review);
            };

            // Initialize game library
            _libraryService = new GameLibraryService(AppDomain.CurrentDomain.BaseDirectory);

            // Initialize opening book service
            openingBookService = new PolyglotBookService();
            LoadOpeningBookSync();
        }

        // Synchronous initial load, called once at startup only (InitializeServices runs once).
        private void LoadOpeningBookSync()
        {
            if (config?.UseOpeningBook == true && !string.IsNullOrEmpty(config.OpeningBooksFolder))
            {
                string booksPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, config.OpeningBooksFolder);
                if (Directory.Exists(booksPath))
                {
                    openingBookService!.LoadBooksFromFolder(booksPath);
                }
            }
        }

        /// <summary>
        /// Rebuilds the opening book service off the UI thread, then swaps it in. Only called
        /// when UseOpeningBook/OpeningBooksFolder actually changed — reading the ~16MB .bin
        /// book is not free and must not block the UI thread or run on every Settings close.
        /// </summary>
        private async Task ReloadOpeningBookAsync()
        {
            bool useBook = config?.UseOpeningBook == true;
            string? folder = config?.OpeningBooksFolder;

            var newService = new PolyglotBookService();
            await Task.Run(() =>
            {
                if (useBook && !string.IsNullOrEmpty(folder))
                {
                    string booksPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, folder);
                    if (Directory.Exists(booksPath))
                        newService.LoadBooksFromFolder(booksPath);
                }
            });

            var oldService = openingBookService;
            openingBookService = newService;
            oldService?.Dispose();
        }

        private void ApplyBoardFxFromConfig()
        {
            boardControl.GradientBoard    = config.GradientBoard;
            boardControl.VignetteEnabled  = config.BoardVignette;
            boardControl.VignetteAlpha    = config.VignetteAlpha;
            boardControl.PieceGlowEnabled = config.PieceGlow;
            boardControl.BoardFrameEnabled = config.BoardFrame;
            boardControl.BoardFrameWidth  = config.BoardFrameWidth;
            try { boardControl.BoardFrameColor = ColorTranslator.FromHtml(config.BoardFrameColor); }
            catch { boardControl.BoardFrameColor = System.Drawing.Color.FromArgb(80, 50, 25); }
        }

        private void CmbPieces_SelectedIndexChanged(object? sender, EventArgs e) => _pickers?.PieceSetPicked();
        private void CmbBoardColor_SelectedIndexChanged(object? sender, EventArgs e) => _pickers?.BoardColorPicked();

        private void InitializeMatchControls()
        {
            InitializeMatchPanel();

            // Move list (Views/MoveListView): rows, drawing and clicks live there.
            moveListBox.NodeSelected    += _nav.GoTo;
            moveListBox.ReviewProvider   = () => _analysis.ReviewLookup;
            moveListBox.IsNavigating     = () => isNavigating;
            moveListBox.IsDarkTheme      = () => ThemeService.IsDarkTheme(config?.Theme);
            moveListBox.FallbackFont     = () => (config?.ConsoleFontFamily ?? "Consolas", config?.ConsoleFontSize ?? 10f);

            pnlBoardControls.Controls.Add(lblChess960Badge);
            lblChess960Badge.BringToFront();
            toolTip.SetToolTip(lblChess960Badge, "Chess960 rules: castle by moving the king onto its rook.\nLoading a normal position (FEN, PGN, New Game) switches back to standard chess.");


        }

        /// <summary>The controls Views/BoardLayout arranges (null while the designer code runs).</summary>
        private Views.LayoutParts LayoutParts() => new(
            outerSplit, splitRightPanels, leftPanel, middlePanel, rightPanel,
            boardControl, evalBar, _materialTop, _materialBottom, _lblBlackEngineInfo, _lblWhiteEngineInfo,
            pnlBoardControls, lblTurn, cmbPieces, lblPieces, cmbBoardColor,
            new[] { btnNewGame, btnFlipBoard, btnTakeBack, btnPrevMove, btnNextMove, btnAutoPlay, btnPlayBot },
            new[] { btnEditPosition, btnTraining, btnMatch, btnTournament, btnChess960 }, btnStats, lblChess960Badge,
            lblFen, txtFen, btnLoadFen, btnCopyFen, btnSettings, lblStatus);

        #region Event Handlers

        private void OuterSplit_SplitterMoved(object? sender, SplitterEventArgs e) => _layout.OuterSplitterMoved(outerSplit.SplitterDistance);
        private void SplitRightPanels_SplitterMoved(object? sender, SplitterEventArgs e) => _layout.InnerSplitterMoved(splitRightPanels.SplitterDistance);
        private void LeftPanel_Resize(object? sender, EventArgs e) => _layout.ArrangeBoard();
        private void PnlBoardControls_Resize(object? sender, EventArgs e) => _layout.ArrangeToolbar(_chess960Active);


        private void BoardControl_MoveMade(object? sender, MoveEventArgs e)
        {
            // Stop an engine line playing out (a move made meanwhile is the user's).
            _nav.StopLineForMove();

            // Clear engine arrows and threat arrows (new analysis will redraw them)
            boardControl.ClearEngineArrows();
            boardControl.ClearThreatArrows();



            // Opening Training recreate phase — intercept before tree processing
            if (_opening.OnMoveMade(e)) return;

            // Puzzle Training — intercept player moves
            if (_puzzles.Active && !_puzzles.Locked)
            {
                PlayMoveSound(e.IsCapture, ConvertUciToSan(e.UciMove, boardControl.GetFEN()));
                _puzzles.ValidateMove(e.UciMove);
                return;
            }
            if (_puzzles.Active && _puzzles.Locked) return;

            _nav.MoveMade(e);
        }

        // Veto a legal-but-wrong puzzle/opening-training move before it commits to the board,
        // instead of letting MoveMade fire and undoing it afterward by reloading the position
        // (the old approach — see PuzzleController.RejectMove/OpeningController.OnMoveAttempted).
        private void BoardControl_MoveAttempted(object? sender, MoveAttemptEventArgs e)
        {
            // isNavigating marks every programmatic boardControl.MakeMove call in this
            // codebase (bot moves, live match moves, PGN import/replay, puzzle opponent
            // response) — only a live user click/drag should ever be vetoed here.
            if (isNavigating) return;

            if (_opening.OnMoveAttempted(e)) return;

            if (_puzzles.IsWrongMove(e.UciMove))
            {
                e.Cancel = true;
                _puzzles.RejectMove(e.ToRow, e.ToCol);
            }
        }

        internal async Task TriggerAutoAnalysis(bool clearHash = false)
        {
            if (_nav.AutoPlaying) return;
            if (_trainingGameActive) return;
            // _trainingGameActive only covers an actual training round/puzzle/drill in
            // progress — it's false while just browsing the Training/Drills panel (e.g.
            // selecting a Drills chapter from its dropdown), which let continuous
            // auto-analysis keep running and drawing engine arrows the whole time the panel
            // was open. Suppress it there too, except when a bot/match session is actively
            // running inside Training (drill-vs-bot, drill-watch) — those still want live
            // analysis assistance even though the panel stays visible throughout.
            if (_trainingUiVisible && !BotActive && !matchRunning) return;
            // A running game review suspends it (Modes/AnalysisController.TriggerAsync).
            await _analysis.TriggerAsync(clearHash);
        }

        private void BoardControl_BoardChanged(object? sender, EventArgs e)
        {
            UpdateFenDisplay();
            UpdateTurnLabel();
            UpdateMaterialStrips();
        }

        /// <summary>
        /// Turns Chess960 on or off for the board and the analysis engine together. Call it
        /// before loading the position: the board reads 960 castling rights (X-FEN KQkq =
        /// outermost rook) only in Chess960 mode. The engine's setoption waits for the same
        /// lock as analysis, so an analysis started right after still sees the new mode.
        /// </summary>
        private void SetChess960Mode(bool on)
        {
            if (_chess960Active == on && boardControl.Chess960Mode == on) return;
            _chess960Active = on;
            boardControl.Chess960Mode = on;
            _ = engineService?.SetChess960Async(on);
            _layout.ArrangeToolbar(_chess960Active);   // show/hide the Chess960 badge
        }

        /// <summary>The game's starting position: a Chess960 game restarts from its own start.</summary>
        private string GameStartFen() => _chess960Active ? moveTree.Root.FEN : GameSession.StartingFen;

        private void ResetPositionState(string fen)
        {
            moveTree.Clear(fen);
            moveListBox.ClearMoves();
            analysisOutput.Clear();
            evalBar?.Reset();
            _analysis.Cache.Clear();

            // A full position reset severs any link to a previously-loaded library game —
            // without this, editing the position after opening a saved game (Position Editor
            // Apply, or loading a fresh FEN) then clicking "Save to Library" would reuse the
            // old game's id and silently overwrite it with the unrelated new position.
            _libraryGameId = "";
        }

        private void BtnNewGame_Click(object? sender, EventArgs e)
        {
            CancelClassification();
            _nav.StopAutoPlay();
            if (BotActive) StopBotMode();
            boardControl.ClearEngineArrows();
            boardControl.ClearMoveAnnotation();

            // Leaving Chess960 mode → reset engine flag and board mode
            SetChess960Mode(false);

            boardControl.ResetBoard();
            ResetPositionState(boardControl.GetFEN());
            _analysis.Review = null;
            _analysis.ReviewLookup = null;
            consoleFormatter?.SetActiveClassification(null);
            _pgnHeaders = new(); _importedFinalFen = null;
            _match.ClearPlayers();
            _lblBlackEngineInfo.Visible = false;
            _lblWhiteEngineInfo.Visible = false;
            _libraryGameId = "";
            UpdateFenDisplay();
            UpdateTurnLabel();
            lblStatus.Text = "New game started";
            _ = TriggerAutoAnalysis(clearHash: true);
        }

        private void BtnChess960_Click(object? sender, EventArgs e)
        {
            if (!RequireMatchNotRunning("Stop the match first")) return;
            ShowChess960Dialog();
        }

        private async void ShowChess960Dialog()
        {
            // Open on the position being played, so restarting it (or seeing which one it is) is one click.
            int? current = _chess960Active ? Chess960Service.FindStartPosition(moveTree.Root.FEN) : null;
            using var browser = new Chess960BrowserDialog(ThemeService.IsDarkTheme(config?.Theme), current);
            if (browser.ShowDialog(this) != DialogResult.OK) return;

            int position = browser.SelectedPosition;
            await StartChess960GameAsync(position);

            if (browser.StartBot)
            {
                if (string.IsNullOrEmpty(config?.SelectedEngine))
                {
                    lblStatus.Text = "No engine configured — click ⚙ to set up";
                    return;
                }
                var settings = AskBotSettings(owner: this);
                if (settings == null) return;
                var controller = new BotModeController(this);
                CurrentModeController = controller;
                await controller.Enter(settings, resetBoard: false);
            }
        }

        private async Task StartChess960GameAsync(int position)
        {
            CancelClassification();
            _nav.StopAutoPlay();
            if (BotActive) StopBotMode();
            // Was missing — Training has no equivalent toolbar-button block like Match's
            // "Stop the match first", so without this a Chess960 position could be loaded
            // out from under an active drill/puzzle/opening round, leaving _trainingGameActive
            // and the training timer running against a board the panel no longer matches.
            if (_trainingUiVisible) StopTraining();

            string fen = Chess960Service.GetStartFen(position);

            boardControl.ClearEngineArrows();
            boardControl.ClearMoveAnnotation();
            SetChess960Mode(true);
            boardControl.LoadFEN(fen);

            ResetPositionState(fen);
            _analysis.Review = null;
            _analysis.ReviewLookup = null;
            consoleFormatter?.SetActiveClassification(null);
            _pgnHeaders = new(); _importedFinalFen = null;
            _match.ClearPlayers();
            _lblBlackEngineInfo.Visible = false;
            _lblWhiteEngineInfo.Visible = false;
            _libraryGameId = "";
            UpdateFenDisplay();
            UpdateTurnLabel();
            lblStatus.Text = $"Chess 960 — Position {position} (SP-{position})";

            // Enable Chess960 in the engine — must be done while engine is idle
            if (engineService != null)
                await engineService.SetChess960Async(true);

            _ = TriggerAutoAnalysis(clearHash: true);
        }


        private async void BtnSettings_Click(object? sender, EventArgs e)
        {
            // Snapshot analysis-relevant settings before the dialog modifies config
            string prevEngine = config.SelectedEngine;
            int prevDepth = config.EngineDepth;
            string prevTheme = config.Theme;

            using var settingsForm = new SettingsForm(config);
            if (settingsForm.ShowDialog() == DialogResult.OK)
            {
                bool engineChanged = config.SelectedEngine != prevEngine;
                // The cache holds the engine's output only (lines, evals, WDL, depth); play
                // style, aggressiveness and explanations are applied when a result is shown,
                // so they keep it (changing them used to empty it: every position analysed again).
                bool analysisSettingsChanged = engineChanged
                    || config.EngineDepth != prevDepth;

                if (engineChanged)
                {
                    engineService?.Dispose();
                    engineService = new ChessEngineService(config);
                }
                // consoleFormatter/openingBookService read the same shared `config` instance
                // by reference, so they already see the new values without being rebuilt —
                // rebuilding consoleFormatter here used to leak a RichTextBox event
                // subscription every time Settings closed with OK.
                ExplanationFormatter.LoadFromConfig(config);
                ApplyTheme();
                if (config.Theme != prevTheme)
                {
                    consoleFormatter?.Clear();
                    _ = TriggerAutoAnalysis();
                }
                _layout.ArrangeBoard();
                boardControl.SetSquareColors(
                    ColorTranslator.FromHtml(config.LightSquareColor),
                    ColorTranslator.FromHtml(config.DarkSquareColor));
                _pickers!.ListBoardColors(); // re-sync preset selector after custom color edits
                boardControl.ShowSquareLabels = config.ShowSquareLabels;
                boardControl.HideCoordinates  = !config.ShowCoordinates;
                boardControl.ShowLastMoveHighlight = config.ShowLastMoveHighlight;
                boardControl.ShowLegalMoves = config.ShowLegalMoves;
                boardControl.MovementMode = config.MovementMode;
                _layout.ApplyPanelLayout(config.PanelLayout);
                if (!config.ShowThreatArrows) boardControl.ClearThreatArrows();
                if (_evalGraph != null) _evalGraph.Visible = config.ShowEvalGraph;
                boardControl.AnimationDurationMs = config.AnimationDurationMs;
                ApplyBoardFxFromConfig();

                // Only clear cache when settings that affect analysis results change
                if (analysisSettingsChanged)
                    _analysis.Cache.Clear();

                if (engineChanged)
                    await InitializeEngineAsync();
            }
        }

        private void BtnFlipBoard_Click(object? sender, EventArgs e)
        {
            boardControl.FlipBoard();
            UpdateMaterialStrips();
            _layout.ArrangeBoard();
        }

        private void BtnTakeBack_Click(object? sender, EventArgs e) => _nav.TakeBack();
        private void BtnPrevMove_Click(object? sender, EventArgs e) => _nav.Previous();
        private void BtnNextMove_Click(object? sender, EventArgs e) => _nav.Next();
        private void BtnAutoPlay_Click(object? sender, EventArgs e) => _nav.ToggleAutoPlay();

        private void BtnLoadFen_Click(object? sender, EventArgs e)
        {
            string fen = txtFen.Text.Trim();
            if (!string.IsNullOrEmpty(fen))
            {
                CancelClassification();
                try
                {
                    // The FEN decides the rules, never the previous position: castling rights
                    // only Chess960 allows (king off e1/e8, rook off a/h, or file letters)
                    // mean Chess960, anything else standard chess. Castling is the only rule
                    // the two differ in, and with the king and rooks on their standard squares
                    // a 960 castle ends exactly like a standard one, so nothing is lost. (This
                    // used to only switch INTO 960: a normal FEN loaded after a 960 game kept
                    // 960 rules, and e1-g1 castling was refused.)
                    SetChess960Mode(Chess960Service.IsChess960Position(fen));
                    boardControl.LoadFEN(fen);
                    ResetPositionState(fen);
                    UpdateTurnLabel();
                    lblStatus.Text = "Position loaded from FEN";
                    _ = TriggerAutoAnalysis(clearHash: true);
                }
                catch (Exception ex)
                {
                    lblStatus.Text = $"Invalid FEN: {ex.Message}";
                }
            }
        }

        private void LoadFenIntoBoard(string fen)
        {
            CancelClassification();
            try
            {
                boardControl.LoadFEN(fen);
                ResetPositionState(fen);
                UpdateTurnLabel();
                UpdateFenDisplay();
                lblStatus.Text = "Position loaded";
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Invalid position: {ex.Message}";
            }
        }

        private async void BtnEditPosition_Click(object? sender, EventArgs e)
        {
            // The Position Editor has no Chess960 awareness at all (standard K/Q/k/q
            // castling letters only, no rook-file tracking) — opening it on a Chess960
            // position silently drops the real castling rights and, on Apply, hands back
            // a FEN that corrupts them (GameSession assumes default a/h-file rooks once
            // Chess960Mode + standard castling letters combine). Blocking entry here is
            // cheaper and safer than teaching the editor Shredder-FEN for this pass.
            if (_chess960Active)
            {
                lblStatus.Text = "Position Editor doesn't support Chess 960 positions yet";
                return;
            }

            // Was "matchRunning || _botModeActive" — silently missed Training despite the
            // message below implying any active mode should block this. Closed as part of
            // introducing AppMode (AppMode.cs), not a deliberate pre-existing restriction.
            if (!RequireAnalysisMode("Stop current mode before editing position")) return;

            string currentFen = boardControl.GetFEN();
            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            string templateSet = config?.SelectedSite ?? "Lichess";
            string templatesPath = config?.GetTemplatesPath() ?? "Templates";

            using var editor = new PositionEditorForm(currentFen, templateSet, isDark, templatesPath);
            if (editor.ShowDialog(this) == DialogResult.OK)
            {
                // Cancel any in-progress analysis
                _analysis.Cancel();

                LoadFenIntoBoard(editor.ResultFen);

                // Restart engine clean — guarantees fresh state for any custom position
                if (engineService != null)
                {
                    lblStatus.Text = "Restarting engine...";
                    await engineService.RestartAsync();
                }

                _ = TriggerAutoAnalysis();
            }
        }

        private void BtnCopyFen_Click(object? sender, EventArgs e)
        {
            string fen = boardControl.GetFEN();
            try { Clipboard.SetText(fen); }
            catch { Clipboard.SetDataObject(fen, true); }
            lblStatus.Text = "FEN copied to clipboard";
        }


        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_trainingGameActive) return base.ProcessCmdKey(ref msg, keyData);

            // Intercept arrow keys before they're used for control navigation.
            // Navigation keys are allowed during a running match — they browse the move
            // tree (safe: live moves always extend the match's own anchor, not wherever
            // the viewer navigated, see MatchController.LiveAnchor) — but Ctrl+N would start a brand
            // new game out from under a running match, so that one still needs the guard.
            // Each shortcut works only while its button does: the modes grey buttons out
            // (Bot, Match, the Training panel), and the keys used to bypass that, e.g. Ctrl+N
            // ended a bot game or started a new game under the Training panel.
            bool canNavigate = btnPrevMove.Enabled && btnNextMove.Enabled;
            switch (keyData)
            {
                case Keys.Left when canNavigate:
                    _nav.Previous();
                    return true;
                case Keys.Right when canNavigate:
                    if (_nav.AutoPlaying) _nav.StopAutoPlay();
                    _nav.Next();
                    return true;
                case Keys.Up when canNavigate:
                    // Navigate to previous variation at same level
                    _nav.Variation(-1);
                    return true;
                case Keys.Down when canNavigate:
                    // Navigate to next variation at same level
                    _nav.Variation(1);
                    return true;
                case Keys.Home when canNavigate:
                    _nav.ToStart();
                    return true;
                case Keys.End when canNavigate:
                    _nav.ToEnd();
                    return true;
                case Keys.N | Keys.Control when btnNewGame.Enabled:
                    BtnNewGame_Click(this, EventArgs.Empty);
                    return true;
                case Keys.F | Keys.Control when btnFlipBoard.Enabled:
                    BtnFlipBoard_Click(this, EventArgs.Empty);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        internal void UpdateMaterialStrips() => _layout.ShowMaterial();

        private void AnalysisBoardForm_KeyDown(object? sender, KeyEventArgs e)
        {
            // Arrow keys and Home/End are handled in ProcessCmdKey
            var focused = Control.FromHandle(GetFocus());
            if (e.KeyCode == Keys.Back && focused is not (TextBox or NumericUpDown or RichTextBox or ComboBox))
            {
                BtnTakeBack_Click(sender, e);
                e.Handled = true;
            }
        }

        #endregion







    }
}
