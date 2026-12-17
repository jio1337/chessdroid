using System.Globalization;
using System.Diagnostics;
using System.Threading.Channels;
using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Engine state machine states (SCID-inspired)
    /// </summary>
    public enum EngineState
    {
        Uninitialized,  // Engine not started
        Starting,       // Engine process started, waiting for uciok
        Ready,          // Engine ready, can accept commands
        Analyzing,      // Engine analyzing position
        Error           // Engine in error state, needs restart
    }

    public class ChessEngineService : IDisposable
    {
        private Process? engineProcess;
        private StreamWriter? engineInput;
        private StreamReader? engineOutput;
        private readonly AppConfig config;
        private string? lastEnginePath;
        private EngineState state = EngineState.Uninitialized;
        private readonly object stateLock = new object();
        private readonly SemaphoreSlim _analysisSemaphore = new SemaphoreSlim(1, 1);

        // Last value sent for each UCI option, so SetOptionCachedAsync can skip the
        // round-trip when nothing actually changed. In recent Stockfish versions,
        // changing Threads re-creates the thread pool and clears the hash table, so
        // resending the same value on every single analysis request (as this code used
        // to) silently defeated preserveHashTables and added latency to every navigation.
        // Cleared on every process teardown — a fresh engine process reverts to its own
        // UCI defaults, so a cached "already sent" value from the previous process must
        // not be trusted.
        private readonly Dictionary<string, string> _lastSetOptions = new();

        // Single dedicated background task that owns the StreamReader and is the only
        // thing that ever calls engineOutput.ReadLineAsync. Every other method reads
        // through the channel instead. Before this, half a dozen methods each ran their
        // own inline read loop directly against the shared StreamReader; serialization
        // relied entirely on callers never overlapping, which held in practice but meant
        // a concurrent read from two call sites (e.g. GetMoveForMatchAsync, which does
        // NOT take _analysisSemaphore) would have been undefined behavior on the reader.
        // A Channel<string> makes concurrent consumption well-defined and lets every
        // consumer stay off the UI thread via ConfigureAwait(false) without worrying
        // about who currently owns the pipe.
        private Channel<string>? _lineChannel;
        private CancellationTokenSource? _readerCts;
        private Task? _readerTask;

        private void StartLineReader()
        {
            _readerCts = new CancellationTokenSource();
            var ct = _readerCts.Token;
            var channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = true });
            _lineChannel = channel;
            var output = engineOutput;

            _readerTask = Task.Run(async () =>
            {
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        string? line;
                        try
                        {
                            line = await output!.ReadLineAsync(ct).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex)
                        {
                            CrashLogger.LogHandled(ex, "Engine reader task");
                            break;
                        }
                        if (line == null) break; // EOF — engine process exited
                        await channel.Writer.WriteAsync(line, ct).ConfigureAwait(false);
                    }
                }
                finally
                {
                    channel.Writer.TryComplete();
                }
            }, CancellationToken.None);
        }

        private void StopLineReader()
        {
            try { _readerCts?.Cancel(); } catch { }
            _lineChannel?.Writer.TryComplete();
            _readerCts?.Dispose();
            _readerCts = null;
            _readerTask = null;
            _lineChannel = null;
        }

        /// <summary>
        /// Reads the next engine output line from the background reader's channel.
        /// Returns null on channel completion (engine died/pipe closed) — same meaning
        /// as the old "line == null" EOF case callers already handled by looping back
        /// to their IsEngineAlive() check. Cancelling ct throws OperationCanceledException,
        /// same as the StreamReader.ReadLineAsync(ct) it replaces.
        /// </summary>
        private async Task<string?> ReadEngineLineAsync(CancellationToken ct)
        {
            var reader = _lineChannel?.Reader;
            if (reader == null) return null;
            try
            {
                return await reader.ReadAsync(ct).ConfigureAwait(false);
            }
            catch (ChannelClosedException)
            {
                return null;
            }
        }

        // When set, all match UCI communication is written to this writer in addition to Debug output.
        public TextWriter? MatchLog { get; set; }
        // The match closes this log when it ends, possibly while a search is still answering.
        private void LogM(string msg)
        {
            var log = MatchLog;
            try { log?.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [{EngineName}] {msg}"); log?.Flush(); }
            catch (ObjectDisposedException) { }
        }


        // UCI Protocol Commands
        private const string UCI_CMD_UCI = "uci";

        private const string UCI_CMD_UCINEWGAME = "ucinewgame";
        private const string UCI_CMD_POSITION = "position fen";
        private const string UCI_CMD_GO_DEPTH = "go depth";
        private const string UCI_CMD_SETOPTION = "setoption name";
        private const string UCI_RESPONSE_INFO = "info";
        private const string UCI_RESPONSE_BESTMOVE = "bestmove";
        private const string UCI_TOKEN_MULTIPV = "multipv";
        private const string UCI_TOKEN_SCORE = "score";
        private const string UCI_TOKEN_CP = "cp";
        private const string UCI_TOKEN_MATE = "mate";
        private const string UCI_TOKEN_PV = "pv";
        private const string UCI_TOKEN_WDL = "wdl";

        public ChessEngineService(AppConfig config)
        {
            this.config = config;
        }

        /// <summary>
        /// Get current engine state
        /// </summary>
        public EngineState State
        {
            get { lock (stateLock) return state; }
            private set { lock (stateLock) state = value; }
        }

        /// True if the engine advertised UCI_LimitStrength during init (supports Elo targeting).
        public bool SupportsEloTargeting { get; private set; }

        /// <summary>
        /// Get the name of the currently loaded engine (derived from file name)
        /// </summary>
        public string EngineName
        {
            get
            {
                if (string.IsNullOrEmpty(lastEnginePath))
                    return "Unknown Engine";
                return Path.GetFileNameWithoutExtension(lastEnginePath);
            }
        }

        /// <summary>
        /// Check if engine process is alive and ready
        /// </summary>
        public bool IsEngineAlive()
        {
            return engineProcess != null && !engineProcess.HasExited && engineInput != null && engineOutput != null;
        }

        /// Returns a short description of the process state, used for crash diagnostics in the match log.
        public string GetProcessInfo()
        {
            try
            {
                if (engineProcess == null) return "process=null";
                if (engineProcess.HasExited) return $"exited(code={engineProcess.ExitCode})";
                return "running(pipe_broken?)";
            }
            catch (Exception ex) { return $"exception:{ex.Message}"; }
        }

        /// <summary>
        /// Synchronizes with the engine using isready/readyok protocol.
        /// This ensures all previous commands have been processed before continuing.
        /// SCID-inspired pattern for reliable engine communication.
        /// </summary>
        /// <param name="timeoutMs">Timeout in milliseconds (default 3000ms)</param>
        /// <returns>True if engine responded with readyok, false otherwise</returns>
        private async Task<bool> SyncWithEngineAsync(int timeoutMs = 3000)
        {
            try
            {
                if (!IsEngineAlive())
                {
                    Debug.WriteLine("SyncWithEngine: Engine not alive");
                    LogM("SYNC FAIL: engine not alive before sending isready");
                    State = EngineState.Error;
                    return false;
                }

                if (!await SafeWriteLineAsync("isready").ConfigureAwait(false))
                {
                    Debug.WriteLine("SyncWithEngine: Failed to send isready");
                    LogM("SYNC FAIL: could not write isready to engine pipe");
                    State = EngineState.Error;
                    return false;
                }

                LogM("SYNC: isready sent");
                using var cts = new CancellationTokenSource(timeoutMs);
                while (IsEngineAlive())
                {
                    try
                    {
                        string? line = await ReadEngineLineAsync(cts.Token).ConfigureAwait(false);
                        if (line != null && line.StartsWith("readyok", StringComparison.Ordinal))
                        {
                            Debug.WriteLine("SyncWithEngine: Received readyok - engine synchronized");
                            LogM("SYNC OK: readyok received");
                            State = EngineState.Ready;
                            return true;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        Debug.WriteLine($"SyncWithEngine: Timeout after {timeoutMs}ms waiting for readyok");
                        LogM($"SYNC TIMEOUT: no readyok within {timeoutMs}ms — engine hung?");
                        State = EngineState.Error;
                        return false;
                    }
                }

                Debug.WriteLine("SyncWithEngine: Engine died while waiting for readyok");
                LogM("SYNC FAIL: engine process exited while waiting for readyok");
                State = EngineState.Error;
                return false;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "SyncWithEngine");
                LogM($"SYNC ERROR: {ex.Message}");
                State = EngineState.Error;
                return false;
            }
        }

        /// <summary>
        /// Safely write to engine, checking if process is alive first
        /// </summary>
        /// <summary>Engine threads for continuous analysis on a machine with <paramref name="processors"/> logical processors.</summary>
        internal static int ContinuousThreads(int processors) => Math.Max(1, processors - Math.Max(1, processors / 4));

        // The window and everything else the person runs go first; the engine takes what is left, which is
        // nearly everything. Timed games use engines of their own, on one thread, at normal priority.
        private void LowerPriority()
        {
            try
            {
                if (engineProcess is { HasExited: false } p && p.PriorityClass == ProcessPriorityClass.Normal)
                    p.PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Debug.WriteLine($"Engine priority unchanged: {ex.Message}");
            }
        }

        /// <summary>
        /// Sends "setoption name {name} value {value}" only if it differs from the last
        /// value sent for that option on this process. See _lastSetOptions for why this
        /// matters beyond saving a write.
        /// </summary>
        private async Task<bool> SetOptionCachedAsync(string name, string value)
        {
            if (_lastSetOptions.TryGetValue(name, out string? last) && last == value)
                return true;

            bool ok = await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} {name} value {value}").ConfigureAwait(false);
            if (ok) _lastSetOptions[name] = value;
            return ok;
        }

        // One command at a time: a "stop" from the UI, the annotator and a search's
        // "position"/"go" can arrive together, and overlapping WriteLineAsync calls on the
        // same StreamWriter throw ("stream is currently in use"), losing the command.
        private readonly SemaphoreSlim _writeLock = new(1, 1);

        internal async Task<bool> SafeWriteLineAsync(string command)
        {
            await _writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsEngineAlive())
                {
                    Debug.WriteLine($"Engine not alive, cannot send: {command}");
                    return false;
                }

                await engineInput!.WriteLineAsync(command).ConfigureAwait(false);
                await engineInput.FlushAsync().ConfigureAwait(false);
                return true;
            }
            catch (IOException ex)
            {
                CrashLogger.LogHandled(ex, "Writing to engine (IO)");
                return false;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Writing to engine");
                return false;
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public async Task InitializeAsync(string enginePath)
        {
            try
            {
                // Resolve engine path - check Engines folder if path doesn't exist directly
                string resolvedPath = enginePath;
                if (!File.Exists(resolvedPath))
                {
                    // Try in Engines subfolder
                    string enginesFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Engines");
                    string engineInFolder = Path.Combine(enginesFolder, Path.GetFileName(enginePath));
                    if (File.Exists(engineInFolder))
                    {
                        resolvedPath = engineInFolder;
                        Debug.WriteLine($"Engine resolved to Engines folder: {resolvedPath}");
                    }
                    else
                    {
                        Debug.WriteLine($"Engine not found at: {enginePath} or {engineInFolder}");
                    }
                }

                // Store path for restart capability
                lastEnginePath = resolvedPath;
                State = EngineState.Starting;

                // Clean up any existing process
                CleanupProcess();

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = resolvedPath,
                    // Without this, the child process inherits chessdroid's own CWD
                    // (e.g. wherever `dotnet run` was invoked from), not the engine's
                    // folder. FromZero loads its NNUE weights via a relative path
                    // ("fromzero.bin") -- with the wrong CWD that lookup silently
                    // fails, leaving the engine evaluating every position as a flat
                    // 0 (uninitialized weights) instead of erroring loudly.
                    WorkingDirectory = Path.GetDirectoryName(resolvedPath) ?? AppDomain.CurrentDomain.BaseDirectory,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = false,
                    CreateNoWindow = true
                };

                engineProcess = Process.Start(psi);
                if (engineProcess == null)
                    throw new InvalidOperationException("Failed to start engine process");

                engineInput = engineProcess.StandardInput;
                engineOutput = engineProcess.StandardOutput;
                StartLineReader();

                // Give the process a moment to fully start
                await Task.Delay(100).ConfigureAwait(false);

                if (!IsEngineAlive())
                {
                    throw new InvalidOperationException("Engine process died immediately after start");
                }

                // Step 1: Send 'uci' and wait for 'uciok' response
                if (!await SafeWriteLineAsync(UCI_CMD_UCI).ConfigureAwait(false))
                {
                    throw new InvalidOperationException("Failed to send UCI command");
                }

                // Wait for 'uciok' with timeout — collect option lines to detect capabilities
                bool receivedUciOk = false;
                SupportsEloTargeting = false;
                using (var cts = new CancellationTokenSource(5000))
                {
                    while (!receivedUciOk && IsEngineAlive())
                    {
                        try
                        {
                            string? line = await ReadEngineLineAsync(cts.Token).ConfigureAwait(false);
                            if (line == null) continue;
                            if (line.Contains("UCI_LimitStrength"))
                                SupportsEloTargeting = true;
                            if (line.StartsWith("uciok", StringComparison.Ordinal))
                            {
                                receivedUciOk = true;
                                Debug.WriteLine("Engine: received uciok");
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            CrashLogger.LogWarning("Engine start: timeout waiting for uciok");
                            break;
                        }
                    }
                }

                if (!IsEngineAlive())
                {
                    throw new InvalidOperationException("Engine died during UCI initialization");
                }

                // Step 1.5: Enable WDL output (for Lc0-inspired WDL display)
                await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} UCI_ShowWDL value true").ConfigureAwait(false);
                Debug.WriteLine("Engine: enabled UCI_ShowWDL for WDL output");

                // Step 1.6: Configure Syzygy tablebases if path is set and exists
                if (!string.IsNullOrWhiteSpace(config?.SyzygyPath) && Directory.Exists(config.SyzygyPath))
                {
                    await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} SyzygyPath value {config.SyzygyPath}").ConfigureAwait(false);
                    Debug.WriteLine($"Engine: set SyzygyPath to {config.SyzygyPath}");
                }

                // Step 2: Send 'isready' and wait for 'readyok'
                if (!await SafeWriteLineAsync("isready").ConfigureAwait(false))
                {
                    throw new InvalidOperationException("Failed to send isready command");
                }

                bool receivedReadyOk = false;
                using (var cts2 = new CancellationTokenSource(5000))
                {
                    while (!receivedReadyOk && IsEngineAlive())
                    {
                        try
                        {
                            string? line = await ReadEngineLineAsync(cts2.Token).ConfigureAwait(false);
                            if (line != null && line.StartsWith("readyok", StringComparison.Ordinal))
                            {
                                receivedReadyOk = true;
                                Debug.WriteLine("Engine: received readyok - fully initialized");
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            CrashLogger.LogWarning("Engine start: timeout waiting for readyok");
                            break;
                        }
                    }
                }

                // Set state based on initialization result
                if (receivedUciOk && receivedReadyOk && IsEngineAlive())
                {
                    State = EngineState.Ready;
                }
                else
                {
                    State = EngineState.Error;
                }

                Debug.WriteLine($"Engine initialized: uciok={receivedUciOk}, readyok={receivedReadyOk}, alive={IsEngineAlive()}, state={State}");
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Engine start");
                State = EngineState.Error;
                CleanupProcess();
                throw;
            }
        }

        public async Task<(string bestMove, string evaluation, List<string> pvs, List<string> evaluations, WDLInfo? wdl)> GetBestMoveAsync(
            string fen, int depth, int multiPV, bool preserveHashTables = true, string? searchMoves = null,
            CancellationToken ct = default)
        {
            string bestMove = "";
            string evaluation = "";
            var pvs = new List<string>();
            var evaluations = new List<string>();
            var wdls = new List<WDLInfo?>(); // per line, White's perspective; null where the engine sent none
            WDLInfo? wdlInfo = null;
            int retryCount = 0;

            bool whiteToMove = FenIsWhiteToMove(fen);

            // Tell any running analysis to stop so the semaphore holder exits fast
            if (State == EngineState.Analyzing && IsEngineAlive())
                await SafeWriteLineAsync("stop").ConfigureAwait(false);

            // Serialize: only one GetBestMoveAsync at a time
            try { await _analysisSemaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return (bestMove, evaluation, pvs, evaluations, wdlInfo); }

            try
            {
            while (retryCount < config.MaxEngineRetries)
            {
                // Check engine health before each attempt
                if (!IsEngineAlive())
                {
                    Debug.WriteLine($"Engine not alive at start of attempt {retryCount + 1}, restarting...");
                    await RestartAsync().ConfigureAwait(false);
                    if (!IsEngineAlive())
                    {
                        Debug.WriteLine("Failed to restart engine");
                        retryCount++;
                        continue;
                    }
                }

                try
                {
                    // Sync with engine before sending commands (SCID-inspired)
                    // This ensures the engine is ready and previous commands are processed
                    if (!await SyncWithEngineAsync().ConfigureAwait(false))
                    {
                        Debug.WriteLine("Engine sync failed before analysis");
                        throw new IOException("Engine sync failed");
                    }

                    // Configure MultiPV
                    if (!await SetOptionCachedAsync("MultiPV", multiPV.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false))
                    {
                        throw new IOException("Failed to set MultiPV option");
                    }

                    // Single thread → fully deterministic depth-based results
                    await SetOptionCachedAsync("Threads", "1").ConfigureAwait(false);

                    // Only send ucinewgame if we want to clear hash tables (e.g., new game)
                    // Preserving hash tables allows engine to reuse previous calculations
                    if (!preserveHashTables)
                    {
                        if (!await SafeWriteLineAsync(UCI_CMD_UCINEWGAME).ConfigureAwait(false))
                        {
                            throw new IOException("Failed to send ucinewgame");
                        }
                    }

                    // Set position (sanitize FEN so unknown piece chars don't offset engine columns)
                    if (!await SafeWriteLineAsync($"{UCI_CMD_POSITION} {ChessBoard.SanitizeFenForEngine(fen)}").ConfigureAwait(false))
                    {
                        throw new IOException("Failed to set position");
                    }

                    // Update state to analyzing
                    State = EngineState.Analyzing;

                    // Always depth-based: deterministic, reproducible results at exact depth.
                    string goCommand = $"{UCI_CMD_GO_DEPTH} {depth}";
                    // UCI "searchmoves": search only these root moves (a game move outside the top lines)
                    if (!string.IsNullOrWhiteSpace(searchMoves))
                        goCommand += $" searchmoves {searchMoves}";
                    int effectiveTimeout = config.EngineResponseTimeoutMs;

                    if (!await SafeWriteLineAsync(goCommand).ConfigureAwait(false))
                    {
                        throw new IOException("Failed to start analysis");
                    }

                    // Read analysis results
                    using var timeoutCts = new CancellationTokenSource(effectiveTimeout);
                    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, ct);
                    {
                        while (IsEngineAlive())
                        {
                            string? line = await ReadEngineLineAsync(linkedCts.Token).ConfigureAwait(false);

                            if (line == null) continue;

                            // Parse info lines containing PV
                            if (line.StartsWith(UCI_RESPONSE_INFO, StringComparison.Ordinal) && line.Contains(UCI_TOKEN_PV))
                            {
                                var parsed = UciInfoLineParser.ParsePvLine(line, whiteToMove);
                                int mpvIndex = parsed.MultiPv;
                                string evalStr = parsed.Eval;

                                string pvLine = string.Join(" ", parsed.PvMoves);

                                // Ensure the lists have the correct index
                                while (pvs.Count < mpvIndex)
                                {
                                    pvs.Add("");
                                    evaluations.Add("");
                                    wdls.Add(null);
                                }

                                pvs[mpvIndex - 1] = pvLine;
                                evaluations[mpvIndex - 1] = evalStr;
                                // The engine sends WDL from the side to move's point of view; store it as White's,
                                // like the evaluations. It belongs to this line, so it follows the line when sorted.
                                wdls[mpvIndex - 1] = WhitesView(parsed.Wdl, whiteToMove);

                                // The eval for PV1 (best line)
                                if (mpvIndex == 1)
                                    evaluation = evalStr;
                            }
                            else if (line.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal))
                            {
                                int _bm1 = line.IndexOf(' ');
                                if (_bm1 >= 0)
                                {
                                    int _bm2 = line.IndexOf(' ', _bm1 + 1);
                                    bestMove = _bm2 >= 0 ? line.Substring(_bm1 + 1, _bm2 - _bm1 - 1) : line.Substring(_bm1 + 1);
                                    if (bestMove == "(none)" || bestMove == "0000") bestMove = "";
                                }
                                break;
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(bestMove))
                    {
                        State = EngineState.Ready;
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested)
                    {
                        Debug.WriteLine("[Analysis] Cancelled by caller — draining engine");
                        if (State == EngineState.Analyzing)
                        {
                            await StopAndDrainAsync().ConfigureAwait(false);
                            State = EngineState.Ready;
                        }
                        break;
                    }
                    Debug.WriteLine($"Engine response timeout (attempt {retryCount + 1}/{config.MaxEngineRetries})");
                    State = EngineState.Error;
                }
                catch (IOException ex)
                {
                    CrashLogger.LogHandled(ex, "Engine analysis (IO)");
                    State = EngineState.Error;
                    // IO error likely means pipe is broken - force restart
                    CleanupProcess();
                }
                catch (Exception ex)
                {
                    CrashLogger.LogHandled(ex, "Engine analysis");
                    State = EngineState.Error;
                }

                retryCount++;

                if (retryCount < config.MaxEngineRetries)
                {
                    Debug.WriteLine($"Restarting engine (attempt {retryCount}/{config.MaxEngineRetries})...");
                    await RestartAsync().ConfigureAwait(false);
                    await Task.Delay(200, ct).ConfigureAwait(false); // Give engine time to initialize
                }
            }
            } // end try
            finally { _analysisSemaphore.Release(); }

            // Trim to requested count using GetRange (faster than LINQ Take.ToList)
            if (pvs.Count > multiPV)
            {
                pvs = pvs.GetRange(0, multiPV);
                evaluations = evaluations.GetRange(0, multiPV);
                wdls = wdls.GetRange(0, multiPV);
            }

            // Sort PV lines by evaluation (best to worst for current player)
            // This ensures consistent ordering even if engine sends updates out of order
            if (pvs.Count > 1 && evaluations.Count == pvs.Count)
            {
                (pvs, evaluations, wdls) = BestFirst(pvs, evaluations, wdls, whiteToMove);

                // Update bestMove and evaluation to match the sorted best line
                if (pvs.Count > 0 && !string.IsNullOrEmpty(pvs[0]))
                {
                    // Extract the first move from the best PV line
                    int _pvSp = pvs[0].IndexOf(' ');
                    string firstMove = _pvSp >= 0 ? pvs[0].Substring(0, _pvSp) : pvs[0];
                    if (!string.IsNullOrEmpty(firstMove))
                    {
                        bestMove = firstMove;
                    }
                }
                if (evaluations.Count > 0)
                    evaluation = evaluations[0];
            }

            // The header shows the engine's own WDL for the best line. Engines that don't send WDL
            // get an estimate from the best line's eval instead.
            wdlInfo = (wdls.Count > 0 ? wdls[0] : null) ?? EstimatedWdl(evaluation);

            return (bestMove, evaluation, pvs, evaluations, wdlInfo);
        }

        /// <summary>The engine sends WDL from the side to move's point of view; White's, like the evaluations.</summary>
        private static WDLInfo? WhitesView(WDLInfo? wdl, bool whiteToMove)
            => wdl == null || whiteToMove ? wdl : new WDLInfo(wdl.Loss, wdl.Draw, wdl.Win);

        private static WDLInfo? EstimatedWdl(string evaluation)
            => Models.Score.TryParse(evaluation, out var score) && score.Cp is int centipawns
                ? WDLUtilities.EstimateWDLFromCentipawns(centipawns) : null;

        /// <summary>
        /// The lines best first for the side to move (evaluations are White's view, so Black's
        /// best is the lowest); each keeps its evaluation and WDL.
        /// </summary>
        private static (List<string> pvs, List<string> evals, List<WDLInfo?> wdls) BestFirst(
            List<string> pvs, List<string> evals, List<WDLInfo?> wdls, bool whiteToMove)
        {
            var lines = pvs.Select((pv, i) => (Pv: pv, Eval: evals[i], Wdl: i < wdls.Count ? wdls[i] : null)).ToList();
            lines.Sort((a, b) =>
            {
                int order = ParseEvaluationForSorting(a.Eval).CompareTo(ParseEvaluationForSorting(b.Eval));
                return whiteToMove ? -order : order;
            });
            return (lines.Select(l => l.Pv).ToList(), lines.Select(l => l.Eval).ToList(), lines.Select(l => l.Wdl).ToList());
        }

        private static bool FenIsWhiteToMove(string fen)
        {
            int sp = fen.IndexOf(' ');
            return sp >= 0 && sp + 1 < fen.Length && fen[sp + 1] == 'w';
        }

        private static string? ParseEvalFromInfoLine(string line, bool whiteToMove)
        {
            int scp = line.IndexOf(" score cp ", StringComparison.Ordinal);
            if (scp >= 0)
            {
                int vs = scp + 10, ve = line.IndexOf(' ', scp + 10);
                if (double.TryParse(ve >= 0 ? line.AsSpan(vs, ve - vs) : line.AsSpan(vs), out double cp))
                {
                    double dcp = whiteToMove ? cp : -cp;
                    return Score.FromCentipawns(dcp).ToString();
                }
            }
            else
            {
                int smt = line.IndexOf(" score mate ", StringComparison.Ordinal);
                if (smt >= 0)
                {
                    int vs = smt + 12, ve = line.IndexOf(' ', smt + 12);
                    if (int.TryParse(ve >= 0 ? line.AsSpan(vs, ve - vs) : line.AsSpan(vs), out int mateIn))
                    {
                        int dm = whiteToMove ? mateIn : -mateIn;
                        return Score.FromMate(dm).ToString();
                    }
                }
            }
            return null;
        }

        private async Task StopAndDrainAsync(int timeoutMs = 300)
        {
            if (!IsEngineAlive()) return;
            await SafeWriteLineAsync("stop").ConfigureAwait(false);
            try
            {
                using var cts = new CancellationTokenSource(timeoutMs);
                while (IsEngineAlive())
                {
                    if ((await ReadEngineLineAsync(cts.Token).ConfigureAwait(false))?.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal) == true)
                        break;
                }
            }
            catch { }
        }

        /// <summary>
        /// Parse evaluation string for sorting purposes.
        /// All evaluations are now in WHITE's perspective (converted at parse time).
        /// Returns a numeric value where: higher = better for White, lower = better for Black.
        /// </summary>
        private static double ParseEvaluationForSorting(string evalStr)
        {
            if (!Models.Score.TryParse(evalStr, out var score))
                return double.MinValue;

            // Mate scores are White's view: "Mate in +X" White mates, "Mate in -X" Black mates.
            // White sorts descending and Black ascending, so a mate for the side sorting comes
            // first and the shorter mate before the longer: +X -> 100000 - X, -X -> -100000 + X.
            if (score.Mate is int mateIn)
            {
                if (mateIn > 0) return 100000.0 - mateIn;
                if (mateIn < 0) return -100000.0 + Math.Abs(mateIn);
                return 100000.0; // Mate in 0 (edge case)
            }
            return score.Pawns;
        }

        /// <summary>
        /// Sends "go infinite" and streams live analysis updates as the engine searches deeper.
        /// onUpdate(bestMove, eval, pvs, evals, wdl, depth) is called each time a full depth
        /// completes. Cancelling ct sends "stop" and drains the bestmove response cleanly.
        /// </summary>
        public async Task RunContinuousAnalysisAsync(
            string fen,
            int multiPV,
            Action<string, string, List<string>, List<string>, WDLInfo?, int> onUpdate,
            CancellationToken ct,
            bool preserveHashTables = true)
        {
            if (State == EngineState.Analyzing && IsEngineAlive())
                await SafeWriteLineAsync("stop").ConfigureAwait(false);

            try { await _analysisSemaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }

            try
            {
                if (!IsEngineAlive())
                {
                    await RestartAsync().ConfigureAwait(false);
                    if (!IsEngineAlive()) return;
                }
                if (!await SyncWithEngineAsync().ConfigureAwait(false)) return;

                await SetOptionCachedAsync("MultiPV", multiPV.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);

                // Many threads for continuous analysis (go infinite benefits from parallelism), but not all,
                // and behind the window: with every one taken at normal priority the window stuttered.
                int threadCount = ContinuousThreads(Environment.ProcessorCount);
                LowerPriority();
                await SetOptionCachedAsync("Threads", threadCount.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);

                if (!preserveHashTables)
                    await SafeWriteLineAsync(UCI_CMD_UCINEWGAME).ConfigureAwait(false);

                await SafeWriteLineAsync($"{UCI_CMD_POSITION} {ChessBoard.SanitizeFenForEngine(fen)}").ConfigureAwait(false);

                bool whiteToMove = FenIsWhiteToMove(fen);

                State = EngineState.Analyzing;
                await SafeWriteLineAsync("go infinite").ConfigureAwait(false);

                int    currentDepth    = 0;
                int    lastFiredDepth  = 0;
                int    highestMpvSeen  = 0;
                var    pvBuffer        = new string[multiPV];
                var    evalBuffer      = new string[multiPV];
                string bestMove        = "";
                string bestEval        = "";
                WDLInfo? wdl           = null;

                void FireUpdate(int depth)
                {
                    if (string.IsNullOrEmpty(bestMove) || depth == lastFiredDepth) return;
                    lastFiredDepth = depth;
                    var pvs   = pvBuffer.Take(Math.Max(1, highestMpvSeen)).ToList();
                    var evals = evalBuffer.Take(Math.Max(1, highestMpvSeen)).ToList();
                    onUpdate(bestMove, bestEval, pvs, evals, wdl, depth);
                }

                var pvMoves = new List<string>(64);
                bool completedNaturally = false;
                try
                {
                    while (IsEngineAlive())
                    {
                        string? line = await ReadEngineLineAsync(ct).ConfigureAwait(false);
                        if (line == null) continue;
                        if (line.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal)) { completedNaturally = true; break; }
                        if (!line.StartsWith(UCI_RESPONSE_INFO, StringComparison.Ordinal) || !line.Contains(UCI_TOKEN_PV)) continue;

                        var parsed   = UciInfoLineParser.ParsePvLine(line, whiteToMove);
                        int    depth    = parsed.Depth ?? currentDepth;
                        int    mpv      = parsed.MultiPv;
                        string lineEval = parsed.Eval;
                        pvMoves.Clear();
                        pvMoves.AddRange(parsed.PvMoves);
                        WDLInfo? lineWdl = parsed.Wdl;

                        // New depth: flush completed previous depth, reset buffers
                        if (depth > currentDepth)
                        {
                            if (currentDepth > 0) FireUpdate(currentDepth);
                            currentDepth   = depth;
                            Array.Clear(pvBuffer,   0, multiPV);
                            Array.Clear(evalBuffer, 0, multiPV);
                            highestMpvSeen = 0;
                        }

                        int idx = mpv - 1;
                        if (idx >= 0 && idx < multiPV)
                        {
                            pvBuffer[idx]   = string.Join(" ", pvMoves);
                            evalBuffer[idx] = lineEval;
                            if (mpv == 1)
                            {
                                bestEval = lineEval;
                                bestMove = pvMoves.Count > 0 ? pvMoves[0] : bestMove;
                                // Stockfish WDL is from the side-to-move's perspective.
                                // Convert to White's perspective so DisplayWDLInfo works correctly.
                                if (lineWdl != null)
                                    wdl = whiteToMove ? lineWdl : new WDLInfo(lineWdl.Loss, lineWdl.Draw, lineWdl.Win);
                            }
                            highestMpvSeen = Math.Max(highestMpvSeen, mpv);
                        }

                        // All multiPV lines for this depth received — push live update
                        if (highestMpvSeen >= multiPV) FireUpdate(currentDepth);
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    // Flush final depth on stop
                    if (currentDepth > 0) FireUpdate(currentDepth);

                    // Only stop+drain when cancelled — if bestmove was already consumed
                    // naturally, sending stop to an idle engine gets no response and the
                    // drain timer runs to completion, stalling the next analysis.
                    if (!completedNaturally)
                        await StopAndDrainAsync().ConfigureAwait(false);
                    State = EngineState.Ready;
                }
            }
            finally { _analysisSemaphore.Release(); }
        }

        /// <summary>
        /// Streamlined move request for engine-vs-engine matches.
        /// Unlike GetBestMoveAsync, does NOT send ucinewgame (preserves hash tables),
        /// uses MultiPV=1, and accepts an explicit go command string.
        /// Returns the best move and evaluation (in White's perspective).
        /// </summary>
        public async Task<(string? move, string? eval)> GetMoveForMatchAsync(string fen, string goCommand, int timeoutMs, CancellationToken ct)
        {
            // A search still winding down (Analyzing: e.g. a cancelled request stopping and
            // draining) is waited for on the semaphore below, not answered with "no move":
            // a bot game asking again right after a take back read that as stalemate.
            if (!IsEngineAlive() || State == EngineState.Error)
            {
                LogM($"GetMoveForMatchAsync: early exit — alive={IsEngineAlive()} state={State}");
                return (null, null);
            }

            // Was a bare State-check with no serialization against GetBestMoveAsync/
            // RunContinuousAnalysisAsync/StreamPositionEvalAsync, all of which DO take this
            // semaphore — a concurrent call on the same engine instance was check-then-act.
            //
            // No automated regression test for this specific race: a serious attempt was
            // made (same-thread back-to-back calls, Task.Run'd genuine thread-pool
            // concurrency, up to 40 repetitions) and none reliably reproduced it against a
            // deliberately-reverted pre-fix build. The `State != Ready` early-exit above
            // this comment is unchanged by the fix and still runs before the semaphore wait,
            // so most of the time one caller's check loses the race cleanly (by design, not
            // a bug) before the two calls ever get close enough to actually interleave their
            // writes — the real race window is narrower than a black-box timing test can
            // force without adding a test-only delay seam to this method, which wasn't worth
            // doing. Confirmed safe by code review and by live testing in the app. (Single
            // writes are now serialized too, by SafeWriteLineAsync's own lock; this semaphore
            // keeps a whole position/go exchange together.)
            try { await _analysisSemaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return (null, null); }

            bool whiteToMove = FenIsWhiteToMove(fen);

            try
            {
                // Sync with engine
                if (!await SyncWithEngineAsync().ConfigureAwait(false))
                {
                    LogM("GetMoveForMatchAsync: aborting — sync failed");
                    return (null, null);
                }

                // Set MultiPV to 1
                await SetOptionCachedAsync("MultiPV", "1").ConfigureAwait(false);

                // Set position (sanitize FEN so unknown piece chars don't offset engine columns)
                string sanitizedFen = ChessBoard.SanitizeFenForEngine(fen);
                Debug.WriteLine($"[Match:{EngineName}] send: position fen {sanitizedFen}");
                LogM($">>> position fen {sanitizedFen}");
                await SafeWriteLineAsync($"{UCI_CMD_POSITION} {sanitizedFen}").ConfigureAwait(false);

                // Start search
                State = EngineState.Analyzing;
                Debug.WriteLine($"[Match:{EngineName}] send: {goCommand}");
                LogM($">>> {goCommand}  (timeout={timeoutMs}ms)");
                await SafeWriteLineAsync(goCommand).ConfigureAwait(false);

                // Read until "bestmove", capturing last evaluation from info lines
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeoutMs);

                string? lastEval = null;

                while (IsEngineAlive())
                {
                    string? line = await ReadEngineLineAsync(cts.Token).ConfigureAwait(false);
                    if (line == null) continue;
                    Debug.WriteLine($"[Match:{EngineName}] recv: {line}");
                    LogM($"<<< {line}");

                    if (line.StartsWith(UCI_RESPONSE_INFO, StringComparison.Ordinal) && line.Contains(UCI_TOKEN_SCORE))
                    {
                        string? parsed = ParseEvalFromInfoLine(line, whiteToMove);
                        if (parsed != null) lastEval = parsed;
                    }
                    else if (line.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal))
                    {
                        State = EngineState.Ready;
                        int _bm1 = line.IndexOf(' ');
                        int _bm2 = _bm1 >= 0 ? line.IndexOf(' ', _bm1 + 1) : -1;
                        string move = _bm1 >= 0 ? (_bm2 >= 0 ? line.Substring(_bm1 + 1, _bm2 - _bm1 - 1) : line.Substring(_bm1 + 1)) : "";
                        bool isNullMove = string.IsNullOrEmpty(move) || move == "(none)" || move == "0000"
                            || (move.Length >= 4 && move[0] == move[2] && move[1] == move[3]);
                        if (isNullMove)
                        {
                            LogM($"BESTMOVE: (none/null) — treating as no legal move");
                            return (null, lastEval);
                        }
                        LogM($"BESTMOVE: {move}  eval={lastEval}");
                        return (move, lastEval);
                    }
                }

                int? exitCode = null;
                try { if (engineProcess?.HasExited == true) exitCode = engineProcess.ExitCode; } catch { }
                LogM($"ENGINE DIED while reading output — process exit code: {exitCode?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}");
                State = EngineState.Error;
                return (null, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // The caller abandoned this move (match stopped, bot move taken back) —
                // propagate so it isn't read as stalemate. Stop the search and drain its
                // bestmove first, like the other searches do: a bot game asks this engine
                // for its next move after a take back, and an engine left marked Error (or
                // still searching, with a stale bestmove queued) ended that game as a
                // "Bot error".
                LogM("CANCELLED: move request abandoned by caller");
                await StopAndDrainAsync().ConfigureAwait(false);
                State = EngineState.Ready;
                throw;
            }
            catch (OperationCanceledException)
            {
                // Internal timeout — return null so caller treats it as no legal move
                Debug.WriteLine("GetMoveForMatchAsync: Timed out");
                LogM($"TIMEOUT: no bestmove within {timeoutMs}ms");
                State = EngineState.Error;
                return (null, null);
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "GetMoveForMatchAsync");
                LogM($"EXCEPTION: {ex.GetType().Name} — {ex.Message}");
                State = EngineState.Error;
                return (null, null);
            }
            finally { _analysisSemaphore.Release(); }
        }

        /// <summary>
        /// Evaluates a position to a given depth and returns the eval in White's perspective.
        /// Used for neutral annotation during engine matches (annotator engine only — never called on playing engines).
        /// </summary>
        public async Task<string?> GetPositionEvalAsync(string fen, int depth, CancellationToken ct)
        {
            if (!IsEngineAlive() || State != EngineState.Ready)
                return null;

            // See GetMoveForMatchAsync's comment — same check-then-act gap against the
            // semaphore-protected analysis methods, closed the same way.
            try { await _analysisSemaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return null; }

            bool whiteToMove = FenIsWhiteToMove(fen);
            string? lastEval = null;

            try
            {
                if (!await SyncWithEngineAsync().ConfigureAwait(false))
                    return null;

                await SetOptionCachedAsync("MultiPV", "1").ConfigureAwait(false);
                await SafeWriteLineAsync($"{UCI_CMD_POSITION} {ChessBoard.SanitizeFenForEngine(fen)}").ConfigureAwait(false);

                State = EngineState.Analyzing;
                await SafeWriteLineAsync($"go depth {depth}").ConfigureAwait(false);

                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(6000);

                while (IsEngineAlive())
                {
                    string? line = await ReadEngineLineAsync(cts.Token).ConfigureAwait(false);
                    if (line == null) continue;

                    if (line.StartsWith(UCI_RESPONSE_INFO, StringComparison.Ordinal) && line.Contains(UCI_TOKEN_SCORE))
                    {
                        string? parsed = ParseEvalFromInfoLine(line, whiteToMove);
                        if (parsed != null) lastEval = parsed;
                    }
                    else if (line.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal))
                    {
                        State = EngineState.Ready;
                        return lastEval;
                    }
                }

                State = EngineState.Error;
                return null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                State = EngineState.Error;
                throw;
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("GetPositionEvalAsync: Timed out");
                State = EngineState.Error;
                return lastEval;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "GetPositionEvalAsync");
                State = EngineState.Error;
                return null;
            }
            finally { _analysisSemaphore.Release(); }
        }

        /// <summary>
        /// Evaluates a position using a fixed time budget (go movetime N).
        /// Preferred over depth-based evaluation for match annotation — always finishes
        /// within timeMsPerMove ms regardless of position complexity.
        /// </summary>
        public async Task<string?> GetPositionEvalTimedAsync(string fen, int timeMsPerMove, CancellationToken ct)
        {
            if (!IsEngineAlive() || State != EngineState.Ready)
                return null;

            // See GetMoveForMatchAsync's comment — same check-then-act gap, closed the same way.
            try { await _analysisSemaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return null; }

            bool whiteToMove = FenIsWhiteToMove(fen);
            string? lastEval = null;

            try
            {
                if (!await SyncWithEngineAsync().ConfigureAwait(false))
                    return null;

                await SetOptionCachedAsync("MultiPV", "1").ConfigureAwait(false);
                await SafeWriteLineAsync($"{UCI_CMD_POSITION} {ChessBoard.SanitizeFenForEngine(fen)}").ConfigureAwait(false);

                State = EngineState.Analyzing;
                await SafeWriteLineAsync($"go movetime {timeMsPerMove}").ConfigureAwait(false);

                // Hard timeout = movetime + generous buffer for engine overhead
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeMsPerMove + 2000);

                while (IsEngineAlive())
                {
                    string? line = await ReadEngineLineAsync(cts.Token).ConfigureAwait(false);
                    if (line == null) continue;

                    if (line.StartsWith(UCI_RESPONSE_INFO, StringComparison.Ordinal) && line.Contains(UCI_TOKEN_SCORE))
                    {
                        string? parsed = ParseEvalFromInfoLine(line, whiteToMove);
                        if (parsed != null) lastEval = parsed;
                    }
                    else if (line.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal))
                    {
                        State = EngineState.Ready;
                        return lastEval;
                    }
                }

                State = EngineState.Error;
                return null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                State = EngineState.Error;
                throw;
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("GetPositionEvalTimedAsync: Timed out");
                State = EngineState.Error;
                return lastEval;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "GetPositionEvalTimedAsync");
                State = EngineState.Error;
                return null;
            }
            finally { _analysisSemaphore.Release(); }
        }

        /// <summary>
        /// Evaluates a position with continuous depth-based search, calling onEvalUpdate at each
        /// depth. Runs until maxDepth is reached or the CancellationToken is cancelled.
        /// On cancellation: sends stop, drains to bestmove, sets State=Ready, returns last eval.
        /// With <paramref name="lines"/> above 1 the search keeps that many lines, and
        /// <paramref name="onAnalysis"/> gets those of the deepest completed depth when it ends
        /// (cut short or not): what GetBestMoveAsync would have returned for the position.
        /// </summary>
        public async Task<string?> StreamPositionEvalAsync(string fen, int maxDepth, Action<string> onEvalUpdate, CancellationToken ct,
            int lines = 1, Action<Models.CachedAnalysis>? onAnalysis = null)
        {
            var collected = new DepthLines(FenIsWhiteToMove(fen));
            string? eval = await StreamPositionEvalAsync(fen, maxDepth, lines, collected, onEvalUpdate, ct).ConfigureAwait(false);
            if (collected.Deepest is { } analysis) onAnalysis?.Invoke(analysis);
            return eval;
        }

        /// <summary>Gathers a MultiPV search's lines depth by depth; <see cref="Deepest"/> is the last full set.</summary>
        internal sealed class DepthLines(bool whiteToMove)
        {
            private readonly SortedDictionary<int, UciPvLine> _current = new();
            private int _depth;

            public Models.CachedAnalysis? Deepest { get; private set; }

            public void Add(UciPvLine line)
            {
                if (line.Depth is not int depth || line.PvMoves.Count == 0 || line.Eval == "") return;
                if (depth < _depth) return;   // a finished depth's line, repeated while the next one is searched
                if (depth > _depth) { Complete(); _current.Clear(); _depth = depth; }
                _current[line.MultiPv] = line;
            }

            /// <summary>
            /// The depth has all its lines. A search stopped from outside ends in the middle of a
            /// depth: with fewer lines than the depth before, that one stays.
            /// </summary>
            public void Complete()
            {
                if (_current.Count == 0 || _current.Count < (Deepest?.PVs.Count ?? 0)) return;
                var pvs = _current.Values.Select(l => string.Join(" ", l.PvMoves)).ToList();
                var evals = _current.Values.Select(l => l.Eval).ToList();
                var wdls = _current.Values.Select(l => WhitesView(l.Wdl, whiteToMove)).ToList();
                (pvs, evals, wdls) = BestFirst(pvs, evals, wdls, whiteToMove);
                Deepest = new Models.CachedAnalysis
                {
                    BestMove = pvs[0].Split(' ')[0],
                    Evaluation = evals[0],
                    PVs = pvs,
                    Evaluations = evals,
                    WDL = wdls[0] ?? EstimatedWdl(evals[0]),
                    Depth = _depth,
                };
            }
        }

        private async Task<string?> StreamPositionEvalAsync(string fen, int maxDepth, int lines, DepthLines collected,
            Action<string> onEvalUpdate, CancellationToken ct)
        {
            if (!IsEngineAlive() || State != EngineState.Ready)
                return null;

            try { await _analysisSemaphore.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return null; }

            bool whiteToMove = FenIsWhiteToMove(fen);
            string? lastEval = null;

            try
            {
                if (!await SyncWithEngineAsync().ConfigureAwait(false))
                    return null;

                await SetOptionCachedAsync("MultiPV", lines.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
                await SafeWriteLineAsync($"{UCI_CMD_POSITION} {ChessBoard.SanitizeFenForEngine(fen)}").ConfigureAwait(false);

                State = EngineState.Analyzing;
                await SafeWriteLineAsync($"go depth {maxDepth}").ConfigureAwait(false);

                while (IsEngineAlive())
                {
                    string? line = await ReadEngineLineAsync(ct).ConfigureAwait(false);
                    if (line == null) continue;

                    if (line.StartsWith(UCI_RESPONSE_INFO, StringComparison.Ordinal) && line.Contains(UCI_TOKEN_SCORE))
                    {
                        var info = UciInfoLineParser.ParsePvLine(line, whiteToMove);
                        collected.Add(info);
                        if (info.MultiPv > 1) continue;   // the eval is the best line's
                        string? parsed = ParseEvalFromInfoLine(line, whiteToMove);
                        if (parsed != null) { lastEval = parsed; onEvalUpdate(lastEval); }
                    }
                    else if (line.StartsWith(UCI_RESPONSE_BESTMOVE, StringComparison.Ordinal))
                    {
                        State = EngineState.Ready;
                        collected.Complete();
                        return lastEval;
                    }
                }

                State = EngineState.Error;
                return lastEval;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (State == EngineState.Analyzing)
                    await StopAndDrainAsync().ConfigureAwait(false);
                State = EngineState.Ready;
                return lastEval;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "StreamPositionEvalAsync");
                State = EngineState.Error;
                return null;
            }
            finally { _analysisSemaphore.Release(); }
        }

        public async Task SetChess960Async(bool enabled)
        {
            if (!IsEngineAlive()) return;

            // Was: a bare `State != EngineState.Ready` check with no wait — if a search was
            // still winding down (State == Analyzing) at the moment of the call, this silently
            // no-oped and the setoption never reached the engine, leaving app and engine
            // disagreeing about Chess960/Shredder-FEN notation with no error shown. Tell any
            // in-flight search to stop, then take the same serialization semaphore
            // GetBestMoveAsync holds while analyzing, so we can't race a concurrent analysis
            // call either, and confirm the engine is actually idle (readyok) before sending.
            if (State == EngineState.Analyzing)
                await SafeWriteLineAsync("stop").ConfigureAwait(false);

            try { await _analysisSemaphore.WaitAsync().ConfigureAwait(false); }
            catch (ObjectDisposedException) { return; }

            try
            {
                if (!await SyncWithEngineAsync().ConfigureAwait(false)) return;
                await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} UCI_Chess960 value {(enabled ? "true" : "false")}").ConfigureAwait(false);
            }
            finally
            {
                _analysisSemaphore.Release();
            }
        }

        public async Task SetSkillLevelAsync(int level)
        {
            if (!IsEngineAlive() || State != EngineState.Ready) return;
            level = Math.Clamp(level, 0, 20);
            await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} Skill Level value {level}").ConfigureAwait(false);
        }

        /// Sends UCI_LimitStrength + UCI_Elo for engines that support it (SF9+).
        /// Also sends Skill Level as fallback for older engines — unknown setoptions are silently ignored.
        public async Task SetEloTargetAsync(int elo, int skillLevelFallback)
        {
            if (!IsEngineAlive() || State != EngineState.Ready) return;
            elo = Math.Clamp(elo, 1320, 3190);
            await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} UCI_LimitStrength value true").ConfigureAwait(false);
            await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} UCI_Elo value {elo}").ConfigureAwait(false);
            await SafeWriteLineAsync($"{UCI_CMD_SETOPTION} Skill Level value {skillLevelFallback}").ConfigureAwait(false);
        }

        private void CleanupProcess()
        {
            try
            {
                State = EngineState.Uninitialized;
                _lastSetOptions.Clear(); // a new process reverts to UCI defaults
                StopLineReader();

                if (engineInput != null)
                {
                    try { engineInput.Close(); } catch { }
                    engineInput = null;
                }

                if (engineOutput != null)
                {
                    try { engineOutput.Close(); } catch { }
                    engineOutput = null;
                }

                if (engineProcess != null)
                {
                    try
                    {
                        if (!engineProcess.HasExited)
                        {
                            engineProcess.Kill(entireProcessTree: true);
                        }
                        engineProcess.Dispose();
                    }
                    catch { }
                    engineProcess = null;
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Engine cleanup");
            }
        }

        public async Task RestartAsync()
        {
            Debug.WriteLine("RestartAsync called");

            CleanupProcess();

            // Wait a bit for OS to release resources
            await Task.Delay(100).ConfigureAwait(false);

            // Use lastEnginePath if available, otherwise build full path from config
            string? enginePath = lastEnginePath;
            if (string.IsNullOrEmpty(enginePath) && !string.IsNullOrEmpty(config?.SelectedEngine))
            {
                // Build full path: Engines folder + selected engine filename
                enginePath = Path.Combine(config.GetEnginesPath(), config.SelectedEngine);
            }

            if (!string.IsNullOrEmpty(enginePath))
            {
                try
                {
                    Debug.WriteLine($"Initializing engine from: {enginePath}");
                    await InitializeAsync(enginePath).ConfigureAwait(false);
                    Debug.WriteLine("Engine started successfully");
                }
                catch (Exception ex)
                {
                    CrashLogger.LogHandled(ex, "Engine restart");
                }
            }
            else
            {
                Debug.WriteLine("Cannot start engine: no engine path in config or stored");
            }
        }

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CleanupProcess();
            _analysisSemaphore.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
