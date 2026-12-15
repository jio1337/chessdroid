using System.Globalization;
using System.Diagnostics;
using System.Text.RegularExpressions;
using ChessDroid.Models;

namespace ChessDroid.Services
{
    public static class PgnImportService
    {
        private static readonly Regex PgnEvalCommentRegex    = new(@"\[([+-]?\d+\.?\d*)\]", RegexOptions.Compiled);
        private static readonly Regex StripMovesRegex        = new(@",?\s*\d+\.", RegexOptions.Compiled);
        private static readonly Regex MoveTokenPrefixRegex   = new(@"^\d+\.+", RegexOptions.Compiled);
        private static readonly char[] SanTokenWhitespace = { ' ', '\t', '\r', '\n' };

        /// <summary>A PGN's [Opening "..."] tag; group 1 is its value ("ECO — Name" for the catalog's).</summary>
        public static readonly Regex OpeningHeaderRegex = new(@"\[Opening ""([^""]+)""\]", RegexOptions.Compiled);

        /// <summary>The SAN moves of a move text ("1. e4 e5 2. Nf3"), without move numbers or a result.</summary>
        public static List<string> FilterSanTokens(string sanMoves)
            => sanMoves.Split(SanTokenWhitespace, StringSplitOptions.RemoveEmptyEntries)
                       .Select(t => MoveTokenPrefixRegex.Replace(t, ""))   // "1." goes, "1.h4" keeps its move
                       .Where(t => t != "" &&
                                    t != "1-0" && t != "0-1" && t != "1/2-1/2" && t != "*")
                       .ToList();

        // Pure PGN text helpers live in Core (PgnText); these forward for existing callers.
        public static Dictionary<string, string> ParseHeaders(string pgn) => PgnText.ParseHeaders(pgn);
        public static List<(char type, string value)> TokenizeMoveText(string moveText) => PgnText.TokenizeMoveText(moveText);
        public static string StripAnnotationSymbols(string san) => PgnText.StripAnnotationSymbols(san);
        public static string NormalizeCheckSuffix(string san, string fenAfter) => PgnText.NormalizeCheckSuffix(san, fenAfter);
        public static string GetNagForSymbol(string symbol) => PgnText.GetNagForSymbol(symbol);
        public static string GetSymbolForNag(string nag) => PgnText.GetSymbolForNag(nag);
        public static string GetInlineSymbol(string san) => PgnText.GetInlineSymbol(san);

        /// <summary>Delegates to the Core converter (this used to be a second, identical copy).</summary>
        public static string? ConvertSanToUci(string san, string fen, bool chess960 = false) => ChessNotationService.ConvertSanToUci(san, fen, chess960);

        public static string StripMovesFromOpeningName(string name)
        {
            var m = StripMovesRegex.Match(name);
            return m.Success ? name[..m.Index].TrimEnd(',', ' ') : name;
        }


        public static MoveQualityAnalyzer.MoveQuality GetQualityForSymbol(string symbol) => symbol switch
        {
            "!!" => MoveQualityAnalyzer.MoveQuality.Brilliant,
            "!"  => MoveQualityAnalyzer.MoveQuality.Precise,
            "?!" => MoveQualityAnalyzer.MoveQuality.Inaccuracy,
            "?"  => MoveQualityAnalyzer.MoveQuality.Mistake,
            "??" => MoveQualityAnalyzer.MoveQuality.Blunder,
            _    => MoveQualityAnalyzer.MoveQuality.Best
        };

        public static string BuildPgnComment(MoveReviewResult result)
        {
            string eval = $"[{result.EvalAfter.ToString("+0.00;-0.00", System.Globalization.CultureInfo.InvariantCulture)}]";
            string label = result.Quality switch
            {
                MoveQualityAnalyzer.MoveQuality.Brilliant  => "Brilliant",
                MoveQualityAnalyzer.MoveQuality.Precise    => "Precise",
                MoveQualityAnalyzer.MoveQuality.Best       => "Best",
                MoveQualityAnalyzer.MoveQuality.Excellent  => "Excellent",
                MoveQualityAnalyzer.MoveQuality.Good       => "Good",
                MoveQualityAnalyzer.MoveQuality.Book       => "Book",
                MoveQualityAnalyzer.MoveQuality.Inaccuracy => "Inaccuracy",
                MoveQualityAnalyzer.MoveQuality.Mistake    => "Mistake",
                MoveQualityAnalyzer.MoveQuality.Blunder    => "Blunder",
                MoveQualityAnalyzer.MoveQuality.Forced     => "Forced",
                _ => "Best"
            };
            return $"{{ {eval} {label} }}";
        }

        public static double? ParseEvalFromComment(string comment)
        {
            var m = PgnEvalCommentRegex.Match(comment);
            if (!m.Success) return null;
            return double.TryParse(m.Groups[1].Value.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : (double?)null;
        }

        public static MoveQualityAnalyzer.MoveQuality ParseQualityFromComment(string comment)
        {
            if (comment.Contains("Brilliant"))  return MoveQualityAnalyzer.MoveQuality.Brilliant;
            if (comment.Contains("Precise"))    return MoveQualityAnalyzer.MoveQuality.Precise;
            if (comment.Contains("Blunder"))    return MoveQualityAnalyzer.MoveQuality.Blunder;
            if (comment.Contains("Mistake"))    return MoveQualityAnalyzer.MoveQuality.Mistake;
            if (comment.Contains("Inaccuracy")) return MoveQualityAnalyzer.MoveQuality.Inaccuracy;
            if (comment.Contains("Book"))       return MoveQualityAnalyzer.MoveQuality.Book;
            if (comment.Contains("Excellent"))  return MoveQualityAnalyzer.MoveQuality.Excellent;
            if (comment.Contains("Forced"))     return MoveQualityAnalyzer.MoveQuality.Forced;
            if (comment.Contains("Good"))       return MoveQualityAnalyzer.MoveQuality.Good;
            return MoveQualityAnalyzer.MoveQuality.Best;
        }

        public static string SerializeCachedAnalysis(CachedAnalysis ca)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"[%cda d={ca.Depth}");
            if (!string.IsNullOrEmpty(ca.BestMove))   sb.Append(CultureInfo.InvariantCulture, $";b={ca.BestMove}");
            if (!string.IsNullOrEmpty(ca.Evaluation)) sb.Append(CultureInfo.InvariantCulture, $";e={ca.Evaluation}");
            if (ca.PVs.Count > 0)         sb.Append(CultureInfo.InvariantCulture, $";v={string.Join("~", ca.PVs)}");
            if (ca.Evaluations.Count > 0) sb.Append(CultureInfo.InvariantCulture, $";f={string.Join("~", ca.Evaluations)}");
            if (ca.WDL != null)           sb.Append(CultureInfo.InvariantCulture, $";w={ca.WDL.Win}/{ca.WDL.Draw}/{ca.WDL.Loss}");
            sb.Append(']');
            return $"{{ {sb} }}";
        }

        public static CachedAnalysis? DeserializeCachedAnalysis(string comment)
        {
            if (!comment.StartsWith("[%cda ", StringComparison.Ordinal) || !comment.EndsWith(']')) return null;
            string inner = comment.Substring(6, comment.Length - 7);
            var ca = new CachedAnalysis();
            foreach (var field in inner.Split(';'))
            {
                int eq = field.IndexOf('=');
                if (eq < 0) continue;
                string key = field.Substring(0, eq);
                string val = field.Substring(eq + 1);
                switch (key)
                {
                    case "d": if (int.TryParse(val, out int d)) ca.Depth = d; break;
                    case "b": ca.BestMove = val; break;
                    case "e": ca.Evaluation = val; break;
                    case "v": ca.PVs = val.Split('~').Where(x => !string.IsNullOrEmpty(x)).ToList(); break;
                    case "f": ca.Evaluations = val.Split('~').Where(x => !string.IsNullOrEmpty(x)).ToList(); break;
                    case "w":
                        var wp = val.Split('/');
                        if (wp.Length == 3 &&
                            int.TryParse(wp[0], out int win) &&
                            int.TryParse(wp[1], out int draw) &&
                            int.TryParse(wp[2], out int loss))
                            ca.WDL = new WDLInfo(win, draw, loss);
                        break;
                }
            }
            return ca.Depth > 0 ? ca : null;
        }
    }
}
