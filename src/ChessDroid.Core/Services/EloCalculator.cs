namespace ChessDroid.Services
{
    public static class EloCalculator
    {
        private const int KFactorChessdroid = 32;

        public static double ExpectedScore(int myElo, int opponentElo)
            => 1.0 / (1.0 + Math.Pow(10.0, (opponentElo - myElo) / 400.0));

        /// <summary>
        /// FIDE K-factor from the player's own rating: 10 once rated 2400+, 20 below. (FIDE's
        /// K=40 for new and junior players needs game count and age, which a PGN doesn't
        /// carry.) Was a flat 10, which halved every club player's change.
        /// </summary>
        public static int FideKFactor(int rating) => rating >= 2400 ? 10 : 20;

        /// <summary>FIDE Elo change with the player's own K-factor. score: 1.0=win, 0.5=draw, 0.0=loss</summary>
        public static int EloChange(int myElo, int opponentElo, double score)
        {
            double expected = ExpectedScore(myElo, opponentElo);
            return (int)Math.Round(FideKFactor(myElo) * (score - expected));
        }

        /// <summary>Chessdroid internal rating change (K=32). Moves faster than FIDE for a small engine pool.</summary>
        public static int EloChangeChessdroid(int myElo, int opponentElo, double score)
        {
            double expected = ExpectedScore(myElo, opponentElo);
            return (int)Math.Round(KFactorChessdroid * (score - expected));
        }

        public static string FormatDelta(int delta)
            => delta >= 0 ? $"+{delta}" : $"{delta}";
    }
}
