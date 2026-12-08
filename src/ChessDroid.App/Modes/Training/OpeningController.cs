using System.Diagnostics;
using System.Globalization;
using ChessDroid.Controls;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>
    /// Training's Opening training: an opening (picked, or random from the catalog) plays
    /// itself on the board a chosen number of times, then the player recreates it move by
    /// move; wrong moves are refused and counted, a hint shows the next move's piece. Owns
    /// the run, its autoplay timer and the per-opening stats. Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class OpeningController : IDisposable
    {
        private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        private static readonly Random Rng = new();

        private readonly ITrainingHost _host;
        private readonly System.Windows.Forms.Timer _autoplayTimer = new() { Interval = 900 };

        private bool _recreatePhase;
        private bool _recreateLocked;   // true during the wrong move's flash and the last move's pause

        // The opening picked with "Choose…" (what "Selected" trains), and the one being (or
        // last) trained, which "Try Again" replays. They were one: after a random run its
        // opening became "Selected", and "Choose…" was skipped.
        private OpeningEntry? _pickedOpening;
        private OpeningEntry? _runOpening;
        private int _selectedWatches;
        private readonly List<string> _uciMoves = new();
        private readonly List<string> _fens = new();
        private int _playIndex;
        private int _watchesLeft;
        private int _recreateIndex;
        private readonly Dictionary<int, int> _posMistakes = new(); // posIndex → attempt count
        private int _hintsUsed;
        private int _sessionRuns;
        private int _sessionPerfect;
        // Counts the runs (a new one, or one left): a delayed step of a run that is over
        // does nothing, even when another Opening run has started since.
        private int _run;

        public OpeningController(ITrainingHost host)
        {
            _host = host;
            _autoplayTimer.Tick += (_, _) => AutoplayTick();
        }

        private TrainingPanel P => _host.Panel;
        private ChessBoardControl Board => _host.Board;

        /// <summary>An opening was trained (or picked), so "Try Again" can replay it.</summary>
        public bool HasOpening => _runOpening != null;

        /// <summary>Training closes or goes back to its menu: the run stops.</summary>
        public void Halt()
        {
            _run++;
            _autoplayTimer.Stop();
            _recreatePhase  = false;
            _recreateLocked = false;
            if (P._btnOpHint != null) P._btnOpHint.Enabled = false;
        }

        /// <summary>"Selected" is on: the label under it names the picked opening, or asks for one.</summary>
        public void ShowPicked()
        {
            if (P._lblSelectedOpening == null) return;
            P._lblSelectedOpening.Text = _pickedOpening != null
                ? $"{_pickedOpening.Eco}  {_pickedOpening.Name}"
                : "(choose an opening)";
        }

        /// <summary>"Choose…": picks the opening to train from the catalog.</summary>
        public void SelectOpening()
        {
            string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
            var entries = OpeningCatalog.Browse(booksFolder);
            using var selDialog = new OpeningExplorerDialog(entries, pgn =>
            {
                // Parse ECO+name from PGN [Opening] tag: "[Opening "ECO — Name"]"
                var match = PgnImportService.OpeningHeaderRegex.Match(pgn);
                if (match.Success)
                {
                    string openingTag = match.Groups[1].Value;
                    int dash = openingTag.IndexOf(" — ", StringComparison.Ordinal); // em-dash
                    if (dash >= 0)
                    {
                        string eco = openingTag.Substring(0, dash);
                        string name = openingTag.Substring(dash + 3);
                        _pickedOpening = entries.FirstOrDefault(e =>
                            e.Eco == eco && e.Name == name) ?? entries.FirstOrDefault(e => e.Eco == eco);
                    }
                }
                if (_pickedOpening != null && P._lblSelectedOpening != null)
                    P._lblSelectedOpening.Text = $"{_pickedOpening.Eco}  {_pickedOpening.Name}";
                if (P._rbOpSelected != null) P._rbOpSelected.Checked = true;
            }, ThemeService.IsDarkTheme(_host.Config?.Theme));
            selDialog.ShowDialog(_host.Window);
        }

        // Every delayed callback (watch->recreate transition, wrong-move flash-restore,
        // end-of-run) re-checks this before mutating anything: a run interrupted mid-delay
        // (e.g. Engine Match, which closes Training) must not stomp whatever came next.
        private bool IsRoundActive() => _host.IsShown(TrainingSubMode.Opening) && _host.RoundActive;

        /// <summary>Runs <paramref name="action"/> after <paramref name="delayMs"/> if this run is still on.</summary>
        private void Later(int delayMs, Action action)
        {
            int run = _run;
            _host.After(delayMs, () => { if (run == _run) action(); });
        }

        private void PrepareLine(string sanMoves)
        {
            _uciMoves.Clear();
            _fens.Clear();
            _fens.Add(StartFen);

            string savedFen = Board.GetFEN();
            bool savedNav = _host.IsNavigating;
            _host.SetNavigating(true);
            try
            {
                string currentFen = StartFen;
                foreach (var san in PgnImportService.FilterSanTokens(sanMoves))
                {
                    string? uci = PgnImportService.ConvertSanToUci(san, currentFen);
                    if (uci == null) break;

                    Board.LoadFEN(currentFen);
                    if (!Board.MakeMove(uci)) break;

                    currentFen = Board.GetFEN();
                    _uciMoves.Add(uci);
                    _fens.Add(currentFen);
                }
            }
            finally
            {
                Board.LoadFEN(savedFen);
                _host.SetNavigating(savedNav);
            }
        }

        /// <summary>Start pressed in Opening training.</summary>
        public void Start()
        {
            OpeningEntry? entry;
            if (P._rbOpRandom?.Checked == true)
            {
                string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
                var all = OpeningCatalog.Browse(booksFolder);
                if (all.Count == 0) return;
                entry = all[Rng.Next(all.Count)];
            }
            else
            {
                if (_pickedOpening == null) { SelectOpening(); if (_pickedOpening == null) return; }
                entry = _pickedOpening;
            }

            StartRun(entry);
        }

        /// <summary>
        /// "Try Again": replays the opening just trained (with "Random", Start would pick a
        /// new one).
        /// </summary>
        public void Retry() => StartRun(_runOpening!);

        private void StartRun(OpeningEntry entry)
        {
            PrepareLine(entry.Moves);
            if (_uciMoves.Count == 0)
            {
                MessageBox.Show("Could not parse the opening line.", "Opening Training", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _runOpening = entry;
            _selectedWatches = P._rbWatches3?.Checked == true ? 3
                             : P._rbWatches2?.Checked == true ? 2
                             : P._rbWatches1?.Checked == true ? 1 : 0;
            _watchesLeft = _selectedWatches;

            _run++;
            _host.CancelAnalysis();
            _host.BeginRound();

            P._pnlTrainingStart!.Visible = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlTrainingGame!.Visible = true;

            if (_selectedWatches == 0)
                StartRecreate();
            else
                StartWatch();
        }

        private void StartWatch()
        {
            if (!IsRoundActive()) return;

            _playIndex = 0;
            _recreatePhase = false;
            _autoplayTimer.Stop();

            _host.SetNavigating(true);
            Board.IsFlipped = false;
            Board.LoadFEN(_fens[0]);
            _host.SetNavigating(false);
            Board.ClearTrainingHighlight();

            if (P._lblOpGameStatus != null) P._lblOpGameStatus.Visible = true;
            if (P._lblTrainingTimer != null) P._lblTrainingTimer.Visible = false;

            UpdateWatchDisplay();
            _autoplayTimer.Start();
        }

        private void AutoplayTick()
        {
            if (_playIndex >= _uciMoves.Count)
            {
                _autoplayTimer.Stop();
                _watchesLeft--;

                if (_watchesLeft > 0)
                    Later(800, StartWatch);
                else
                    Later(800, StartRecreate);
                return;
            }

            string uci = _uciMoves[_playIndex];
            string fen = _fens[_playIndex + 1];
            string preFen = _fens[_playIndex];

            string san = _host.ToSan(uci, preFen);

            _host.SetNavigating(true);
            Board.LoadFEN(fen);
            _host.SetNavigating(false);

            if (_host.Config?.ShowAnimations == true)
                Board.StartAnimation(uci);
            _host.PlayMoveSound(san.Contains('x'), san);

            SetText(P._lblTrainingTarget, san);

            _playIndex++;
            UpdateWatchDisplay();
        }

        private string OpeningTitle
            => $"{_runOpening?.Eco}  {PgnImportService.StripMovesFromOpeningName(_runOpening?.Name ?? "")}";

        private void UpdateWatchDisplay()
        {
            int watchNum = _selectedWatches - _watchesLeft + 1;
            SetText(P._lblTrainingRound, $"Watch  {watchNum} / {_selectedWatches}");
            SetText(P._lblTrainingScore, OpeningTitle);
            SetText(P._lblOpGameStatus,  $"Move  {_playIndex} / {_uciMoves.Count}");
            if (_playIndex == 0) SetText(P._lblTrainingTarget, "…");
        }

        private void StartRecreate()
        {
            if (!IsRoundActive()) return;

            _recreateIndex  = 0;
            _hintsUsed      = 0;
            _posMistakes.Clear();
            _recreateLocked = false;
            _recreatePhase  = true;
            if (P._btnOpHint != null) P._btnOpHint.Enabled = true;
            Board.ClearTrainingHighlight();

            _host.SetNavigating(true);
            Board.LoadFEN(_fens[0]);
            _host.SetNavigating(false);

            SetText(P._lblTrainingRound,  "Recreate");
            SetText(P._lblTrainingTarget, "?");
            SetText(P._lblTrainingScore,  OpeningTitle);
            SetText(P._lblOpGameStatus,   $"Move  1 / {_uciMoves.Count}");
        }

        /// <summary>The Hint button: highlights the piece the next move starts from.</summary>
        public void Hint()
        {
            if (!_recreatePhase || _recreateLocked) return;
            if (_recreateIndex >= _uciMoves.Count) return;
            _hintsUsed++;
            string uci = _uciMoves[_recreateIndex];
            _host.ShowHint(uci, P._btnOpHint, () =>
            {
                if (_recreatePhase && !_recreateLocked && P._btnOpHint != null)
                    P._btnOpHint.Enabled = true;
            });
        }

        /// <summary>
        /// A move is about to be played on the board (by the player). While the opening is
        /// recreated, a wrong one is refused (<c>e.Cancel</c>) and counted. True when the
        /// run handled it.
        /// </summary>
        public bool OnMoveAttempted(MoveAttemptEventArgs e)
        {
            if (!_recreatePhase) return false;
            if (_recreateIndex >= _uciMoves.Count || _recreateLocked) return true;
            if (e.UciMove != _uciMoves[_recreateIndex])
            {
                e.Cancel = true;
                RejectMove(e.ToRow, e.ToCol);
            }
            return true;
        }

        /// <summary>A move was played on the board. True when the run took it (recreating).</summary>
        public bool OnMoveMade(MoveEventArgs e)
        {
            if (!_recreatePhase) return false;
            string moveSan = _host.ToSan(e.UciMove, _fens[_recreateIndex]);
            _host.PlayMoveSound(e.IsCapture, moveSan);
            ValidateMove(e.UciMove);
            return true;
        }

        private void ValidateMove(string uciMove)
        {
            if (_recreateIndex >= _uciMoves.Count || _recreateLocked) return;

            string expected = _uciMoves[_recreateIndex];

            if (uciMove == expected)
            {
                _recreateIndex++;
                if (P._btnOpHint != null) P._btnOpHint.Enabled = true;

                if (_recreateIndex >= _uciMoves.Count)
                {
                    // Last move — lock briefly then show result
                    _recreateLocked = true;
                    Later(700, End);
                }
                else
                {
                    UpdateRecreateDisplay();
                }
            }
            else
            {
                // Unreachable in normal play: OnMoveAttempted refuses a wrong recreate move
                // before it is played. Kept as a defensive net: if this fires, the veto has
                // a gap worth investigating, not something to crash on.
                CrashLogger.LogWarning($"OpeningController.ValidateMove: unexpected wrong move '{uciMove}' reached post-commit handling (expected '{expected}') — the MoveAttempted veto should have caught this.");
            }
        }

        // The move was refused before it reached the board: nothing to revert, only the
        // mistake count, the red square and the pause.
        private void RejectMove(int toRow, int toCol)
        {
            _posMistakes[_recreateIndex] = _posMistakes.GetValueOrDefault(_recreateIndex) + 1;
            _recreateLocked = true;
            Board.SetTrainingHighlight(toRow, toCol, TrainingColors.Error);

            Later(600, () =>
            {
                if (!IsRoundActive()) return;
                Board.ClearTrainingHighlight();
                _recreateLocked = false;
                if (P._btnOpHint != null) P._btnOpHint.Enabled = true;
            });
            UpdateRecreateDisplay();
        }

        private void UpdateRecreateDisplay()
        {
            int total = _uciMoves.Count;
            int done = _recreateIndex;
            SetText(P._lblOpGameStatus,   $"Move  {Math.Min(done + 1, total)} / {total}    ✗ {_posMistakes.Count}");
            SetText(P._lblTrainingTarget, "?");
        }

        private void End()
        {
            if (!IsRoundActive()) return;

            _autoplayTimer.Stop();
            _recreatePhase = false;
            _recreateLocked = false;
            if (P._btnOpHint != null) P._btnOpHint.Enabled = false;

            Board.ClearTrainingHighlight();
            _host.SetNavigating(true);
            _host.RestoreBoardKeepMode();
            _host.SetNavigating(false);

            int total = _uciMoves.Count;
            int wrongPositions = _posMistakes.Count;
            int correct = total - wrongPositions;

            bool isPerfect = wrongPositions == 0 && _hintsUsed == 0;
            _sessionRuns++;
            if (isPerfect) _sessionPerfect++;

            // Persist lifetime stats
            OpeningStats? lifetimeStats = null;
            var config = _host.Config!;
            if (_runOpening != null)
            {
                string key = $"{_runOpening.Eco}|{_runOpening.Name}";
                if (!config.OpeningTrainingStats.TryGetValue(key, out lifetimeStats))
                    lifetimeStats = new OpeningStats();

                lifetimeStats.TotalRuns++;
                if (isPerfect) lifetimeStats.PerfectRuns++;
                lifetimeStats.TotalHintsUsed += _hintsUsed;
                int runMistakes = _posMistakes.Values.Sum();
                lifetimeStats.TotalMistakes += runMistakes;
                if (runMistakes < lifetimeStats.BestRunMistakes) lifetimeStats.BestRunMistakes = runMistakes;
                lifetimeStats.LastAttempted = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                config.OpeningTrainingStats[key] = lifetimeStats;
                config.Save();
            }

            if (P._lblTrainingFinalScore != null)
                P._lblTrainingFinalScore.Text = $"{correct} / {total} correct"
                    + (wrongPositions == 0 ? "  —  Perfect!" : "")
                    + (_hintsUsed > 0 ? $"  ({_hintsUsed} hint{(_hintsUsed == 1 ? "" : "s")})" : "");

            if (P._lblTrainingPB != null)
            {
                string openingName = $"{_runOpening?.Eco}  {_runOpening?.Name}";
                string sessionStr  = $"Session: {_sessionRuns} run{(_sessionRuns == 1 ? "" : "s")} · {_sessionPerfect} perfect";
                string lifetimeStr = lifetimeStats != null
                    ? $"All time: {lifetimeStats.TotalRuns} run{(lifetimeStats.TotalRuns == 1 ? "" : "s")} · {lifetimeStats.PerfectRuns} perfect"
                      + (lifetimeStats.BestRunMistakes == 0 ? " · clean ✓" : lifetimeStats.BestRunMistakes < int.MaxValue ? $" · best run: {lifetimeStats.BestRunMistakes} mistake{(lifetimeStats.BestRunMistakes == 1 ? "" : "s")}" : "")
                    : "";
                P._lblTrainingPB.Text = openingName + Environment.NewLine + sessionStr + "  ·  " + lifetimeStr;
            }

            if (P._lblOpMissedMoves != null)
            {
                if (wrongPositions == 0)
                {
                    P._lblOpMissedMoves.Visible = false;
                }
                else
                {
                    var parts = _posMistakes.OrderBy(kv => kv.Key).Select(kv =>
                    {
                        string san = _host.ToSan(_uciMoves[kv.Key], _fens[kv.Key]);
                        int moveNum = kv.Key / 2 + 1;
                        string prefix = kv.Key % 2 == 0 ? $"{moveNum}." : $"{moveNum}…";
                        return $"{prefix}{san} ×{kv.Value}";
                    });
                    P._lblOpMissedMoves.Text = "Missed:  " + string.Join("   ", parts);
                    P._lblOpMissedMoves.Visible = true;
                }
            }

            P._pnlTrainingGame!.Visible = false;
            P._pnlTrainingResult!.Visible = true;

            if (P._lblOpGameStatus != null) P._lblOpGameStatus.Visible = false;
            if (P._lblTrainingTimer != null) P._lblTrainingTimer.Visible = true;

            _host.AnalyzeBoard();
        }

        private static void SetText(Label? lbl, string text) { if (lbl != null) lbl.Text = text; }

        /// <summary>The window is gone: releases the timers.</summary>
        public void Dispose()
        {
            _autoplayTimer.Dispose();
        }
    }
}
