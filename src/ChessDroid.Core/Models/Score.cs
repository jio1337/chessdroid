using System.Globalization;

namespace ChessDroid.Models
{
    /// <summary>
    /// A chess engine evaluation: either a centipawn score or a mate-in-N count, never both.
    /// CHESSDROID_AUDIT.md §5.1: evaluations used to travel as hand-formatted strings
    /// ("+0.35", "Mate in -3"), built independently in 3 places inside ChessEngineService —
    /// this centralizes that one format into a single ToString(). Exactly one of Cp/Mate is
    /// set; both represent the value already from the POV the caller wants displayed (the
    /// White/Black flip happens before constructing a Score, same as it did before this
    /// struct existed — this only replaces the final formatting step, not the POV logic).
    /// </summary>
    public readonly record struct Score(int? Cp, int? Mate)
    {
        public static Score FromCentipawns(double displayCentipawns) => new((int)Math.Round(displayCentipawns), null);
        public static Score FromMate(int displayMateIn) => new(null, displayMateIn);

        /// <summary>The centipawn score in pawns (+0.35); 0 for a mate score.</summary>
        public double Pawns => (Cp ?? 0) / 100.0;

        public bool IsMate => Mate.HasValue;

        /// <summary>
        /// Reads an eval string back: ToString()'s "Mate in +3" / "Mate in -3" / "+0.35", and the
        /// short forms "#3" / "#-3" and "M3" / "+M3" / "-M3". The one place that knows the
        /// format; what a mate is worth numerically is left to each caller (an eval bar, a sort,
        /// a classification threshold each want a different number).
        /// </summary>
        public static bool TryParse(string? text, out Score score)
        {
            score = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim();

            if (s.StartsWith("Mate in", StringComparison.OrdinalIgnoreCase))
                return TryMate(s.AsSpan(7), negate: false, out score);
            if (s.StartsWith('#'))
                return TryMate(s.AsSpan(1), negate: false, out score);
            if (s.StartsWith('M'))
                return TryMate(s.AsSpan(1), negate: false, out score);
            if (s.StartsWith("+M", StringComparison.Ordinal))
                return TryMate(s.AsSpan(2), negate: false, out score);
            if (s.StartsWith("-M", StringComparison.Ordinal))
                return TryMate(s.AsSpan(2), negate: true, out score);

            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double pawns) || !double.IsFinite(pawns))
                return false;
            score = FromCentipawns(pawns * 100.0);
            return true;
        }

        private static bool TryMate(ReadOnlySpan<char> number, bool negate, out Score score)
        {
            score = default;
            if (!int.TryParse(number.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n))
                return false;
            score = FromMate(negate ? -Math.Abs(n) : n);
            return true;
        }

        public override string ToString()
        {
            if (Mate.HasValue)
            {
                int m = Mate.Value;
                return m > 0 ? $"Mate in +{m}" : m < 0 ? $"Mate in {m}" : "Mate in 0";
            }

            double pawns = (Cp ?? 0) / 100.0;
            return (pawns >= 0 ? "+" : "") + pawns.ToString("F2", CultureInfo.InvariantCulture);
        }
    }
}
