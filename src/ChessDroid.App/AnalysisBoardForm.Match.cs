using System.Globalization;
using System.Text.RegularExpressions;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form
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

            string whiteEngineName = _matchEngineFiles[cmbWhiteEngine.SelectedIndex];
            string blackEngineName = _matchEngineFiles[cmbBlackEngine.SelectedIndex];
            _matchWhiteName = Path.GetFileNameWithoutExtension(whiteEngineName);
            _matchBlackName = Path.GetFileNameWithoutExtension(blackEngineName);

            // Load engine profiles for ELO display
            config.EngineProfiles.TryGetValue(whiteEngineName, out var whiteProfile);
            config.EngineProfiles.TryGetValue(blackEngineName, out var blackProfile);
            _matchWhiteElo = whiteProfile?.Elo ?? 0;
            _matchBlackElo = blackProfile?.Elo ?? 0;
            _matchWhiteFileName = whiteEngineName;
            _matchBlackFileName = blackEngineName;
            SetEngineInfoLabels(whiteProfile, blackProfile, whiteEngineName, blackEngineName);

            // Series init
            _seriesTotal         = (int)numGames.Value;
            _seriesPlayed        = 0;
            _seriesEng1Score     = 0;
            _seriesEng2Score     = 0;
            _seriesEng1File      = whiteEngineName;
            _seriesEng2File      = blackEngineName;
            _seriesCurrentWhiteFile = whiteEngineName;
            lblSeriesScore.Text  = "";

            // Resolve engine paths
            string enginesPath = config.GetEnginesPath();
            string whiteEnginePath = Path.Combine(enginesPath, whiteEngineName);
            string blackEnginePath = Path.Combine(enginesPath, blackEngineName);

            if (!File.Exists(whiteEnginePath) || !File.Exists(blackEnginePath))
            {
                lblStatus.Text = "Engine file not found";
                return;
            }

            // Build time control from UI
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

            // Get starting FEN - the current position, a Chess960 start, or the standard start
            int? chosen960 = null;
            if (Match960Selected && !chkFromPosition.Checked && txtMatch960Pos.Text.Trim().Length > 0)
            {
                if (!int.TryParse(txtMatch960Pos.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sp) || sp < 0 || sp > 959)
                {
                    lblStatus.Text = "Chess960 position must be a number from 0 to 959 (or empty for random)";
                    return;
                }
                chosen960 = sp;
            }

            string startFen;
            _series960Random = false;
            _match960Position = -1;
            if (chkFromPosition.Checked)
            {
                // Use current board position (played under Chess960 rules if chosen, or if
                // the board is already in Chess960 mode, e.g. from the position browser)
                if (Match960Selected) SetChess960Mode(true);
                startFen = boardControl.GetFEN();
            }
            else if (Match960Selected)
            {
                _series960Random = chosen960 == null;
                _match960Position = chosen960 ?? Chess960Service.GetRandomPosition();
                SetChess960Mode(true);
                startFen = Chess960Service.GetStartFen(_match960Position);
                boardControl.LoadFEN(startFen);
            }
            else
            {
                SetChess960Mode(false);
                startFen = GameSession.StartingFen;
                boardControl.LoadFEN(startFen);
            }
            _seriesStartFen = startFen; // remember for game 2+ in a series
            // Opening book injection (only from standard start, not custom position; the
            // books are standard-chess openings, so never in Chess960)
            bool bookReady = chkUseBook.Checked && !chkFromPosition.Checked && !_chess960Active &&
                             (rbBookChoose.Checked ? _matchBookOpening != null : openingBookService?.IsLoaded == true);
            bool chooseMode = bookReady && rbBookChoose.Checked && _matchBookOpening != null;
            if (bookReady) startFen = GetBookStartFen(startFen);

            CancelClassification();
            if (!chooseMode)
                moveTree.Clear(startFen);
            moveListBox.Items.Clear();
            _movePairs.Clear();
            _analysisCache.Clear(); // Clear analysis cache for new match
            boardControl.ClearBookArrows();
            _bookArrowsActive = false;
            if (chooseMode)
            {
                isNavigating = true;
                try { UpdateMoveList(); }
                finally { isNavigating = false; }
            }

            // Set up match log
            analysisOutput.Clear();
            analysisOutput.SelectionColor = analysisOutput.ForeColor;
            analysisOutput.AppendText($"Engine Match: {GetEngineLabel(whiteEngineName, true)} vs {GetEngineLabel(blackEngineName, true)}\n");
            if (_seriesTotal > 1)
                analysisOutput.AppendText($"Series: {_seriesTotal} games\n");
            analysisOutput.AppendText($"Time Control: {tc}\n");
            string arbiterFile = Path.GetFileName(config.SelectedEngine ?? "");
            analysisOutput.AppendText($"Arbiter: {GetEngineLabel(arbiterFile, false)} (depth {config.EngineDepth})\n");
            if (chkFromPosition.Checked)
                analysisOutput.AppendText("Starting from custom position\n");
            if (_match960Position >= 0)
                analysisOutput.AppendText($"Chess960 position {_match960Position}{(_series960Random ? " (random)" : "")}\n");
            if (bookReady)
            {
                if (rbBookChoose.Checked && _matchBookOpening != null)
                    analysisOutput.AppendText($"Opening: {_matchBookOpening.Eco}  {_matchBookOpening.Name}\n");
                else
                    analysisOutput.AppendText($"Book: {startFen}\n");
            }
            analysisOutput.AppendText("\n");
            _matchTranscript.Clear();
            _matchTranscript.Append(analysisOutput.Text);

            // Disable conflicting controls
            SetMatchControlsEnabled(true);

            // Create and start match service
            matchService?.Dispose();
            matchService = new EngineMatchService(config);
            _previousMatchEval = null; // Reset for brilliant move detection
            matchService.OnMovePlayed += MatchService_OnMovePlayed;
            matchService.OnClockUpdated += MatchService_OnClockUpdated;
            matchService.OnMatchEnded += MatchService_OnMatchEnded;
            matchService.OnStatusChanged += MatchService_OnStatusChanged;
            matchService.OnAnnotatorEvalUpdated += MatchService_OnAnnotatorEvalUpdated;
            matchService.WaitForAnimation    = config.ShowAnimations;
            matchService.AnnotatorEngine      = engineService;
            matchService.AnnotatorDepth       = config.EngineDepth;
            matchService.AdjudicationEnabled  = chkAdjudicate.Checked;
            boardControl.AnimationCompleted  += MatchBoard_AnimationCompleted;

            // Initialize clocks display
            if (tc.Type == TimeControlType.TotalPlusIncrement || tc.Type == TimeControlType.RepeatingPeriod)
            {
                UpdateClockDisplay(tc.TotalTimeMs, tc.TotalTimeMs, true);
            }
            else
            {
                lblWhiteClock.Text = "W: --:--";
                lblBlackClock.Text = "B: --:--";
            }

            clockTimer.Start();

            // Live moves always extend from here, regardless of where the viewer navigates.
            _matchLiveAnchor = moveTree.CurrentNode;
            _matchLiveEval = null;

            // Run match (fire and forget - events handle the rest)
            await matchService.StartMatchAsync(
                whiteEnginePath, blackEnginePath,
                whiteEngineName, blackEngineName,
                tc,
                startFen,
                chess960: _chess960Active);
        }

        private void BtnStopMatch_Click(object? sender, EventArgs e)
        {
            matchService?.StopMatch();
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

        private string GetEngineLabel(string fileName, bool includeElo)
        {
            if (string.IsNullOrEmpty(fileName)) return fileName;
            config.EngineProfiles.TryGetValue(fileName, out var profile);
            string name = !string.IsNullOrEmpty(profile?.DisplayName)
                ? profile.DisplayName
                : Path.GetFileNameWithoutExtension(fileName);
            if (includeElo && profile?.Elo > 0)
                return $"{name} ({profile.Elo})";
            return name;
        }

        private void MatchBoard_AnimationCompleted(object? sender, EventArgs e)
        {
            if (!_awaitingMatchAnimation) return;
            _awaitingMatchAnimation = false;
            matchService?.NotifyAnimationCompleted();
        }

        private void MatchService_OnMovePlayed(string uciMove, string fen, long moveTimeMs, string? eval)
        {
            if (InvokeRequired)
            {
                Invoke(() => MatchService_OnMovePlayed(uciMove, fen, moveTimeMs, eval));
                return;
            }

            isNavigating = true;
            try
            {
                // The live game's actual current position is tracked by _matchLiveAnchor,
                // independent of moveTree.CurrentNode — the viewer may have navigated
                // CurrentNode elsewhere to browse earlier moves while the match keeps
                // playing. fenBeforeMove/newFen below are therefore taken from the anchor
                // and the match's own authoritative "fen" parameter (from EngineMatchService's
                // internal gameState), never from boardControl — boardControl may currently
                // be showing a completely different, browsed position.
                bool wasFollowingLive = moveTree.CurrentNode == _matchLiveAnchor;
                string fenBeforeMove = _matchLiveAnchor!.FEN;
                string newFen = fen;

                string san = ConvertUciToSan(uciMove, fenBeforeMove);

                // Check for brilliant move
                string brilliantSymbol = "";
                string? brilliantExplanation = null;
                double? currentEval = null;

                if (!string.IsNullOrEmpty(eval))
                {
                    currentEval = MovesExplanation.ParseEvaluation(eval);
                    if (currentEval.HasValue)
                    {
                        var (isBrilliant, explanation) = ConsoleOutputFormatter.IsBrilliantMove(
                            fenBeforeMove, uciMove, currentEval.Value, _previousMatchEval);

                        if (isBrilliant)
                        {
                            brilliantSymbol = "!!";
                            brilliantExplanation = explanation;
                        }
                    }
                }

                // Always extend the live anchor (the real game line), regardless of where
                // the viewer is currently browsing.
                string sanWithSymbol = san + brilliantSymbol;
                var newNode = MoveTree.AddMoveAt(_matchLiveAnchor, uciMove, sanWithSymbol, newFen);
                _matchLiveAnchor = newNode;
                if (currentEval.HasValue)
                {
                    newNode.Evaluation = currentEval.Value;
                }

                if (wasFollowingLive)
                {
                    // Viewer is following the live tip — advance the view along with it.
                    // Sound only plays here too: a move sound should only ever fire for a
                    // move the viewer is actually watching land on the board, not for every
                    // move the match plays in the background while they're browsing elsewhere.
                    moveTree.CurrentNode = newNode;
                    PlayMoveSound(san.Contains('x'), san);
                    boardControl.MakeMove(uciMove);
                    if (config?.ShowAnimations == true)
                    {
                        _awaitingMatchAnimation = true;
                        boardControl.StartAnimation(uciMove);
                    }
                    UpdateFenDisplay();
                    UpdateTurnLabel();
                    if (!string.IsNullOrEmpty(eval))
                    {
                        UpdateEvalBar(eval);
                    }
                }
                if (!string.IsNullOrEmpty(eval)) _matchLiveEval = eval;
                // Else: viewer is browsing an earlier position — leave boardControl, the FEN
                // box, turn label, and eval bar showing whatever they navigated to. The move
                // still landed in the tree (below), so Next / the move list picks it up.

                // Rebuild the move list regardless of view state so a browsing viewer sees
                // new live moves appear (UpdateMoveListSelection highlights CurrentNode, not
                // the anchor, so this does not snap their view back to live). The rebuild
                // itself resets scroll position, and selecting a row auto-scrolls it into
                // view — both fight any scrolling the viewer just did by hand, every single
                // move. Explicitly pin the scroll afterward instead: keep tracking the
                // bottom while following live (chat-log style), or restore exactly where the
                // viewer had scrolled to while browsing.
                int savedTopIndex = moveListBox.TopIndex;
                UpdateMoveList();
                if (wasFollowingLive)
                {
                    if (moveListBox.Items.Count > 0)
                        moveListBox.TopIndex = moveListBox.Items.Count - 1;
                }
                else
                {
                    moveListBox.TopIndex = savedTopIndex;
                }

                // Update previous eval for next move
                _previousMatchEval = currentEval;

                // Threefold repetition check for Watch Engines mode
                bool threefold = false;
                if (_drillWatchActive)
                {
                    if (_watchRepetitions.Record(newFen) >= 3)
                    {
                        threefold = true;
                        matchService?.StopMatch();
                    }
                }

                // The running match transcript is kept in _matchTranscript, independent of
                // whatever analysisOutput currently shows (it may be mid-browse, displaying
                // a single-position analysis report instead — see RestoreMatchTranscriptIfBackOnLiveTip).
                var currentNode = newNode;
                double timeSec = moveTimeMs / 1000.0;
                string evalStr = !string.IsNullOrEmpty(eval) ? $" [{eval}]" : "";
                string timeStr = $"({timeSec:F1}s)";
                string brilliantStr = !string.IsNullOrEmpty(brilliantExplanation) ? $" {brilliantExplanation}" : "";

                string moveLogText = currentNode.IsWhiteMove
                    ? $"{currentNode.MoveNumber}. {sanWithSymbol}{evalStr}{brilliantStr} {timeStr}  "
                    : $"{sanWithSymbol}{evalStr}{brilliantStr} {timeStr}\n";
                _matchTranscript.Append(moveLogText);
                if (threefold) _matchTranscript.Append("\nDraw — threefold repetition\n");

                if (wasFollowingLive)
                {
                    analysisOutput.AppendText(moveLogText);
                    if (threefold) analysisOutput.AppendText("\nDraw — threefold repetition\n");
                    analysisOutput.ScrollToCaret();
                }
            }
            finally
            {
                isNavigating = false;
            }
        }

        private void MatchService_OnClockUpdated(long whiteMs, long blackMs, bool whiteToMove)
        {
            if (InvokeRequired)
            {
                Invoke(() => MatchService_OnClockUpdated(whiteMs, blackMs, whiteToMove));
                return;
            }

            UpdateClockDisplay(whiteMs, blackMs, whiteToMove);
        }

        private void MatchService_OnMatchEnded(EngineMatchResult result)
        {
            if (InvokeRequired)
            {
                Invoke(() => MatchService_OnMatchEnded(result));
                return;
            }

            clockTimer.Stop();
            matchRunning = false;

            // Show result
            analysisOutput.AppendText($"\n\n{result.GetResultString()}\n");
            if (result.TimeControl == TimeControlType.TotalPlusIncrement &&
                result.Termination != MatchTermination.UserStopped)
            {
                analysisOutput.AppendText($"White remaining: {FormatClock(result.WhiteTimeRemainingMs)}\n");
                analysisOutput.AppendText($"Black remaining: {FormatClock(result.BlackTimeRemainingMs)}\n");
            }

            // Elo change (FIDE K=10, informational) + Chessdroid Rating update (K=32, persistent)
            if (_matchWhiteElo > 0 && _matchBlackElo > 0 && result.Outcome != MatchOutcome.Interrupted)
            {
                double whiteScore = result.Outcome == MatchOutcome.WhiteWins ? 1.0
                    : result.Outcome == MatchOutcome.Draw ? 0.5 : 0.0;
                int whiteDelta = Services.EloCalculator.EloChange(_matchWhiteElo, _matchBlackElo, whiteScore);
                int blackDelta = Services.EloCalculator.EloChange(_matchBlackElo, _matchWhiteElo, 1.0 - whiteScore);
                string wLabel = GetEngineLabel(_matchWhiteFileName, true);
                string bLabel = GetEngineLabel(_matchBlackFileName, true);
                analysisOutput.AppendText($"\nElo change: {wLabel} {Services.EloCalculator.FormatDelta(whiteDelta)}  {bLabel} {Services.EloCalculator.FormatDelta(blackDelta)}\n");

                // Chessdroid Rating — seeds from CCRL on first game, then drifts with K=32
                config.EngineProfiles.TryGetValue(_matchWhiteFileName, out var wProf);
                config.EngineProfiles.TryGetValue(_matchBlackFileName, out var bProf);
                if (wProf != null && bProf != null)
                {
                    int wCurr = wProf.ChessdroidElo > 0 ? wProf.ChessdroidElo : wProf.Elo;
                    int bCurr = bProf.ChessdroidElo > 0 ? bProf.ChessdroidElo : bProf.Elo;
                    int wChessDelta = Services.EloCalculator.EloChangeChessdroid(wCurr, bCurr, whiteScore);
                    int bChessDelta = Services.EloCalculator.EloChangeChessdroid(bCurr, wCurr, 1.0 - whiteScore);
                    int wNew = wCurr + wChessDelta;
                    int bNew = bCurr + bChessDelta;

                    config.EngineProfiles[_matchWhiteFileName] = new EngineProfile
                    {
                        DisplayName = wProf.DisplayName, Elo = wProf.Elo,
                        ChessdroidElo = wNew, GamesPlayed = wProf.GamesPlayed + 1
                    };
                    config.EngineProfiles[_matchBlackFileName] = new EngineProfile
                    {
                        DisplayName = bProf.DisplayName, Elo = bProf.Elo,
                        ChessdroidElo = bNew, GamesPlayed = bProf.GamesPlayed + 1
                    };
                    config.Save();

                    string wName = !string.IsNullOrEmpty(wProf.DisplayName) ? wProf.DisplayName : Path.GetFileNameWithoutExtension(_matchWhiteFileName);
                    string bName = !string.IsNullOrEmpty(bProf.DisplayName) ? bProf.DisplayName : Path.GetFileNameWithoutExtension(_matchBlackFileName);
                    analysisOutput.AppendText($"Chessdroid:  {wName} {wCurr} → {wNew} ({Services.EloCalculator.FormatDelta(wChessDelta)})  |  {bName} {bCurr} → {bNew} ({Services.EloCalculator.FormatDelta(bChessDelta)})\n");
                }
            }

            analysisOutput.ScrollToCaret();

            lblStatus.Text = result.GetResultString();

            // Set eval bar to reflect the actual result.
            // The arbiter reports "Mate in 0" for the final checkmate position, which is ambiguous
            // (SetMate(0) always resolves to full-black). Use SetTerminalMate instead.
            if (result.Outcome == MatchOutcome.WhiteWins)
            {
                evalBar?.SetTerminalMate(true);
                boardControl.TriggerParticles();
                PlayGameEndSound();
            }
            else if (result.Outcome == MatchOutcome.BlackWins)
            {
                evalBar?.SetTerminalMate(false);
                boardControl.TriggerParticles();
                PlayGameEndSound();
            }
            else
            {
                PlayGameEndSound();
            }

            // Auto-save PGN
            if (chkAutoSavePgn.Checked && result.Outcome != MatchOutcome.Interrupted)
                AutoSaveMatchPgn();

            // Series: update scores and continue if games remain
            if (result.Outcome != MatchOutcome.Interrupted)
            {
                bool eng1WasWhite = _seriesCurrentWhiteFile == _seriesEng1File;
                if (result.Outcome == MatchOutcome.WhiteWins)
                    (eng1WasWhite ? ref _seriesEng1Score : ref _seriesEng2Score) += 1.0;
                else if (result.Outcome == MatchOutcome.BlackWins)
                    (eng1WasWhite ? ref _seriesEng2Score : ref _seriesEng1Score) += 1.0;
                else if (result.Outcome == MatchOutcome.Draw)
                { _seriesEng1Score += 0.5; _seriesEng2Score += 0.5; }

                _seriesPlayed++;
                UpdateSeriesScoreLabel();
            }

            // Clean up match service
            boardControl.AnimationCompleted -= MatchBoard_AnimationCompleted;
            _awaitingMatchAnimation = false;
            if (matchService != null)
            {
                matchService.OnMovePlayed -= MatchService_OnMovePlayed;
                matchService.OnClockUpdated -= MatchService_OnClockUpdated;
                matchService.OnMatchEnded -= MatchService_OnMatchEnded;
                matchService.OnStatusChanged -= MatchService_OnStatusChanged;
                matchService.OnAnnotatorEvalUpdated -= MatchService_OnAnnotatorEvalUpdated;
                matchService.Dispose();
                matchService = null;
            }

            // Continue series or re-enable controls
            if (result.Outcome != MatchOutcome.Interrupted && _seriesPlayed < _seriesTotal)
                _ = StartNextSeriesGameAsync();
            else
            {
                SetMatchControlsEnabled(false);
                _matchLiveAnchor = null;
                if (_drillWatchActive)
                {
                    _drillWatchActive = false;
                    SetDrillControlsEnabled(true);
                    if (_trainingPanel._btnDrillWatchEngines != null) { _trainingPanel._btnDrillWatchEngines.Text = "⚙ Watch engines"; _trainingPanel._btnDrillWatchEngines.Enabled = true; }
                    if (CurrentModeController is TrainingModeController) CurrentModeController = null;
                }
            }
        }

        private void UpdateSeriesScoreLabel()
        {
            if (_seriesTotal <= 1) return;
            string s1 = _seriesEng1Score % 1 == 0 ? $"{_seriesEng1Score:0}" : $"{_seriesEng1Score:0.0}";
            string s2 = _seriesEng2Score % 1 == 0 ? $"{_seriesEng2Score:0}" : $"{_seriesEng2Score:0.0}";
            lblSeriesScore.Text = $"({_seriesPlayed}/{_seriesTotal})  {s1} – {s2}";
        }

        private void AutoSaveMatchPgn()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MatchGames");
                Directory.CreateDirectory(dir);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string file = Path.Combine(dir, $"match_{stamp}.pgn");
                File.WriteAllText(file, GeneratePgn());
                analysisOutput.AppendText($"Saved: {file}\n");
            }
            catch (Exception ex)
            {
                analysisOutput.AppendText($"Auto-save failed: {ex.Message}\n");
            }
        }

        private async Task StartNextSeriesGameAsync()
        {
            // Swap colors for odd-numbered games
            bool eng1IsWhite = _seriesPlayed % 2 == 0;
            string whiteFile = eng1IsWhite ? _seriesEng1File : _seriesEng2File;
            string blackFile = eng1IsWhite ? _seriesEng2File : _seriesEng1File;
            _seriesCurrentWhiteFile = whiteFile;

            _matchWhiteFileName = whiteFile;
            _matchBlackFileName = blackFile;
            _matchWhiteName = Path.GetFileNameWithoutExtension(whiteFile);
            _matchBlackName = Path.GetFileNameWithoutExtension(blackFile);

            config.EngineProfiles.TryGetValue(whiteFile, out var whiteProfile);
            config.EngineProfiles.TryGetValue(blackFile, out var blackProfile);
            _matchWhiteElo = whiteProfile?.Elo ?? 0;
            _matchBlackElo = blackProfile?.Elo ?? 0;
            SetEngineInfoLabels(whiteProfile, blackProfile, whiteFile, blackFile);

            string enginesPath = config.GetEnginesPath();
            string whitePath = Path.Combine(enginesPath, whiteFile);
            string blackPath = Path.Combine(enginesPath, blackFile);
            if (!File.Exists(whitePath) || !File.Exists(blackPath)) { SetMatchControlsEnabled(false); return; }

            // Build time control from UI
            var tc = new EngineMatchTimeControl();
            switch (cmbTimeControlType.SelectedIndex)
            {
                case 0: tc.Type = TimeControlType.FixedDepth;          tc.Depth       = (int)numDepth.Value;       break;
                case 1: tc.Type = TimeControlType.FixedTimePerMove;    tc.MoveTimeMs  = (int)numMoveTime.Value;    break;
                case 2: tc.Type = TimeControlType.TotalPlusIncrement;
                        tc.TotalTimeMs = (int)numTotalTime.Value * 1000;
                        tc.IncrementMs = (int)numIncrement.Value * 1000;                                            break;
                case 3: tc.Type = TimeControlType.RepeatingPeriod;
                        tc.TotalTimeMs  = (int)numTotalTime.Value * 1000;
                        tc.MovesPerPeriod = (int)numIncrement.Value;                                                break;
            }

            // Random Chess960 series: a new position after each pair of games (same position,
            // colours swapped, then the next one).
            if (_series960Random && _seriesPlayed % 2 == 0)
            {
                _match960Position = Chess960Service.GetRandomPosition();
                _seriesStartFen = Chess960Service.GetStartFen(_match960Position);
            }

            string startFen = _seriesStartFen;
            boardControl.LoadFEN(startFen);
            bool bookReady = chkUseBook.Checked && !chkFromPosition.Checked && !_chess960Active &&
                             (rbBookChoose.Checked ? _matchBookOpening != null : openingBookService?.IsLoaded == true);
            bool chooseMode = bookReady && rbBookChoose.Checked && _matchBookOpening != null;
            if (bookReady) startFen = GetBookStartFen(startFen);

            CancelClassification();
            if (!chooseMode)
                moveTree.Clear(startFen);
            moveListBox.Items.Clear();
            _movePairs.Clear();
            _analysisCache.Clear();
            boardControl.ClearBookArrows();
            _bookArrowsActive = false;
            if (chooseMode)
            {
                isNavigating = true;
                try { UpdateMoveList(); }
                finally { isNavigating = false; }
            }

            string whiteName = GetEngineLabel(whiteFile, true);
            string blackName = GetEngineLabel(blackFile, true);
            string position960 = _match960Position >= 0 ? $"Chess960 position {_match960Position}\n" : "";
            string gameHeader = $"\n— Game {_seriesPlayed + 1}/{_seriesTotal}: {whiteName} (W) vs {blackName} (B) —\n{position960}\n";
            analysisOutput.AppendText(gameHeader);
            _matchTranscript.Append(gameHeader);

            matchService?.Dispose();
            matchService = new EngineMatchService(config);
            _previousMatchEval = null;
            matchService.OnMovePlayed          += MatchService_OnMovePlayed;
            matchService.OnClockUpdated        += MatchService_OnClockUpdated;
            matchService.OnMatchEnded          += MatchService_OnMatchEnded;
            matchService.OnStatusChanged       += MatchService_OnStatusChanged;
            matchService.OnAnnotatorEvalUpdated += MatchService_OnAnnotatorEvalUpdated;
            matchService.WaitForAnimation      = config.ShowAnimations;
            matchService.AnnotatorEngine       = engineService;
            matchService.AnnotatorDepth        = config.EngineDepth;
            matchService.AdjudicationEnabled   = chkAdjudicate.Checked;
            boardControl.AnimationCompleted    += MatchBoard_AnimationCompleted;

            if (tc.Type == TimeControlType.TotalPlusIncrement || tc.Type == TimeControlType.RepeatingPeriod)
                UpdateClockDisplay(tc.TotalTimeMs, tc.TotalTimeMs, true);
            else
            { lblWhiteClock.Text = "W: --:--"; lblBlackClock.Text = "B: --:--"; }

            clockTimer.Start();
            _matchLiveAnchor = moveTree.CurrentNode;
            _matchLiveEval = null;
            await matchService.StartMatchAsync(whitePath, blackPath, _matchWhiteName, _matchBlackName, tc, startFen, chess960: _chess960Active);
        }

        private string GetBookStartFen(string startFen)
        {
            // Choose mode: replay ECO opening moves, populate move tree from move 1
            if (rbBookChoose.Checked && _matchBookOpening != null)
                return PopulateOpeningMovesToTree(_matchBookOpening.Moves);

            // Random mode: 2 Polyglot plies
            const int BookPlies = 2;
            var board = ChessBoard.FromFEN(startFen);
            string castling = "KQkq";
            string ep = "-";
            bool whiteToMove = true;
            string fenRnd = startFen;
            for (int i = 0; i < BookPlies; i++)
            {
                var move = openingBookService!.GetBestBookMove(fenRnd);
                if (move == null) break;
                ChessRulesService.ApplyUciMove(board, move.UciMove, ref castling, ref ep);
                whiteToMove = !whiteToMove;
                fenRnd = $"{board.ToFEN()} {(whiteToMove ? "w" : "b")} {castling} {ep} 0 1";
            }
            boardControl.LoadFEN(fenRnd);
            return fenRnd;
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

        private void MatchService_OnStatusChanged(string status)
        {
            if (InvokeRequired)
            {
                Invoke(() => MatchService_OnStatusChanged(status));
                return;
            }

            lblStatus.Text = status;
        }

        private void MatchService_OnAnnotatorEvalUpdated(string eval)
        {
            if (InvokeRequired)
            {
                Invoke(() => MatchService_OnAnnotatorEvalUpdated(eval));
                return;
            }

            // The annotator always evaluates the live position. While the viewer browses an
            // earlier move or their own variation, the bar shows that position instead (from
            // its analysis); the live eval is kept and shown again on returning to live.
            _matchLiveEval = eval;
            if (moveTree.CurrentNode == _matchLiveAnchor)
                UpdateEvalBar(eval);
        }

        private void ClockTimer_Tick(object? sender, EventArgs e)
        {
            if (matchService?.IsRunning != true) return;

            UpdateClockDisplay(
                matchService.WhiteRemainingMs,
                matchService.BlackRemainingMs,
                matchService.WhiteToMove);
        }

        private void UpdateClockDisplay(long whiteMs, long blackMs, bool whiteToMove)
        {
            lblWhiteClock.Text = $"W: {FormatClock(whiteMs)}";
            lblBlackClock.Text = $"B: {FormatClock(blackMs)}";

            // Highlight active side using theme colors
            if (matchRunning)
            {
                var scheme = ThemeService.GetColorScheme(config?.Theme ?? "Dark");
                lblWhiteClock.BackColor = whiteToMove ? scheme.ClockActiveBackColor : scheme.ClockBackColor;
                lblBlackClock.BackColor = !whiteToMove ? scheme.ClockActiveBackColor : scheme.ClockBackColor;
            }
        }

        private static string FormatClock(long ms)
        {
            if (ms <= 0) return "0:00.0";
            int totalSeconds = (int)(ms / 1000);
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            int tenths = (int)((ms % 1000) / 100);
            return $"{minutes}:{seconds:D2}.{tenths}";
        }

        private void SetClassifyControlsEnabled(bool classifying)
        {
            btnNewGame.Enabled        = !classifying;
            btnLoadFen.Enabled        = !classifying;
            btnEditPosition.Enabled   = !classifying;
            btnImportPgn.Enabled      = !classifying;
            btnExportPgn.Enabled      = !classifying;
            btnSaveToLibrary.Enabled  = !classifying;
            btnOpenLibrary.Enabled    = !classifying;
            btnOpenings.Enabled       = !classifying;
            btnSettings.Enabled       = !classifying;
            btnTraining.Enabled       = !classifying;
            btnTournament.Enabled     = !classifying;
            btnPlayBot.Enabled        = !classifying;
            btnStartMatch.Enabled     = !classifying;
        }

        private void SetBotControlsEnabled(bool active)
        {
            btnNewGame.Enabled        = !active;
            btnLoadFen.Enabled        = !active;
            btnEditPosition.Enabled   = !active;
            btnImportPgn.Enabled      = !active;
            btnExportPgn.Enabled      = !active;
            btnSaveToLibrary.Enabled  = !active;
            btnOpenLibrary.Enabled    = !active;
            btnOpenings.Enabled       = !active;
            btnClassifyMoves.Enabled  = !active;
            btnSettings.Enabled       = !active;
            btnTraining.Enabled       = !active;
            btnTournament.Enabled     = !active;
            btnStartMatch.Enabled     = !active;
            btnChess960.Enabled       = !active;
            // Takebacks disabled during challenge mode; always re-enabled when bot stops.
            btnTakeBack.Enabled       = !active || _botSettings?.ChallengeMode != true;
        }

        /// <summary>Thin IModeController wrapper around StopMatch — see Modes/IModeController.cs.</summary>
        private sealed class MatchModeController : Modes.IModeController
        {
            private readonly AnalysisBoardForm _form;
            public MatchModeController(AnalysisBoardForm form) => _form = form;
            public void ExitMode() => _form.matchService?.StopMatch();
        }

        private void SetMatchControlsEnabled(bool running)
        {
            matchRunning = running;
            if (running) CurrentModeController = new MatchModeController(this);
            else if (CurrentModeController is MatchModeController) CurrentModeController = null;

            // Disable/enable game controls
            btnNewGame.Enabled        = !running;
            btnTakeBack.Enabled       = true; // match: variation moves only (BtnTakeBack_Click)
            btnLoadFen.Enabled        = !running;
            btnEditPosition.Enabled   = !running;
            btnPlayBot.Enabled        = !running;
            btnImportPgn.Enabled      = !running;
            btnExportPgn.Enabled      = !running;
            btnSaveToLibrary.Enabled  = !running;
            btnOpenLibrary.Enabled    = !running;
            btnOpenings.Enabled       = !running;
            btnClassifyMoves.Enabled  = !running;
            btnSettings.Enabled       = !running;
            btnTraining.Enabled       = !running;
            btnTournament.Enabled     = !running;
            btnChess960.Enabled       = !running;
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
