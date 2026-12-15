using System.Globalization;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What the Engine Match panel asks for when Start is pressed.</summary>
    internal sealed record MatchSetup(
        string WhiteFile, string BlackFile, EngineMatchTimeControl TimeControl, int Games,
        bool Adjudicate, bool FromPosition,
        bool Chess960, string Chess960PositionText,
        bool UseBook, bool BookChoose, OpeningEntry? Opening);

    /// <summary>What an engine match needs from the window that shows it.</summary>
    internal interface IMatchHost
    {
        AppConfig Config { get; }
        MoveTree Tree { get; }
        /// <summary>The match log (the analysis console).</summary>
        RichTextBox Log { get; }
        ChessEngineService? AnnotatorEngine { get; }
        /// <summary>The named openings (ECO catalog) that book openings are picked from.</summary>
        IReadOnlyList<OpeningEntry> OpeningCatalog { get; }
        bool Chess960Active { get; }
        string BoardFen { get; }

        /// <summary>Runs <paramref name="action"/> on the window's thread (match events come from the engines' threads).</summary>
        void RunOnUi(Action action);
        void SetStatus(string text);
        void SetChess960Mode(bool on);
        void LoadBoard(string fen);
        /// <summary>The Engine Match panel's Auto-save PGN box (read when each game ends).</summary>
        bool AutoSavePgnChecked { get; }
        /// <summary>Stops a running game review (move classification).</summary>
        void CancelReview();
        /// <summary>A new game: empty the move list, the analysis cache and the book arrows; refill the list from the tree when it holds the opening.</summary>
        void ClearForNewGame(bool refillMoveList);
        void SetNavigating(bool on);
        /// <summary>The live move lands on the board the viewer is following (with its sound).</summary>
        void PlayLiveMove(string uciMove, string san);
        void AnimateMove(string uciMove);
        /// <summary>FEN box, side to move and eval bar for the live position.</summary>
        void ShowLivePosition(string? eval);
        /// <summary>Rebuilds the move list, following the live game or keeping the viewer's scroll.</summary>
        void RefreshMoveList(bool followLive);
        void ShowEval(string eval);
        /// <summary>Keeps a live position's analysis, so visiting it shows the lines at once.</summary>
        void KeepAnalysis(string fen, CachedAnalysis analysis);
        /// <summary>The match is over: searches its positions to the full depth where the next move came too soon.</summary>
        void FinishAnalysis();
        void RefreshEvalGraph();
        void ShowPlayers(EngineProfile? white, EngineProfile? black, string whiteFile, string blackFile);
        void ShowClocks(long whiteMs, long blackMs, bool whiteToMove);
        void ShowNoClocks();
        void ShowSeriesScore(string text);
        /// <summary>The Engine Match panel and toolbar while a match runs (or after it stopped).</summary>
        void ShowMatchRunning(bool running);
        void UpdateModeGating();
        void ShowResult(MatchOutcome outcome);
        /// <summary>A drill's Watch Engines game has ended: back to the drill panel.</summary>
        void WatchFinished();
        string ToSan(string uciMove, string fenBefore);
        string ExportPgn();
        /// <summary>Plays an opening's SAN moves from the start into the move tree; returns the position reached.</summary>
        string PlayOpeningIntoTree(string sanMoves);
    }

    /// <summary>
    /// An engine match (one game or a series, Engine Match panel) or a drill's Watch Engines
    /// game: owns the match service, the series (score, colours, Chess960 positions), the
    /// players, the live game's tip and transcript while the viewer browses, and the end of
    /// each game (log, ratings, auto-save, next game). Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class MatchController : IDisposable
    {
        private readonly IMatchHost _host;
        private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 100 };
        private readonly RepetitionTracker _watchRepetitions = new();
        private readonly Random _random = new();
        private OpeningEntry? _gameOpening;     // the opening the current game starts with
        private OpeningEntry? _randomOpening;   // a random one, kept for two games of a series
        private EngineMatchService? _service;
        private MatchSetup? _setup;
        private double? _previousEval;
        private bool _awaitingAnimation;

        // Series
        private int _seriesTotal = 1;
        private int _seriesPlayed;
        private double _eng1Score, _eng2Score;
        private string _eng1File = "", _eng2File = "", _currentWhiteFile = "";
        private string _seriesStartFen = "";
        private bool _series960Random;
        private int _match960Position = -1;

        public MatchController(IMatchHost host)
        {
            _host = host;
            _clockTimer.Tick += (_, _) =>
            {
                if (_service?.IsRunning != true) return;
                _host.ShowClocks(_service.WhiteRemainingMs, _service.BlackRemainingMs, _service.WhiteToMove);
            };
        }

        /// <summary>A match (or Watch Engines game) is being played.</summary>
        public bool Running { get; private set; }
        /// <summary>The engines are actually playing (false between Start and the first move's set-up).</summary>
        public bool ServiceRunning => _service?.IsRunning == true;
        /// <summary>A drill's Watch Engines game.</summary>
        public bool Watching { get; private set; }

        /// <summary>
        /// The live game's tip, independent of the move the viewer is on: they can browse the
        /// game while the engines keep playing. Null when no match is running.
        /// </summary>
        public MoveNode? LiveAnchor { get; private set; }
        /// <summary>The annotator's latest eval of the live position, shown again on returning to it.</summary>
        public string? LiveEval { get; private set; }
        /// <summary>
        /// The match log's own copy: browsing lets the console show a single position's analysis
        /// instead, and returning to the live game puts this back.
        /// </summary>
        public System.Text.StringBuilder Transcript { get; } = new();

        // The current game's players (also used by PGN export and game review).
        /// <summary>The Match panel is open (the Match button; it takes turns with Training).</summary>
        public bool PanelOpen { get; set; }

        public string WhiteName { get; private set; } = "";
        public string BlackName { get; private set; } = "";
        public string WhiteFile { get; private set; } = "";
        public string BlackFile { get; private set; } = "";
        public int WhiteElo { get; private set; }
        public int BlackElo { get; private set; }

        /// <summary>The position no longer comes from a match (new game, import, edit).</summary>
        public void ClearPlayers()
        {
            WhiteName = BlackName = WhiteFile = BlackFile = "";
        }

        public bool IsOnLiveLine(MoveNode node)
        {
            for (var n = LiveAnchor; n != null; n = n.Parent)
                if (n == node) return true;
            return false;
        }

        /// <summary>Stops the game being played (Stop button, closing Training, ...).</summary>
        public void Stop() => _service?.StopMatch();

        /// <summary>The board finished animating a live move: the next engine may move.</summary>
        public void AnimationCompleted()
        {
            if (!_awaitingAnimation) return;
            _awaitingAnimation = false;
            _service?.NotifyAnimationCompleted();
        }

        /// <summary>
        /// The window is closing: the match is cancelled, and its end no longer reaches the
        /// window (it came back to controls already gone).
        /// </summary>
        public void Dispose()
        {
            _clockTimer.Dispose();
            ReleaseService();
        }

        /// <summary>Stops listening to the match service, then disposes it.</summary>
        private void ReleaseService()
        {
            if (_service == null) return;
            _service.OnMovePlayed -= OnMovePlayed;
            _service.OnClockUpdated -= OnClockUpdated;
            _service.OnMatchEnded -= OnMatchEnded;
            _service.OnStatusChanged -= OnStatusChanged;
            _service.OnAnnotatorEvalUpdated -= OnAnnotatorEvalUpdated;
            _service.OnPositionAnalysed -= OnPositionAnalysed;
            _service.Dispose();
            _service = null;
        }

        // ── Engine Match ─────────────────────────────────────────────────

        public async Task StartAsync(MatchSetup setup)
        {
            var config = _host.Config;
            _setup = setup;
            _randomOpening = null;
            WhiteName = Path.GetFileNameWithoutExtension(setup.WhiteFile);
            BlackName = Path.GetFileNameWithoutExtension(setup.BlackFile);

            config.EngineProfiles.TryGetValue(setup.WhiteFile, out var whiteProfile);
            config.EngineProfiles.TryGetValue(setup.BlackFile, out var blackProfile);
            WhiteElo = whiteProfile?.Elo ?? 0;
            BlackElo = blackProfile?.Elo ?? 0;
            WhiteFile = setup.WhiteFile;
            BlackFile = setup.BlackFile;
            _host.ShowPlayers(whiteProfile, blackProfile, setup.WhiteFile, setup.BlackFile);

            _seriesTotal = setup.Games;
            _seriesPlayed = 0;
            _eng1Score = _eng2Score = 0;
            _eng1File = setup.WhiteFile;
            _eng2File = setup.BlackFile;
            _currentWhiteFile = setup.WhiteFile;
            _host.ShowSeriesScore("");

            string enginesPath = config.GetEnginesPath();
            string whitePath = Path.Combine(enginesPath, setup.WhiteFile);
            string blackPath = Path.Combine(enginesPath, setup.BlackFile);
            if (!File.Exists(whitePath) || !File.Exists(blackPath))
            {
                _host.SetStatus("Engine file not found");
                return;
            }

            var tc = setup.TimeControl;

            int? chosen960 = null;
            string posText = setup.Chess960PositionText.Trim();
            if (setup.Chess960 && !setup.FromPosition && posText.Length > 0)
            {
                if (!int.TryParse(posText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sp) || sp < 0 || sp > 959)
                {
                    _host.SetStatus("Chess960 position must be a number from 0 to 959 (or empty for random)");
                    return;
                }
                chosen960 = sp;
            }

            // The current position, a Chess960 start, or the standard start.
            string startFen;
            _series960Random = false;
            _match960Position = -1;
            if (setup.FromPosition)
            {
                // Played under Chess960 rules if chosen, or if the board already is in
                // Chess960 mode (e.g. from the position browser).
                if (setup.Chess960) _host.SetChess960Mode(true);
                startFen = _host.BoardFen;
            }
            else if (setup.Chess960)
            {
                _series960Random = chosen960 == null;
                _match960Position = chosen960 ?? Chess960Service.GetRandomPosition();
                _host.SetChess960Mode(true);
                startFen = Chess960Service.GetStartFen(_match960Position);
                _host.LoadBoard(startFen);
            }
            else
            {
                _host.SetChess960Mode(false);
                startFen = GameSession.StartingFen;
                _host.LoadBoard(startFen);
            }
            _seriesStartFen = startFen;

            var (bookStartFen, bookReady) = PrepareGame(startFen);
            startFen = bookStartFen;

            var log = _host.Log;
            log.Clear();
            log.SelectionColor = log.ForeColor;
            log.AppendText($"Engine Match: {EngineLabel(setup.WhiteFile, true)} vs {EngineLabel(setup.BlackFile, true)}\n");
            if (_seriesTotal > 1)
                log.AppendText($"Series: {_seriesTotal} games\n");
            log.AppendText($"Time Control: {tc}\n");
            string arbiterFile = Path.GetFileName(config.SelectedEngine ?? "");
            log.AppendText($"Arbiter: {EngineLabel(arbiterFile, false)} (depth {config.EngineDepth})\n");
            if (setup.FromPosition)
                log.AppendText("Starting from custom position\n");
            if (_match960Position >= 0)
                log.AppendText($"Chess960 position {_match960Position}{(_series960Random ? " (random)" : "")}\n");
            if (bookReady) log.AppendText(OpeningLine());
            log.AppendText("\n");
            Transcript.Clear();
            Transcript.Append(log.Text);

            Running = true;
            _host.ShowMatchRunning(true);

            CreateService(waitForAnimation: config.ShowAnimations, adjudicate: setup.Adjudicate);
            ShowStartClocks(tc);
            _clockTimer.Start();

            // Live moves always extend from here, wherever the viewer navigates.
            LiveAnchor = _host.Tree.CurrentNode;
            LiveEval = null;

            await _service!.StartMatchAsync(whitePath, blackPath, setup.WhiteFile, setup.BlackFile, tc, startFen,
                chess960: _host.Chess960Active);
        }

        /// <summary>
        /// Sets up the board and move tree for a game from <paramref name="startFen"/>, with the
        /// book opening when one is used: its moves go into the move tree from move 1. Returns
        /// the position the engines start from.
        /// </summary>
        private (string startFen, bool bookReady) PrepareGame(string startFen)
        {
            var setup = _setup!;
            // Only from the standard start (not a custom position), and never in Chess960:
            // the openings are standard chess.
            _gameOpening = null;
            if (setup.UseBook && !setup.FromPosition && !_host.Chess960Active)
            {
                if (setup.BookChoose)
                    _gameOpening = setup.Opening;
                else
                {
                    // Random: a named opening from the catalog, played in full like a chosen
                    // one (it used to be the Polyglot book's top two moves: always 1.e4 c5).
                    // Kept for two games so both engines play it with each colour, then a new one.
                    if (_randomOpening == null || _seriesPlayed % 2 == 0) _randomOpening = PickRandomOpening();
                    _gameOpening = _randomOpening;
                }
            }
            bool bookReady = _gameOpening != null;
            if (bookReady) startFen = _host.PlayOpeningIntoTree(_gameOpening!.Moves);

            _host.CancelReview();
            if (!bookReady) _host.Tree.Clear(startFen);
            _host.ClearForNewGame(refillMoveList: bookReady);
            return (startFen, bookReady);
        }

        private OpeningEntry? PickRandomOpening()
        {
            var openings = _host.OpeningCatalog.Where(o => !string.IsNullOrWhiteSpace(o.Moves)).ToList();
            return openings.Count > 0 ? openings[_random.Next(openings.Count)] : null;
        }

        /// <summary>"Opening: B90  Sicilian Defense: Najdorf Variation (random)", or "" with no opening.</summary>
        private string OpeningLine()
            => _gameOpening == null ? ""
             : $"Opening: {_gameOpening.Eco}  {_gameOpening.Name}{(_setup!.BookChoose ? "" : " (random)")}\n";

        private async Task StartNextSeriesGameAsync()
        {
            var setup = _setup!;
            var config = _host.Config;
            // The game that just ended cleared this; the series goes on.
            Running = true;
            _host.UpdateModeGating();

            // Colours swap every game.
            bool eng1IsWhite = _seriesPlayed % 2 == 0;
            string whiteFile = eng1IsWhite ? _eng1File : _eng2File;
            string blackFile = eng1IsWhite ? _eng2File : _eng1File;
            _currentWhiteFile = whiteFile;

            WhiteFile = whiteFile;
            BlackFile = blackFile;
            WhiteName = Path.GetFileNameWithoutExtension(whiteFile);
            BlackName = Path.GetFileNameWithoutExtension(blackFile);

            config.EngineProfiles.TryGetValue(whiteFile, out var whiteProfile);
            config.EngineProfiles.TryGetValue(blackFile, out var blackProfile);
            WhiteElo = whiteProfile?.Elo ?? 0;
            BlackElo = blackProfile?.Elo ?? 0;
            _host.ShowPlayers(whiteProfile, blackProfile, whiteFile, blackFile);

            string enginesPath = config.GetEnginesPath();
            string whitePath = Path.Combine(enginesPath, whiteFile);
            string blackPath = Path.Combine(enginesPath, blackFile);
            if (!File.Exists(whitePath) || !File.Exists(blackPath))
            {
                Running = false;
                _host.ShowMatchRunning(false);
                return;
            }

            var tc = setup.TimeControl;

            // Random Chess960 series: a new position after each pair of games (same position,
            // colours swapped, then the next one).
            if (_series960Random && _seriesPlayed % 2 == 0)
            {
                _match960Position = Chess960Service.GetRandomPosition();
                _seriesStartFen = Chess960Service.GetStartFen(_match960Position);
            }

            string startFen = _seriesStartFen;
            _host.LoadBoard(startFen);
            (startFen, _) = PrepareGame(startFen);

            string position960 = _match960Position >= 0 ? $"Chess960 position {_match960Position}\n" : "";
            string openingLine = setup.BookChoose ? "" : OpeningLine();   // a random one may change
            string gameHeader = $"\n— Game {_seriesPlayed + 1}/{_seriesTotal}: {EngineLabel(whiteFile, true)} (W) vs {EngineLabel(blackFile, true)} (B) —\n{position960}{openingLine}\n";
            _host.Log.AppendText(gameHeader);
            Transcript.Append(gameHeader);

            CreateService(waitForAnimation: config.ShowAnimations, adjudicate: setup.Adjudicate);
            ShowStartClocks(tc);
            _clockTimer.Start();
            LiveAnchor = _host.Tree.CurrentNode;
            LiveEval = null;
            await _service!.StartMatchAsync(whitePath, blackPath, WhiteName, BlackName, tc, startFen, chess960: _host.Chess960Active);
        }

        // ── Drill Watch Engines ──────────────────────────────────────────

        /// <summary>
        /// A drill's Watch Engines game from <paramref name="fen"/> at 60+0 (the caller has set
        /// up the board, move tree and drill panel).
        /// </summary>
        public async Task StartWatchAsync(string chapterName, string fen, string whiteFile, string blackFile)
        {
            var config = _host.Config;
            string enginesPath = config.GetEnginesPath();
            string whitePath = Path.Combine(enginesPath, whiteFile);
            string blackPath = Path.Combine(enginesPath, blackFile);

            config.EngineProfiles.TryGetValue(whiteFile, out var wProf);
            config.EngineProfiles.TryGetValue(blackFile, out var bProf);
            WhiteName = !string.IsNullOrEmpty(wProf?.DisplayName) ? wProf!.DisplayName : Path.GetFileNameWithoutExtension(whiteFile);
            BlackName = !string.IsNullOrEmpty(bProf?.DisplayName) ? bProf!.DisplayName : Path.GetFileNameWithoutExtension(blackFile);
            WhiteElo = wProf?.Elo ?? 0;
            BlackElo = bProf?.Elo ?? 0;
            WhiteFile = whiteFile;
            BlackFile = blackFile;

            // A single game.
            _setup = null;
            _seriesTotal = 1;
            _seriesPlayed = 0;
            _eng1Score = _eng2Score = 0;
            _eng1File = whiteFile;
            _eng2File = blackFile;
            _currentWhiteFile = whiteFile;
            _host.ShowSeriesScore("");

            _watchRepetitions.Reset(fen);

            var log = _host.Log;
            log.AppendText($"Engine Watch — {chapterName}\n");
            log.AppendText($"{WhiteName} vs {BlackName}  |  60+0\n\n");
            Transcript.Clear();
            Transcript.Append(log.Text);

            CreateService(waitForAnimation: null, adjudicate: null);
            _host.ShowPlayers(wProf, bProf, whiteFile, blackFile);

            var tc = new EngineMatchTimeControl
            {
                Type = TimeControlType.TotalPlusIncrement,
                TotalTimeMs = 60_000,
                IncrementMs = 0
            };

            _clockTimer.Start();
            Running = true;
            _host.UpdateModeGating();
            LiveAnchor = _host.Tree.CurrentNode;
            LiveEval = null;

            await _service!.StartMatchAsync(whitePath, blackPath, WhiteName, BlackName, tc, fen);
        }

        /// <summary>Marks a Watch Engines game as starting (before the board is set up for it).</summary>
        public void BeginWatch() => Watching = true;

        // ── The match service and its events ────────────────────────────

        private void CreateService(bool? waitForAnimation, bool? adjudicate)
        {
            var config = _host.Config;
            _service?.Dispose();
            _service = new EngineMatchService(config);
            _previousEval = null;   // for brilliant-move detection
            _service.OnMovePlayed += OnMovePlayed;
            _service.OnClockUpdated += OnClockUpdated;
            _service.OnMatchEnded += OnMatchEnded;
            _service.OnStatusChanged += OnStatusChanged;
            _service.OnAnnotatorEvalUpdated += OnAnnotatorEvalUpdated;
            _service.OnPositionAnalysed += OnPositionAnalysed;
            _service.AnnotatorLines = 3;   // what the analysis console shows
            if (waitForAnimation.HasValue) _service.WaitForAnimation = waitForAnimation.Value;
            _service.AnnotatorEngine = _host.AnnotatorEngine;
            _service.AnnotatorDepth = config.EngineDepth;
            if (adjudicate.HasValue) _service.AdjudicationEnabled = adjudicate.Value;
        }

        private void ShowStartClocks(EngineMatchTimeControl tc)
        {
            if (tc.Type == TimeControlType.TotalPlusIncrement || tc.Type == TimeControlType.RepeatingPeriod)
                _host.ShowClocks(tc.TotalTimeMs, tc.TotalTimeMs, true);
            else
                _host.ShowNoClocks();
        }

        private void OnMovePlayed(string uciMove, string fen, long moveTimeMs, string? eval)
            => _host.RunOnUi(() => MovePlayed(uciMove, fen, moveTimeMs, eval));

        private void MovePlayed(string uciMove, string fen, long moveTimeMs, string? eval)
        {
            var tree = _host.Tree;
            _host.SetNavigating(true);
            try
            {
                // The live game's position is LiveAnchor, not tree.CurrentNode (the viewer may
                // be browsing an earlier move), and the new position is the match's own FEN,
                // never the board's (which may show a browsed position).
                bool wasFollowingLive = tree.CurrentNode == LiveAnchor;
                string fenBeforeMove = LiveAnchor!.FEN;
                string san = _host.ToSan(uciMove, fenBeforeMove);

                string brilliantSymbol = "";
                string? brilliantExplanation = null;
                double? currentEval = null;
                if (!string.IsNullOrEmpty(eval))
                {
                    currentEval = MovesExplanation.ParseEvaluation(eval);
                    if (currentEval.HasValue)
                    {
                        var (isBrilliant, explanation) = ConsoleOutputFormatter.IsBrilliantMove(
                            fenBeforeMove, uciMove, currentEval.Value, _previousEval);
                        if (isBrilliant)
                        {
                            brilliantSymbol = "!!";
                            brilliantExplanation = explanation;
                        }
                    }
                }

                // The live line always grows at its tip, wherever the viewer is.
                string sanWithSymbol = san + brilliantSymbol;
                var newNode = MoveTree.AddMoveAt(LiveAnchor, uciMove, sanWithSymbol, fen);
                LiveAnchor = newNode;
                if (currentEval.HasValue) newNode.Evaluation = currentEval.Value;

                if (wasFollowingLive)
                {
                    // Following the live tip: the view moves with it (and only then a sound).
                    tree.CurrentNode = newNode;
                    _host.PlayLiveMove(uciMove, san);
                    if (_host.Config.ShowAnimations)
                    {
                        _awaitingAnimation = true;
                        _host.AnimateMove(uciMove);
                    }
                    _host.ShowLivePosition(eval);
                }
                if (!string.IsNullOrEmpty(eval)) LiveEval = eval;
                // Browsing elsewhere: the board and labels stay on the browsed position; the
                // move is in the tree, so Next / the move list pick it up.

                _host.RefreshMoveList(followLive: wasFollowingLive);

                _previousEval = currentEval;

                // Watch Engines ends a threefold repetition itself.
                bool threefold = false;
                if (Watching && _watchRepetitions.Record(fen) >= 3)
                {
                    threefold = true;
                    _service?.StopMatch();
                }

                double timeSec = moveTimeMs / 1000.0;
                string evalStr = !string.IsNullOrEmpty(eval) ? $" [{eval}]" : "";
                string timeStr = $"({timeSec.ToString("F1", CultureInfo.InvariantCulture)}s)";
                string brilliantStr = !string.IsNullOrEmpty(brilliantExplanation) ? $" {brilliantExplanation}" : "";
                string moveLogText = newNode.IsWhiteMove
                    ? $"{newNode.MoveNumber}. {sanWithSymbol}{evalStr}{brilliantStr} {timeStr}  "
                    : $"{sanWithSymbol}{evalStr}{brilliantStr} {timeStr}\n";
                Transcript.Append(moveLogText);
                if (threefold) Transcript.Append("\nDraw — threefold repetition\n");

                if (wasFollowingLive)
                {
                    var log = _host.Log;
                    log.AppendText(moveLogText);
                    if (threefold) log.AppendText("\nDraw — threefold repetition\n");
                    log.ScrollToCaret();
                }
            }
            finally
            {
                _host.SetNavigating(false);
            }
        }

        private void OnClockUpdated(long whiteMs, long blackMs, bool whiteToMove)
            => _host.RunOnUi(() => _host.ShowClocks(whiteMs, blackMs, whiteToMove));

        private void OnStatusChanged(string status) => _host.RunOnUi(() => _host.SetStatus(status));

        private void OnAnnotatorEvalUpdated(string eval) => _host.RunOnUi(() =>
        {
            // The annotator evaluates the live position; while the viewer browses, the bar
            // shows the browsed position instead, and the live eval returns with them.
            LiveEval = eval;
            if (_host.Tree.CurrentNode == LiveAnchor) _host.ShowEval(eval);
        });

        // The annotator's search of a live position has ended. Its lines are the analysis the
        // console shows when the viewer visits the move; its eval replaces the first, shallow one
        // the move was given, so the graph and the console agree.
        private void OnPositionAnalysed(string fen, CachedAnalysis analysis) => _host.RunOnUi(() =>
        {
            analysis.Provisional = analysis.Depth < _host.Config.EngineDepth;
            _host.KeepAnalysis(fen, analysis);
            if (LiveAnchor?.FEN != fen || MovesExplanation.ParseEvaluation(analysis.Evaluation) is not double eval) return;
            LiveAnchor.Evaluation = eval;
            _host.RefreshEvalGraph();
        });

        private void OnMatchEnded(EngineMatchResult result) => _host.RunOnUi(() => MatchEnded(result));

        private void MatchEnded(EngineMatchResult result)
        {
            var config = _host.Config;
            var log = _host.Log;
            _clockTimer.Stop();
            Running = false;

            log.AppendText($"\n\n{result.GetResultString()}\n");
            if (result.TimeControl == TimeControlType.TotalPlusIncrement &&
                result.Termination != MatchTermination.UserStopped)
            {
                log.AppendText($"White remaining: {FormatClock(result.WhiteTimeRemainingMs)}\n");
                log.AppendText($"Black remaining: {FormatClock(result.BlackTimeRemainingMs)}\n");
            }

            if (WhiteElo > 0 && BlackElo > 0 && result.Outcome != MatchOutcome.Interrupted)
                LogRatingChanges(result);

            log.ScrollToCaret();
            _host.SetStatus(result.GetResultString());
            _host.ShowResult(result.Outcome);

            if (_host.AutoSavePgnChecked && result.Outcome != MatchOutcome.Interrupted)
                AutoSavePgn();

            // Series: score the game.
            if (result.Outcome != MatchOutcome.Interrupted)
            {
                bool eng1WasWhite = _currentWhiteFile == _eng1File;
                if (result.Outcome == MatchOutcome.WhiteWins)
                    (eng1WasWhite ? ref _eng1Score : ref _eng2Score) += 1.0;
                else if (result.Outcome == MatchOutcome.BlackWins)
                    (eng1WasWhite ? ref _eng2Score : ref _eng1Score) += 1.0;
                else if (result.Outcome == MatchOutcome.Draw)
                { _eng1Score += 0.5; _eng2Score += 0.5; }

                _seriesPlayed++;
                if (_seriesTotal > 1)
                    _host.ShowSeriesScore(SeriesScoreText(_seriesPlayed, _seriesTotal, _eng1Score, _eng2Score));
            }

            _awaitingAnimation = false;
            ReleaseService();

            if (result.Outcome != MatchOutcome.Interrupted && _seriesPlayed < _seriesTotal)
            {
                _ = StartNextSeriesGameAsync();
            }
            else
            {
                _host.ShowMatchRunning(false);
                LiveAnchor = null;
                if (Watching)
                {
                    Watching = false;
                    _host.WatchFinished();
                }
                else
                {
                    _host.FinishAnalysis();
                }
            }
        }

        /// <summary>FIDE Elo change (informational) and the persistent Chessdroid rating.</summary>
        private void LogRatingChanges(EngineMatchResult result)
        {
            var config = _host.Config;
            var log = _host.Log;
            double whiteScore = result.Outcome == MatchOutcome.WhiteWins ? 1.0
                : result.Outcome == MatchOutcome.Draw ? 0.5 : 0.0;
            int whiteDelta = EloCalculator.EloChange(WhiteElo, BlackElo, whiteScore);
            int blackDelta = EloCalculator.EloChange(BlackElo, WhiteElo, 1.0 - whiteScore);
            log.AppendText($"\nElo change: {EngineLabel(WhiteFile, true)} {EloCalculator.FormatDelta(whiteDelta)}  {EngineLabel(BlackFile, true)} {EloCalculator.FormatDelta(blackDelta)}\n");

            // Chessdroid rating: seeded from CCRL on the first game, then drifts with K=32.
            config.EngineProfiles.TryGetValue(WhiteFile, out var wProf);
            config.EngineProfiles.TryGetValue(BlackFile, out var bProf);
            if (wProf == null || bProf == null) return;

            int wCurr = wProf.ChessdroidElo > 0 ? wProf.ChessdroidElo : wProf.Elo;
            int bCurr = bProf.ChessdroidElo > 0 ? bProf.ChessdroidElo : bProf.Elo;
            int wDelta = EloCalculator.EloChangeChessdroid(wCurr, bCurr, whiteScore);
            int bDelta = EloCalculator.EloChangeChessdroid(bCurr, wCurr, 1.0 - whiteScore);
            int wNew = wCurr + wDelta;
            int bNew = bCurr + bDelta;

            config.EngineProfiles[WhiteFile] = new EngineProfile
            {
                DisplayName = wProf.DisplayName, Elo = wProf.Elo,
                ChessdroidElo = wNew, GamesPlayed = wProf.GamesPlayed + 1
            };
            config.EngineProfiles[BlackFile] = new EngineProfile
            {
                DisplayName = bProf.DisplayName, Elo = bProf.Elo,
                ChessdroidElo = bNew, GamesPlayed = bProf.GamesPlayed + 1
            };
            config.Save();

            string wName = !string.IsNullOrEmpty(wProf.DisplayName) ? wProf.DisplayName : Path.GetFileNameWithoutExtension(WhiteFile);
            string bName = !string.IsNullOrEmpty(bProf.DisplayName) ? bProf.DisplayName : Path.GetFileNameWithoutExtension(BlackFile);
            log.AppendText($"Chessdroid:  {wName} {wCurr} → {wNew} ({EloCalculator.FormatDelta(wDelta)})  |  {bName} {bCurr} → {bNew} ({EloCalculator.FormatDelta(bDelta)})\n");
        }

        private void AutoSavePgn()
        {
            var log = _host.Log;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MatchGames");
                Directory.CreateDirectory(dir);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string file = Path.Combine(dir, $"match_{stamp}.pgn");
                File.WriteAllText(file, _host.ExportPgn());
                log.AppendText($"Saved: {file}\n");
            }
            catch (Exception ex)
            {
                log.AppendText($"Auto-save failed: {ex.Message}\n");
            }
        }

        /// <summary>"Stockfish 18 (3650)": the engine's display name (or file name), with its rating.</summary>
        public string EngineLabel(string fileName, bool includeElo)
        {
            if (string.IsNullOrEmpty(fileName)) return fileName;
            _host.Config.EngineProfiles.TryGetValue(fileName, out var profile);
            string name = !string.IsNullOrEmpty(profile?.DisplayName)
                ? profile.DisplayName
                : Path.GetFileNameWithoutExtension(fileName);
            if (includeElo && profile?.Elo > 0)
                return $"{name} ({profile.Elo})";
            return name;
        }

        /// <summary>"(3/4)  2.5 – 0.5": games played of the series and each engine's score.</summary>
        internal static string SeriesScoreText(int played, int total, double score1, double score2)
        {
            string s1 = score1 % 1 == 0 ? $"{score1:0}" : $"{score1:0.0}";
            string s2 = score2 % 1 == 0 ? $"{score2:0}" : $"{score2:0.0}";
            return $"({played}/{total})  {s1} – {s2}";
        }

        internal static string FormatClock(long ms)
        {
            if (ms <= 0) return "0:00.0";
            int totalSeconds = (int)(ms / 1000);
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            int tenths = (int)((ms % 1000) / 100);
            return $"{minutes}:{seconds:D2}.{tenths}";
        }
    }
}
