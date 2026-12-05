using System.Diagnostics;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form
    {
        #region Move Classification

        private async void BtnClassifyMoves_Click(object? sender, EventArgs e)
        {
            // While a review runs this is its Stop button.
            if (_analysis.ReviewRunning)
            {
                CancelClassification();
                return;
            }

            var mainLine = moveTree.GetMainLine();
            if (mainLine.Count == 0)
            {
                lblStatus.Text = "No moves to classify";
                return;
            }

            if (engineService == null)
            {
                lblStatus.Text = "Engine not available";
                return;
            }

            int chosenDepth = Views.AnalyzeDepthDialog.Ask(this, mainLine.Count, config?.EngineDepth ?? 15,
                ThemeService.IsDarkTheme(config?.Theme));
            if (chosenDepth < 0) return;

            // CHESSDROID_AUDIT.md §4.2's own suggested migration order is Bot → Classification
            // → Match → ... — this is the next slice after Bot's existing Enter/Exit pair.
            var controller = new ClassificationModeController(this);
            CurrentModeController = controller;
            await controller.Enter(mainLine, chosenDepth);
        }

        /// <summary>Thin IModeController wrapper around ClassifyMoves/CancelClassification — see Modes/IModeController.cs.</summary>
        private sealed class ClassificationModeController : Modes.IModeController
        {
            private readonly AnalysisBoardForm _form;
            public ClassificationModeController(AnalysisBoardForm form) => _form = form;
            public Task Enter(List<MoveNode> mainLine, int depth) => _form.ClassifyMoves(mainLine, depth);
            public void ExitMode() => _form.CancelClassification();
        }

        private void CancelClassification() => _analysis.CancelReview();

        private async Task ClassifyMoves(List<MoveNode> mainLine, int depth)
        {
            var classification = await _analysis.ReviewAsync(mainLine, depth);
            if (CurrentModeController is ClassificationModeController) CurrentModeController = null;

            if (classification == null)
            {
                lblStatus.Text = "Classification cancelled";
                return;
            }

            _analysis.Review = classification;

            isNavigating = true;
            UpdateMoveListWithClassification();
            isNavigating = false;

            RefreshEvalGraph();
            consoleFormatter?.SetActiveClassification(classification);
            consoleFormatter?.DisplayClassificationSummary(classification);

            var eloText = TryGetEloPerformanceText();
            if (eloText != null) analysisOutput.AppendText(eloText);

            lblStatus.Text = $"Game review — White {classification.WhiteAccuracy:F1}%  Black {classification.BlackAccuracy:F1}%";
        }

        private string? TryGetEloPerformanceText()
        {
            // PGN headers take priority (imported games); fall back to engine match fields
            int whiteElo = 0, blackElo = 0;

            if (_game.Headers.TryGetValue("WhiteElo", out string? wStr) && int.TryParse(wStr, out int we) && we > 0)
                whiteElo = we;
            else if (_match.WhiteElo > 0)
                whiteElo = _match.WhiteElo;

            if (_game.Headers.TryGetValue("BlackElo", out string? bStr) && int.TryParse(bStr, out int be) && be > 0)
                blackElo = be;
            else if (_match.BlackElo > 0)
                blackElo = _match.BlackElo;

            if (whiteElo <= 0 || blackElo <= 0) return null;

            string resultStr = _game.Result();
            double whiteScore = resultStr switch
            {
                "1-0"     => 1.0,
                "0-1"     => 0.0,
                "1/2-1/2" => 0.5,
                _         => -1.0
            };
            if (whiteScore < 0) return null;

            string white = !string.IsNullOrEmpty(_match.WhiteFile) ? GetEngineLabel(_match.WhiteFile, false)
                : _game.Headers.GetValueOrDefault("White", "White");
            string black = !string.IsNullOrEmpty(_match.BlackFile) ? GetEngineLabel(_match.BlackFile, false)
                : _game.Headers.GetValueOrDefault("Black", "Black");

            int whiteDelta = Services.EloCalculator.EloChange(whiteElo, blackElo, whiteScore);
            int blackDelta = Services.EloCalculator.EloChange(blackElo, whiteElo, 1.0 - whiteScore);

            return $"\nElo change: {white} {Services.EloCalculator.FormatDelta(whiteDelta)}  {black} {Services.EloCalculator.FormatDelta(blackDelta)}\n";
        }

        private void UpdateMoveListWithClassification()
        {
            if (_analysis.Review == null) return;

            // O(1) lookup for DrawItem: symbols and colours are read from here on every draw,
            // so they survive the list being rebuilt (variations, navigation).
            _analysis.ReviewLookup = _analysis.Review.MoveResults.ToDictionary(r => r.Node, r => r);
            moveListBox.Invalidate();
        }

        #endregion
    }
}
