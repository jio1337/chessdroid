using ChessDroid.Controls;
using ChessDroid.Views;

namespace ChessDroid.Modes.Training
{
    /// <summary>What Training's modes (Puzzles, Square, Board Vision, ...) need from the window that shows them.</summary>
    internal interface ITrainingHost
    {
        AppConfig? Config { get; }
        ChessBoardControl Board { get; }
        TrainingPanel Panel { get; }
        /// <summary>Training is open on <paramref name="mode"/> (a delayed step of a mode that was left does nothing).</summary>
        bool IsShown(TrainingSubMode mode);
        /// <summary>A round is being played (cleared when it ends or Training closes).</summary>
        bool RoundActive { get; }

        void SetStatus(string text);
        /// <summary>The board is being moved by code (the mode's own moves), not by the player.</summary>
        void SetNavigating(bool on);
        void PlayMoveSound(bool isCapture, string san);
        string ToSan(string uciMove, string fenBefore);
        /// <summary>Runs <paramref name="action"/> on the window's thread after <paramref name="delayMs"/> (not once it closed).</summary>
        void After(int delayMs, Action action);
        /// <summary>Queues <paramref name="action"/> on the window's thread.</summary>
        void Post(Action action);
        /// <summary>Runs <paramref name="action"/> on the window's thread now (not once it closed).</summary>
        void RunNow(Action action);
        /// <summary>A round starts: remember the board, lock Training's mode buttons.</summary>
        void BeginRound();
        /// <summary>The round is over: the board as it was before it.</summary>
        void RestoreBoard();
        /// <summary>As <see cref="RestoreBoard"/>, keeping the mode-controller record (Rush and Gauntlet ends).</summary>
        void RestoreBoardKeepMode();
        /// <summary>Highlights the square the hint's move starts from, with <paramref name="button"/> off until it fades.</summary>
        void ShowHint(string uci, Button? button, Action? onExpire);
        void Highlight(Button? button, bool active);
        /// <summary>Stops the analysis of the board's position.</summary>
        void CancelAnalysis();
        /// <summary>Analyses the board's position (after a round, back on the analysis board).</summary>
        void AnalyzeBoard();
        /// <summary>Hides the material strips above and below the board.</summary>
        void HideMaterialStrips();
        /// <summary>The colour Board Vision's timers fall back to (the window's parent's text colour, if any).</summary>
        Color? ParentForeColor { get; }
    }
}
