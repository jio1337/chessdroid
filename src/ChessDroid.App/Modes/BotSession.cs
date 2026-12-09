using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What a bot game needs from the window that shows it.</summary>
    internal interface IBotHost
    {
        /// <summary>The position on the board.</summary>
        string Fen { get; }
        /// <summary>The legal moves on the board, in UCI (Chess960 castling as king takes rook).</summary>
        IReadOnlyCollection<string> LegalMoves { get; }
        void SetStatus(string text);
        void SetBoardInteraction(bool enabled);
        /// <summary>Plays the bot's move on the board and in the move list.</summary>
        void PlayBotMove(string uciMove, string? eval);
        /// <summary>The bot has moved and the game goes on: the user's turn.</summary>
        void BotMoved();
        /// <summary>The game is over (<paramref name="checkmate"/>: someone was mated).</summary>
        void BotGameOver(string result, bool checkmate);
    }

    /// <summary>The engine a bot game plays against (a seam so tests can script its moves).</summary>
    internal interface IBotEngine : IDisposable
    {
        bool SupportsEloTargeting { get; }
        /// <summary>The engine crashed or stopped answering.</summary>
        bool IsBroken { get; }
        Task<(string? move, string? eval)> GetMoveAsync(string fen, string goCommand, int timeoutMs, CancellationToken ct);
    }

    /// <summary>
    /// A game against the engine (Play vs Bot, and a drill's Practice vs Bot): owns the bot
    /// engine, its settings, the bot's move in progress and the repetition count, and decides
    /// when the game is over. The window shows it through <see cref="IBotHost"/>. Extracted
    /// from AnalysisBoardForm.
    /// </summary>
    internal sealed class BotSession : IDisposable
    {
        private readonly IBotHost _host;
        private readonly AppConfig _config;
        private readonly RepetitionTracker _repetitions = new();
        private readonly int _replyDelayMs;
        private IBotEngine? _engine;
        private CancellationTokenSource _moveCts = new();
        private Task? _moveTask;

        public BotSession(IBotHost host, AppConfig config, BotSettings settings, bool isDrill, int replyDelayMs = 300)
        {
            _host = host;
            _config = config;
            Settings = settings;
            IsDrill = isDrill;
            _replyDelayMs = replyDelayMs;
        }

        public BotSettings Settings { get; }
        /// <summary>A drill's Practice vs Bot (always played as a challenge).</summary>
        public bool IsDrill { get; }

        /// <summary>Starts counting repetitions from the game's first position.</summary>
        public void Begin(string startFen) => _repetitions.Reset(startFen);

        /// <summary>
        /// Starts the bot engine. Returns null when it is ready, or the status line to show
        /// when it failed. <paramref name="eloUnsupported"/> names an engine that will play at
        /// full strength because it can't limit its strength.
        /// </summary>
        public async Task<(string? error, string? eloUnsupported)> StartEngineAsync(bool chess960)
        {
            ChessEngineService? engine = null;
            try
            {
                string engineFile = !string.IsNullOrEmpty(Settings.EngineFileName)
                    ? Settings.EngineFileName : _config.SelectedEngine;
                engine = new ChessEngineService(_config);
                await engine.InitializeAsync(Path.Combine(_config.GetEnginesPath(), engineFile));
                if (engine.State != EngineState.Ready)
                {
                    engine.Dispose();
                    return ("Failed to start bot engine", null);
                }
                await engine.SetEloTargetAsync(Settings.EloTarget, Settings.GetSkillLevel());
                if (chess960) await engine.SetChess960Async(true);
            }
            catch (Exception ex)
            {
                engine?.Dispose();
                return ($"Bot engine error: {ex.Message}", null);
            }
            _engine = new EngineAdapter(engine);
            return (null, engine.SupportsEloTargeting ? null : engine.EngineName);
        }

        /// <summary>Plays against <paramref name="engine"/> instead of starting one (tests).</summary>
        internal void UseEngine(IBotEngine engine) => _engine = engine;

        /// <summary>"1500 Elo", or the engine's own rating when it plays at full strength.</summary>
        /// <summary>The bot's engine as the Engines folder names it ("stockfish19").</summary>
        public string EngineLabel()
            => Path.GetFileNameWithoutExtension(
                !string.IsNullOrEmpty(Settings.EngineFileName) ? Settings.EngineFileName : _config.SelectedEngine);

        public string DifficultyLabel()
        {
            if (_engine?.SupportsEloTargeting == true)
                return Settings.GetDifficultyLabel();

            string engineKey = !string.IsNullOrEmpty(Settings.EngineFileName)
                ? Settings.EngineFileName : _config.SelectedEngine;
            if (_config.EngineProfiles.TryGetValue(engineKey, out var profile) && profile.Elo > 0)
                return $"~{profile.Elo} CCRL";
            return "full strength";
        }

        /// <summary>The bot's turn: it answers after a short pause (so the user sees their move).</summary>
        public void RequestBotMove() => _moveTask = BotMoveAsync();

        /// <summary>The bot's move in progress, if any (tests wait on it).</summary>
        internal Task MoveInProgress => _moveTask ?? Task.CompletedTask;

        /// <summary>
        /// The user has moved: ends the game on a draw (insufficient material, 50 moves,
        /// threefold repetition), otherwise asks the bot for its reply.
        /// </summary>
        public void UserMoved(string fen)
        {
            string? draw = DrawReason(fen);
            if (draw != null) { End(fen, draw); return; }
            RequestBotMove();
        }

        /// <summary>
        /// How many moves Take Back removes from the end of <paramref name="fensFromStart"/>
        /// (the game's positions, first to current): back to before the user's last move, so
        /// it is the user's turn again. That is the user's move plus the bot's reply, or just
        /// the user's move when the bot hasn't replied yet; 0 when the user hasn't moved.
        /// </summary>
        public int MovesToTakeBack(IReadOnlyList<string> fensFromStart)
        {
            for (int i = fensFromStart.Count - 1, moves = 1; i > 0; i--, moves++)
            {
                // The move into position i was the user's if the bot is to move there.
                bool botToMove = SideToMoveIsWhite(fensFromStart[i]) == Settings.BotPlaysWhite;
                if (botToMove) return moves;
            }
            return 0;
        }

        /// <summary>
        /// Take back: abandons the bot's move in progress (later moves still play) and uncounts
        /// the positions taken back, which no longer happened in the game. (They used to stay
        /// counted: playing a move and taking it back three times was a threefold repetition.)
        /// </summary>
        public void TookBack(IEnumerable<string> fensTakenBack)
        {
            CancelPendingMove();
            foreach (var fen in fensTakenBack) _repetitions.Forget(fen);
        }

        /// <summary>Abandons the bot's move in progress; later moves still play.</summary>
        public void CancelPendingMove()
        {
            _moveCts.Cancel();
            _moveCts = new CancellationTokenSource();
        }

        /// <summary>
        /// The user stops the game. The bot's move may still be waiting on the engine:
        /// disposing the engine under it fails that read with an ObjectDisposedException
        /// instead of a clean cancellation, so the engine is disposed once the move unwinds.
        /// </summary>
        public void Stop()
        {
            _moveCts.Cancel();
            var engine = _engine;
            _engine = null;
            _ = DisposeAfterAsync(engine, _moveTask);
        }

        /// <summary>The window is closing: the engine process goes now.</summary>
        public void Dispose()
        {
            _engine?.Dispose();
            _engine = null;
        }

        private async Task BotMoveAsync()
        {
            if (_engine == null) return;   // stopped or over
            var token = _moveCts.Token;    // this move's: a take back cancels it

            try { await Task.Delay(_replyDelayMs, token); }
            catch (OperationCanceledException) { return; }

            _host.SetBoardInteraction(false);
            _host.SetStatus("Bot thinking...");

            try
            {
                string fen = _host.Fen;
                int moveTimeMs = Settings.GetMoveTimeMs();
                var (bestMove, eval) = await _engine.GetMoveAsync(fen, $"go movetime {moveTimeMs}", moveTimeMs + 5000, token);

                if (_engine == null || token.IsCancellationRequested) return;   // stopped or taken back meanwhile
                if (string.IsNullOrEmpty(bestMove))
                {
                    // "No move" is a result only when the bot really has none. A timed-out,
                    // crashed or busy engine also answers with no move, and must not score a
                    // mate or stalemate the game never reached.
                    if (_engine.IsBroken || HasAnyLegalMove(fen))
                        End(fen, "Bot error — engine timed out or crashed");
                    else
                        End(fen);
                    return;
                }

                // The board applies whatever it is given, so an engine's illegal move (or a
                // promotion without its piece, which would open the promotion dialog) stops here.
                if (!_host.LegalMoves.Contains(bestMove))
                {
                    End(fen, $"Bot error — engine played an illegal move ({bestMove})");
                    return;
                }

                _host.PlayBotMove(bestMove, eval);

                string currentFen = _host.Fen;
                if (!HasAnyLegalMove(currentFen)) { End(currentFen); return; }
                string? draw = DrawReason(currentFen);
                if (draw != null) { End(currentFen, draw); return; }

                _host.SetBoardInteraction(true);
                _host.SetStatus($"Your turn — {DifficultyLabel()}");
                _host.BotMoved();
            }
            catch (OperationCanceledException)
            {
                // The move was abandoned (take back, stop).
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Bot move");
                _host.SetStatus("Bot error — try again");
                _host.SetBoardInteraction(true);
            }
        }

        private string? DrawReason(string fen)
        {
            var parts = fen.Split(' ');
            if (parts.Length >= 1 && ChessRulesService.IsInsufficientMaterial(parts[0]))
                return "Draw — insufficient material";
            if (parts.Length >= 5 && int.TryParse(parts[4], out int halfMoves) && halfMoves >= 100)
                return "Draw — 50-move rule";
            if (_repetitions.Record(fen) >= 3)
                return "Draw — threefold repetition";
            return null;
        }

        /// <summary>Ends the game: <paramref name="forcedResult"/>, or mate/stalemate of the side to move.</summary>
        private void End(string fen, string? forcedResult = null)
        {
            _moveCts.Cancel();

            bool checkmate = false;
            string result;
            if (forcedResult != null)
            {
                result = forcedResult;
            }
            else
            {
                bool whiteToMove = SideToMoveIsWhite(fen);
                try { checkmate = ChessRulesService.IsKingInCheck(ChessBoard.FromFEN(fen), whiteToMove); } catch { }
                if (checkmate)
                {
                    bool botWins = Settings.BotPlaysWhite != whiteToMove;
                    result = botWins ? "Checkmate — Bot wins!" : "Checkmate — You win!";
                }
                else
                {
                    result = "Stalemate — Draw!";
                }
            }

            var engine = _engine;
            _engine = null;
            _host.BotGameOver(result, checkmate);
            engine?.Dispose();
        }

        private static bool SideToMoveIsWhite(string fen)
        {
            var parts = fen.Split(' ');
            return parts.Length >= 2 && parts[1] == "w";
        }

        /// <summary>
        /// Can the side to move make a move? (MoveGenerator: complete, perft-verified;
        /// ChessRulesService.HasAnyLegalMove missed castling and en passant escapes.)
        /// </summary>
        internal static bool HasAnyLegalMove(string fen) => LegalMovesOf(fen).Count > 0;

        /// <summary>The side to move's legal moves in UCI, from a standard FEN.</summary>
        internal static List<string> LegalMovesOf(string fen)
        {
            var parts = fen.Split(' ');
            string castlingStr = parts.Length >= 3 ? parts[2] : "-";
            string epStr = parts.Length >= 4 ? parts[3] : "-";

            var castling = new CastlingState(
                WhiteKingside: castlingStr.Contains('K'),
                WhiteQueenside: castlingStr.Contains('Q'),
                BlackKingside: castlingStr.Contains('k'),
                BlackQueenside: castlingStr.Contains('q'));

            (int Row, int Col)? enPassant = (epStr != "-" && epStr.Length == 2)
                ? (8 - (epStr[1] - '0'), epStr[0] - 'a')
                : null;

            return MoveGenerator.GetAllLegalMovesUci(ChessBoard.FromFEN(fen), SideToMoveIsWhite(fen), castling, enPassant);
        }

        private static async Task DisposeAfterAsync(IBotEngine? engine, Task? moveTask)
        {
            if (moveTask != null)
            {
                try { await moveTask; }
                catch { /* expected: cancellation or an engine fault already reported */ }
            }
            engine?.Dispose();
        }

        private sealed class EngineAdapter : IBotEngine
        {
            private readonly ChessEngineService _engine;
            public EngineAdapter(ChessEngineService engine) => _engine = engine;
            public bool SupportsEloTargeting => _engine.SupportsEloTargeting;
            public bool IsBroken => _engine.State == EngineState.Error || !_engine.IsEngineAlive();
            public Task<(string? move, string? eval)> GetMoveAsync(string fen, string goCommand, int timeoutMs, CancellationToken ct)
                => _engine.GetMoveForMatchAsync(fen, goCommand, timeoutMs, ct);
            public void Dispose() => _engine.Dispose();
        }
    }
}
