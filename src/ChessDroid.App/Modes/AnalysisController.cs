using System.Collections.Concurrent;
using System.Diagnostics;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What the analysis of the board's position needs from the window that shows it.</summary>
    internal interface IAnalysisHost
    {
        AppConfig? Config { get; }
        /// <summary>The analysis engine (replaced when the engine changes in Settings).</summary>
        ChessEngineService? Engine { get; }
        ConsoleOutputFormatter? Console { get; }
        PolyglotBookService? Book { get; }
        MoveTree Tree { get; }
        /// <summary>The position, its legal moves, and the engine/book/threat arrows drawn on it.</summary>
        ChessBoardControl Board { get; }
        EvalBarControl? EvalBar { get; }
        /// <summary>The move list or board is being moved through by code (arrows wait until it settles).</summary>
        bool Navigating { get; }
        /// <summary>A bot game in challenge mode: no hints, so no analysis.</summary>
        bool ChallengeMode { get; }

        void SetStatus(string text);
        /// <summary>The eval bar for an engine evaluation ("+0.45", "Mate in 3").</summary>
        void ShowEval(string evaluation);
        void RefreshEvalGraph();
        void PlayGameEndSound();
        /// <summary>Runs <paramref name="action"/> on the window's thread, queued when called from another thread.</summary>
        void PostToUi(Action action);
        /// <summary>A game review started or ended: the toolbar follows.</summary>
        void UpdateModeGating();
    }

    /// <summary>
    /// The analysis of the board's position (auto-analysis after each move or step, fixed
    /// depth or live "go infinite") and the game review (Analyze): owns the analysis cache,
    /// the positions known to be mate/stalemate, the review and its symbols, the side engine
    /// that searches the game's own moves, and the engine/book/threat arrows they draw.
    /// Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class AnalysisController : IDisposable
    {
        private readonly IAnalysisHost _host;

        public AnalysisController(IAnalysisHost host) => _host = host;

        /// <summary>Analysis cache - keyed by FEN (position only, not full FEN with move counters).
        /// Thread-safe for concurrent async access. Also filled by a review and by a PGN's saved analysis.</summary>
        public ConcurrentDictionary<string, CachedAnalysis> Cache { get; } = new();

        // Positions already proven to have no legal moves (checkmate/stalemate). A terminal
        // position was never cached in Cache (there's no bestMove to store), so
        // revisiting one — e.g. navigating away and back — re-ran a full engine search purely
        // to rediscover "no legal moves" before the checkmate animation/sound could fire
        // again, which is what made repeated re-triggering feel laggy. Depth-independent
        // (no legal moves regardless of depth), so unlike Cache this never needs
        // invalidating on a depth-setting change.
        private readonly ConcurrentDictionary<string, byte> _knownTerminalPositions = new();

        /// <summary>The game review shown (from Analyze or a PGN's saved review).</summary>
        public MoveClassificationResult? Review { get; set; }
        /// <summary>The review per move, for O(1) DrawItem colour lookups.</summary>
        public Dictionary<MoveNode, MoveReviewResult>? ReviewLookup { get; set; }

        private CancellationTokenSource? _reviewCts;
        /// <summary>A game review is running (its engine searches hold the engine).</summary>
        public bool ReviewRunning => _reviewCts != null;
        /// <summary>The review is between its start and its end (the toolbar is locked meanwhile).</summary>
        public bool Reviewing { get; private set; }

        // Auto-analysis
        private CancellationTokenSource? _autoCts;
        private DateTime _lastLiveUpdate = DateTime.MinValue; // throttle for go-infinite update flood
        private bool _bookArrowsActive; // true when book arrows are shown (suppress engine arrows)

        /// <summary>Empties the cache: another game, another engine or depth.</summary>
        public void ClearCache()
        {
            _autoPlayCts?.Cancel();
            _autoPlayed.Clear();
            _finishCts?.Cancel();
            _unfinished.Clear();
            Cache.Clear();
            _zugzwangCache.Clear();
            _cacheVersion++;
        }
        private int _cacheVersion;   // a search started before the cache was emptied has no place in it

        /// <summary>Keeps a position's analysis from an engine match, unless a deeper one is known.</summary>
        public void Keep(string fen, CachedAnalysis analysis)
        {
            string key = PositionKey(fen);
            if (!Cache.TryGetValue(key, out var known) || known.Depth <= analysis.Depth) Cache[key] = analysis;
        }

        /// <summary>Stops the position's analysis in progress.</summary>
        public void Cancel() => _autoCts?.Cancel();

        /// <summary>Removes the engine and book arrows.</summary>
        public void ClearArrows()
        {
            _host.Board.ClearEngineArrows();
            _host.Board.ClearBookArrows();
            _bookArrowsActive = false;
        }

        /// <summary>Removes the book arrows.</summary>
        public void ClearBookArrows()
        {
            _host.Board.ClearBookArrows();
            _bookArrowsActive = false;
        }

        // Engine, book and threat arrows: they belonged to a position no longer analysed.
        private void ClearAllArrows()
        {
            _host.Board.ClearEngineArrows();
            _host.Board.ClearBookArrows();
            _host.Board.ClearThreatArrows();
            _bookArrowsActive = false;
        }

        /// <summary>
        /// Analyses the board's position after a short debounce, replacing any analysis in
        /// progress. The window decides beforehand whether analysis applies at all.
        /// </summary>
        public async Task TriggerAsync(bool clearHash = false)
        {
            _autoPlayCts?.Cancel();
            if (_autoPlayed.Count > 0)   // auto-play has stopped
            {
                Finish(_autoPlayed);
                _autoPlayed.Clear();
            }

            // Classification is a long-running GetBestMoveAsync loop holding the engine's
            // analysis semaphore. GetBestMoveAsync sends "stop" to whatever is currently
            // analyzing BEFORE it waits for that semaphore — so if navigation fired another
            // analysis request while classification is running, it would truncate
            // classification's in-flight search and cause it to read a shallow eval as
            // final (see ReviewAsync). Suspend auto-analysis for
            // the duration instead of racing it. The arrows on the board belong to the
            // position before this move or step, so they go (they used to stay, drawn on
            // every position browsed during the review).
            if (_reviewCts != null)
            {
                ClearAllArrows();
                return;
            }

            // Cancel previous analysis if still running
            _autoCts?.Cancel();
            _autoCts = new CancellationTokenSource();
            var token = _autoCts.Token;

            // Debounce — pass token so rapid navigation cancels the sleep immediately
            try { await Task.Delay(150, token); }
            catch (OperationCanceledException) { return; }

            if (!token.IsCancellationRequested)
            {
                await AnalyzeCurrentPosition(clearHash, token);
            }
        }

        // Auto-play's search of the step on the board; the next step (or any analysis) ends it.
        private CancellationTokenSource? _autoPlayCts;
        private Task _autoPlaySearch = Task.CompletedTask;
        private readonly List<MoveNode> _autoPlayed = new();   // the steps it searched, until it stops

        /// <summary>
        /// The eval bar for a step of auto-play: the eval already known for it, or else the
        /// engine's as it searches until the next step (which the eval graph gets too).
        /// </summary>
        public async Task ShowAutoPlayEvalAsync()
        {
            _autoPlayCts?.Cancel();
            if (_host.ChallengeMode) return;   // no hints

            var node = _host.Tree.CurrentNode;
            string key = PositionKey(node.FEN);
            string? known = Cache.TryGetValue(key, out var cached) ? cached.Evaluation
                : ReviewLookup != null && ReviewLookup.TryGetValue(node, out var review) && review.EvalAfterText != "" ? review.EvalAfterText
                : node.Evaluation is double pawns ? Score.FromCentipawns(pawns * 100).ToString()
                : null;
            // The game's last position, mated or stalemated, is shown when auto-play stops on it.
            if (_host.Board.GetAllLegalMovesUci().Count == 0) return;
            if (!string.IsNullOrEmpty(known)) { _host.ShowEval(known); return; }

            if (_reviewCts != null || _host.Engine is not { } engine || engine.State == EngineState.Uninitialized) return;
            var cts = _autoPlayCts = new CancellationTokenSource();
            if (_autoPlayed.Count == 0 && node.Parent != null) _autoPlayed.Add(node.Parent);   // where it started
            _autoPlayed.Add(node);
            var previous = _autoPlaySearch;
            _autoPlaySearch = SearchAutoPlayStepAsync(engine, node, previous, cts.Token);
            await _autoPlaySearch;
        }

        private async Task SearchAutoPlayStepAsync(ChessEngineService engine, MoveNode node, Task previous, CancellationToken ct)
        {
            try
            {
                await previous;   // the step before: its search was told to stop, the engine is still answering
                if (ct.IsCancellationRequested) return;
                int depth = _host.Config?.EngineDepth ?? 15, cacheVersion = _cacheVersion;
                await engine.StreamPositionEvalAsync(node.FEN, depth,
                    eval => _host.PostToUi(() => { if (!ct.IsCancellationRequested) _host.ShowEval(eval); }), ct,
                    lines: 3, onAnalysis: analysis => _host.PostToUi(() =>
                    {
                        if (cacheVersion != _cacheVersion) return;   // another game, engine or depth by now
                        analysis.Provisional = analysis.Depth < depth;
                        Keep(node.FEN, analysis);
                        node.Evaluation ??= MovesExplanation.ParseEvaluation(analysis.Evaluation);
                        _host.RefreshEvalGraph();
                    }));
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested) CrashLogger.LogHandled(ex, "Auto-play eval", node.FEN);
            }
        }

        private async Task AnalyzeCurrentPosition(bool clearHash = false, CancellationToken ct = default)
        {
            if (_host.ChallengeMode) return; // challenge mode: no hints

            var engineService = _host.Engine;
            var config = _host.Config;
            var consoleFormatter = _host.Console;
            if (engineService == null)
            {
                Debug.WriteLine("[Analysis] FAILED — engineService is null");
                _host.SetStatus("Engine not available");
                return;
            }

            _provisionalShown = null;
            string fen = _host.Board.GetFEN();
            Debug.WriteLine($"[Analysis] Starting — FEN: {fen}  State: {engineService.State}");
            string cacheKey = PositionKey(fen);

            // No legal moves = checkmate or stalemate. This was previously discovered only
            // by sending the position to the engine and waiting for it to report back an
            // empty bestmove — a real round-trip (stop the previous search, isready/readyok,
            // setoption, go, wait) that could take a second or more, which is what made the
            // very first time a mate position was hit feel laggy before the terminal-position
            // cache below could even kick in. MoveGenerator is the same perft-verified
            // move-legality source of truth used everywhere else in the app (board click
            // highlighting, EngineMatchService, bot mode) — checking it locally first makes
            // checkmate/stalemate detection instant on first encounter too, not just on
            // revisit, with no engine involved at all.
            if (_host.Board.GetAllLegalMovesUci().Count == 0)
            {
                _knownTerminalPositions[cacheKey] = 0;
                ShowTerminalPosition(fen);
                return;
            }

            // Belt-and-suspenders: already proven terminal via the engine round-trip taken
            // on some earlier call (e.g. before this local check existed, or should the
            // local and engine-side legality checks ever disagree) — skip the engine.
            if (_knownTerminalPositions.ContainsKey(cacheKey))
            {
                ShowTerminalPosition(fen);
                return;
            }

            // Book arrows are instant — show them before the engine even starts
            UpdateBookArrowsForPosition(fen);
            int depth = config?.EngineDepth ?? 15;
            int multiPV = 3;

            // If a classification is active and the cache already has this position's result,
            // show it directly — skip continuous analysis entirely. A review run at a lower depth
            // than Settings' is still the one whose symbols and evals are on screen: its lines go
            // with them. (They were searched again, and the first visit threw the rest away.)
            if (ReviewLookup != null &&
                Cache.TryGetValue(cacheKey, out var classifiedCache) &&
                classifiedCache.Depth >= Math.Min(depth, Review?.EngineDepth ?? depth))
            {
                await DisplayAnalysisResult(fen, classifiedCache.BestMove, classifiedCache.Evaluation,
                    classifiedCache.PVs, classifiedCache.Evaluations, classifiedCache.WDL,
                    classifiedCache.Depth, fromCache: true, ct);
                return;
            }

            // No engine was ever started (none set up): show what needs no engine — lines already
            // known for this position (a PGN's saved analysis) or else the book — but don't start
            // a search that can only fail after its restart retries. It used to say
            // "Analyzing..." a moment after every load or move, then "Engine not running",
            // replacing what had just happened ("Position loaded from FEN"), and tests checking
            // the status raced it.
            if (engineService.State == EngineState.Uninitialized)
            {
                if (Cache.TryGetValue(cacheKey, out var known) && known.Depth >= depth)
                    await DisplayAnalysisResult(fen, known.BestMove, known.Evaluation,
                        known.PVs, known.Evaluations, known.WDL, known.Depth, fromCache: true, ct);
                else
                    ShowBookInfoImmediate(fen);
                return;
            }

            if (config?.ContinuousAnalysis == true)
            {
                _host.SetStatus("Analyzing...");
                consoleFormatter?.ResetLiveExpand();
                consoleFormatter?.SetLiveExtraMoves(null);
                ShowBookInfoImmediate(fen);
                _lastLiveUpdate = DateTime.MinValue; // always show first depth update immediately

                // The game's next move, searched on a side engine so the live search runs on
                // undisturbed; it joins the live lines when ready (if they don't include it).
                _ = ShowLiveGameMoveAsync(fen, depth, ct);

                string lastBestMove = "";
                int lastDepth = 0;

                try
                {
                    await engineService.RunContinuousAnalysisAsync(fen, multiPV,
                        (bestMove, eval, pvs, evals, wdl, currentDepth) =>
                        {
                            if (ct.IsCancellationRequested) return;
                            lastBestMove = bestMove;
                            lastDepth = currentDepth;

                            // Throttle UI updates — go infinite fires updates at every depth,
                            // which can be dozens/sec at low depths. Without throttling, rapid
                            // moves or piece dragging floods the BeginInvoke queue and causes
                            // visible stuttering. 150ms cap matches the debounce delay.
                            var now = DateTime.UtcNow;
                            if ((now - _lastLiveUpdate).TotalMilliseconds < 150) return;
                            _lastLiveUpdate = now;

                            void Update()
                            {
                                if (ct.IsCancellationRequested) return;
                                _host.SetStatus($"depth {currentDepth}");
                                _host.Console?.DisplayLiveLines(fen, eval, pvs, evals, wdl, currentDepth);
                                if (!_host.Navigating && !_bookArrowsActive)
                                    ShowEngineArrows(pvs, evals, fen);
                                _host.ShowEval(eval);
                            }
                            _host.PostToUi(Update);
                        }, ct, preserveHashTables: !clearHash);

                    // Engine stopped without a move. For normal stops (navigation, new move) the
                    // result is simply discarded; otherwise the engine isn't working (mates and
                    // stalemates never get here: the legal-move check above finds them).
                    if (!ct.IsCancellationRequested && (lastBestMove == "(none)" || lastBestMove == "0000" || string.IsNullOrEmpty(lastBestMove)))
                        ShowNoEngineAnswer(engineService);
                }
                catch (Exception ex)
                {
                    if (!ct.IsCancellationRequested)
                    {
                        _host.SetStatus($"Analysis error: {ex.Message}");
                        CrashLogger.LogHandled(ex, "Analysis", fen);
                    }
                }
                return;
            }

            // Fixed-depth mode

            // Check cache first (depth check only - PV count varies by position). Each entry
            // knows its own depth, so a shallower one is searched again and the others stay.
            if (Cache.TryGetValue(cacheKey, out var cached) &&
                (cached.Depth >= depth || cached.Provisional))
            {
                if (cached.Provisional)
                {
                    _provisionalShown = cacheKey;
                    if (PositionKey(_host.Tree.CurrentNode.FEN) == cacheKey) Finish(new[] { _host.Tree.CurrentNode });
                }
                await DisplayAnalysisResult(fen, cached.BestMove, cached.Evaluation,
                    cached.PVs, cached.Evaluations, cached.WDL, cached.Depth, fromCache: true, ct);
                return;
            }

            _host.SetStatus("Analyzing...");
            ShowBookInfoImmediate(fen);

            try
            {
                var result = await engineService.GetBestMoveAsync(fen, depth, multiPV, preserveHashTables: !clearHash, ct: ct);

                // Guard: if cancelled or navigated away, discard result — an empty bestMove
                // from a cancelled search must not be misread as checkmate/stalemate.
                if (ct.IsCancellationRequested || PositionKey(_host.Board.GetFEN()) != cacheKey)
                    return;

                if (string.IsNullOrEmpty(result.bestMove) || result.bestMove == "(none)" || result.bestMove == "0000")
                {
                    // No move from the engine. The position has legal moves (the check above
                    // finds mates and stalemates), so the engine isn't working.
                    ShowNoEngineAnswer(engineService);
                    return;
                }

                var pvs = result.pvs ?? new List<string>();
                var evals = result.evaluations ?? new List<string>();

                Cache[cacheKey] = new CachedAnalysis
                {
                    BestMove = result.bestMove,
                    Evaluation = result.evaluation,
                    PVs = new List<string>(pvs),
                    Evaluations = new List<string>(evals),
                    WDL = result.wdl,
                    Depth = depth
                };

                // Stale check: discard if user navigated away while engine was thinking.
                if (ct.IsCancellationRequested || PositionKey(_host.Board.GetFEN()) != cacheKey)
                    return;

                await DisplayAnalysisResult(fen, result.bestMove, result.evaluation,
                    pvs, evals, result.wdl, depth, fromCache: false, ct);
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _host.SetStatus($"Analysis error: {ex.Message}");
                    CrashLogger.LogHandled(ex, "Analysis", fen);
                }
            }
        }

        /// <summary>
        /// The engine gave no move for a position that has legal moves: it isn't running (none
        /// set up, or it failed) or didn't answer. This used to be read as "no legal moves", so
        /// every analysed position said "Stalemate — Draw".
        /// </summary>
        private void ShowNoEngineAnswer(ChessEngineService engine)
        {
            ClearAllArrows();
            bool running = engine.State is EngineState.Ready or EngineState.Analyzing;
            _host.SetStatus(running ? "No answer from the engine" : "Engine not running — click ⚙ to check it");
        }

        private static bool IsWhiteToMove(string fen)
        {
            int sp = fen.IndexOf(' ');
            return sp >= 0 && sp + 1 < fen.Length && fen[sp + 1] == 'w';
        }

        /// <summary>Displays the checkmate/stalemate end-of-game UI (status text, eval bar,
        /// particles + sound for checkmate) for a position already known to have no legal
        /// moves. Shared by the fresh-detection paths and the _knownTerminalPositions
        /// fast-path so a revisited terminal position still re-fires the animation/sound
        /// without paying for another engine search.</summary>
        private void ShowTerminalPosition(string fen)
        {
            // No moves, so no arrows: the ones on the board were the previous position's.
            ClearAllArrows();

            var board = ChessBoard.FromFEN(fen);
            bool sideToMoveIsWhite = IsWhiteToMove(fen);
            bool inCheck = ChessUtilities.IsKingInCheck(board, sideToMoveIsWhite);
            if (inCheck)
            {
                string winner = sideToMoveIsWhite ? "Black" : "White";
                _host.Console?.ShowGameOver($"Checkmate — {winner} wins!");
                _host.EvalBar?.SetMate(sideToMoveIsWhite ? -1 : 1);
                _host.SetStatus($"Checkmate — {winner} wins");
                _host.Board.TriggerParticles();
            }
            else
            {
                _host.Console?.ShowGameOver("Stalemate — Draw");
                _host.EvalBar?.Reset();
                _host.SetStatus("Stalemate — Draw");
            }
            _host.PlayGameEndSound();
        }

        /// <summary>A position's identity for the caches: the FEN without its move counters.</summary>
        public static string PositionKey(string fen)
        {
            // FEN format: pieces side castling enpassant halfmove fullmove
            // We only need the first 4 parts for position identity
            var parts = fen.Split(' ');
            if (parts.Length >= 4)
            {
                return $"{parts[0]} {parts[1]} {parts[2]} {parts[3]}";
            }
            return fen;
        }

        private async Task DisplayAnalysisResult(string fen, string bestMove, string evaluation,
            List<string> pvs, List<string> evals, WDLInfo? wdl,
            int depth, bool fromCache, CancellationToken ct = default)
        {
            var config = _host.Config;
            var consoleFormatter = _host.Console;

            // Apply aggressiveness filter
            var candidates = new List<(string move, string evaluation, string pvLine, int sharpness)>();

            for (int i = 0; i < Math.Min(pvs.Count, evals.Count); i++)
            {
                string pvLine = pvs[i];
                string eval = evals[i];
                string firstMove = pvLine.Split(' ')[0];
                int sharpness = MoveSharpnessAnalyzer.CalculateSharpness(firstMove, fen, eval, pvLine);
                candidates.Add((firstMove, eval, pvLine, sharpness));
            }

            // Select based on style
            int aggressiveness = config?.Aggressiveness ?? 50;
            string recommendedMove = bestMove;

            if (candidates.Count >= 2 && aggressiveness != 50 && config?.PlayStyleEnabled == true)
            {
                int selectedIndex = MoveSharpnessAnalyzer.SelectMoveByAggressiveness(candidates, aggressiveness, 0.30);
                if (selectedIndex >= 0 && selectedIndex < candidates.Count)
                {
                    recommendedMove = candidates[selectedIndex].move;
                }
            }

            var bookMoves = FetchBookMoves(fen);

            bool showBest   = config?.ShowBestLine   ?? true;
            bool showSecond = config?.ShowSecondLine ?? true;
            bool showThird  = config?.ShowThirdLine  ?? true;
            var gameMove = new List<ConsoleOutputFormatter.ExtraMoveLine>();

            if (config?.ShowExplanations == false)
            {
                consoleFormatter?.DisplayAnalysisResultsRaw(
                    recommendedMove, evaluation, pvs, evals, fen,
                    showBest, showSecond, showThird, depth, wdl, bookMoves);

                // Same game-move line as with explanations (see below), raw style.
                var rawGameMove = await GetExtraMoveLinesAsync(fen, pvs, depth, ct);
                if (rawGameMove.Count > 0 && !ct.IsCancellationRequested &&
                    PositionKey(_host.Board.GetFEN()) == PositionKey(fen))
                {
                    consoleFormatter?.DisplayAnalysisResultsRaw(
                        recommendedMove, evaluation, pvs, evals, fen,
                        showBest, showSecond, showThird, depth, wdl, bookMoves, rawGameMove);
                }
            }
            else if (consoleFormatter != null)
            {
                await consoleFormatter.DisplayAnalysisResultsAsync(
                    recommendedMove, evaluation, pvs, evals, fen,
                    showBest, showSecond, showThird, wdl, bookMoves, ct: ct);

                // The game's next move isn't among the top lines (2.f4 in a King's Gambit), or
                // the user added variations here: search each on its own and show them as extra,
                // graded lines. Rendered after the top lines so they never wait on these searches.
                gameMove = await GetExtraMoveLinesAsync(fen, pvs, depth, ct);
                if (gameMove.Count > 0 && !ct.IsCancellationRequested &&
                    PositionKey(_host.Board.GetFEN()) == PositionKey(fen))
                {
                    await consoleFormatter.DisplayAnalysisResultsAsync(
                        recommendedMove, evaluation, pvs, evals, fen,
                        showBest, showSecond, showThird, wdl, bookMoves, gameMove, ct: ct);
                }
            }

            // Update engine arrows (book arrows already set upfront in UpdateBookArrowsForPosition)
            if (!_host.Navigating && !_bookArrowsActive)
                ShowEngineArrows(pvs, evals, fen);

            // Store evaluation on the move node so the eval graph can read it
            _host.Tree.CurrentNode.Evaluation = MovesExplanation.ParseEvaluation(evaluation);
            _host.RefreshEvalGraph();

            // Update eval bar with the evaluation
            _host.ShowEval(evaluation);

            // Update threat arrows — derived from the same detection as the text output
            if (config?.ShowThreatArrows == true)
            {
                string[] fenParts = fen.Split(' ');
                bool weAreWhite = fenParts.Length > 1 && fenParts[1] == "w";
                string ep = fenParts.Length > 4 ? fenParts[3] : "-";
                var threats = ThreatDetection.GetThreatArrows(_host.Board.GetBoardState(), weAreWhite, ep);
                _host.Board.SetThreatArrows(threats);
            }
            else
            {
                _host.Board.ClearThreatArrows();
            }

            string cacheIndicator = fromCache ? " (cached)" : "";
            _host.SetStatus($"Analysis complete (depth {depth}){cacheIndicator}");

            // Last, since it takes searches of its own: everything else is on screen already.
            if (consoleFormatter != null && config is { ShowExplanations: true, ShowEndgameAnalysis: true } &&
                await FindZugzwangAsync(fen, pvs, evaluation, depth, ct) is { } zugzwang &&
                !ct.IsCancellationRequested && PositionKey(_host.Board.GetFEN()) == PositionKey(fen))
            {
                await consoleFormatter.DisplayAnalysisResultsAsync(
                    recommendedMove, evaluation, pvs, evals, fen,
                    showBest, showSecond, showThird, wdl, bookMoves, gameMove, zugzwang, ct);
            }
        }

        // Zugzwang answers (null = none) by position, best line's start and depth.
        private readonly Dictionary<string, Zugzwang.Info?> _zugzwangCache = new();

        /// <summary>Who is in zugzwang here or within the best line's first moves: at most three short searches, in endings only.</summary>
        private async Task<Zugzwang.Info?> FindZugzwangAsync(string fen, List<string> pvs, string evaluation, int depth, CancellationToken ct)
        {
            if (_host.Engine == null || pvs.Count == 0) return null;
            string key = $"{PositionKey(fen)}|{depth}|{string.Join(' ', pvs[0].Split(' ').Take(5))}";
            if (_zugzwangCache.TryGetValue(key, out var known)) return known;
            int version = _cacheVersion;
            try
            {
                var found = await Zugzwang.FindAsync(_host.Engine, fen, pvs[0], evaluation, depth, ct);
                if (!ct.IsCancellationRequested && version == _cacheVersion) _zugzwangCache[key] = found;
                return found;
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested) CrashLogger.LogHandled(ex, "Zugzwang search", fen);
                return null;
            }
        }

        // Game-move lines already searched, keyed by position + move + depth.
        private readonly Dictionary<string, (string pv, string eval)> _gameMoveLineCache = new();

        // Continuous mode's main engine is busy with "go infinite", so the game-move search
        // runs on a second, single-threaded instance of the same engine, started on first use.
        private SideEngineHost? _sideEngine;
        private bool _sideEngineClosed; // set on window close: no host gets created after that

        private async Task<ChessEngineService?> GetSideEngineAsync()
        {
            var config = _host.Config;
            if (_sideEngineClosed || config == null || string.IsNullOrEmpty(config.SelectedEngine)) return null;
            _sideEngine ??= new SideEngineHost(config);
            var engine = await _sideEngine.GetAsync(Path.Combine(config.GetEnginesPath(), config.SelectedEngine));

            // Castling is written differently in Chess960: the engine has to know (off when it starts).
            bool chess960 = _host.Board.Chess960Mode;
            if (engine != null && chess960 != (_sideEngine960 == engine))
            {
                await engine.SetChess960Async(chess960);
                _sideEngine960 = chess960 ? engine : null;
            }
            return engine;
        }

        private ChessEngineService? _sideEngine960;   // the side engine last told it plays Chess960

        // ── Positions searched short of the full depth ──────────────────────

        // Moves of an engine match or of auto-play: the search had only until the next move.
        private readonly List<MoveNode> _unfinished = new();
        private bool _finishing;
        private CancellationTokenSource? _finishCts;
        private string? _provisionalShown;   // the position on screen, when its lines are provisional

        /// <summary>
        /// An engine match is over: its positions (and its opening's) get the full analysis depth
        /// where the judge, with only as long as the engines think, stopped short of it.
        /// </summary>
        public void FinishMatch(MoveTree tree) => Finish(tree.GetMainLine().Prepend(tree.Root));

        /// <summary>
        /// Searches <paramref name="nodes"/> to the full depth on the side engine, in the
        /// background: the one on the board first, then the last ones, as the viewer steps back
        /// from them. Live analysis searches for itself.
        /// </summary>
        private void Finish(IEnumerable<MoveNode> nodes)
        {
            if (_sideEngineClosed || _host.Config is not { ContinuousAnalysis: false } config || _host.Engine == null ||
                _host.Engine.State == EngineState.Uninitialized) return;
            _unfinished.AddRange(nodes.Where(n => !Known(n, config.EngineDepth)).Except(_unfinished).ToList());
            if (!_finishing && _unfinished.Count > 0) _ = FinishAsync();
        }

        private bool Known(MoveNode node, int depth)
            => Cache.TryGetValue(PositionKey(node.FEN), out var known) && known.Depth >= depth;

        private async Task FinishAsync()
        {
            _finishing = true;
            _finishCts = new CancellationTokenSource();
            var ct = _finishCts.Token;
            try
            {
                var engine = await GetSideEngineAsync();
                while (_unfinished.Count > 0 && !ct.IsCancellationRequested)
                {
                    if (engine == null)
                    {
                        // Nothing will finish them: each is analysed as usual when visited.
                        foreach (var entry in Cache.Where(e => e.Value.Provisional).ToList()) Cache.TryRemove(entry);
                        _unfinished.Clear();
                        return;
                    }
                    int depth = _host.Config?.EngineDepth ?? 15;
                    var current = _host.Tree.CurrentNode;
                    var node = _unfinished.Contains(current) ? current : _unfinished[^1];
                    _unfinished.Remove(node);
                    if (Known(node, depth)) continue;   // visited or repeated meanwhile

                    var (bestMove, evaluation, pvs, evals, wdl) = await engine.GetBestMoveAsync(node.FEN, depth, 3, ct: ct);
                    if (ct.IsCancellationRequested) return;
                    if (string.IsNullOrEmpty(bestMove)) continue;   // the game's last position: mate or stalemate

                    string key = PositionKey(node.FEN);
                    Cache[key] = new CachedAnalysis
                    {
                        BestMove = bestMove, Evaluation = evaluation, PVs = pvs, Evaluations = evals, WDL = wdl, Depth = depth,
                    };
                    node.Evaluation = MovesExplanation.ParseEvaluation(evaluation);
                    _host.RefreshEvalGraph();
                    if (_provisionalShown == key && PositionKey(_host.Board.GetFEN()) == key)
                    {
                        // The deeper lines replace the ones on screen (stepping away cancels, as usual).
                        _autoCts?.Cancel();
                        _autoCts = new CancellationTokenSource();
                        await AnalyzeCurrentPosition(ct: _autoCts.Token);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested) CrashLogger.LogHandled(ex, "Finishing the analysis of played moves");
            }
            finally
            {
                _finishing = false;
                // The cache was emptied and another game's moves came in while this one wound down.
                if (ct.IsCancellationRequested && _unfinished.Count > 0 && !_sideEngineClosed) _ = FinishAsync();
            }
        }

        /// <summary>
        /// Continuous mode: search the game's next move on the side engine and hand it to the
        /// live display. The live lines decide whether to show it (only while it isn't one of them).
        /// </summary>
        private async Task ShowLiveGameMoveAsync(string fen, int depth, CancellationToken ct)
        {
            try
            {
                var lines = await GetExtraMoveLinesAsync(fen, new List<string>(), depth, ct, useSideEngine: true);
                if (lines.Count > 0 && !ct.IsCancellationRequested && PositionKey(_host.Board.GetFEN()) == PositionKey(fen))
                    _host.Console?.SetLiveExtraMoves(fen, lines);
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Live game-move line", fen);
            }
        }

        // At most this many tree moves get their own search per position.
        private const int MaxExtraMoveLines = 3;

        /// <summary>
        /// The tree's next moves from the current node that aren't already top lines, each
        /// searched alone with UCI "searchmoves" at the analysis depth: the game's next move
        /// (when this position is on the game's main line) and the first move of each variation
        /// branching here. Empty when there's none or the search was cancelled. Only reached
        /// from auto-analysis, which is suspended while a Game Review holds the engine.
        /// </summary>
        private async Task<List<ConsoleOutputFormatter.ExtraMoveLine>> GetExtraMoveLinesAsync(string fen, List<string> pvs, int depth,
            CancellationToken ct, bool useSideEngine = false)
        {
            var result = new List<ConsoleOutputFormatter.ExtraMoveLine>();
            if (_host.Engine == null || ct.IsCancellationRequested) return result;
            var node = _host.Tree.CurrentNode;
            if (PositionKey(node.FEN) != PositionKey(fen)) return result;

            foreach (var (uci, isGameMove) in node.GetUnlistedNextMoves(pvs.Select(p => p.Split(' ')[0]), MaxExtraMoveLines))
            {
                var line = await SearchTreeMoveAsync(fen, uci, depth, useSideEngine, ct);
                if (ct.IsCancellationRequested) return new();
                if (line is { } l)
                    result.Add(new ConsoleOutputFormatter.ExtraMoveLine(l.pv, l.eval, isGameMove));
            }
            return result;
        }

        private async Task<(string pv, string eval)?> SearchTreeMoveAsync(string fen, string uci, int depth, bool useSideEngine,
            CancellationToken ct)
        {
            string key = $"{PositionKey(fen)}|{uci}|{depth}";
            if (_gameMoveLineCache.TryGetValue(key, out var cachedLine)) return cachedLine;
            if (LineFromNextPosition(uci, depth) is { } known) return known;

            try
            {
                var engine = useSideEngine ? await GetSideEngineAsync() : _host.Engine;
                if (engine == null || ct.IsCancellationRequested) return null;
                var result = await engine.GetBestMoveAsync(fen, depth, 1, preserveHashTables: true, searchMoves: uci, ct: ct);
                if (ct.IsCancellationRequested || result.pvs == null || result.evaluations == null ||
                    result.pvs.Count == 0 || result.evaluations.Count == 0 ||
                    result.pvs[0].Split(' ')[0] != uci)
                    return null;
                var line = (result.pvs[0], result.evaluations[0]);
                _gameMoveLineCache[key] = line;
                return line;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Game-move search", fen);
                return null;
            }
        }

        /// <summary>
        /// The line of a next move whose position is already analysed (a reviewed game, an engine
        /// match): the move, then that position's best line. No search needed.
        /// </summary>
        private (string pv, string eval)? LineFromNextPosition(string uci, int depth)
        {
            var next = _host.Tree.CurrentNode.Children.FirstOrDefault(c => c.UciMove == uci);
            return next != null && Cache.TryGetValue(PositionKey(next.FEN), out var after) &&
                   (after.Depth >= depth || after.Provisional)
                ? LineThrough(uci, next.IsWhiteMove, after) : null;
        }

        /// <summary>
        /// <paramref name="after"/>'s best line with the move that led there in front. A mate the
        /// mover gives is one move further away from before the move; one it suffers is not.
        /// </summary>
        internal static (string pv, string eval)? LineThrough(string uci, bool moverWhite, CachedAnalysis after)
        {
            if (!Score.TryParse(after.Evaluation, out var score)) return null;
            string rest = after.PVs.FirstOrDefault() ?? "";
            int sign = moverWhite ? 1 : -1;
            string eval = score.Mate is int mate && mate * sign >= 0
                ? Score.FromMate(mate + sign).ToString() : after.Evaluation;
            return ((uci + " " + rest).TrimEnd(), eval);
        }

        /// <summary>A UCI move's from/to squares as board rows and columns (row 0 = rank 8).</summary>
        public static (int fromRow, int fromCol, int toRow, int toCol) UciToSquares(string uci)
        {
            int fromCol = uci[0] - 'a';
            int fromRow = 7 - (uci[1] - '1');
            int toCol = uci[2] - 'a';
            int toRow = 7 - (uci[3] - '1');
            return (fromRow, fromCol, toRow, toCol);
        }

        private List<BookMove>? FetchBookMoves(string fen)
        {
            var openingBookService = _host.Book;
            if (openingBookService?.IsLoaded != true) return null;
            var moves = openingBookService.GetBookMovesForPosition(fen);
            if (moves == null || moves.Count == 0) return null;
            return moves.Select(pm => new BookMove
            {
                UciMove = pm.UciMove,
                Games = pm.Weight,
                Priority = pm.Weight,
                WinRate = 50,
                Wins = 0,
                Losses = 0,
                Draws = 0,
                Source = "Book"
            }).ToList();
        }

        private void ShowBookInfoImmediate(string fen)
        {
            var bookMoves = FetchBookMoves(fen);
            _host.Console?.SetBookContext(fen, bookMoves);
            if (_host.Config?.ShowOpeningName == true || _host.Config?.ShowBookMoves == true)
                _host.Console?.ShowBookContextNow(fen, bookMoves);
        }

        private void UpdateBookArrowsForPosition(string fen)
        {
            if (_host.Navigating) return;
            var config = _host.Config;
            var openingBookService = _host.Book;
            bool inBook = config?.ShowBookMoves == true && config?.ShowBookArrows == true && openingBookService?.IsLoaded == true;
            if (inBook)
            {
                var moves = openingBookService!.GetBookMovesForPosition(fen);
                inBook = moves.Count > 0;
                if (inBook)
                {
                    int totalWeight = moves.Sum(m => m.Weight);
                    double topPct = totalWeight > 0 ? moves[0].Weight / (double)totalWeight * 100.0 : 1.0;
                    var arrows = new List<(int, int, int, int, Color)>();
                    foreach (var bm in moves.Take(5))
                    {
                        if (bm.UciMove.Length < 4) continue;
                        var (fromRow, fromCol, toRow, toCol) = UciToSquares(bm.UciMove);
                        double pct = totalWeight > 0 ? bm.Weight / (double)totalWeight * 100.0 : 0;
                        int alpha = Math.Max(80, (int)(pct / topPct * 200));
                        arrows.Add((fromRow, fromCol, toRow, toCol, Color.FromArgb(alpha, 15, 155, 200)));
                    }
                    _host.Board.ClearEngineArrows();
                    _host.Board.SetBookArrows(arrows);
                }
            }
            if (!inBook)
                _host.Board.ClearBookArrows();
            _bookArrowsActive = inBook;
        }

        /// <summary>
        /// The engine arrows the settings ask for: none, the best 1-3 lines, or "Only moves":
        /// the best move's arrow only when it's the only good one (the console's "only good
        /// move"), so the board stays clear the rest of the time.
        /// </summary>
        private void ShowEngineArrows(List<string> pvs, List<string> evals, string fen)
        {
            int setting = _host.Config?.EngineArrowCount ?? 1;
            int count = setting == AppConfig.OnlyMoveArrows
                ? (evals.Count >= 2 && ConsoleOutputFormatter.IsOnlyMove(evals[0], evals[1], fen) ? 1 : 0)
                : setting;
            if (count > 0)
                UpdateEngineArrows(pvs, count);
            else
                _host.Board.ClearEngineArrows();
        }

        private void UpdateEngineArrows(List<string> pvs, int arrowCount)
        {
            var arrows = new List<(int fromRow, int fromCol, int toRow, int toCol, Color color)>();

            var colors = new[]
            {
                Color.FromArgb(180, 0, 200, 80),    // Green  — best
                Color.FromArgb(180, 200, 200, 0),   // Yellow — 2nd
                Color.FromArgb(180, 200, 60, 60)    // Red    — 3rd
            };

            for (int i = 0; i < arrowCount && i < pvs.Count; i++)
            {
                if (!string.IsNullOrEmpty(pvs[i]))
                {
                    string firstMove = pvs[i].Split(' ')[0];
                    if (firstMove.Length >= 4)
                    {
                        var sq = UciToSquares(firstMove);
                        arrows.Add((sq.fromRow, sq.fromCol, sq.toRow, sq.toCol, colors[i]));
                    }
                }
            }

            _host.Board.SetEngineArrows(arrows);
        }

        // ── Game review (Analyze) ─────────────────────────────────────────

        /// <summary>
        /// Reviews <paramref name="mainLine"/> at <paramref name="depth"/> (every position's
        /// lines go into the cache). Returns the review, or null when it was cancelled.
        /// </summary>
        public async Task<MoveClassificationResult?> ReviewAsync(List<MoveNode> mainLine, int depth)
        {
            _reviewCts?.Dispose();
            _reviewCts = new CancellationTokenSource();
            var ct = _reviewCts.Token;

            _autoPlayCts?.Cancel();

            // The review's first search stops the position's analysis. Cancel it too: a live
            // ("go infinite") search would otherwise still post its last lines and arrows,
            // landing on whatever position the user has stepped to by then.
            _autoCts?.Cancel();

            Reviewing = true;
            _host.UpdateModeGating();
            ClearCache();

            MoveClassificationResult? classification;
            try
            {
                var svc = new MoveClassificationService(_host.Engine!);
                classification = await svc.ClassifyAsync(
                    mainLine,
                    depth,
                    Cache,
                    status => _host.SetStatus(status),
                    () => _host.RefreshEvalGraph(),
                    ct);
            }
            finally
            {
                // Even if the review throws, so the toolbar can't stay locked.
                Reviewing = false;
                _host.UpdateModeGating();
            }
            _reviewCts?.Dispose();
            _reviewCts = null;
            return classification;
        }

        /// <summary>Stops the game review in progress.</summary>
        public void CancelReview()
        {
            _reviewCts?.Cancel();
        }

        /// <summary>The window is closing: no side engine gets started after this.</summary>
        public void Dispose()
        {
            _sideEngineClosed = true;
            _unfinished.Clear();
            _finishCts?.Cancel();
            _autoPlayCts?.Cancel();
            _sideEngine?.Dispose();
        }
    }
}
