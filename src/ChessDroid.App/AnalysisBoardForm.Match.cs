using System.Globalization;
using System.Text.RegularExpressions;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Modes;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form, IMatchHost
    {
        #region Engine Match

        /// <summary>Connects the Engine Match panel (Views/MatchPanel.cs) to the match.</summary>
        private void InitializeMatchPanel()
        {
            var panel = grpEngineMatch;
            panel.SetEngines(new EnginePathResolver(config).GetAvailableEngines(), config.EngineProfiles);
            panel.AddChess960Options(toolTip, ThemeService.GetColorScheme(config?.Theme ?? "Dark"));
            panel.IsMatchRunning = () => matchRunning;
            panel.StartClicked += BtnStartMatch_Click;
            panel.StopClicked += (_, _) => _match.Stop();
            panel.ProfilesClicked += BtnEngineProfiles_Click;
            panel.ChooseOpeningRequested += (_, _) => SelectMatchOpening();
        }

        private async void BtnStartMatch_Click(object? sender, EventArgs e)
        {
            if (!RequireBotModeNotActive("Stop bot mode first")) return;

            var setup = grpEngineMatch.ReadSetup();
            if (setup == null)
            {
                lblStatus.Text = "Select both engines first";
                return;
            }
            await _match.StartAsync(setup);
        }

        private void SelectMatchOpening()
        {
            string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
            var entries = ChessDroid.Services.OpeningCatalog.Browse(booksFolder);
            if (entries.Count == 0)
            {
                lblStatus.Text = "No openings found in Books folder";
                grpEngineMatch.ChooseRandomOpening();
                return;
            }

            using var dlg = new OpeningExplorerDialog(entries, pgn =>
            {
                var m = PgnOpeningHeaderRegex.Match(pgn);
                if (!m.Success) return;
                string tag = m.Groups[1].Value;
                int dash = tag.IndexOf(" — ", StringComparison.Ordinal);
                if (dash < 0) return;
                string eco = tag[..dash];
                string name = tag[(dash + 3)..];
                grpEngineMatch.SetChosenOpening(entries.FirstOrDefault(e => e.Eco == eco && e.Name == name)
                                                ?? entries.FirstOrDefault(e => e.Eco == eco));
            }, ThemeService.IsDarkTheme(config?.Theme));
            dlg.ShowDialog(this);

            if (grpEngineMatch.ChosenOpening == null)
                grpEngineMatch.ChooseRandomOpening();
        }

        private void BtnEngineProfiles_Click(object? sender, EventArgs e)
        {
            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            using var dlg = new EngineProfilesDialog(config!, isDark);
            dlg.ShowDialog(this);
        }

        private void SetEngineInfoLabels(EngineProfile? whiteProfile, EngineProfile? blackProfile,
            string whiteFileName, string blackFileName)
        {
            static string BuildLabel(EngineProfile? profile, string fileName)
            {
                string name = !string.IsNullOrEmpty(profile?.DisplayName)
                    ? profile.DisplayName
                    : Path.GetFileNameWithoutExtension(fileName);
                return profile?.Elo > 0 ? $"{name} [{profile.Elo}]" : name;
            }

            SetPlayerLabels(BuildLabel(whiteProfile, whiteFileName), BuildLabel(blackProfile, blackFileName));
        }

        /// <summary>
        /// Shows the players from the loaded PGN's headers (White/Black, WhiteElo/BlackElo) on
        /// the board, the way engine matches show their engines. Hidden when neither is known.
        /// </summary>
        private void ShowPgnPlayerLabels()
            => SetPlayerLabels(
                PlayerLabel(_pgnHeaders.GetValueOrDefault("White"), _pgnHeaders.GetValueOrDefault("WhiteElo")),
                PlayerLabel(_pgnHeaders.GetValueOrDefault("Black"), _pgnHeaders.GetValueOrDefault("BlackElo")));

        private void SetPlayerLabels(string? white, string? black)
        {
            bool show = config?.ShowMaterialStrips != false && (white != null || black != null);
            _lblWhiteEngineInfo.Text = white ?? "";
            _lblBlackEngineInfo.Text = black ?? "";
            toolTip.SetToolTip(_lblWhiteEngineInfo, white); // full name when ellipsised
            toolTip.SetToolTip(_lblBlackEngineInfo, black);
            _lblWhiteEngineInfo.Visible = show;
            _lblBlackEngineInfo.Visible = show;
        }

        /// <summary>
        /// "Mackenzie, George Henry [2400]" from PGN header values; null for an unknown player
        /// (missing, empty or the PGN placeholder "?"). The Elo is added only when it's a number.
        /// </summary>
        internal static string? PlayerLabel(string? name, string? elo)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || name == "?") return null;
            return int.TryParse(elo, NumberStyles.Integer, CultureInfo.InvariantCulture, out int e) && e > 0
                ? $"{name} [{e}]" : name;
        }

        private string GetEngineLabel(string fileName, bool includeElo) => _match.EngineLabel(fileName, includeElo);

        // ── IMatchHost: how an engine match shows on this window ─────────────
        AppConfig IMatchHost.Config => config;
        MoveTree IMatchHost.Tree => moveTree;
        RichTextBox IMatchHost.Log => analysisOutput;
        ChessEngineService? IMatchHost.AnnotatorEngine => engineService;
        IReadOnlyList<OpeningEntry> IMatchHost.OpeningCatalog
            => _openingCatalog ??= ChessDroid.Services.OpeningCatalog.Browse(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books"));
        private List<OpeningEntry>? _openingCatalog;
        bool IMatchHost.Chess960Active => _chess960Active;
        string IMatchHost.BoardFen => boardControl.GetFEN();
        bool IMatchHost.AutoSavePgnChecked => grpEngineMatch.AutoSavePgn;

        void IMatchHost.RunOnUi(Action action)
        {
            if (InvokeRequired) Invoke(action);
            else action();
        }

        void IMatchHost.SetStatus(string text) => lblStatus.Text = text;
        void IMatchHost.SetChess960Mode(bool on) => SetChess960Mode(on);
        void IMatchHost.LoadBoard(string fen) => boardControl.LoadFEN(fen);
        void IMatchHost.CancelReview() => CancelClassification();
        void IMatchHost.SetNavigating(bool on) => isNavigating = on;
        void IMatchHost.ShowEval(string eval) => UpdateEvalBar(eval);
        void IMatchHost.ShowPlayers(EngineProfile? white, EngineProfile? black, string whiteFile, string blackFile)
            => SetEngineInfoLabels(white, black, whiteFile, blackFile);
        void IMatchHost.ShowClocks(long whiteMs, long blackMs, bool whiteToMove) => UpdateClockDisplay(whiteMs, blackMs, whiteToMove);
        void IMatchHost.ShowSeriesScore(string text) => grpEngineMatch.SeriesScore = text;
        void IMatchHost.ShowMatchRunning(bool running) => SetMatchControlsEnabled(running);
        void IMatchHost.UpdateModeGating() => ApplyModeGating();
        string IMatchHost.ToSan(string uciMove, string fenBefore) => ConvertUciToSan(uciMove, fenBefore);
        string IMatchHost.ExportPgn() => GeneratePgn();
        string IMatchHost.PlayOpeningIntoTree(string sanMoves) => PopulateOpeningMovesToTree(sanMoves);

        void IMatchHost.ShowNoClocks() => grpEngineMatch.ShowNoClocks();

        void IMatchHost.ClearForNewGame(bool refillMoveList)
        {
            moveListBox.ClearMoves();
            _analysisCache.Clear();
            boardControl.ClearBookArrows();
            _bookArrowsActive = false;
            if (refillMoveList)
            {
                isNavigating = true;
                try { UpdateMoveList(); }
                finally { isNavigating = false; }
            }
        }

        void IMatchHost.PlayLiveMove(string uciMove, string san)
        {
            PlayMoveSound(san.Contains('x'), san);
            boardControl.MakeMove(uciMove);
        }

        void IMatchHost.AnimateMove(string uciMove) => boardControl.StartAnimation(uciMove);

        void IMatchHost.ShowLivePosition(string? eval)
        {
            UpdateFenDisplay();
            UpdateTurnLabel();
            if (!string.IsNullOrEmpty(eval))
                UpdateEvalBar(eval);
        }

        void IMatchHost.RefreshMoveList(bool followLive)
        {
            // Rebuilding the list resets its scroll and selecting a row scrolls it into view,
            // which would fight the viewer's own scrolling on every move: keep following the
            // bottom while on the live game, or restore where the viewer had scrolled to.
            int savedTopIndex = moveListBox.TopIndex;
            UpdateMoveList();
            if (followLive)
            {
                if (moveListBox.Items.Count > 0)
                    moveListBox.TopIndex = moveListBox.Items.Count - 1;
            }
            else
            {
                moveListBox.TopIndex = savedTopIndex;
            }
        }

        void IMatchHost.ShowResult(MatchOutcome outcome)
        {
            // The arbiter reports "Mate in 0" for the final position, which SetMate can't
            // place on a side: show the winner directly.
            if (outcome == MatchOutcome.WhiteWins)
            {
                evalBar?.SetTerminalMate(true);
                boardControl.TriggerParticles();
            }
            else if (outcome == MatchOutcome.BlackWins)
            {
                evalBar?.SetTerminalMate(false);
                boardControl.TriggerParticles();
            }
            PlayGameEndSound();
        }

        void IMatchHost.WatchFinished()
        {
            SetDrillControlsEnabled(true);
            if (_trainingPanel._btnDrillWatchEngines != null) { _trainingPanel._btnDrillWatchEngines.Text = "⚙ Watch engines"; _trainingPanel._btnDrillWatchEngines.Enabled = true; }
            if (CurrentModeController is TrainingModeController) CurrentModeController = null;
        }

        private void UpdateClockDisplay(long whiteMs, long blackMs, bool whiteToMove)
            // The side to move is highlighted while a match runs.
            => grpEngineMatch.ShowClocks(whiteMs, blackMs, whiteToMove,
                matchRunning ? ThemeService.GetColorScheme(config?.Theme ?? "Dark") : null);

        private string PopulateOpeningMovesToTree(string sanMoves)
        {
            const string standardStart = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
            moveTree.Clear(standardStart);
            string currentFen = standardStart;
            bool savedNav = isNavigating;
            isNavigating = true;
            try
            {
                var tokens = FilterSanTokens(sanMoves);
                foreach (var san in tokens)
                {
                    string? uci = PgnImportService.ConvertSanToUci(san, currentFen);
                    if (uci == null) break;
                    boardControl.LoadFEN(currentFen);
                    if (!boardControl.MakeMove(uci)) break;
                    currentFen = boardControl.GetFEN();
                    moveTree.AddMove(uci, san, currentFen);
                }
            }
            finally
            {
                isNavigating = savedNav;
            }
            return currentFen;
        }

        /// <summary>Thin IModeController wrapper around StopMatch — see Modes/IModeController.cs.</summary>
        private sealed class MatchModeController : Modes.IModeController
        {
            private readonly AnalysisBoardForm _form;
            public MatchModeController(AnalysisBoardForm form) => _form = form;
            public void ExitMode() => _form._match.Stop();
        }

        private void SetMatchControlsEnabled(bool running)
        {
            if (running) CurrentModeController = new MatchModeController(this);
            else if (CurrentModeController is MatchModeController) CurrentModeController = null;

            // Disable/enable game controls
            ApplyModeGating();   // toolbar buttons (Modes/ModeGate.cs)
            // The board stays playable during a match: moves made while viewing the live
            // game or an earlier move become variations (the live game keeps the main line —
            // see MoveTree.AddMoveAt), like analysing a live game on Lichess or Chess.com.
            boardControl.InteractionEnabled = true;

            // The panel's options lock while a match runs; Stop shows instead of Start.
            grpEngineMatch.SetRunning(running);

            // Cancel auto-analysis during match
            if (running)
            {
                autoAnalysisCts?.Cancel();
            }
        }

        #endregion

        // Relocated from AnalysisBoardForm.Training.cs — not training-related, just
        // misplaced there historically (see CHESSDROID_AUDIT.md §4.2).
        private void BtnMatch_Click(object? sender, EventArgs e)
        {
            if (!RequireMatchNotRunning("Stop the match first")) return;

            _matchPanelActive = !_matchPanelActive;
            grpEngineMatch.Visible = _matchPanelActive;
            HighlightButton(btnMatch, _matchPanelActive);

            if (_matchPanelActive && _trainingUiVisible)
            {
                // Was silent — StopTraining() resets the board with zero status feedback,
                // so a user mid-training round would see the board reset with no indication
                // of what just happened or why. StopTraining() has two early-return paths
                // (drill-vs-bot blocks entirely and sets its own "Stop the drill first"
                // message; drill-watch defers to an async match-stop) where _trainingUiVisible
                // is still true afterward — only show this message when training actually
                // finished stopping, so neither of those is clobbered.
                StopTraining();
                if (!_trainingUiVisible)
                    lblStatus.Text = "Training stopped — opening Engine Match";
            }
        }

        private void BtnTournament_Click(object? sender, EventArgs e)
        {
            if (!RequireMatchNotRunning("Stop the match first")) return;
            var form = new TournamentForm(config);
            form.Show(this);
        }

        private void BtnStats_Click(object? sender, EventArgs e)
        {
            // Was missing — every sibling button here (Match, Tournament) guards on
            // matchRunning; Stats didn't, so it could be opened mid-match.
            if (!RequireMatchNotRunning("Stop the match first")) return;
            using var dlg = new StatsDialog(config, config.Theme);
            dlg.ShowDialog(this);
        }
    }
}
