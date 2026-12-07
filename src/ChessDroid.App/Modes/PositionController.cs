using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What setting up a position needs from the window.</summary>
    internal interface IPositionHost
    {
        AppConfig Config { get; }
        ChessBoardControl Board { get; }
        MoveTree Tree { get; }
        IWin32Window Window { get; }
        /// <summary>The analysis engine (replaced when Settings picks another).</summary>
        ChessEngineService? Engine { get; }
        void SetStatus(string text);
        void CancelReview();
        void CancelAnalysis();
        void StopAutoPlay();
        /// <summary>Ends a bot game, if one is being played.</summary>
        void StopBotGame();
        bool TrainingOpen { get; }
        void StopTraining();
        /// <summary>True when no match runs; otherwise shows <paramref name="blockedMessage"/>.</summary>
        bool RequireMatchNotRunning(string blockedMessage);
        /// <summary>True in analysis; otherwise shows <paramref name="blockedMessage"/>.</summary>
        bool RequireAnalysisMode(string blockedMessage);
        /// <summary>A new game from <paramref name="fen"/>: the move list, console, analysis, record and review start over.</summary>
        void ResetPosition(string fen);
        void ShowFen();
        void ShowTurn();
        /// <summary>The Chess960 badge shown or hidden (it sits in the toolbar).</summary>
        void ShowChess960Badge();
        void Analyze(bool clearHash);
        /// <summary>A bot game from the board's position (asks its settings; says so with no engine).</summary>
        Task PlayBotFromHereAsync();
    }

    /// <summary>
    /// Setting up a position: New Game, Load FEN, the Position Editor, the Chess960 browser
    /// and its games, Copy FEN, and the board's Chess960 mode.
    /// </summary>
    internal sealed class PositionController
    {
        private readonly IPositionHost host;

        public PositionController(IPositionHost host) => this.host = host;

        /// <summary>The board plays Chess960 rules (a Chess960 game is on it).</summary>
        public bool Chess960 => host.Board?.Chess960Mode == true;

        /// <summary>
        /// Turns Chess960 on or off for the board and the analysis engine together. Call it
        /// before loading the position: the board reads 960 castling rights (X-FEN KQkq =
        /// outermost rook) only in Chess960 mode. The engine's setoption waits for the same
        /// lock as analysis, so an analysis started right after still sees the new mode.
        /// </summary>
        public void SetChess960(bool on)
        {
            var board = host.Board;
            if (board.Chess960Mode == on) return;
            board.Chess960Mode = on;
            _ = host.Engine?.SetChess960Async(on);
            host.ShowChess960Badge();   // show/hide the Chess960 badge
        }

        /// <summary>The game's starting position: a Chess960 game restarts from its own start.</summary>
        public string GameStartFen() => Chess960 ? host.Tree.Root.FEN : GameSession.StartingFen;

        public void NewGame()
        {
            var board = host.Board;
            host.CancelReview();
            host.StopAutoPlay();
            host.StopBotGame();
            board.ClearEngineArrows();
            board.ClearMoveAnnotation();

            // Leaving Chess960 mode → reset engine flag and board mode
            SetChess960(false);

            board.ResetBoard();
            host.ResetPosition(board.GetFEN());
            host.ShowFen();
            host.ShowTurn();
            host.SetStatus("New game started");
            host.Analyze(clearHash: true);
        }

        /// <summary>The 960 button: the Chess960 position browser (not during a match).</summary>
        public void OpenChess960Browser()
        {
            if (!host.RequireMatchNotRunning("Stop the match first")) return;
            ShowChess960Browser();
        }

        private async void ShowChess960Browser()
        {
            var config = host.Config;
            // Open on the position being played, so restarting it (or seeing which one it is) is one click.
            int? current = Chess960 ? Chess960Service.FindStartPosition(host.Tree.Root.FEN) : null;
            using var browser = new Chess960BrowserDialog(ThemeService.IsDarkTheme(config?.Theme), current);
            if (browser.ShowDialog(host.Window) != DialogResult.OK) return;

            int position = browser.SelectedPosition;
            await StartChess960Async(position);

            if (browser.StartBot)
                await host.PlayBotFromHereAsync();
        }

        private async Task StartChess960Async(int position)
        {
            var board = host.Board;
            host.CancelReview();
            host.StopAutoPlay();
            host.StopBotGame();
            // Was missing — Training has no equivalent toolbar-button block like Match's
            // "Stop the match first", so without this a Chess960 position could be loaded
            // out from under an active drill/puzzle/opening round, leaving the round active
            // and the training timer running against a board the panel no longer matches.
            if (host.TrainingOpen) host.StopTraining();

            string fen = Chess960Service.GetStartFen(position);

            board.ClearEngineArrows();
            board.ClearMoveAnnotation();
            SetChess960(true);
            board.LoadFEN(fen);

            host.ResetPosition(fen);
            host.ShowFen();
            host.ShowTurn();
            host.SetStatus($"Chess 960 — Position {position} (SP-{position})");

            // Enable Chess960 in the engine — must be done while engine is idle
            var engine = host.Engine;
            if (engine != null)
                await engine.SetChess960Async(true);

            host.Analyze(clearHash: true);
        }

        /// <summary>Load FEN: the typed position on the board (the FEN decides the variant).</summary>
        public void LoadFen(string text)
        {
            string fen = text.Trim();
            if (!string.IsNullOrEmpty(fen))
            {
                host.CancelReview();
                // The board reads any text: "not a fen" became a board, a game started from
                // the text itself and Chess960 switched on.
                string? problem = FenValidator.Problem(fen);
                if (problem != null)
                {
                    host.SetStatus($"Invalid FEN: {problem}");
                    return;
                }
                try
                {
                    // The FEN decides the rules, never the previous position: castling rights
                    // only Chess960 allows (king off e1/e8, rook off a/h, or file letters)
                    // mean Chess960, anything else standard chess. Castling is the only rule
                    // the two differ in, and with the king and rooks on their standard squares
                    // a 960 castle ends exactly like a standard one, so nothing is lost. (This
                    // used to only switch INTO 960: a normal FEN loaded after a 960 game kept
                    // 960 rules, and e1-g1 castling was refused.)
                    SetChess960(Chess960Service.IsChess960Position(fen));
                    host.Board.LoadFEN(fen);
                    host.ResetPosition(fen);
                    host.ShowTurn();
                    host.SetStatus("Position loaded from FEN");
                    host.Analyze(clearHash: true);
                }
                catch (Exception ex)
                {
                    host.SetStatus($"Invalid FEN: {ex.Message}");
                }
            }
        }

        private void LoadEditedPosition(string fen)
        {
            host.CancelReview();
            try
            {
                host.Board.LoadFEN(fen);
                host.ResetPosition(fen);
                host.ShowTurn();
                host.ShowFen();
                host.SetStatus("Position loaded");
            }
            catch (Exception ex)
            {
                host.SetStatus($"Invalid position: {ex.Message}");
            }
        }

        /// <summary>Edit Position: the Position Editor, its position put on the board.</summary>
        public async Task EditAsync()
        {
            // The Position Editor has no Chess960 awareness at all (standard K/Q/k/q
            // castling letters only, no rook-file tracking) — opening it on a Chess960
            // position silently drops the real castling rights and, on Apply, hands back
            // a FEN that corrupts them (GameSession assumes default a/h-file rooks once
            // Chess960Mode + standard castling letters combine). Blocking entry here is
            // cheaper and safer than teaching the editor Shredder-FEN for this pass.
            if (Chess960)
            {
                host.SetStatus("Position Editor doesn't support Chess 960 positions yet");
                return;
            }

            // Was "matchRunning || _botModeActive" — silently missed Training despite the
            // message below implying any active mode should block this. Closed as part of
            // introducing AppMode (AppMode.cs), not a deliberate pre-existing restriction.
            if (!host.RequireAnalysisMode("Stop current mode before editing position")) return;

            var config = host.Config;
            string currentFen = host.Board.GetFEN();
            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            string templateSet = config?.SelectedSite ?? "Lichess";
            string templatesPath = config?.GetTemplatesPath() ?? "Templates";

            using var editor = new PositionEditorForm(currentFen, templateSet, isDark, templatesPath);
            if (editor.ShowDialog(host.Window) == DialogResult.OK)
            {
                // Cancel any in-progress analysis
                host.CancelAnalysis();

                LoadEditedPosition(editor.ResultFen);

                // Restart engine clean — guarantees fresh state for any custom position. Not when
                // none was ever started: "Restarting engine..." then stayed in the status for good
                // (only the search that followed used to replace it).
                var engine = host.Engine;
                if (engine != null && engine.State != EngineState.Uninitialized)
                {
                    host.SetStatus("Restarting engine...");
                    await engine.RestartAsync();
                }

                host.Analyze(clearHash: false);
            }
        }

        /// <summary>
        /// Copy FEN: the board's position on the clipboard. Another program can hold the
        /// clipboard open (clipboard managers, remote desktop); after a second of retries the
        /// copy is given up and the status says so.
        /// </summary>
        public void CopyFen()
        {
            string fen = host.Board.GetFEN();
            try
            {
                Clipboard.SetDataObject(fen, copy: true, retryTimes: 10, retryDelay: 100);
                host.SetStatus("FEN copied to clipboard");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                host.SetStatus("Couldn't copy the FEN: another program is using the clipboard");
            }
        }
    }
}
