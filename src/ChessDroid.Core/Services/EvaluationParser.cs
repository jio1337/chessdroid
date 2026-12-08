using ChessDroid.Models;
namespace ChessDroid.Services
{
    public static class EvaluationParser
    {
        /// <summary>
        /// Pawns, White's view; a mate counts as 10-15 pawns, more the shorter it is (the move
        /// classification's thresholds are built on that scale).
        /// </summary>
        public static double? ParseNullable(string evalStr)
        {
            if (!Score.TryParse(evalStr, out var score))
                return null;

            if (score.Mate is int mateIn)
            {
                double mateScore = Math.Max(10, 15 - Math.Abs(mateIn) * 0.5);
                return mateIn < 0 ? -mateScore : mateScore;
            }
            return score.Pawns;
        }

        public static double Parse(string evalStr) => ParseNullable(evalStr) ?? 0;
    }
}
