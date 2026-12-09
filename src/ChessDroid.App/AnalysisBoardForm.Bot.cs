using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IBotHost, IBotControllerHost
    {
        #region Bot Mode

        // Playing the bot: dialog, start/stop, game end, Challenge mode (Modes/BotController.cs).
        internal readonly BotController _botGame;
        // The game against the bot (Modes/BotSession.cs); null when none is being played.
        private BotSession? _bot => _botGame.Session;
        private bool BotActive => _botGame.Active;
        // A drill's Practice vs Bot is running (it keeps the Training panel open).
        private bool DrillBotActive => _botGame.DrillActive;

        private async void BtnPlayBot_Click(object? sender, EventArgs e) => await _botGame.ToggleAsync();

        /// <summary>Ends the bot game (a drill's goes back to its drill).</summary>
        private void StopBotMode() => _botGame.Stop();

        // ── IBotHost: how the bot game shows on this window ─────────────────
        string IBotHost.Fen => boardControl.GetFEN();
        IReadOnlyCollection<string> IBotHost.LegalMoves => boardControl.GetAllLegalMovesUci();
        void IBotHost.SetStatus(string text) => lblStatus.Text = text;
        void IBotHost.SetBoardInteraction(bool enabled) => boardControl.InteractionEnabled = enabled;
        void IBotHost.BotMoved() => _ = TriggerAutoAnalysis();

        void IBotHost.PlayBotMove(string uciMove, string? eval)
        {
            isNavigating = true;
            try
            {
                string fenBeforeMove = moveTree.CurrentNode.FEN;
                boardControl.MakeMove(uciMove);
                string san = ConvertUciToSan(uciMove, fenBeforeMove);
                if (config?.ShowAnimations == true)
                    boardControl.StartAnimation(uciMove);
                PlayMoveSound(san.Contains('x'), san);
                moveTree.AddMove(uciMove, san, boardControl.GetFEN());

                UpdateMoveList();
                UpdateFenDisplay();
                UpdateTurnLabel();

                if (!string.IsNullOrEmpty(eval))
                    UpdateEvalBar(eval);
            }
            finally
            {
                isNavigating = false;
            }
        }

        void IBotHost.BotGameOver(string result, bool checkmate) => _botGame.GameOver(result, checkmate);

        // ── What Modes/BotController uses of the window ──
        AppConfig IBotControllerHost.Config => config;
        Controls.ChessBoardControl IBotControllerHost.Board => boardControl;
        IWin32Window IBotControllerHost.Window => this;
        IBotHost IBotControllerHost.SessionHost => this;
        bool IBotControllerHost.Chess960 => Chess960Active;
        void IBotControllerHost.SetStatus(string text) => lblStatus.Text = text;
        void IBotControllerHost.CancelReview() => CancelClassification();
        void IBotControllerHost.CancelAnalysis() => _analysis.Cancel();
        void IBotControllerHost.ClearArrows() => _analysis.ClearArrows();
        void IBotControllerHost.ApplyModeGating() => ApplyModeGating();
        bool IBotControllerHost.RequireMatchNotRunning(string blockedMessage) => RequireMatchNotRunning(blockedMessage);
        string IBotControllerHost.GameStartFen() => _position.GameStartFen();
        void IBotControllerHost.ResetPosition(string fen) => ResetPositionState(fen);
        void IBotControllerHost.ShowBotButton(bool playing)
        {
            btnPlayBot.Text = playing ? "⏹" : "♞";
            toolTip.SetToolTip(btnPlayBot, playing ? "Stop Bot" : "Play vs Bot");
        }
        void IBotControllerHost.AppendConsole(string text) => analysisOutput.AppendText(text);
        void IBotControllerHost.ClearConsole()
        {
            if (consoleFormatter != null) consoleFormatter.Clear(); else analysisOutput.Clear();
        }
        void IBotControllerHost.SetConsoleHeader(string? header)
        {
            if (consoleFormatter != null) consoleFormatter.PinnedHeader = header;
        }
        void IBotControllerHost.ResetEvalBar() => evalBar?.Reset();
        void IBotControllerHost.ArrangeBoard() => _layout.ArrangeBoard();
        void IBotControllerHost.ApplyTheme() => _appearance.ApplyTheme();
        void IBotControllerHost.ApplyConsoleFont() => _appearance.ApplyConsoleFont();
        void IBotControllerHost.PlayGameEndSound() => PlayGameEndSound();
        void IBotControllerHost.Analyze() => _ = TriggerAutoAnalysis();
        void IBotControllerHost.DrillPracticeEnded() => _drills.PracticeEnded();

        #endregion
    }
}
