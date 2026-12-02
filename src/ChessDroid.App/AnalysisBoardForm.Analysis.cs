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
        bool IAnalysisHost.ChallengeMode => _challengeSnapshot != null;
        void IAnalysisHost.SetStatus(string text) => lblStatus.Text = text;
        void IAnalysisHost.ShowEval(string evaluation) => UpdateEvalBar(evaluation);
        void IAnalysisHost.RefreshEvalGraph() => RefreshEvalGraph();
        void IAnalysisHost.PlayGameEndSound() => PlayGameEndSound();
        void IAnalysisHost.PostToUi(Action action)
        {
            if (InvokeRequired) BeginInvoke(action); else action();
        }
        void IAnalysisHost.UpdateModeGating() => ApplyModeGating();

        private static readonly char[] SanTokenWhitespace = { ' ', '\t', '\r', '\n' };

        private static List<string> FilterSanTokens(string sanMoves)
            => sanMoves.Split(SanTokenWhitespace, StringSplitOptions.RemoveEmptyEntries)
                       .Where(t => !PgnMoveTokenPrefixRegex.IsMatch(t) &&
                                    t != "1-0" && t != "0-1" && t != "1/2-1/2" && t != "*")
                       .ToList();

        private void UpdateEvalBar(string evaluation)
        {
            if (evalBar == null || string.IsNullOrEmpty(evaluation))
                return;

            if (evaluation.StartsWith("Mate in ", StringComparison.Ordinal))
            {
                string mateStr = evaluation.Replace("Mate in ", "").Trim();
                if (int.TryParse(mateStr, out int mateIn))
                {
                    evalBar.SetMate(mateIn);
                }
            }
            else
            {
                string cleaned = evaluation.Replace("+", "");
                if (double.TryParse(cleaned, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double pawns))
                {
                    evalBar.SetEvaluation(pawns * 100.0); // Convert pawns to centipawns
                }
            }
        }

        #endregion
    }
}
