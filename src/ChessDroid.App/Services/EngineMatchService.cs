using System.Diagnostics;
using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Manages an engine-vs-engine match with two separate UCI engine instances.
    /// Handles the match loop, clock management, and game-over detection.
    /// </summary>
    public class EngineMatchService : IDisposable
    {
        private ChessEngineService? whiteEngine;
        private ChessEngineService? blackEngine;
        private string whiteEngineName = "";
        private string blackEngineName = "";

        private StreamWriter? _matchLog;
        // The log is closed by Dispose, possibly while the match loop is still running.
        private void LogM(string msg)
        {
            try { _matchLog?.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [MatchSvc] {msg}"); _matchLog?.Flush(); }
            catch (ObjectDisposedException) { }
        }

        // Time tracking
        private readonly Stopwatch moveStopwatch = new Stopwatch();
        private long whiteRemainingMs;
        private long blackRemainingMs;
        private long whiteElapsedThisMove;
        private long blackElapsedThisMove;
        private int whitePeriodMovesLeft;
        private int blackPeriodMovesLeft;

        // Game state
        // Same position state (and move application) as the analysis board — see GameSession.
        private GameSession session = new();
        private readonly RepetitionTracker repetitions = new();
        private int moveCount;
        private bool isRunning;
        private CancellationTokenSource? matchCts;

        // Animation sync — set WaitForAnimation = true when board animations are enabled
        public bool WaitForAnimation { get; set; }

        // Adjudication — resign when |eval| >= 500cp for 10 plies; draw when |eval| <= 10cp for 10 plies
        // Thresholds aligned with Lichess (600cp resign / 10cp draw / 10 plies).
        // Draw cp matches exactly; resign cp kept at 500 (slightly more aggressive).
        public bool AdjudicationEnabled { get; set; }
        private const int AdjudicateResignCp = 500;
        private const int AdjudicateDrawCp   = 10;
        private const int AdjudicatePlies    = 10;
        private readonly List<int> _adjEvalHistory = new();

        // When set, this engine annotates every move with a neutral evaluation instead of
        // using each playing engine's self-reported score (which oscillates between engines).
        public ChessEngineService? AnnotatorEngine { get; set; }
        public int AnnotatorDepth { get; set; } = DefaultAnnotatorDepth;
        public const int DefaultAnnotatorDepth = 14;

        // Continuous annotation state
        private CancellationTokenSource? _annotCts;
        private Task<string?>? _annotTask;

        private TaskCompletionSource<bool>? _animTcs;

        private readonly AppConfig config;
        private EngineMatchTimeControl timeControl = new();

        // Events (invoked on background thread - callers must marshal to UI thread)
        public event Action<string, string, long, string?>? OnMovePlayed;  // (uciMove, fen, moveTimeMs, eval)
        public event Action<long, long, bool>? OnClockUpdated;    // (whiteMs, blackMs, whiteToMove)
        public event Action<EngineMatchResult>? OnMatchEnded;
        public event Action<string>? OnStatusChanged;
        /// <summary>How many lines the annotator keeps per position (the analysis console shows 3).</summary>
        public int AnnotatorLines { get; set; } = 1;
        /// <summary>(fen, lines): the annotator is done with a position, at the latest before the next move is reported.</summary>
        public event Action<string, CachedAnalysis>? OnPositionAnalysed;
        public event Action<string>? OnAnnotatorEvalUpdated;       // fired at each depth during continuous annotation

        public bool IsRunning => isRunning;
        private bool IsClockRunning => timeControl.Type == TimeControlType.TotalPlusIncrement
                                    || timeControl.Type == TimeControlType.RepeatingPeriod;
        public long WhiteRemainingMs => isRunning && IsClockRunning
            && session.WhiteToMove && moveStopwatch.IsRunning
            ? Math.Max(0, whiteRemainingMs - moveStopwatch.ElapsedMilliseconds)
            : whiteRemainingMs;
        public long BlackRemainingMs => isRunning && IsClockRunning
            && !session.WhiteToMove && moveStopwatch.IsRunning
            ? Math.Max(0, blackRemainingMs - moveStopwatch.ElapsedMilliseconds)
            : blackRemainingMs;
        public bool WhiteToMove => session.WhiteToMove;

        public EngineMatchService(AppConfig config)
        {
            this.config = config;
        }

        public async Task StartMatchAsync(
            string whiteEnginePath,
            string blackEnginePath,
            string whiteEngine,
            string blackEngine,
            EngineMatchTimeControl timeControl,
            string? startingFen = null,
            bool chess960 = false)
        {
            this.whiteEngineName = whiteEngine;
            this.blackEngineName = blackEngine;
            this.timeControl = timeControl;
            matchCts = new CancellationTokenSource();

            try
            {
                // Open log file. Used to be a single fixed "match_debug.txt" in the exe
                // directory, overwritten on every match — fine for one match at a time, but
                // Tournament mode runs up to 4 EngineMatchService instances concurrently, and
                // StreamWriter opens a file with exclusive write access by default: only the
                // first of the 4 concurrent StartMatchAsync calls could actually open it, and
                // the other 3 threw IOException here, BEFORE this try block existed around
                // this line — so the exception propagated straight out of this fire-and-forget
                // async method as a silent unobserved task exception, and those 3 matches'
                // engines never even got created. Now unique per match and inside the try, so
                // any failure here is caught below and surfaces via OnMatchEnded instead.
                string logsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(logsDir);
                string logPath = Path.Combine(logsDir, $"match_debug_{Guid.NewGuid():N}.txt");
                _matchLog = new StreamWriter(logPath, append: false) { AutoFlush = true };
                LogM($"=== MATCH START: {whiteEngine} (W) vs {blackEngine} (B) | TC={timeControl} | FEN={startingFen ?? "startpos"} ===");

                OnStatusChanged?.Invoke($"Initializing {whiteEngine} (White)...");

                // Create two separate engine instances
                this.whiteEngine = new ChessEngineService(config);
                await this.whiteEngine.InitializeAsync(whiteEnginePath);
                this.whiteEngine.MatchLog = _matchLog;

                if (this.whiteEngine.State != EngineState.Ready)
                {
                    LogM($"ERROR: white engine failed to initialize (state={this.whiteEngine.State})");
                    OnMatchEnded?.Invoke(new EngineMatchResult
                    {
                        Outcome = MatchOutcome.Interrupted,
                        Termination = Stopped ? MatchTermination.UserStopped : MatchTermination.EngineError,
                        TotalMoves = 0
                    });
                    return;
                }

                OnStatusChanged?.Invoke($"Initializing {blackEngine} (Black)...");

                this.blackEngine = new ChessEngineService(config);
                await this.blackEngine.InitializeAsync(blackEnginePath);
                this.blackEngine.MatchLog = _matchLog;

                if (this.blackEngine.State != EngineState.Ready)
                {
                    LogM($"ERROR: black engine failed to initialize (state={this.blackEngine.State})");
                    OnMatchEnded?.Invoke(new EngineMatchResult
                    {
                        Outcome = MatchOutcome.Interrupted,
                        Termination = Stopped ? MatchTermination.UserStopped : MatchTermination.EngineError,
                        TotalMoves = 0
                    });
                    return;
                }

                // Chess960: engines must castle as king-takes-rook, or a castle onto an empty
                // square (king c1, rook h1 -> "c1g1") can't be told apart from a king move.
                if (chess960)
                {
                    await this.whiteEngine.SetChess960Async(true);
                    await this.blackEngine.SetChess960Async(true);
                }

                // Initialize game state
                string fen = startingFen ?? GameSession.StartingFen;
                session = new GameSession { Chess960Mode = chess960 };
                session.LoadFen(fen);
                repetitions.Reset(fen);
                _adjEvalHistory.Clear();
                moveCount = 0;

                // Initialize clocks
                if (timeControl.Type == TimeControlType.TotalPlusIncrement ||
                    timeControl.Type == TimeControlType.RepeatingPeriod)
                {
                    whiteRemainingMs = timeControl.TotalTimeMs;
                    blackRemainingMs = timeControl.TotalTimeMs;
                }
                else
                {
                    whiteRemainingMs = 0;
                    blackRemainingMs = 0;
                }

                if (timeControl.Type == TimeControlType.RepeatingPeriod)
                {
                    whitePeriodMovesLeft = timeControl.MovesPerPeriod;
                    blackPeriodMovesLeft = timeControl.MovesPerPeriod;
                }

                isRunning = true;
                OnStatusChanged?.Invoke($"Match started: {whiteEngine} vs {blackEngine}");

                // Run the match loop
                await RunMatchLoopAsync(matchCts.Token);
            }
            catch (OperationCanceledException)
            {
                // Cancellation propagated from delay/animation wait between moves (e.g. fixed-depth stop)
                OnStatusChanged?.Invoke("Match stopped");
                OnMatchEnded?.Invoke(new EngineMatchResult
                {
                    Outcome = MatchOutcome.Interrupted,
                    Termination = MatchTermination.UserStopped,
                    TotalMoves = moveCount,
                    TimeControl = timeControl.Type
                });
            }
            catch (Exception ex) when (Stopped)
            {
                // Closing the window disposes what the loop is still using: whatever that throws
                // is the stop, not an engine error.
                CrashLogger.LogHandled(ex, "EngineMatchService.StartMatch (stopped)");
                OnStatusChanged?.Invoke("Match stopped");
                OnMatchEnded?.Invoke(new EngineMatchResult
                {
                    Outcome = MatchOutcome.Interrupted,
                    Termination = MatchTermination.UserStopped,
                    TotalMoves = moveCount,
                    TimeControl = timeControl.Type
                });
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "EngineMatchService.StartMatch");
                OnStatusChanged?.Invoke($"Match error: {ex.Message}");
                OnMatchEnded?.Invoke(new EngineMatchResult
                {
                    Outcome = MatchOutcome.Interrupted,
                    Termination = MatchTermination.EngineError,
                    TotalMoves = moveCount,
                    TimeControl = timeControl.Type
                });
            }
            finally
            {
                isRunning = false;
            }
        }

        public void StopMatch()
        {
            matchCts?.Cancel();
        }

        public void NotifyAnimationCompleted()
        {
            _animTcs?.TrySetResult(true);
        }

        private async Task RunMatchLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                bool whiteToMove = session.WhiteToMove;
                var activeEngine = whiteToMove ? whiteEngine : blackEngine;
                string activeName = whiteToMove ? whiteEngineName : blackEngineName;
                string side = whiteToMove ? "White" : "Black";

                // Build FEN and go command (computed before alive check so we can log it on error)
                string fen = session.GetFen();
                long activeRemaining = whiteToMove ? whiteRemainingMs : blackRemainingMs;
                LogM($"--- Move #{moveCount + 1} | {side} ({activeName}) | wtime={whiteRemainingMs} btime={blackRemainingMs} | FEN: {fen}");

                if (activeEngine == null || !activeEngine.IsEngineAlive())
                {
                    string exitInfo = activeEngine?.GetProcessInfo() ?? "engine=null";
                    LogM($"ENGINE DEAD: {side} ({activeName}) not alive — {exitInfo} — EndMatch(EngineError)");
                    EndMatch(MatchTermination.EngineError,
                        whiteToMove ? MatchOutcome.BlackWins : MatchOutcome.WhiteWins);
                    return;
                }

                OnStatusChanged?.Invoke($"{activeName} ({side}) thinking...");

                int movesToGo = timeControl.Type == TimeControlType.RepeatingPeriod
                    ? (whiteToMove ? whitePeriodMovesLeft : blackPeriodMovesLeft)
                    : 0;
                string goCommand = timeControl.BuildGoCommand(whiteRemainingMs, blackRemainingMs, movesToGo);
                int timeoutMs = timeControl.GetTimeoutMs(activeRemaining);

                // Fire clock update
                OnClockUpdated?.Invoke(whiteRemainingMs, blackRemainingMs, whiteToMove);

                // Measure thinking time
                moveStopwatch.Restart();

                // The engine's move and its own eval of it (White's view), the fallback when
                // no annotator runs (see below).
                string? bestMove;
                string? engineEval;
                try
                {
                    (bestMove, engineEval) = await activeEngine.GetMoveForMatchAsync(fen, goCommand, timeoutMs, ct);
                }
                catch (OperationCanceledException)
                {
                    // Match was stopped
                    EndMatch(MatchTermination.UserStopped, MatchOutcome.Interrupted);
                    return;
                }

                // Stopped while the engine answered: closing the window disposes the engines,
                // which then read as dead. A move (or none) after the stop is no result.
                if (ct.IsCancellationRequested)
                {
                    EndMatch(MatchTermination.UserStopped, MatchOutcome.Interrupted);
                    return;
                }

                moveStopwatch.Stop();
                long moveTimeMs = moveStopwatch.ElapsedMilliseconds;
                LogM($"GetMoveForMatchAsync returned: move={bestMove ?? "(null)"} in {moveTimeMs}ms");

                // Update clock
                if (timeControl.Type == TimeControlType.TotalPlusIncrement)
                {
                    if (whiteToMove)
                    {
                        whiteRemainingMs -= moveTimeMs;
                        whiteRemainingMs += timeControl.IncrementMs;
                        if (whiteRemainingMs <= 0)
                        {
                            whiteRemainingMs = 0;
                            EndMatch(MatchTermination.TimeForfeit, MatchOutcome.BlackWins);
                            return;
                        }
                    }
                    else
                    {
                        blackRemainingMs -= moveTimeMs;
                        blackRemainingMs += timeControl.IncrementMs;
                        if (blackRemainingMs <= 0)
                        {
                            blackRemainingMs = 0;
                            EndMatch(MatchTermination.TimeForfeit, MatchOutcome.WhiteWins);
                            return;
                        }
                    }
                }
                else if (timeControl.Type == TimeControlType.RepeatingPeriod)
                {
                    if (whiteToMove)
                    {
                        whiteRemainingMs -= moveTimeMs;
                        if (whiteRemainingMs <= 0)
                        {
                            whiteRemainingMs = 0;
                            EndMatch(MatchTermination.TimeForfeit, MatchOutcome.BlackWins);
                            return;
                        }
                        whitePeriodMovesLeft--;
                        if (whitePeriodMovesLeft <= 0)
                        {
                            whiteRemainingMs += timeControl.TotalTimeMs;
                            whitePeriodMovesLeft = timeControl.MovesPerPeriod;
                        }
                    }
                    else
                    {
                        blackRemainingMs -= moveTimeMs;
                        if (blackRemainingMs <= 0)
                        {
                            blackRemainingMs = 0;
                            EndMatch(MatchTermination.TimeForfeit, MatchOutcome.WhiteWins);
                            return;
                        }
                        blackPeriodMovesLeft--;
                        if (blackPeriodMovesLeft <= 0)
                        {
                            blackRemainingMs += timeControl.TotalTimeMs;
                            blackPeriodMovesLeft = timeControl.MovesPerPeriod;
                        }
                    }
                }

                // Track elapsed for display
                if (whiteToMove)
                    whiteElapsedThisMove = moveTimeMs;
                else
                    blackElapsedThisMove = moveTimeMs;

                // A null move can mean two very different things: the engine genuinely has
                // no legal move (real checkmate/stalemate), or it timed out/crashed/died
                // mid-search (GetMoveForMatchAsync sets State = Error in that case). Only
                // trust the checkmate/stalemate read when the engine is still healthy —
                // otherwise this is a forfeit, not a drawn or lost-on-the-board game.
                if (string.IsNullOrEmpty(bestMove))
                {
                    if (activeEngine.State == EngineState.Error || !activeEngine.IsEngineAlive())
                    {
                        LogM($"ENGINE TIMEOUT/CRASH: {side} ({activeName}) returned no move while unhealthy — EndMatch(EngineError)");
                        EndMatch(MatchTermination.EngineError,
                            whiteToMove ? MatchOutcome.BlackWins : MatchOutcome.WhiteWins);
                        return;
                    }

                    // Determine if it's checkmate or stalemate by checking if king is in check
                    bool inCheck = IsKingInCheck(session.Board, whiteToMove);
                    if (inCheck)
                    {
                        EndMatch(MatchTermination.Checkmate,
                            whiteToMove ? MatchOutcome.BlackWins : MatchOutcome.WhiteWins);
                    }
                    else
                    {
                        EndMatch(MatchTermination.Stalemate, MatchOutcome.Draw);
                    }
                    return;
                }

                // Apply the move to game state
                char movingPiece = GetMovingPiece(bestMove);

                // Sanity check: the piece being moved must belong to the side to move.
                // If violated, the engine played a piece it doesn't own — corrupted board or engine bug.
                bool wrongColor = movingPiece == '.' ||
                                  (whiteToMove  && char.IsLower(movingPiece)) ||
                                  (!whiteToMove && char.IsUpper(movingPiece));
                if (wrongColor)
                {
                    CrashLogger.LogWarning($"[Match] ILLEGAL MOVE DETECTED: {activeName} played {bestMove} " +
                                    $"(piece='{movingPiece}', side={(whiteToMove ? "White" : "Black")}) in FEN: {fen}");
                    EndMatch(MatchTermination.EngineError,
                        whiteToMove ? MatchOutcome.BlackWins : MatchOutcome.WhiteWins);
                    return;
                }

                // Board, castling rights (incl. Chess960 rook files), en passant, clocks, side to move.
                session.ExecuteMove(bestMove);
                moveCount++;

                // Stop the previous annotation (it was running while the engine thought).
                // Drain completes in ~50ms (stop + bestmove). Fast enough to be imperceptible.
                if (_annotCts != null && _annotTask != null)
                {
                    _annotCts.Cancel();
                    try { await _annotTask; } catch { }
                    _annotCts.Dispose();
                    _annotCts = null;
                    _annotTask = null;
                }

                string newFen = session.GetFen();
                // The annotator is the one judge of the game whenever it runs: each engine sees
                // the position its own way, and their evals in turn would swing the eval bar,
                // the eval graph and the brilliant-move check from one view to the other.
                // Without one (a tournament board nobody is watching) the moving engine's eval
                // still gives the record and adjudication a number.
                string? moveEval = null;

                if (AnnotatorEngine?.State == EngineState.Ready)
                {
                    // Start continuous annotation — fires OnAnnotatorEvalUpdated at each depth
                    // (the live eval bar), and keeps running while the next engine thinks.
                    // Wait briefly for its first result so the move gets an eval.
                    var firstEvalTcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _annotCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

                    _annotTask = AnnotatorEngine.StreamPositionEvalAsync(
                        newFen,
                        config.EngineDepth,
                        eval =>
                        {
                            firstEvalTcs.TrySetResult(eval);
                            OnAnnotatorEvalUpdated?.Invoke(eval);
                        },
                        _annotCts.Token,
                        AnnotatorLines,
                        analysis => OnPositionAnalysed?.Invoke(newFen, analysis));

                    try
                    {
                        using var quickCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        quickCts.CancelAfter(300);
                        moveEval = await firstEvalTcs.Task.WaitAsync(quickCts.Token);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch { /* 300ms timeout — proceed with null eval */ }
                }
                else
                {
                    moveEval = engineEval;
                }

                OnMovePlayed?.Invoke(bestMove, newFen, moveTimeMs, moveEval);
                OnClockUpdated?.Invoke(whiteRemainingMs, blackRemainingMs, session.WhiteToMove);

                // Adjudication
                if (AdjudicationEnabled && TryCheckAdjudication(moveEval, out var adjTermination, out var adjOutcome))
                {
                    EndMatch(adjTermination, adjOutcome);
                    return;
                }

                // Check for checkmate or stalemate by verifying legal moves exist
                if (!HasAnyLegalMove())
                {
                    bool inCheck = IsKingInCheck(session.Board, session.WhiteToMove);
                    if (inCheck)
                    {
                        // The side that just moved delivered checkmate
                        EndMatch(MatchTermination.Checkmate,
                            session.WhiteToMove ? MatchOutcome.BlackWins : MatchOutcome.WhiteWins);
                    }
                    else
                    {
                        EndMatch(MatchTermination.Stalemate, MatchOutcome.Draw);
                    }
                    return;
                }

                // Check draw conditions
                if (session.HalfmoveClock >= 100)
                {
                    EndMatch(MatchTermination.FiftyMoveRule, MatchOutcome.Draw);
                    return;
                }

                if (repetitions.Record(newFen) >= 3)
                {
                    EndMatch(MatchTermination.ThreefoldRepetition, MatchOutcome.Draw);
                    return;
                }

                if (ChessRulesService.IsInsufficientMaterial(session.Board.ToFEN()))
                {
                    EndMatch(MatchTermination.InsufficientMaterial, MatchOutcome.Draw);
                    return;
                }

                // Wait for the board animation to finish before requesting the next move.
                // Falls back to a 700ms safety timeout so the match never hangs if the
                // AnimationCompleted event is somehow missed.
                if (WaitForAnimation)
                {
                    _animTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    try { await _animTcs.Task.WaitAsync(TimeSpan.FromMilliseconds(700), ct); }
                    catch (TimeoutException) { }
                    _animTcs = null;
                }
                else
                {
                    await Task.Delay(30, ct);
                }
            }

            // If we reach here, cancellation was requested
            EndMatch(MatchTermination.UserStopped, MatchOutcome.Interrupted);
        }

        private char GetMovingPiece(string uciMove)
        {
            if (uciMove.Length < 4) return '.';
            int srcFile = uciMove[0] - 'a';
            int srcRank = 8 - (uciMove[1] - '0');
            if (srcFile < 0 || srcFile > 7 || srcRank < 0 || srcRank > 7) return '.';
            return session.Board.GetPiece(srcRank, srcFile);
        }

        private bool TryCheckAdjudication(string? evalStr, out MatchTermination termination, out MatchOutcome outcome)
        {
            termination = MatchTermination.None;
            outcome = MatchOutcome.Interrupted;

            int? cp = ParseEvalCp(evalStr);
            if (cp == null) return false;

            _adjEvalHistory.Add(cp.Value);
            if (_adjEvalHistory.Count > AdjudicatePlies)
                _adjEvalHistory.RemoveAt(0);

            if (_adjEvalHistory.Count < AdjudicatePlies) return false;

            // Resign: all recent evals heavily favour one side
            if (_adjEvalHistory.All(e => e >= AdjudicateResignCp))
            {
                termination = MatchTermination.AdjudicationResign;
                outcome = MatchOutcome.WhiteWins;
                return true;
            }
            if (_adjEvalHistory.All(e => e <= -AdjudicateResignCp))
            {
                termination = MatchTermination.AdjudicationResign;
                outcome = MatchOutcome.BlackWins;
                return true;
            }

            // Draw: all recent evals are near zero
            if (_adjEvalHistory.All(e => Math.Abs(e) <= AdjudicateDrawCp))
            {
                termination = MatchTermination.AdjudicationDraw;
                outcome = MatchOutcome.Draw;
                return true;
            }

            return false;
        }

        // Centipawns, White's view; a mate either way counts as +-30000.
        internal static int? ParseEvalCp(string? eval)
        {
            if (!Models.Score.TryParse(eval, out var score)) return null;
            if (score.Mate is int mate) return mate >= 0 ? 30000 : -30000;
            return score.Cp;
        }

        // The match was stopped or the service disposed (the window closed).
        private bool Stopped => _disposed || matchCts?.IsCancellationRequested == true;

        private void EndMatch(MatchTermination termination, MatchOutcome outcome)
        {
            // Stopped (the window closed) while the loop was between its checks: Dispose takes
            // the engines away, so the loop finds none and reads it as an engine error.
            if (termination == MatchTermination.EngineError && Stopped)
            {
                termination = MatchTermination.UserStopped;
                outcome = MatchOutcome.Interrupted;
            }
            isRunning = false;
            LogM($"=== END MATCH: termination={termination} outcome={outcome} moves={moveCount} ===");
            _annotCts?.Cancel();

            var result = new EngineMatchResult
            {
                Outcome = outcome,
                Termination = termination,
                TotalMoves = moveCount,
                WhiteTimeRemainingMs = whiteRemainingMs,
                BlackTimeRemainingMs = blackRemainingMs,
                TimeControl = timeControl.Type
            };

            OnStatusChanged?.Invoke(result.GetResultString());
            OnMatchEnded?.Invoke(result);
        }

        // CHESSDROID_AUDIT.md §6.3: was an independent copy; redirected onto MoveGenerator's
        // (Phase 4 slice 1, perft-verified) after characterization tests (IsKingInCheckConsistencyTests,
        // in ChessDroid.Tests) confirmed the other 3 independent copies already agreed everywhere.
        private static bool IsKingInCheck(ChessBoard board, bool whiteKing) => MoveGenerator.IsKingInCheck(board, whiteKing);

        /// <summary>
        /// Checks if the side to move has at least one legal move (false = checkmate or
        /// stalemate), through the same MoveGenerator the analysis board uses.
        /// </summary>
        private bool HasAnyLegalMove() => session.GetAllLegalMovesUci().Count > 0;

        private bool _disposed;

        /// <summary>Ends the match and its engines. Safe to call more than once.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            matchCts?.Cancel();
            matchCts?.Dispose();
            _annotCts?.Cancel();
            _annotCts?.Dispose();
            if (whiteEngine != null) whiteEngine.MatchLog = null;
            if (blackEngine != null) blackEngine.MatchLog = null;
            try { _matchLog?.Close(); } catch { }
            _matchLog = null;

            if (whiteEngine != null)
            {
                try { whiteEngine.Dispose(); } catch { }
                whiteEngine = null;
            }

            if (blackEngine != null)
            {
                try { blackEngine.Dispose(); } catch { }
                blackEngine = null;
            }

            GC.SuppressFinalize(this);
        }
    }
}
