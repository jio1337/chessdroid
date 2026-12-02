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

        private void CmbTimeControlType_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateTimeControlParams();
        }

        private void UpdateTimeControlParams()
        {
            int idx = cmbTimeControlType.SelectedIndex;

            // Fixed Depth
            lblDepth.Visible = idx == 0;
            numDepth.Visible = idx == 0;

            // Time per Move
            lblMoveTime.Visible = idx == 1;
            numMoveTime.Visible = idx == 1;

            // Total + Increment and CCRL Period both show the two time/count fields,
            // but with different labels and ranges.
            lblTotalTime.Visible = idx == 2 || idx == 3;
            numTotalTime.Visible = idx == 2 || idx == 3;
            lblIncrement.Visible = idx == 2 || idx == 3;
            numIncrement.Visible = idx == 2 || idx == 3;

            if (idx == 3)
            {
                lblTotalTime.Text = "Period(s):";
                lblIncrement.Text = "Moves/p: ";
                numIncrement.Maximum = 200;
                if (numTotalTime.Value == 300) numTotalTime.Value = 900;   // sensible default for CCRL
                if (numIncrement.Value <= 60)  numIncrement.Value = 40;
            }
            else
            {
                lblTotalTime.Text = "Time(s): ";
                lblIncrement.Text = "Inc(s):  ";
                numIncrement.Maximum = 60;
            }
        }

        private void InitializeMatchVariantControls()
        {
            cmbMatchVariant.Items.AddRange(new object[] { "Standard", "Chess960" });
            cmbMatchVariant.SelectedIndex = 0;
            cmbMatchVariant.SelectedIndexChanged += (_, _) => UpdateMatchVariantControls();
            // The dice is the "random positions" switch: it clears the box, and stays lit while
            // the box is empty. Typing a number plays that one position in every game.
            btnMatch960Roll.Click += (_, _) => txtMatch960Pos.Text = "";
            btnMatch960Roll.FlatStyle = FlatStyle.Flat;
            txtMatch960Pos.TextChanged += (_, _) => ShowChess960RandomMode(btnMatch960Roll, txtMatch960Pos);
            ShowChess960RandomMode(btnMatch960Roll, txtMatch960Pos);
            toolTip.SetToolTip(cmbMatchVariant, "Standard chess or Chess960 (Fischer Random)");
            toolTip.SetToolTip(txtMatch960Pos, "Chess960 position number (0-959) to play in every game.\nEmpty (dice lit) = random positions, a new one every 2 games (each played with both colours).");
            toolTip.SetToolTip(btnMatch960Roll, "Random positions: a new one every 2 games (clears the position number)");
            grpEngineMatch.Controls.AddRange(new Control[] { lblMatchVariant, cmbMatchVariant, lblMatch960Pos, txtMatch960Pos, btnMatch960Roll });
            // Added after the window was themed: theme them now.
            var scheme = ThemeService.GetColorScheme(config?.Theme ?? "Dark");
            foreach (var c in new Control[] { lblMatchVariant, cmbMatchVariant, lblMatch960Pos, txtMatch960Pos, btnMatch960Roll })
                Theming.Apply(c, scheme);
        }

        private bool Match960Selected => cmbMatchVariant.SelectedIndex == 1;

        /// <summary>Lights the Chess960 dice (green border) while random positions are on, i.e. the box is empty.</summary>
        internal static void ShowChess960RandomMode(Button dice, TextBox position)
        {
            bool random = position.Text.Trim().Length == 0;
            dice.FlatAppearance.BorderColor = random ? Color.FromArgb(76, 175, 80) : Color.FromArgb(100, 100, 105);
            dice.FlatAppearance.BorderSize  = random ? 2 : 1;
        }

        private void UpdateMatchVariantControls()
        {
            bool is960 = Match960Selected;
            lblMatch960Pos.Visible = txtMatch960Pos.Visible = btnMatch960Roll.Visible = is960;
            // The books hold standard-chess openings only.
            chkUseBook.Enabled = !is960 && !matchRunning;
            if (is960 && chkUseBook.Checked) chkUseBook.Checked = false;
        }

        private async void BtnStartMatch_Click(object? sender, EventArgs e)
        {
            if (!RequireBotModeNotActive("Stop bot mode first")) return;

            if (cmbWhiteEngine.SelectedIndex < 0 || cmbBlackEngine.SelectedIndex < 0 ||
                cmbWhiteEngine.SelectedIndex >= _matchEngineFiles.Length ||
                cmbBlackEngine.SelectedIndex >= _matchEngineFiles.Length)
            {
                lblStatus.Text = "Select both engines first";
                return;
            }

            await _match.StartAsync(new MatchSetup(
                WhiteFile: _matchEngineFiles[cmbWhiteEngine.SelectedIndex],
                BlackFile: _matchEngineFiles[cmbBlackEngine.SelectedIndex],
                TimeControl: ReadTimeControl(),
                Games: (int)numGames.Value,
                Adjudicate: chkAdjudicate.Checked,
                FromPosition: chkFromPosition.Checked,
                Chess960: Match960Selected,
                Chess960PositionText: txtMatch960Pos.Text,
                UseBook: chkUseBook.Checked,
                BookChoose: rbBookChoose.Checked,
                Opening: _matchBookOpening));
        }

        /// <summary>The time control chosen in the Engine Match panel.</summary>
        private EngineMatchTimeControl ReadTimeControl()
        {
            var tc = new EngineMatchTimeControl();
            switch (cmbTimeControlType.SelectedIndex)
            {
                case 0: // Fixed Depth
                    tc.Type = TimeControlType.FixedDepth;
                    tc.Depth = (int)numDepth.Value;
                    break;
                case 1: // Time per Move
                    tc.Type = TimeControlType.FixedTimePerMove;
                    tc.MoveTimeMs = (int)numMoveTime.Value;
                    break;
                case 2: // Total + Increment
                    tc.Type = TimeControlType.TotalPlusIncrement;
                    tc.TotalTimeMs = (int)numTotalTime.Value * 1000;
                    tc.IncrementMs = (int)numIncrement.Value * 1000;
                    break;
                case 3: // CCRL Period (N moves / T seconds, repeating)
                    tc.Type = TimeControlType.RepeatingPeriod;
                    tc.TotalTimeMs = (int)numTotalTime.Value * 1000;
                    tc.MovesPerPeriod = (int)numIncrement.Value;
                    break;
            }
            return tc;
        }

        private void BtnStopMatch_Click(object? sender, EventArgs e)
        {
            _match.Stop();
        }

        private void ChkUseBook_CheckedChanged(object? sender, EventArgs e)
        {
            bool on = chkUseBook.Checked;
            rbBookRandom.Enabled = on;
            rbBookChoose.Enabled = on;
            if (!on) lblMatchOpening.Visible = false;
            // Opening book and "start from current position" are mutually exclusive
            chkFromPosition.Enabled = !on;
            if (on) chkFromPosition.Checked = false;
        }

        private void RbBookChoose_CheckedChanged(object? sender, EventArgs e)
        {
            if (!rbBookChoose.Checked) { lblMatchOpening.Visible = false; return; }
            SelectMatchOpening();
        }

        private void SelectMatchOpening()
        {
            string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
            var entries = ChessDroid.Services.OpeningCatalog.Browse(booksFolder);
            if (entries.Count == 0)
            {
                lblStatus.Text = "No openings found in Books folder";
                rbBookRandom.Checked = true;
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
                _matchBookOpening = entries.FirstOrDefault(e => e.Eco == eco && e.Name == name)
                                 ?? entries.FirstOrDefault(e => e.Eco == eco);
                if (_matchBookOpening != null)
                {
                    lblMatchOpening.Text = $"{_matchBookOpening.Eco}  {_matchBookOpening.Name}";
                    lblMatchOpening.Visible = true;
                }
            }, ThemeService.IsDarkTheme(config?.Theme));
            dlg.ShowDialog(this);

            if (_matchBookOpening == null)
                rbBookRandom.Checked = true;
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
        bool IMatchHost.AutoSavePgnChecked => chkAutoSavePgn.Checked;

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
        void IMatchHost.ShowSeriesScore(string text) => lblSeriesScore.Text = text;
        void IMatchHost.ShowMatchRunning(bool running) => SetMatchControlsEnabled(running);
        void IMatchHost.UpdateModeGating() => ApplyModeGating();
        string IMatchHost.ToSan(string uciMove, string fenBefore) => ConvertUciToSan(uciMove, fenBefore);
        string IMatchHost.ExportPgn() => GeneratePgn();
        string IMatchHost.PlayOpeningIntoTree(string sanMoves) => PopulateOpeningMovesToTree(sanMoves);

        void IMatchHost.ShowNoClocks()
        {
            lblWhiteClock.Text = "W: --:--";
            lblBlackClock.Text = "B: --:--";
        }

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
        {
            lblWhiteClock.Text = $"W: {MatchController.FormatClock(whiteMs)}";
            lblBlackClock.Text = $"B: {MatchController.FormatClock(blackMs)}";

            // Highlight active side using theme colors
            if (matchRunning)
            {
                var scheme = ThemeService.GetColorScheme(config?.Theme ?? "Dark");
                lblWhiteClock.BackColor = whiteToMove ? scheme.ClockActiveBackColor : scheme.ClockBackColor;
                lblBlackClock.BackColor = !whiteToMove ? scheme.ClockActiveBackColor : scheme.ClockBackColor;
            }
        }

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

            // Match controls
            cmbWhiteEngine.Enabled   = !running;
            cmbBlackEngine.Enabled   = !running;
            cmbTimeControlType.Enabled = !running;
            numDepth.Enabled         = !running;
            numMoveTime.Enabled      = !running;
            numTotalTime.Enabled     = !running;
            numIncrement.Enabled     = !running;
            numGames.Enabled         = !running;
            chkAdjudicate.Enabled    = !running;
            chkAutoSavePgn.Enabled   = !running;
            chkUseBook.Enabled       = !running && !Match960Selected;
            cmbMatchVariant.Enabled  = !running;
            txtMatch960Pos.Enabled   = !running;
            btnMatch960Roll.Enabled  = !running;
            rbBookRandom.Enabled     = !running && chkUseBook.Checked;
            rbBookChoose.Enabled     = !running && chkUseBook.Checked;

            // Toggle start/stop buttons
            btnStartMatch.Visible = !running;
            btnStopMatch.Visible = running;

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
