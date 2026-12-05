using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;
using ChessDroid.Modes.Training;
using ChessDroid.Views;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IDrillHost, ITrainingShellHost
    {
        #region Training

        // Training's shell: open/close, the chosen sub-mode, rounds (Modes/Training/TrainingShell.cs).
        internal readonly TrainingShell _training;
        // Square training and Board Vision (Modes/Training/SquareController.cs, VisionController.cs).
        internal readonly SquareController _square;
        internal readonly VisionController _vision;

        internal TrainingPanel _trainingPanel = null!;

        // Opening training (Modes/Training/OpeningController.cs).
        internal readonly OpeningController _opening;

        // Training's Drills (Modes/Training/DrillController.cs).
        internal readonly DrillController _drills;

        // Training's Puzzles (Modes/Training/PuzzleController.cs).
        internal readonly PuzzleController _puzzles;

        private void BtnTraining_Click(object? sender, EventArgs e) => _training.Toggle();

        // ── Puzzle Training ────────────────────────────────────────────────────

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
        bool ITrainingHost.IsShown(TrainingSubMode mode) => _training.IsOpen && _training.SubMode == mode;
        bool ITrainingHost.RoundActive => _training.RoundActive;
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
        bool ITrainingHost.IsNavigating => isNavigating;
        IWin32Window ITrainingHost.Window => this;
        void ITrainingHost.PlayMoveSound(bool isCapture, string san) => PlayMoveSound(isCapture, san);
        string ITrainingHost.ToSan(string uciMove, string fenBefore) => ConvertUciToSan(uciMove, fenBefore);
        void ITrainingHost.After(int delayMs, Action action) => ScheduleInvoke(delayMs, action);
        void ITrainingHost.Post(Action action) => BeginInvoke(action);
        void ITrainingHost.BeginRound() => _training.BeginRound();
        void ITrainingHost.RestoreBoard() => _training.RestoreBoard();
        void ITrainingHost.RestoreBoardKeepMode() => _training.RestoreBoardKeepMode();
        void ITrainingHost.ShowHint(string uci, Button? button, Action? onExpire) => ShowTrainingHint(uci, button, onExpire);
        void ITrainingHost.Highlight(Button? button, bool active) => HighlightButton(button, active);

        // ── IDrillHost ──
        bool IDrillHost.DrillsSelected => _training.SubMode == TrainingSubMode.Drill;
        bool IDrillHost.BotActive => BotActive;
        void IDrillHost.StopBot() => StopBotMode();
        bool IDrillHost.MatchIdle(string message) => RequireMatchNotRunning(message);
        bool IDrillHost.BotIdle(string message) => RequireBotModeNotActive(message);
        BotSettings? IDrillHost.AskBotSettings() => AskBotSettings(drillMode: true);
        void IDrillHost.WarnEloUnsupported(string engineName) => WarnEloUnsupported(engineName);
        void IDrillHost.LeaveTraining() => _training.Stop(backToAnalysisPosition: false);

        void IDrillHost.ShowPosition(string fen)
        {
            boardControl.LoadFEN(fen);
            moveTree.Clear(fen);
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();
        }

        BotSession IDrillHost.PreparePractice(string fen, BotSettings settings)
        {
            // Board setup (Training stays open — we keep the training panel visible)
            CancelClassification();
            _analysis.ClearArrows();
            boardControl.LoadFEN(fen);
            moveTree.Clear(fen);
            var bot = new BotSession(this, config!, settings, isDrill: true);
            bot.Begin(fen);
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
            return bot;
        }

        void IDrillHost.BeginPractice(BotSession bot)
        {
            _bot = bot;
            btnPlayBot.Text = "⏹";
            toolTip.SetToolTip(btnPlayBot, "Stop Bot");
            boardControl.InteractionEnabled = true;
            ApplyModeGating();

            // Always challenge mode for drills — no eval bar, no engine lines, no hints
            ApplyChallengeMode();
        }

        void IDrillHost.BeginWatch() => _match.BeginWatch();

        void IDrillHost.PrepareWatch(string fen)
        {
            boardControl.LoadFEN(fen);
            moveTree.Clear(fen);
            moveListBox.ClearMoves();
            _analysis.Cache.Clear();
            analysisOutput.Clear();
            evalBar?.Reset();
            UpdateMoveList();
            UpdateFenDisplay();
            UpdateTurnLabel();
        }

        Task IDrillHost.StartWatchAsync(string name, string fen, string whiteEngine, string blackEngine)
            => _match.StartWatchAsync(name, fen, whiteEngine, blackEngine);

        // ── Training's shell ──
        bool ITrainingShellHost.Chess960 => Chess960Active;
        void ITrainingShellHost.SetChess960Mode(bool on) => _position.SetChess960(on);
        void ITrainingShellHost.ClearArrows() => _analysis.ClearArrows();
        void ITrainingShellHost.ShowAnalysisSide(bool show)
        {
            analysisOutput.Visible = show;
            grpEngineMatch.Visible = show && _match.PanelOpen;
            lblAnalysis.Visible = show;
            evalBar.Visible = show && config?.ShowEvalBar != false;
            if (_evalGraph != null) _evalGraph.Visible = show && (config?.ShowEvalGraph ?? true);
        }
        void ITrainingShellHost.ShowTrainingButton(bool open)
        {
            btnTraining.Text = open ? "⏹" : "♟";
            toolTip.SetToolTip(btnTraining, open ? "Stop Training" : "Training");
        }
        void ITrainingShellHost.CloseMatchPanel()
        {
            if (!_match.PanelOpen) return;
            _match.PanelOpen = false;
            grpEngineMatch.Visible = false;
            HighlightButton(btnMatch, false);
        }
        void ITrainingShellHost.ShowMaterialStripsAsSet()
        {
            bool showStrips = config?.ShowMaterialStrips != false;
            _materialTop.Visible    = showStrips;
            _materialBottom.Visible = showStrips;
        }
        void ITrainingShellHost.ApplyModeGating() => ApplyModeGating();
        bool ITrainingShellHost.DrillWatchActive => DrillWatchActive;
        bool ITrainingShellHost.DrillBotActive => DrillBotActive;
        void ITrainingShellHost.StopWatch() => StopEngineMatch();
        bool ITrainingShellHost.CanPost => IsHandleCreated;

        #endregion
    }
}
