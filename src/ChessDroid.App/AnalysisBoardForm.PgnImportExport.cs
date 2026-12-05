using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, Modes.IGameRecordHost
    {
        #region PGN Import/Export (Modes/GameRecordController)

        private void BtnExportPgn_Click(object? sender, EventArgs e) => _game.ExportToFile();
        private void BtnImportPgn_Click(object? sender, EventArgs e) => _game.ImportFromDialog();
        private void BtnSaveToLibrary_Click(object? sender, EventArgs e) => _game.SaveToLibrary();
        private void BtnOpenLibrary_Click(object? sender, EventArgs e) => _game.OpenFromLibrary();
        private void BtnOpenings_Click(object? sender, EventArgs e) => _game.OpenOpenings();

        AppConfig Modes.IGameRecordHost.Config => config;
        ChessBoardControl Modes.IGameRecordHost.Board => boardControl;
        MoveTree Modes.IGameRecordHost.Tree => moveTree;
        IWin32Window Modes.IGameRecordHost.Window => this;
        Modes.AnalysisController Modes.IGameRecordHost.Analysis => _analysis;
        Modes.MatchController Modes.IGameRecordHost.Match => _match;
        Modes.NavigationController Modes.IGameRecordHost.Nav => _nav;
        bool Modes.IGameRecordHost.Chess960 => Chess960Active;
        string Modes.IGameRecordHost.EngineName => engineService?.EngineName ?? "";
        void Modes.IGameRecordHost.SetStatus(string text) => lblStatus.Text = text;
        bool Modes.IGameRecordHost.RequireAnalysisMode(string blockedMessage) => RequireAnalysisMode(blockedMessage);
        void Modes.IGameRecordHost.SetChess960Mode(bool on) => _position.SetChess960(on);
        void Modes.IGameRecordHost.CancelClassification() => CancelClassification();
        void Modes.IGameRecordHost.ClearMoveList() => moveListBox.ClearMoves();
        void Modes.IGameRecordHost.ShowMoveList() => UpdateMoveList();
        void Modes.IGameRecordHost.ShowReviewInMoveList() => UpdateMoveListWithClassification();
        void Modes.IGameRecordHost.ShowCurrentMove() => UpdateMoveListSelection();
        void Modes.IGameRecordHost.RefreshEvalGraph() => RefreshEvalGraph();
        void Modes.IGameRecordHost.ShowFen() => UpdateFenDisplay();
        void Modes.IGameRecordHost.ShowTurn() => UpdateTurnLabel();
        void Modes.IGameRecordHost.SetPlayerLabels(string? white, string? black) => SetPlayerLabels(white, black);
        void Modes.IGameRecordHost.ClearReviewLink() => consoleFormatter?.SetActiveClassification(null);
        void Modes.IGameRecordHost.ShowReviewSummary(MoveClassificationResult review)
        {
            consoleFormatter?.SetActiveClassification(review);
            consoleFormatter?.DisplayClassificationSummary(review);
        }

        #endregion
    }
}
