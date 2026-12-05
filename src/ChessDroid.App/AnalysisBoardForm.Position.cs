using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, Modes.IPositionHost
    {
        #region Setting up a position (Modes/PositionController)

        private void BtnNewGame_Click(object? sender, EventArgs e) => _position.NewGame();
        private void BtnChess960_Click(object? sender, EventArgs e) => _position.OpenChess960Browser();
        private void BtnLoadFen_Click(object? sender, EventArgs e) => _position.LoadFen(txtFen.Text);
        private async void BtnEditPosition_Click(object? sender, EventArgs e) => await _position.EditAsync();
        private void BtnCopyFen_Click(object? sender, EventArgs e) => _position.CopyFen();

        AppConfig Modes.IPositionHost.Config => config;
        ChessBoardControl Modes.IPositionHost.Board => boardControl;
        MoveTree Modes.IPositionHost.Tree => moveTree;
        IWin32Window Modes.IPositionHost.Window => this;
        ChessEngineService? Modes.IPositionHost.Engine => engineService;
        void Modes.IPositionHost.SetStatus(string text) => lblStatus.Text = text;
        void Modes.IPositionHost.CancelReview() => CancelClassification();
        void Modes.IPositionHost.CancelAnalysis() => _analysis.Cancel();
        void Modes.IPositionHost.StopAutoPlay() => _nav.StopAutoPlay();
        void Modes.IPositionHost.StopBotGame() { if (BotActive) StopBotMode(); }
        bool Modes.IPositionHost.TrainingOpen => _training.IsOpen;
        void Modes.IPositionHost.StopTraining() => _training.Stop();
        bool Modes.IPositionHost.RequireMatchNotRunning(string blockedMessage) => RequireMatchNotRunning(blockedMessage);
        bool Modes.IPositionHost.RequireAnalysisMode(string blockedMessage) => RequireAnalysisMode(blockedMessage);
        void Modes.IPositionHost.ResetPosition(string fen) => ResetPositionState(fen);
        void Modes.IPositionHost.ShowFen() => UpdateFenDisplay();
        void Modes.IPositionHost.ShowTurn() => UpdateTurnLabel();
        void Modes.IPositionHost.ShowChess960Badge() => _layout.ArrangeToolbar(Chess960Active);
        void Modes.IPositionHost.Analyze(bool clearHash) => _ = TriggerAutoAnalysis(clearHash);

        async Task Modes.IPositionHost.PlayBotFromHereAsync()
        {
            if (string.IsNullOrEmpty(config?.SelectedEngine))
            {
                lblStatus.Text = "No engine configured — click ⚙ to set up";
                return;
            }
            var settings = AskBotSettings(owner: this);
            if (settings == null) return;
            await StartBotEngineAsync(settings, resetBoard: false);
        }

        #endregion
    }
}
