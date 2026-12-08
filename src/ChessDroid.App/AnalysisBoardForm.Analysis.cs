using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IAnalysisHost
    {
        #region Analysis

        // The position's analysis and the game review live in Modes/AnalysisController.cs;
        // this is what they use of the window.
        AppConfig? IAnalysisHost.Config => config;
        ChessEngineService? IAnalysisHost.Engine => engineService;
        ConsoleOutputFormatter? IAnalysisHost.Console => consoleFormatter;
        PolyglotBookService? IAnalysisHost.Book => openingBookService;
        MoveTree IAnalysisHost.Tree => moveTree;
        ChessBoardControl IAnalysisHost.Board => boardControl;
        EvalBarControl? IAnalysisHost.EvalBar => evalBar;
        bool IAnalysisHost.Navigating => isNavigating;
        bool IAnalysisHost.ChallengeMode => _botGame.ChallengeOn;
        void IAnalysisHost.SetStatus(string text) => lblStatus.Text = text;
        void IAnalysisHost.ShowEval(string evaluation) => UpdateEvalBar(evaluation);
        void IAnalysisHost.RefreshEvalGraph() => RefreshEvalGraph();
        void IAnalysisHost.PlayGameEndSound() => PlayGameEndSound();
        void IAnalysisHost.PostToUi(Action action)
        {
            if (InvokeRequired) BeginInvoke(action); else action();
        }
        void IAnalysisHost.UpdateModeGating() => ApplyModeGating();

        private void UpdateEvalBar(string evaluation)
        {
            if (evalBar != null && ChessDroid.Models.Score.TryParse(evaluation, out var score))
                evalBar.SetScore(score);
        }

        #endregion
    }
}
