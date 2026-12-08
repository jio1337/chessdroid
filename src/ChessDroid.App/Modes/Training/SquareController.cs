using System.Globalization;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>
    /// Training's Square training: a square is named, the player clicks it on an empty
    /// board (Easy shows the coordinates, Challenge doesn't; White's, Black's or a random
    /// view). Owns the round (questions, score, clock, the right/wrong flash) and its
    /// personal bests per difficulty and side. Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class SquareController : IDisposable
    {
        private const int WrongFlashMs   = 280;
        private const int CorrectFlashMs = 380;
        private static readonly Random Rng = new();

        private readonly ITrainingHost _host;
        private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 100 };
        private readonly System.Windows.Forms.Timer _flashTimer = new() { Interval = 16 };

        private int  _targetRow, _targetCol;
        private int  _correct, _wrong;
        private int  _questions;   // set from numericupdown at round start
        private int  _timeLimitSec; // 0 = no limit
        private bool _awaitingNext;
        private DateTime _roundStart;
        private bool _inWrongFlash, _inCorrectFlash;
        private int  _flashMs;
        private int  _correctRow, _correctCol;

        public SquareController(ITrainingHost host)
        {
            _host = host;
            _clockTimer.Tick += (_, _) => ClockTick();
            _flashTimer.Tick += (_, _) => FlashTick();
        }

        private TrainingPanel P => _host.Panel;
        private ChessBoardControl Board => _host.Board;

        /// <summary>The round stops (Training closes, or back to its start screen).</summary>
        public void Halt()
        {
            _clockTimer.Stop();
            _flashTimer.Stop();
        }

        /// <summary>The personal-best key of the chosen difficulty and side, e.g. "Easy-White".</summary>
        private string ModeKey()
        {
            string diff = P._rbTrainingEasy?.Checked == true ? "Easy" : "Challenge";
            string side = P._rbTrainingRandom?.Checked == true ? "Random"
                        : P._rbTrainingBlack?.Checked == true  ? "Black" : "White";
            return $"{diff}-{side}";
        }

        /// <summary>Start pressed in Square training.</summary>
        public void Start()
        {
            _host.BeginRound();
            _questions   = (int)(P._numQuestions?.Value ?? 10);
            _timeLimitSec = (int)(P._numTimeLimit?.Value ?? 0);
            _host.CancelAnalysis();

            bool playAsBlack = P._rbTrainingBlack?.Checked == true ||
                               (P._rbTrainingRandom?.Checked == true && Rng.Next(2) == 1);
            Board.IsFlipped = playAsBlack;
            Board.TrainingMode            = true;
            Board.HoverSquareLabelEnabled = P._rbTrainingEasy?.Checked == true;
            Board.HideCoordinates         = P._rbTrainingEasy?.Checked != true;
            Board.LoadFEN(TrainingBoard.EmptyFen);
            // The empty board would read as every piece captured (Board Vision hides them too).
            _host.HideMaterialStrips();

            _correct = 0;
            _wrong = 0;
            _awaitingNext = false;
            _inWrongFlash = false;
            _inCorrectFlash = false;

            P._pnlTrainingStart!.Visible = false;
            P._pnlTrainingResult!.Visible = false;
            P._pnlTrainingGame!.Visible = true;

            _roundStart = DateTime.Now;
            _clockTimer.Start();
            NextQuestion();
        }

        private void NextQuestion()
        {
            _awaitingNext = false;
            Board.ClearTrainingHighlight();

            if (P._rbTrainingRandom?.Checked == true)
                Board.IsFlipped = Rng.Next(2) == 1;

            (_targetRow, _targetCol) = PickTarget(Rng, _targetRow, _targetCol);
            string name = $"{(char)('a' + _targetCol)}{8 - _targetRow}";

            if (P._lblTrainingRound != null)
                P._lblTrainingRound.Text = $"Question  {_correct + _wrong + 1}  /  {_questions}";
            if (P._lblTrainingTarget != null)
                P._lblTrainingTarget.Text = name;

            UpdateStats();
        }

        /// <summary>
        /// A random square, never the one just asked for (the same square could come up twice
        /// in a row, which looked like the answer hadn't registered).
        /// </summary>
        internal static (int row, int col) PickTarget(Random rng, int previousRow, int previousCol)
        {
            int row, col;
            do
            {
                row = rng.Next(0, 8);
                col = rng.Next(0, 8);
            } while (row == previousRow && col == previousCol);
            return (row, col);
        }

        /// <summary>The player clicked a board square (the board's SquareClicked).</summary>
        public void SquareClicked(int row, int col)
        {
            if (!_host.RoundActive || _awaitingNext) return;
            _awaitingNext = true;
            _flashMs = 0;

            if (row == _targetRow && col == _targetCol)
            {
                _correct++;
                _inWrongFlash = false;
                _inCorrectFlash = true;
                Board.SetTrainingHighlight(row, col, TrainingColors.Ok);
            }
            else
            {
                _wrong++;
                _inWrongFlash = true;
                _inCorrectFlash = false;
                _correctRow = _targetRow;
                _correctCol = _targetCol;
                Board.SetTrainingHighlight(row, col, TrainingColors.Error);
            }

            UpdateStats();
            _flashTimer.Start();
        }

        private void FlashTick()
        {
            _flashMs += 16;

            if (_inWrongFlash && _flashMs >= WrongFlashMs)
            {
                _inWrongFlash = false;
                _inCorrectFlash = true;
                _flashMs = 0;
                Board.SetTrainingHighlight(_correctRow, _correctCol,
                    TrainingColors.Ok);
                return;
            }

            if (_inCorrectFlash && _flashMs >= CorrectFlashMs)
            {
                _inCorrectFlash = false;
                _flashTimer.Stop();
                Board.ClearTrainingHighlight();

                if (_correct + _wrong >= _questions || TimeExpired())
                    ShowResult();
                else
                    NextQuestion();
            }
        }

        private void ClockTick()
        {
            UpdateStats();
            if (_host.RoundActive && !_awaitingNext && TimeExpired())
            {
                _awaitingNext = true;
                _flashTimer.Stop();
                Board.ClearTrainingHighlight();
                ShowResult();
            }
        }

        private void UpdateStats()
        {
            if (P._lblTrainingScore != null)
                P._lblTrainingScore.Text = $"{_correct} ✓     {_wrong} ✗";

            if (P._lblTrainingTimer != null)
            {
                double elapsed = (DateTime.Now - _roundStart).TotalSeconds;
                if (_timeLimitSec > 0)
                {
                    double remaining = _timeLimitSec - elapsed;
                    if (remaining < 0) remaining = 0;
                    P._lblTrainingTimer.Text = $"{remaining:F1}s remaining";
                    P._lblTrainingTimer.ForeColor = remaining <= 10 ? Color.OrangeRed : TextColor();
                }
                else
                {
                    P._lblTrainingTimer.Text = $"{elapsed:F1}s";
                    P._lblTrainingTimer.ForeColor = TextColor();
                }
            }
        }

        // The theme's text colour (the clock was drawn in the system's black, unreadable on a dark theme).
        private Color TextColor() => ThemeService.GetColorScheme(_host.Config?.Theme ?? "Dark").TextColor;

        private bool TimeExpired()
        {
            if (_timeLimitSec <= 0) return false;
            return (DateTime.Now - _roundStart).TotalSeconds >= _timeLimitSec;
        }

        private void ShowResult()
        {
            _clockTimer.Stop();
            double elapsed = (DateTime.Now - _roundStart).TotalSeconds;

            Board.ClearTrainingHighlight();
            Board.TrainingMode = false;
            _host.RestoreBoard();

            if (P._lblTrainingFinalScore != null)
                P._lblTrainingFinalScore.Text = $"{_correct} / {_questions} correct  ·  {elapsed:F1}s";

            // Personal best
            string key = ModeKey();
            bool newPB = false;
            var config = _host.Config;
            if (config != null)
            {
                if (!config.TrainingPersonalBests.TryGetValue(key, out var pb))
                    pb = new TrainingPersonalBest();

                if (_correct > pb.BestCorrect ||
                    (_correct == pb.BestCorrect && elapsed < pb.BestTime))
                {
                    pb.BestCorrect = _correct;
                    pb.BestQuestions = _questions;
                    pb.BestTime = elapsed;
                    pb.BestTimePerQuestion = _correct > 0 ? elapsed / _correct : double.MaxValue;
                    pb.LastSet = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    config.TrainingPersonalBests[key] = pb;
                    config.Save();
                    newPB = true;
                }

                if (P._lblTrainingPB != null)
                {
                    string pbText = pb.BestTime == double.MaxValue
                        ? ""
                        : $"PB ({key}): {pb.BestCorrect}/{pb.BestQuestions} in {pb.BestTime:F1}s";
                    P._lblTrainingPB.Text = newPB ? $"New personal best!  {pbText}" : pbText;
                }
            }

            if (P._lblOpMissedMoves != null) P._lblOpMissedMoves.Visible = false;
            P._pnlTrainingGame!.Visible = false;
            P._pnlTrainingResult!.Visible = true;

            _host.AnalyzeBoard();
        }

        /// <summary>The settings screen's "Best:" line for the chosen difficulty and side.</summary>
        public void UpdatePBLabel()
        {
            var config = _host.Config;
            if (P._lblSquareSettingsPB == null || config == null) return;
            string key = ModeKey();
            P._lblSquareSettingsPB.Text = config.TrainingPersonalBests.TryGetValue(key, out var pb) && pb.BestTime != double.MaxValue
                ? $"Best: {pb.BestCorrect}/{pb.BestQuestions} correct  ·  {pb.BestTime:F1}s"
                : "";
        }

        /// <summary>The window is gone: releases the timers.</summary>
        public void Dispose()
        {
            _clockTimer.Dispose();
            _flashTimer.Dispose();
        }
    }
}
