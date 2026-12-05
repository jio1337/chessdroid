using System.Diagnostics;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, Modes.INavigationHost
    {
        #region Helpers

        internal void UpdateMoveList()
        {
            moveListBox.ShowTree(moveTree);
            moveListBox.ApplyFont(_appearance.ConsoleFont);
            UpdateMoveListSelection();
        }

        internal void UpdateFenDisplay()
        {
            txtFen.Text = boardControl.GetFEN();
        }

        internal void UpdateTurnLabel()
        {
            lblTurn.Text = boardControl.WhiteToMove ? "White to move" : "Black to move";
            lblTurn.ForeColor = boardControl.WhiteToMove
                ? (ThemeService.IsDarkTheme(config?.Theme) ? Color.White : Color.Black)
                : (ThemeService.IsDarkTheme(config?.Theme) ? Color.LightGray : Color.DimGray);
        }

        internal void UpdateMoveListSelection()
        {
            var current = moveTree.CurrentNode;
            moveListBox.ShowCurrent(current == moveTree.Root ? null : current);
            RefreshEvalGraph();
        }

        private void RefreshEvalGraph()
        {
            if (_evalGraph == null || moveTree == null) return;
            var current = moveTree.CurrentNode == moveTree.Root ? null : moveTree.CurrentNode;
            _evalGraph.SetData(moveTree, current, ThemeService.IsDarkTheme(config?.Theme));
        }

        internal static string ConvertUciToSan(string uciMove, string fen)
        {
            try
            {
                return ChessNotationService.ConvertFullPvToSan(
                    uciMove, fen,
                    ChessRulesService.ApplyUciMove,
                    ChessRulesService.CanReachSquare,
                    ChessRulesService.FindAllPiecesOfSameType);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"ConvertUciToSan failed for '{uciMove}': {ex.Message}");
                return uciMove; // Fallback to UCI notation
            }
        }

        #endregion

        // ── INavigationHost (Modes/NavigationController.cs) ──
        AppConfig Modes.INavigationHost.Config => config;
        ChessBoardControl Modes.INavigationHost.Board => boardControl;
        MoveTree Modes.INavigationHost.Tree => moveTree;
        bool Modes.INavigationHost.Navigating { get => isNavigating; set => isNavigating = value; }
        void Modes.INavigationHost.SetStatus(string text) => lblStatus.Text = text;
        void Modes.INavigationHost.ShowMoveList() => UpdateMoveList();
        void Modes.INavigationHost.ShowCurrentMove() => UpdateMoveListSelection();
        void Modes.INavigationHost.ShowFen() => UpdateFenDisplay();
        void Modes.INavigationHost.ShowTurn() => UpdateTurnLabel();
        void Modes.INavigationHost.UpdateMaterialStrips() => UpdateMaterialStrips();
        void Modes.INavigationHost.PlayMoveSound(bool isCapture, string san) => PlayMoveSound(isCapture, san);
        void Modes.INavigationHost.Analyze() => _ = TriggerAutoAnalysis();
        void Modes.INavigationHost.CancelAnalysis() => _analysis.Cancel();
        void Modes.INavigationHost.ClearArrows() => _analysis.ClearArrows();
        void Modes.INavigationHost.SetAutoPlayButton(string text) => btnAutoPlay.Text = text;
        IReadOnlyDictionary<MoveNode, MoveReviewResult>? Modes.INavigationHost.ReviewLookup => _analysis.ReviewLookup;
        Modes.BotSession? Modes.INavigationHost.Bot => _bot;
        bool Modes.INavigationHost.MatchRunning => matchRunning;
        bool Modes.INavigationHost.MatchServiceRunning => _match.ServiceRunning;
        MoveNode? Modes.INavigationHost.LiveAnchor => _match.LiveAnchor;
        bool Modes.INavigationHost.IsOnLiveLine(MoveNode node) => _match.IsOnLiveLine(node);

        // analysisOutput doubles as the running match log and the single-position analysis
        // report (rebuilt whenever a browsed position is analysed). The match keeps its own
        // copy of the log (MatchController.Transcript), put back once the viewer returns to
        // the live game.
        void Modes.INavigationHost.ShowMatchTranscript()
        {
            analysisOutput.Clear();
            analysisOutput.AppendText(_match.Transcript.ToString());
            analysisOutput.ScrollToCaret();
            if (!string.IsNullOrEmpty(_match.LiveEval)) UpdateEvalBar(_match.LiveEval);

            // Same leak as the Training panel's arrow bug: analysis of a browsed position
            // draws engine/book arrows, but landing back on the live tip skips analysis
            // entirely, so nothing ever cleared them — they'd otherwise persist on the board
            // indefinitely while the match plays.
            _analysis.ClearArrows();
        }
    }
}
