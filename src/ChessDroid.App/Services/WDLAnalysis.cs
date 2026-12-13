namespace ChessDroid.Services
{
    /// <summary>
    /// Win/Draw/Loss information from Stockfish evaluation.
    /// Values are in per mille (out of 1000).
    /// Inspired by Leela Chess Zero's WDL evaluation model.
    /// </summary>
    public class WDLInfo
    {
        /// <summary>Win probability (per mille, 0-1000)</summary>
        public int Win { get; }

        /// <summary>Draw probability (per mille, 0-1000)</summary>
        public int Draw { get; }

        /// <summary>Loss probability (per mille, 0-1000)</summary>
        public int Loss { get; }

        public WDLInfo(int win, int draw, int loss)
        {
            Win = win;
            Draw = draw;
            Loss = loss;
        }

        /// <summary>Win probability as percentage (0-100)</summary>
        public double WinPercent => Win / 10.0;

        /// <summary>Draw probability as percentage (0-100)</summary>
        public double DrawPercent => Draw / 10.0;

        /// <summary>Loss probability as percentage (0-100)</summary>
        public double LossPercent => Loss / 10.0;

        /// <summary>The position in words from White's side, on the evaluation ladder (WDLUtilities.Describe).</summary>
        public string GetPositionCharacter() => GetPositionCharacter(WinPercent, LossPercent);

        /// <summary>
        /// The ladder's words from win/loss chances, for a header with no evaluation to read:
        /// the same words WDLUtilities.Describe gives an evaluation. Callers pass the side they
        /// speak for.
        /// </summary>
        public static string GetPositionCharacter(double winPercent, double lossPercent)
        {
            if (winPercent >= 80) return "winning position";
            if (lossPercent >= 80) return "losing position";
            if (winPercent >= 65) return "clear advantage";
            if (lossPercent >= 65) return "clear disadvantage";
            if (winPercent >= 55) return "slight edge";
            if (lossPercent >= 55) return "slight disadvantage";
            return "equal position";
        }

        /// <summary>
        /// Format WDL as a compact display string.
        /// Example: "W:45% D:30% L:25%"
        /// </summary>
        public string ToDisplayString()
        {
            return $"W:{WinPercent:F0}% D:{DrawPercent:F0}% L:{LossPercent:F0}%";
        }

        /// <summary>
        /// Format WDL with the position in words.
        /// Example: "W:45% D:30% L:25% (equal position)"
        /// </summary>
        public string ToDisplayStringWithCharacter()
        {
            return $"{ToDisplayString()} ({GetPositionCharacter()})";
        }

        public override string ToString() => ToDisplayString();
    }

    /// <summary>
    /// Static utilities for WDL-based analysis.
    /// </summary>
    public static class WDLUtilities
    {
        /// <summary>
        /// Convert centipawn evaluation to win probability using Lc0-style formula.
        /// Formula: cp = 111.714640912 × tan(1.5620688421 × Q)
        /// Inverted: Q = atan(cp / 111.714640912) / 1.5620688421
        /// Win% = (Q + 1) / 2 * 100
        /// </summary>
        public static double CentipawnsToWinProbability(double centipawns)
        {
            // Lc0 formula constants
            const double A = 111.714640912;
            const double B = 1.5620688421;

            // Clamp extreme values to avoid overflow
            centipawns = Math.Max(-1500, Math.Min(1500, centipawns));

            // Q = atan(cp / A) / B
            double q = Math.Atan(centipawns / A) / B;

            // Clamp Q to [-1, 1]
            q = Math.Max(-1, Math.Min(1, q));

            // Convert Q to win percentage: (Q + 1) / 2 * 100
            return (q + 1) / 2 * 100;
        }

        /// <summary>
        /// Estimate WDL from centipawn evaluation when engine doesn't provide it.
        /// Uses a simplified model based on evaluation magnitude.
        /// </summary>
        public static WDLInfo EstimateWDLFromCentipawns(double centipawns)
        {
            double winProb = CentipawnsToWinProbability(centipawns);
            double lossProb = 100 - winProb;

            // Estimate draw probability based on evaluation magnitude
            // Near equal positions have higher draw probability
            double absCp = Math.Abs(centipawns);
            double drawProb;

            if (absCp < 20)
                drawProb = 50; // Very equal = high draw chance
            else if (absCp < 50)
                drawProb = 40;
            else if (absCp < 100)
                drawProb = 25;
            else if (absCp < 200)
                drawProb = 15;
            else if (absCp < 400)
                drawProb = 8;
            else
                drawProb = 3; // Large advantage = low draw chance

            // Redistribute the draw probability from win/loss
            double totalWL = winProb + lossProb - drawProb;
            double winRatio = winProb / (winProb + lossProb);
            winProb = totalWL * winRatio;
            lossProb = totalWL * (1 - winRatio);

            // Convert to per mille
            return new WDLInfo(
                (int)(winProb * 10),
                (int)(drawProb * 10),
                (int)(lossProb * 10)
            );
        }

        /// <summary>
        /// The one ladder for an evaluation in words, shared by the "Position:" header and the move
        /// explanations, in pawns for the side spoken for: the usual =, ⩲, ±, +− steps at 0.30, 0.70
        /// and 1.50 — "equal position", "slight edge", "clear advantage", "winning position", and
        /// the same downwards. Nothing about sharpness: an evaluation alone can't tell.
        /// </summary>
        public static string Describe(double pawnsForSide) => pawnsForSide switch
        {
            >= 1.50 => "winning position",
            >= 0.70 => "clear advantage",
            >= 0.30 => "slight edge",
            > -0.30 => "equal position",
            > -0.70 => "slight disadvantage",
            > -1.50 => "clear disadvantage",
            _ => "losing position",
        };

        /// <summary>Header colour for a ladder label: calmer for an equal game, warmer as it tilts.</summary>
        public static System.Drawing.Color GetCharacterColor(string label, bool isDarkMode = false) => label switch
        {
            "winning position" or "losing position" => isDarkMode ? System.Drawing.Color.OrangeRed : System.Drawing.Color.Firebrick,
            "clear advantage" or "clear disadvantage" => isDarkMode ? System.Drawing.Color.Orange : System.Drawing.Color.SaddleBrown,
            "slight edge" or "slight disadvantage" => isDarkMode ? System.Drawing.Color.Gold : System.Drawing.Color.DimGray,
            _ => isDarkMode ? System.Drawing.Color.LightBlue : System.Drawing.Color.SteelBlue,
        };
    }
}
