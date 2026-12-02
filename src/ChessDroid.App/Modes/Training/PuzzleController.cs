using System.Globalization;
using ChessDroid.Controls;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>What Training's Puzzles need from the window that shows them.</summary>
    internal interface IPuzzleHost
    {
        AppConfig? Config { get; }
        ChessBoardControl Board { get; }
        TrainingPanel Panel { get; }
        /// <summary>Training is open on Puzzles (a delayed step of a puzzle that was left does nothing).</summary>
        bool PuzzlesShown { get; }

        void SetStatus(string text);
        /// <summary>The board is being moved by code (the puzzle's own moves), not by the player.</summary>
        void SetNavigating(bool on);
        void PlayMoveSound(bool isCapture, string san);
        string ToSan(string uciMove, string fenBefore);
        /// <summary>Runs <paramref name="action"/> on the window's thread after <paramref name="delayMs"/> (not once it closed).</summary>
        void After(int delayMs, Action action);
        /// <summary>Queues <paramref name="action"/> on the window's thread.</summary>
        void Post(Action action);
        /// <summary>A puzzle round starts: remember the board, lock Training's mode buttons.</summary>
        void BeginRound();
        /// <summary>The round is over: the board as it was before it.</summary>
        void RestoreBoard();
        /// <summary>As <see cref="RestoreBoard"/>, keeping the mode-controller record (Rush and Gauntlet ends).</summary>
        void RestoreBoardKeepMode();
        /// <summary>Highlights the square the hint's move starts from, with <paramref name="button"/> off until it fades.</summary>
        void ShowHint(string uci, Button? button, Action? onExpire);
        void Highlight(Button? button, bool active);
    }

    /// <summary>
    /// Training's Puzzles: Training (endless, with streaks), Rush (against the clock),
    /// Gauntlet (until the first mistake) and the Daily puzzle. Owns the puzzle queue, the
    /// current puzzle and the player's progress through it, the counters and personal
    /// bests, and the puzzle settings (sub-mode, theme/opening/rating filters, rush length).
    /// Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class PuzzleController
    {
        private readonly IPuzzleHost _host;

        public PuzzleController(IPuzzleHost host) => _host = host;

        private TrainingPanel P => _host.Panel;
        private ChessBoardControl Board => _host.Board;

        internal static readonly (string Label, string? Theme)[] ThemeOptions =
        {
            ("Any",                  null),
            ("Mate in 1",            "mateIn1"),
            ("Mate in 2",            "mateIn2"),
            ("Mate in 3",            "mateIn3"),
            ("Fork",                 "fork"),
            ("Pin",                  "pin"),
            ("Skewer",               "skewer"),
            ("Sacrifice",            "sacrifice"),
            ("Discovered Attack",    "discoveredAttack"),
            ("Back Rank Mate",       "backRankMate"),
            ("Endgame",              "endgame"),
        };

        internal static readonly (string Label, string? Opening)[] OpeningOptions =
        {
            ("Any Opening",             null),
            ("Sicilian Defense",        "Sicilian_Defense"),
            ("French Defense",          "French_Defense"),
            ("Ruy Lopez",               "Ruy_Lopez"),
            ("Italian Game",            "Italian_Game"),
            ("Caro-Kann Defense",       "Caro-Kann_Defense"),
            ("King's Indian Defense",   "Kings_Indian_Defense"),
            ("Queen's Gambit",          "Queens_Gambit"),
            ("English Opening",         "English_Opening"),
            ("Nimzo-Indian Defense",    "Nimzo-Indian_Defense"),
            ("Slav Defense",            "Slav_Defense"),
            ("Dutch Defense",           "Dutch_Defense"),
            ("King's Gambit",           "Kings_Gambit"),
            ("Scandinavian Defense",    "Scandinavian_Defense"),
            ("Grunfeld Defense",        "Grunfeld_Defense"),
            ("Scotch Game",             "Scotch_Game"),
            ("Pirc Defense",            "Pirc_Defense"),
            ("Modern Defense",          "Modern_Defense"),
            ("Benoni Defense",          "Benoni_Defense"),
            ("Four Knights Game",       "Four_Knights_Game"),
            ("Petrov's Defense",        "Petrovs_Defense"),
            ("Indian Defense",          "Indian_Defense"),
        };

        // Puzzle Training state
        /// <summary>A puzzle round is on (a puzzle is being played or the next one is coming).</summary>
        public bool Active { get; private set; }
        /// <summary>The player can't move now (the puzzle's own move is playing, or a wrong move is showing).</summary>
        public bool Locked { get; private set; }
        /// <summary>The puzzle on the board (kept after the Daily puzzle is solved, for Analyze).</summary>
        public LichessPuzzle? Current { get; private set; }
        /// <summary>Index into Current.Moves of the move the player must play next.</summary>
        public int MoveIndex { get; private set; }
        private readonly List<LichessPuzzle> _queue = new();
        private int    _clean;      // solved with zero wrong moves and zero hints
        private int    _struggled;  // solved but used hints or wrong moves
        private int    _attempted;
        private bool   _wrongThisPuzzle;   // any wrong move or hint used this puzzle
        private DateTime _startTime; // when player first got control (after trigger)
        private string?  _folder;
        /// <summary>The theme filter (Lichess theme name), from the panel's Theme box.</summary>
        public string? ThemeFilter { get; set; }

        /// <summary>"training" | "rush" | "gauntlet" | "daily"</summary>
        public string SubMode { get; private set; } = "training";
        /// <summary>The opening filter (Lichess opening tag), from the panel's Opening box.</summary>
        public string? OpeningFilter { get; set; }
        private int     _ratingMin;
        private int     _ratingMax = int.MaxValue;
        private int     _rushDurationSeconds = 180;
        private System.Windows.Forms.Timer? _rushTimer;
        private int     _rushSecondsRemaining;
        private int     _gauntletStreak;
        private int     _gauntletBestStreak;
        private int     _streak;
        private int     _streakBest;
        private int     _hintsUsed;

        private bool RoundActive => _host.PuzzlesShown && Active;

        /// <summary>Training opened: puzzles come from <paramref name="folder"/>; Puzzles is offered only when it has some.</summary>
        public void UseFolder(string folder)
        {
            _folder = folder;
            if (P._btnPuzzleMode != null)
                P._btnPuzzleMode.Visible = LichessPuzzleService.HasPuzzles(_folder);
        }

        /// <summary>Start pressed in Puzzles: the selected sub-mode's round.</summary>
        public void Start()
        {
            if (SubMode == "rush")     { _ = RushStart();     return; }
            if (SubMode == "gauntlet") { _ = GauntletStart(); return; }
            if (SubMode == "daily")    { DailyStart();    return; }
            _ = TrainingStart();
        }

        /// <summary>
        /// The round is stopped (Training closed, or back to its start screen): no puzzle
        /// is playing and the puzzle screen is hidden.
        /// </summary>
        public void Halt(bool hideFinishedButtons)
        {
            _rushTimer?.Stop();
            Active = false;
            Locked = false;
            if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = false;
            if (hideFinishedButtons)
            {
                if (P._btnPuzzleNext    != null) P._btnPuzzleNext.Visible    = false;
                if (P._btnPuzzleAnalyze != null) P._btnPuzzleAnalyze.Visible = false;
            }
            if (P._pnlPuzzleGame != null) P._pnlPuzzleGame.Visible = false;
        }

        /// <summary>A Training (not Daily) session with solved puzzles is on screen: stopping it shows its results.</summary>
        public bool HasTrainingResults => P._pnlPuzzleGame?.Visible == true
            && SubMode == "training"
            && (_clean + _struggled) > 0
            && SubMode != "daily";

        public void ShowTrainingResults()
        {
            Active = false;
            Locked = false;
            Board.ClearTrainingHighlight();
            Board.ClearSelection();
            if (P._btnPuzzleNext    != null) P._btnPuzzleNext.Visible    = false;
            if (P._btnPuzzleAnalyze != null) P._btnPuzzleAnalyze.Visible = false;

            int total = _clean + _struggled;
            int acc   = total > 0 ? _clean * 100 / total : 0;

            var config = _host.Config;
            if (config != null && total > 0)
            {
                config.PuzzleTrainingTotalAttempted += total;
                config.PuzzleTrainingTotalClean     += _clean;
                config.Save();
            }

            if (P._lblTrainingFinalScore != null)
                P._lblTrainingFinalScore.Text = $"Solved: {total}   ·   {acc}% clean   ·   {_clean} perfect";
            if (P._lblTrainingPB != null)
                P._lblTrainingPB.Text = _streakBest > 0 ? $"Best streak: {_streakBest}" : "";
            if (P._lblOpMissedMoves != null) P._lblOpMissedMoves.Visible = false;

            _host.RestoreBoard();

            P._pnlPuzzleGame!.Visible     = false;
            P._pnlTrainingResult!.Visible = true;
        }

        // ── Settings ───────────────────────────────────────────────────────

        public void SetSubMode(string subMode) // "training" | "rush" | "gauntlet" | "daily"
        {
            SubMode = subMode;
            var config = _host.Config;
            bool isTraining = subMode == "training";
            bool isDaily    = subMode == "daily";
            // Training, Rush and Gauntlet all draw from the theme and opening filters, so all
            // three show them (Rush and Gauntlet used to hide them while still applying them).
            if (P._pnlThemeFilterRow    != null) P._pnlThemeFilterRow.Visible    = !isDaily;
            if (P._pnlOpeningFilterRow  != null) P._pnlOpeningFilterRow.Visible  = !isDaily;
            if (P._pnlPuzzleAutoNextRow != null) P._pnlPuzzleAutoNextRow.Visible = isTraining;
            if (P._pnlRushTimeRow       != null) P._pnlRushTimeRow.Visible       = subMode == "rush";
            if (P._lblGauntletDesc      != null) P._lblGauntletDesc.Visible      = subMode == "gauntlet";
            if (P._pnlRatingRow         != null) P._pnlRatingRow.Visible         = !isDaily;
            _host.Highlight(P._btnPuzzleSubTraining, isTraining);
            _host.Highlight(P._btnPuzzleSubRush,     subMode == "rush");
            _host.Highlight(P._btnPuzzleSubGauntlet, subMode == "gauntlet");
            _host.Highlight(P._btnPuzzleSubDaily,    isDaily);
            if (P._lnkResetPuzzleBests != null)
            {
                // Each sub-mode resets its own bests; a daily streak counts days, not a best.
                P._lnkResetPuzzleBests.Visible = !isDaily;
                P._lnkResetPuzzleBests.Text = subMode switch
                {
                    "rush" => "Reset Rush bests", "gauntlet" => "Reset Gauntlet bests", _ => "Reset Training bests",
                };
            }
            if (P._pnlPuzzleSettings != null)
                P._pnlPuzzleSettings.Height = subMode == "rush" ? 246 : subMode == "gauntlet" ? 236 : isDaily ? 92 : 242;
            if (P._lblPuzzleSettingsPB != null)
            {
                if (isDaily)
                {
                    string today  = DateTime.Today.ToString("MMM d", CultureInfo.InvariantCulture);
                    int streak    = config?.DailyPuzzleStreak ?? 0;
                    string pb     = config?.DailyPuzzleBestStreak > 1 ? $"  ·  Best: {config.DailyPuzzleBestStreak}" : "";
                    string solved = config?.DailyPuzzleLastSolvedDate == DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ? "  ·  Solved ✓" : "";
                    P._lblPuzzleSettingsPB.Text = $"{today}  ·  Streak: {streak}{pb}{solved}";
                }
                else
                {
                    P._lblPuzzleSettingsPB.Text = subMode switch
                    {
                        "rush"     => config?.PuzzleRushBest > 0           ? $"Best: {config.PuzzleRushBest} puzzles" : "",
                        "gauntlet" => config?.GauntletBestStreak > 0       ? $"Best streak: {config.GauntletBestStreak}" : "",
                        _          => config?.PuzzleTrainingBestStreak > 0 ? $"Best streak: {config.PuzzleTrainingBestStreak}" : "",
                    };
                }
            }
        }

        public void SelectRushTime(int minutes)
        {
            _rushDurationSeconds = minutes * 60;
            _host.Highlight(P._rushTimeBtn1, minutes == 1);
            _host.Highlight(P._rushTimeBtn2, minutes == 2);
            _host.Highlight(P._rushTimeBtn3, minutes == 3);
            _host.Highlight(P._rushTimeBtn4, minutes == 4);
            _host.Highlight(P._rushTimeBtn5, minutes == 5);
        }

        public void SelectRating(int min, int max)
        {
            _ratingMin = min;
            _ratingMax = max;
            _host.Highlight(P._ratingBtnAny,    min == 0 && max == int.MaxValue);
            _host.Highlight(P._ratingBtnBeg,    min == 0 && max == 1199);
            _host.Highlight(P._ratingBtnInt,    min == 1400 && max == 1799);
            _host.Highlight(P._ratingBtnAdv,    min == 1800 && max == 2199);
            _host.Highlight(P._ratingBtnMaster, min == 2200 && max == int.MaxValue);
            if (P._lblRatingRange != null)
                P._lblRatingRange.Text = (min == 0 && max == int.MaxValue) ? "" :
                                       max == int.MaxValue                ? $"≥ {min}" :
                                       min == 0                           ? $"< {max + 1}" :
                                                                            $"{min} – {max + 1}";
        }

        /// <summary>The theme changed: the sub-mode, rush-length and rating buttons are highlighted again.</summary>
        public void RefreshHighlights()
        {
            SetSubMode(SubMode);
            int rushMins = _rushDurationSeconds / 60;
            SelectRushTime(rushMins > 0 ? rushMins : 3);
            SelectRating(_ratingMin, _ratingMax);
        }

        /// <summary>
        /// The panel's "Reset … bests": the selected sub-mode's saved bests and this session's
        /// best for it. The other sub-modes keep theirs (it used to reset all three, and
        /// Board Vision's best streak with them).
        /// </summary>
        public void ResetBests()
        {
            var config = _host.Config;
            if (config == null) return;
            switch (SubMode)
            {
                case "rush":
                    config.PuzzleRushBest = 0;
                    config.PuzzleRushBestByMinutes.Clear();
                    break;
                case "gauntlet":
                    config.GauntletBestStreak     = 0;
                    config.GauntletBestStreakDate = "";
                    config.GauntletRecentScores.Clear();
                    _gauntletBestStreak = 0;
                    break;
                case "training":
                    config.PuzzleTrainingBestStreak     = 0;
                    config.PuzzleTrainingBestStreakDate = "";
                    config.PuzzleTrainingTotalAttempted = 0;
                    config.PuzzleTrainingTotalClean     = 0;
                    _streakBest = 0;
                    break;
                default:
                    return;
            }
            config.Save();
            UpdateStats();
            SetSubMode(SubMode);
        }

        // ── Rounds ─────────────────────────────────────────────────────────

        private void ResetCounters()
        {
            _clean     = 0;
            _struggled = 0;
            _attempted = 0;
            _hintsUsed  = 0;
            _queue.Clear();
        }

        private async Task TrainingStart()
        {
            if (string.IsNullOrEmpty(_folder)) return;
            ResetCounters();
            _streak    = 0;
            _streakBest = _host.Config?.PuzzleTrainingBestStreak ?? 0;
            var batch = await Task.Run(() => LichessPuzzleService.GetRandomBatch(
                _folder, 200, ThemeFilter, _ratingMin, _ratingMax, OpeningFilter));
            _queue.AddRange(batch);

            _host.BeginRound();

            P._pnlTrainingStart!.Visible  = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlPuzzleGame!.Visible     = true;

            await LoadNext();
        }

        private void DailyStart()
        {
            if (string.IsNullOrEmpty(_folder)) return;
            var daily = LichessPuzzleService.GetDailyPuzzle(_folder);
            if (daily == null) { _host.SetStatus("No puzzles found."); return; }

            ResetCounters();
            _streak    = 0;
            _streakBest = 0;
            _queue.Add(daily);

            _host.BeginRound();

            P._pnlTrainingStart!.Visible  = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlPuzzleGame!.Visible     = true;

            _ = LoadNext();
        }

        private void DailyCompleted()
        {
            var config = _host.Config;
            string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (config != null && config.DailyPuzzleLastSolvedDate != today)
            {
                // Update streak
                bool consecutive = config.DailyPuzzleLastSolvedDate ==
                                   DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                config.DailyPuzzleStreak = consecutive ? config.DailyPuzzleStreak + 1 : 1;
                if (config.DailyPuzzleStreak > config.DailyPuzzleBestStreak)
                    config.DailyPuzzleBestStreak = config.DailyPuzzleStreak;
                config.DailyPuzzleLastSolvedDate = today;
                config.Save();
            }

            bool clean = _struggled == 0 && _hintsUsed == 0;
            if (clean && config != null) { config.DailyPuzzleCleanSolves++; config.Save(); }
            string streakStr = (config?.DailyPuzzleStreak ?? 0) > 0
                ? $"  ·  Streak: {config!.DailyPuzzleStreak}" : "";
            string result = clean ? $"Solved clean!{streakStr}" : $"Solved{streakStr}";
            SetText(P._lblPuzzleFeedback, result);

            if (P._btnPuzzleAnalyze != null) P._btnPuzzleAnalyze.Visible = true;
            if (P._btnPuzzleNext    != null) P._btnPuzzleNext.Visible    = false;
            if (P._btnPuzzleSkip    != null) P._btnPuzzleSkip.Visible    = false;
            Locked = true;
        }

        /// <summary>The next puzzle (Next button, or after a solve or skip).</summary>
        public async Task LoadNext()
        {
            if (P._btnPuzzleNext    != null) P._btnPuzzleNext.Visible    = false;
            if (P._btnPuzzleAnalyze != null) P._btnPuzzleAnalyze.Visible = false;
            if (P._btnPuzzleSkip    != null) P._btnPuzzleSkip.Visible    = SubMode == "training";
            Board.ClearTrainingHighlight();
            Board.ClearSelection();
            Locked      = false;
            _wrongThisPuzzle   = false;

            // The daily puzzle is done: keep it as the current puzzle so "Analyze" can load it.
            // (It used to be cleared first, so Analyze found no puzzle and did nothing.)
            if (_queue.Count == 0 && SubMode == "daily") { DailyCompleted(); return; }

            Current     = null;

            if (_queue.Count == 0)
            {

                // GetRandomBatch reads from one randomly chosen file/offset, so a narrow
                // combination of theme + rating + opening filters can legitimately come
                // back empty on a given attempt. Retry with fresh randomness a few times
                // before giving up, instead of indexing into an empty queue below.
                const int maxAttempts = 5;
                string puzzlesFolder = _folder!;
                string? themeFilter = ThemeFilter, openingFilter = OpeningFilter;
                int ratingMin = _ratingMin, ratingMax = _ratingMax;
                for (int attempt = 0; attempt < maxAttempts && _queue.Count == 0; attempt++)
                {
                    var batch = await Task.Run(() => LichessPuzzleService.GetRandomBatch(
                        puzzlesFolder, 200, themeFilter, ratingMin, ratingMax, openingFilter));
                    _queue.AddRange(batch);
                }

                if (_queue.Count == 0)
                {
                    SetText(P._lblPuzzleFeedback, "No puzzles match these filters — try widening theme/rating/opening.");
                    if (P._btnPuzzleNext != null) P._btnPuzzleNext.Visible = false;
                    if (P._btnPuzzleSkip != null) P._btnPuzzleSkip.Visible = false;
                    Active = false;
                    return;
                }
            }

            Current = _queue[0];
            _queue.RemoveAt(0);
            MoveIndex  = 1;
            _attempted++;
            Active     = true;

            SetText(P._lblPuzzleFeedback, "");
            if (P._lblPuzzleThemes  != null) P._lblPuzzleThemes.Text =
                ThemeFilter != null ? $"▸ {P._cmbPuzzleTheme?.Text}" : "";
            if (P._lblPuzzleRating  != null) P._lblPuzzleRating.Text =
                $"Puzzle #{_attempted}  ·  Rating {Current.Rating}";
            if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = false;  // enabled after trigger plays
            UpdateStats();

            // Determine player side from FEN side-to-move (player is opposite of trigger mover)
            bool fenWhiteToMove = Current.Fen.Contains(" w ");
            _host.SetNavigating(true);
            Board.LoadFEN(Current.Fen);
            Board.IsFlipped = fenWhiteToMove; // fenWhiteToMove=true → opponent is white → player is black → flip
            _host.SetNavigating(false);

            // Short pause then play trigger move
            Locked = true;
            _host.After(500, PlayTrigger);
        }

        private void PlayTrigger()
        {
            if (Current == null) return;
            string trigger = Current.Moves[0];
            string preFen  = Board.GetFEN();

            _host.SetNavigating(true);
            Board.MakeMove(trigger);
            _host.SetNavigating(false);

            string san = _host.ToSan(trigger, preFen);
            _host.PlayMoveSound(san.Contains('x'), san);
            var config = _host.Config;
            if (config?.ShowAnimations == true)
                Board.StartAnimation(trigger);

            int delay = config?.ShowAnimations == true ? (config.AnimationDurationMs + 100) : 150;
            _host.After(delay, () =>
            {
                _startTime = DateTime.Now;
                Locked    = false;
                if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = true;
            });
        }

        public void Hint()
        {
            if (!Active || Locked || Current == null) return;
            if (MoveIndex >= Current.Moves.Length) return;
            _hintsUsed++;
            _wrongThisPuzzle = true;
            _streak    = 0;
            UpdateStats();
            string uci = Current.Moves[MoveIndex];
            _host.ShowHint(uci, P._btnPuzzleHint, () =>
            {
                if (Active && !Locked && P._btnPuzzleHint != null)
                    P._btnPuzzleHint.Enabled = true;
            });
        }

        /// <summary>The player's move went onto the board: right (next step) or wrong (shown, then taken back).</summary>
        public void ValidateMove(string uciMove)
        {
            if (Current == null || MoveIndex >= Current.Moves.Length) return;
            string expected = Current.Moves[MoveIndex];
            var config = _host.Config;

            if (uciMove == expected)
            {
                MoveIndex++;
                if (MoveIndex >= Current.Moves.Length)
                {
                    // Puzzle solved
                    if (_wrongThisPuzzle) { _struggled++; _streak = 0; }
                    else
                    {
                        _clean++;
                        if (SubMode == "training")
                        {
                            _streak++;
                            if (_streak > _streakBest)
                            {
                                _streakBest = _streak;
                                if (config != null)
                                {
                                    config.PuzzleTrainingBestStreak     = _streakBest;
                                    config.PuzzleTrainingBestStreakDate = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                                    config.Save();
                                }
                            }
                        }
                    }
                    if (SubMode == "gauntlet") _gauntletStreak++;
                    Locked = true;
                    if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = false;
                    double elapsed = (DateTime.Now - _startTime).TotalSeconds;
                    string timeStr = SubMode == "gauntlet" ? "" : elapsed < 60
                        ? $"  {elapsed:F1}s"
                        : $"  {(int)(elapsed/60)}m {(int)(elapsed%60)}s";
                    SetText(P._lblPuzzleFeedback, $"✓ Correct!{timeStr}");
                    RevealThemes();
                    UpdateStats();
                    int solveDelay = SubMode == "gauntlet" ? 700 : 1400;
                    bool manualNext = SubMode == "training" && P._chkPuzzleAutoNext?.Checked == false;
                    if (manualNext)
                        _host.Post(() =>
                        {
                            if (P._btnPuzzleNext    != null) P._btnPuzzleNext.Visible    = true;
                            if (P._btnPuzzleAnalyze != null) P._btnPuzzleAnalyze.Visible = true;
                            if (P._btnPuzzleSkip    != null) P._btnPuzzleSkip.Visible    = false;
                        });
                    else
                        _host.After(solveDelay, () => _ = LoadNext());
                }
                else
                {
                    // Correct move, opponent responds
                    Locked = true;
                    SetText(P._lblPuzzleFeedback, "");
                    _host.After(400, PlayOpponentResponse);
                }
            }
            else
            {
                _wrongThisPuzzle = true;
                Locked    = true;
                int toRow = 7 - (uciMove[3] - '1');
                int toCol = uciMove[2] - 'a';
                Board.SetTrainingHighlight(toRow, toCol, TrainingColors.Error);
                SetText(P._lblPuzzleFeedback, "✗ Wrong");

                if (SubMode == "gauntlet")
                {
                    // Restore correct position, then end after brief flash
                    _host.SetNavigating(true);
                    Board.LoadFEN(Current.Fen);
                    for (int i = 0; i < MoveIndex; i++)
                        Board.MakeMove(Current.Moves[i]);
                    _host.SetNavigating(false);
                    _host.After(900, GauntletEnd);
                    return;
                }

                // Training / Rush: restore position and let player retry
                _host.SetNavigating(true);
                Board.LoadFEN(Current.Fen);
                for (int i = 0; i < MoveIndex; i++)
                    Board.MakeMove(Current.Moves[i]);
                _host.SetNavigating(false);

                _host.After(800, () =>
                {
                    if (!RoundActive) return;
                    Board.ClearTrainingHighlight();
                    SetText(P._lblPuzzleFeedback, "");
                    Locked = false;
                    if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = true;
                });
            }
        }

        /// <summary>The player is about to play <paramref name="uciMove"/>, which isn't the puzzle's answer.</summary>
        public bool IsWrongMove(string uciMove)
            => Active && !Locked && Current != null
               && MoveIndex < Current.Moves.Length
               && uciMove != Current.Moves[MoveIndex];

        // Called from BoardControl_MoveAttempted when a puzzle move is vetoed before it ever
        // reaches the board — nothing to revert, only the wrong-move bookkeeping/feedback.
        public void RejectMove(int toRow, int toCol)
        {
            _wrongThisPuzzle = true;
            Locked    = true;
            Board.SetTrainingHighlight(toRow, toCol, TrainingColors.Error);
            SetText(P._lblPuzzleFeedback, "✗ Wrong");

            if (SubMode == "gauntlet")
            {
                _host.After(900, GauntletEnd);
                return;
            }

            // Training / Rush: let the player retry after a brief flash.
            _host.After(800, () =>
            {
                if (!RoundActive) return;
                Board.ClearTrainingHighlight();
                SetText(P._lblPuzzleFeedback, "");
                Locked = false;
                if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = true;
            });
        }

        private void PlayOpponentResponse()
        {
            if (!RoundActive) return;
            if (Current == null || MoveIndex >= Current.Moves.Length) return;
            string response = Current.Moves[MoveIndex];
            string preFen   = Board.GetFEN();

            _host.SetNavigating(true);
            Board.MakeMove(response);
            _host.SetNavigating(false);

            string san = _host.ToSan(response, preFen);
            _host.PlayMoveSound(san.Contains('x'), san);
            var config = _host.Config;
            if (config?.ShowAnimations == true)
                Board.StartAnimation(response);

            MoveIndex++;
            int delay = config?.ShowAnimations == true ? (config.AnimationDurationMs + 100) : 150;
            _host.After(delay, () =>
            {
                if (!RoundActive) return;
                Locked = false;
                if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = true;
            });
        }

        public void Skip()
        {
            if (!Active) return;
            _attempted = Math.Max(0, _attempted - 1); // don't count skips
            Locked = true;
            if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = false;
            RevealThemes();
            SetText(P._lblPuzzleFeedback, "");
            bool manualNext = SubMode == "training" && P._chkPuzzleAutoNext?.Checked == false;
            if (manualNext)
            {
                if (P._btnPuzzleNext    != null) P._btnPuzzleNext.Visible    = true;
                if (P._btnPuzzleAnalyze != null) P._btnPuzzleAnalyze.Visible = true;
                if (P._btnPuzzleSkip    != null) P._btnPuzzleSkip.Visible    = false;
            }
            else
                _host.After(900, () => _ = LoadNext());
        }

        private void RevealThemes()
        {
            if (P._lblPuzzleThemes == null || Current == null) return;
            string themes  = string.Join(" · ", Current.Themes.Take(5));
            string opening = Current.OpeningTags.Replace('_', ' ').Trim();
            P._lblPuzzleThemes.Text = string.IsNullOrEmpty(opening)
                ? themes
                : $"{themes}\n{opening}";
        }

        public void UpdateStats()
        {
            if (P._lblPuzzleStats == null) return;
            string s;
            if (SubMode == "gauntlet")
            {
                s = $"Streak: {_gauntletStreak}   Best: {_gauntletBestStreak}";
            }
            else if (SubMode == "rush")
            {
                int pb = _host.Config?.PuzzleRushBest ?? 0;
                string pbStr = pb > 0 ? $"   ·   PB: {pb}" : "";
                s = $"Solved: {_clean + _struggled}   ~ Helped: {_struggled}{pbStr}";
            }
            else
            {
                int total = _clean + _struggled;
                string accStr = total > 0 ? $"   ·   {_clean * 100 / total}% clean" : "";
                string streakStr = _streak > 0 ? $"   ·   Streak {_streak}" : "";
                string pbStr = _streakBest > 1 ? $" (best {_streakBest})" : "";
                s = $"✓ {_clean}   ~ {_struggled}{accStr}{streakStr}{pbStr}";
            }
            P._lblPuzzleStats.Text = s;
        }

        // ── Puzzle Rush ────────────────────────────────────────────────────────

        private async Task RushStart()
        {
            if (string.IsNullOrEmpty(_folder)) return;
            ResetCounters();
            var batch = await Task.Run(() => LichessPuzzleService.GetRandomBatch(
                _folder, 300, ThemeFilter, _ratingMin, _ratingMax, OpeningFilter));
            _queue.AddRange(batch);

            _host.BeginRound();

            P._pnlTrainingStart!.Visible  = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlPuzzleGame!.Visible     = true;

            // Show rush timer, hide skip (rushing = no time to skip)
            if (P._lblRushTimer    != null) P._lblRushTimer.Visible    = true;
            if (P._btnPuzzleSkip   != null) P._btnPuzzleSkip.Visible   = false;
            if (P._btnPuzzleHint   != null) P._btnPuzzleHint.Visible   = true;

            _rushSecondsRemaining = _rushDurationSeconds;
            UpdateRushDisplay();

            _rushTimer?.Dispose();
            _rushTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _rushTimer.Tick += RushTick;
            _rushTimer.Start();

            await LoadNext();
        }

        private void RushTick(object? sender, EventArgs e)
        {
            _rushSecondsRemaining--;
            UpdateRushDisplay();
            if (_rushSecondsRemaining <= 0)
            {
                _rushTimer?.Stop();
                Locked = true;
                if (P._btnPuzzleHint != null) P._btnPuzzleHint.Enabled = false;
                _host.After(300, RushEnd);
            }
        }

        private void UpdateRushDisplay()
        {
            if (P._lblRushTimer == null) return;
            int m = _rushSecondsRemaining / 60;
            int s = _rushSecondsRemaining % 60;
            P._lblRushTimer.Text = $"{m}:{s:D2}";
            P._lblRushTimer.ForeColor = _rushSecondsRemaining <= 10
                ? Color.FromArgb(220, 80, 80)
                : ThemeService.GetColorScheme(_host.Config?.Theme ?? "Dark").TextColor;
        }

        private void RushEnd()
        {
            Active = false;
            _rushTimer?.Stop();
            Board.ClearTrainingHighlight();
            Board.ClearSelection();
            if (P._lblRushTimer  != null) P._lblRushTimer.Visible  = false;
            if (P._btnPuzzleSkip != null) P._btnPuzzleSkip.Visible = true;

            var config = _host.Config;
            int solved = _clean + _struggled;
            if (P._lblTrainingFinalScore != null)
                P._lblTrainingFinalScore.Text = $"Puzzles solved: {solved}  ({_clean} clean)";
            if (P._lblTrainingPB != null)
            {
                int durationMin = _rushDurationSeconds / 60;
                int prevBest = 0;
                config?.PuzzleRushBestByMinutes.TryGetValue(durationMin, out prevBest);
                bool newPb = solved > prevBest;
                if (newPb && config != null)
                {
                    config.PuzzleRushBestByMinutes[durationMin] = solved;
                    config.PuzzleRushBest = Math.Max(config.PuzzleRushBest, solved);
                    config.Save();
                }
                P._lblTrainingPB.Text = newPb ? $"New best!  {solved}" : prevBest > 0 ? $"Best ({durationMin} min): {prevBest}" : "";
            }
            if (P._lblOpMissedMoves != null) P._lblOpMissedMoves.Visible = false;

            _host.RestoreBoardKeepMode();

            P._pnlPuzzleGame!.Visible    = false;
            P._pnlTrainingResult!.Visible = true;
        }

        // ── Puzzle Gauntlet ────────────────────────────────────────────────────

        private async Task GauntletStart()
        {
            if (string.IsNullOrEmpty(_folder)) return;
            ResetCounters();
            _gauntletStreak     = 0;
            _gauntletBestStreak = _host.Config?.GauntletBestStreak ?? 0;
            _queue.Clear();
            var batch = await Task.Run(() => LichessPuzzleService.GetRandomBatch(
                _folder, 300, ThemeFilter, _ratingMin, _ratingMax, OpeningFilter));
            _queue.AddRange(batch);

            _host.BeginRound();

            P._pnlTrainingStart!.Visible  = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlPuzzleGame!.Visible     = true;

            if (P._lblRushTimer  != null) P._lblRushTimer.Visible  = false;
            if (P._btnPuzzleHint != null) P._btnPuzzleHint.Visible = false; // no hints in gauntlet
            if (P._btnPuzzleSkip != null) P._btnPuzzleSkip.Visible = false; // no skips in gauntlet

            await LoadNext();
        }

        private void GauntletEnd()
        {
            Active = false;
            Board.ClearTrainingHighlight();
            Board.ClearSelection();

            var config = _host.Config;
            if (_gauntletStreak > _gauntletBestStreak)
            {
                _gauntletBestStreak = _gauntletStreak;
                if (config != null)
                {
                    config.GauntletBestStreak     = _gauntletBestStreak;
                    config.GauntletBestStreakDate  = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
            }
            if (config != null)
            {
                config.GauntletRecentScores.Add(_gauntletStreak);
                if (config.GauntletRecentScores.Count > 5)
                    config.GauntletRecentScores.RemoveAt(0);
                config.Save();
            }

            if (P._btnPuzzleHint != null) P._btnPuzzleHint.Visible = true;
            if (P._btnPuzzleSkip != null) P._btnPuzzleSkip.Visible = true;

            if (P._lblTrainingFinalScore != null)
                P._lblTrainingFinalScore.Text = $"Streak: {_gauntletStreak}";
            if (P._lblTrainingPB != null)
                P._lblTrainingPB.Text = _gauntletBestStreak > _gauntletStreak
                    ? $"Best streak: {_gauntletBestStreak}"
                    : _gauntletStreak > 0 ? "New personal best!" : "";
            if (P._lblOpMissedMoves != null) P._lblOpMissedMoves.Visible = false;

            _host.RestoreBoardKeepMode();

            P._pnlPuzzleGame!.Visible    = false;
            P._pnlTrainingResult!.Visible = true;
        }

        private static void SetText(Label? lbl, string text)  { if (lbl != null) lbl.Text = text; }
    }
}
