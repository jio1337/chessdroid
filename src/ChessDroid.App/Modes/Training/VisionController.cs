using System.Globalization;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>
    /// Training's Board Vision: a square is named, the player answers whether it is light
    /// or dark, on a blank monochrome board. Training (untimed, optional manual Next),
    /// Timed (a clock per question and one for the run) and Survival (three lives). Owns
    /// the run, its two timers and the personal bests. Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class VisionController : IDisposable
    {
        private static readonly Random Rng = new();
        private static readonly string[] AllSquares = Enumerable.Range(0, 64)
            .Select(i => $"{(char)('a' + i % 8)}{i / 8 + 1}").ToArray();

        private readonly ITrainingHost _host;
        private readonly System.Windows.Forms.Timer _questionTimer = new() { Interval = 1000 };
        private readonly System.Windows.Forms.Timer _globalTimer = new() { Interval = 1000 };

        private int     _correct;
        private int     _wrong;
        private int     _streak;
        private int     _bestStreak;
        private DateTime _startTime;
        private string  _currentSquare = "a1";

        /// <summary>"training" | "timed" | "survival"</summary>
        public string SubMode { get; private set; } = "training";
        private int     _timedSeconds = 5;
        private int     _secondsRemaining;
        private int     _lives;
        private int     _globalDurationSeconds = 180;
        private int     _globalSecondsRemaining;
        // A run is on: the next question and the end of a Survival run come a moment after an
        // answer, and must not come once the run was stopped (back to the menu, or Training closed).
        private bool    _running;

        public VisionController(ITrainingHost host)
        {
            _host = host;
            _questionTimer.Tick += (_, _) => QuestionTick();
            _globalTimer.Tick += (_, _) => GlobalTick();
        }

        private TrainingPanel P => _host.Panel;
        private ChessBoardControl Board => _host.Board;

        /// <summary>Training closes: the run's clocks stop.</summary>
        public void Halt()
        {
            _running = false;
            _questionTimer.Stop();
            _globalTimer.Stop();
        }

        private static bool IsLightSquareName(string sq)
        {
            int col  = sq[0] - 'a'; // 0-7
            int rank = sq[1] - '0'; // 1-8
            return (col + rank) % 2 == 0;
        }

        /// <summary>Start pressed in Board Vision.</summary>
        public void Start()
        {
            _correct    = 0;
            _wrong      = 0;
            _streak     = 0;
            _bestStreak = 0;
            _lives      = 3;
            _startTime  = DateTime.Now;
            _running    = true;

            _host.BeginRound();

            Board.TrainingMode      = false;
            Board.MonochromeMode    = true;
            Board.HideCoordinates   = true;
            Board.IsFlipped         = false;
            _host.SetNavigating(true);
            Board.LoadFEN(TrainingBoard.EmptyFen);
            _host.SetNavigating(false);

            _host.HideMaterialStrips();

            bool hasTimed = SubMode != "training";
            if (P._lblVisionTimer       != null) { P._lblVisionTimer.Visible       = hasTimed;                        P._lblVisionTimer.Text = ""; }
            if (P._lblVisionLives       != null) { P._lblVisionLives.Visible       = SubMode == "survival";    UpdateLivesLabel(); }
            if (P._lblVisionGlobalTimer != null) { P._lblVisionGlobalTimer.Visible = SubMode == "timed";       P._lblVisionGlobalTimer.Text = ""; }

            if (SubMode == "timed")
            {
                _globalSecondsRemaining = _globalDurationSeconds;
                UpdateGlobalTimerLabel();
                _globalTimer.Start();
            }

            P._pnlTrainingStart!.Visible  = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlVisionGame!.Visible     = true;

            LoadNext();
        }

        /// <summary>The next square (Next button, or after an answer).</summary>
        public void LoadNext()
        {
            if (P._btnVisionNext != null) P._btnVisionNext.Visible = false;
            _currentSquare = PickSquare(Rng, _currentSquare);
            if (P._lblVisionQuestion != null)
                P._lblVisionQuestion.Text = $"Is  {_currentSquare}  light or dark?";
            if (P._lblVisionScore != null)
                P._lblVisionScore.Text = $"✓ {_correct}   ✗ {_wrong}   Streak: {_streak}";
            if (P._btnVisionLight != null) P._btnVisionLight.Enabled = true;
            if (P._btnVisionDark  != null) P._btnVisionDark.Enabled  = true;

            if (SubMode != "training")
            {
                _secondsRemaining = _timedSeconds;
                UpdateTimerLabel();
                _questionTimer.Start();
            }
        }

        /// <summary>
        /// A random square, never the one just asked about (the same square could come up twice
        /// in a row, which looked like the answer hadn't registered).
        /// </summary>
        internal static string PickSquare(Random rng, string? previous)
        {
            string square;
            do square = AllSquares[rng.Next(AllSquares.Length)];
            while (square == previous);
            return square;
        }

        /// <summary>The Light or Dark button.</summary>
        public void Answer(bool guessedLight)
        {
            _questionTimer.Stop();
            if (P._btnVisionLight != null) P._btnVisionLight.Enabled = false;
            if (P._btnVisionDark  != null) P._btnVisionDark.Enabled  = false;
            HandleResult(IsLightSquareName(_currentSquare) == guessedLight, timeout: false);
        }

        private void HandleResult(bool correct, bool timeout)
        {
            string squareAnswer = IsLightSquareName(_currentSquare) ? "Light" : "Dark";
            if (correct)
            {
                _correct++;
                _streak++;
                if (P._lblVisionQuestion != null)
                    P._lblVisionQuestion.Text = $"{_currentSquare} — {squareAnswer} ✓";
            }
            else
            {
                _wrong++;
                _streak = 0;
                if (SubMode == "survival") { _lives--; UpdateLivesLabel(); }
                if (P._lblVisionQuestion != null)
                    P._lblVisionQuestion.Text = $"{_currentSquare} — {squareAnswer}  {(timeout ? "⏱" : "✗")}";
            }

            if (P._lblVisionScore != null)
                P._lblVisionScore.Text = $"✓ {_correct}   ✗ {_wrong}   Streak: {_streak}";
            if (P._lblVisionTimer != null) P._lblVisionTimer.Text = "";
            if (_streak > _bestStreak) _bestStreak = _streak;

            if (SubMode == "survival" && _lives <= 0)
            {
                _host.After(900, () => { if (_running) SurvivalEnd(); });
                return;
            }

            bool manualNext = SubMode == "training" && P._chkVisionAutoNext?.Checked == false;
            if (manualNext)
                { if (P._btnVisionNext != null) P._btnVisionNext.Visible = true; }
            else
                _host.After(correct ? 350 : 700, () => { if (_running) LoadNext(); });
        }

        public void SetSubMode(string subMode) // "training" | "timed" | "survival"
        {
            SubMode = subMode;
            bool hasTimed = subMode != "training";
            if (P._pnlVisionTimeRow       != null) P._pnlVisionTimeRow.Visible       = hasTimed;
            if (P._pnlVisionGlobalTimeRow != null) P._pnlVisionGlobalTimeRow.Visible = subMode == "timed";
            if (P._pnlVisionAutoNextRow   != null) P._pnlVisionAutoNextRow.Visible   = subMode == "training";
            if (P._pnlVisionSettings != null)
                P._pnlVisionSettings.Height = subMode == "timed" ? 180 : hasTimed ? 150 : 146;
            if (P._lblVisionDesc != null)
                P._lblVisionDesc.Text = subMode == "survival"
                    ? "3 lives — wrong or timeout costs a life.\nRun ends when lives reach zero."
                    : subMode == "timed"
                    ? "Answer before time runs out.\nTimeout counts as wrong."
                    : "Is the square light or dark?\nAll 64 squares — no visual clues.";
            _host.Highlight(P._btnVisionSubTraining, subMode == "training");
            _host.Highlight(P._btnVisionSubTimed,    subMode == "timed");
            _host.Highlight(P._btnVisionSubSurvival, subMode == "survival");
            UpdatePBLabel();
        }

        /// <summary>The settings screen's "Best:" line for the chosen sub-mode (and Timed length).</summary>
        public void UpdatePBLabel()
        {
            var config = _host.Config;
            if (P._lblVisionSettingsPB == null || config == null) return;
            string key = SubMode == "survival" ? "Vision-Survival"
                : $"Vision-Timed-{_globalDurationSeconds}";
            if (SubMode == "training")
                { P._lblVisionSettingsPB.Text = ""; return; }
            P._lblVisionSettingsPB.Text = config.TrainingPersonalBests.TryGetValue(key, out var pb) && pb.BestCorrect > 0
                ? $"Best: {pb.BestCorrect} correct"
                : "";
        }

        public void SelectTime(int seconds)
        {
            _timedSeconds = seconds;
            _host.Highlight(P._visionTimeBtn3,  seconds == 3);
            _host.Highlight(P._visionTimeBtn5,  seconds == 5);
            _host.Highlight(P._visionTimeBtn10, seconds == 10);
        }

        public void SelectGlobalTime(int seconds)
        {
            _globalDurationSeconds = seconds;
            _host.Highlight(P._visionGlobalBtn1, seconds == 60);
            _host.Highlight(P._visionGlobalBtn3, seconds == 180);
            _host.Highlight(P._visionGlobalBtn5, seconds == 300);
            UpdatePBLabel();
        }

        /// <summary>The theme changed: the sub-mode and time buttons are highlighted again.</summary>
        public void RefreshHighlights()
        {
            SetSubMode(SubMode);
            SelectTime(_timedSeconds);
            SelectGlobalTime(_globalDurationSeconds);
        }

        private void GlobalTick()
        {
            _globalSecondsRemaining--;
            UpdateGlobalTimerLabel();
            if (_globalSecondsRemaining <= 0)
            {
                _globalTimer.Stop();
                _questionTimer.Stop();
                if (P._btnVisionLight != null) P._btnVisionLight.Enabled = false;
                if (P._btnVisionDark  != null) P._btnVisionDark.Enabled  = false;
                _host.RunNow(TimedEnd);
            }
        }

        private void UpdateGlobalTimerLabel()
        {
            if (P._lblVisionGlobalTimer == null) return;
            int m = _globalSecondsRemaining / 60;
            int s = _globalSecondsRemaining % 60;
            P._lblVisionGlobalTimer.Text = $"⏱ {m}:{s:D2}";
            P._lblVisionGlobalTimer.ForeColor = _globalSecondsRemaining <= 10
                ? Color.FromArgb(220, 80, 80)
                : TextColor();
        }

        private void TimedEnd()
        {
            var config = _host.Config;
            if (config != null)
            {
                string key = $"Vision-Timed-{_globalDurationSeconds}";
                if (!config.TrainingPersonalBests.TryGetValue(key, out var pb))
                    pb = new TrainingPersonalBest();
                double elapsed = _globalDurationSeconds; // timed mode always runs full duration
                double tpq     = _correct > 0 ? elapsed / _correct : double.MaxValue;
                if (_correct > pb.BestCorrect ||
                    (_correct == pb.BestCorrect && tpq < pb.BestTimePerQuestion))
                {
                    pb.BestCorrect         = _correct;
                    pb.BestQuestions       = _correct + _wrong;
                    pb.BestTime            = elapsed;
                    pb.BestTimePerQuestion = tpq;
                    pb.LastSet             = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    config.TrainingPersonalBests[key] = pb;
                }
                if (_bestStreak > config.VisionBestStreak)
                    config.VisionBestStreak = _bestStreak;
                config.Save();
            }
            End($"✓ {_correct} correct   ✗ {_wrong} wrong", $"Best streak: {_bestStreak}");
        }

        private void QuestionTick()
        {
            _secondsRemaining--;
            UpdateTimerLabel();
            if (_secondsRemaining <= 0)
            {
                _questionTimer.Stop();
                if (P._btnVisionLight != null) P._btnVisionLight.Enabled = false;
                if (P._btnVisionDark  != null) P._btnVisionDark.Enabled  = false;
                HandleResult(false, timeout: true);
            }
        }

        private void UpdateTimerLabel()
        {
            if (P._lblVisionTimer == null) return;
            P._lblVisionTimer.Text = _secondsRemaining > 0 ? $"⏱ {_secondsRemaining}" : "";
            P._lblVisionTimer.ForeColor = _secondsRemaining <= 2
                ? Color.FromArgb(220, 80, 80)
                : TextColor();
        }

        // The theme's text colour (the clocks were drawn in plain white, unreadable on a light theme).
        private Color TextColor() => ThemeService.GetColorScheme(_host.Config?.Theme ?? "Dark").TextColor;

        private void UpdateLivesLabel()
        {
            if (P._lblVisionLives == null) return;
            P._lblVisionLives.Text = _lives switch { >= 3 => "♥ ♥ ♥", 2 => "♥ ♥", 1 => "♥", _ => "✗" };
            P._lblVisionLives.ForeColor = _lives <= 1 ? Color.FromArgb(220, 80, 80) : Color.FromArgb(200, 80, 80);
        }

        private void SurvivalEnd()
        {
            var config = _host.Config;
            if (config != null)
            {
                string key = "Vision-Survival";
                if (!config.TrainingPersonalBests.TryGetValue(key, out var pb))
                    pb = new TrainingPersonalBest();
                double elapsed = (DateTime.Now - _startTime).TotalSeconds;
                double tpq     = _correct > 0 ? elapsed / _correct : double.MaxValue;
                if (_correct > pb.BestCorrect ||
                    (_correct == pb.BestCorrect && tpq < pb.BestTimePerQuestion))
                {
                    pb.BestCorrect         = _correct;
                    pb.BestQuestions       = _correct + _wrong;
                    pb.BestTime            = elapsed;
                    pb.BestTimePerQuestion = tpq;
                    pb.LastSet             = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    config.TrainingPersonalBests[key] = pb;
                }
                if (_bestStreak > config.VisionBestStreak)
                    config.VisionBestStreak = _bestStreak;
                config.Save();
            }
            End($"✓ {_correct} correct   Best streak: {_bestStreak}", "");
        }

        private void End(string scoreText, string pbText)
        {
            _running = false;
            P._pnlVisionGame!.Visible     = false;
            P._pnlTrainingResult!.Visible = true;
            if (P._lblTrainingFinalScore != null) P._lblTrainingFinalScore.Text = scoreText;
            if (P._lblTrainingPB        != null) P._lblTrainingPB.Text = pbText;
            if (P._lblOpMissedMoves     != null) P._lblOpMissedMoves.Visible = false;
        }

        /// <summary>The window is gone: releases the timers.</summary>
        public void Dispose()
        {
            _questionTimer.Dispose();
            _globalTimer.Dispose();
        }
    }
}
