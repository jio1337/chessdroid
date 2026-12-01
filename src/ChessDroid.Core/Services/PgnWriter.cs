using System.Globalization;
using System.Text;
using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Writes PGN: the export header lines and the move text (main line, nested variations,
    /// 80-column wrapping). Pure, moved out of AnalysisBoardForm. Each move's full token
    /// (number + SAN + NAG + comments) comes from a callback, because review annotations and
    /// cached analysis belong to the App.
    /// </summary>
    public static class PgnWriter
    {
        /// <summary>
        /// The Seven Tag Roster plus WhiteElo/BlackElo for an exported game. Event/Site/Date/Round
        /// and the Elos come from <paramref name="imported"/> (the loaded PGN's headers) when
        /// present, else chessdroid's defaults; <paramref name="whiteElo"/>/<paramref name="blackElo"/>
        /// (an engine match's profiles) win when set.
        /// </summary>
        public static IEnumerable<string> HeaderLines(IReadOnlyDictionary<string, string> imported,
            string white, string black, int whiteElo, int blackElo, DateTime now, string result = "*")
        {
            string Get(string key, string fallback)
                => imported.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;
            static string? Elo(int fromMatch, string? fromPgn)
                => fromMatch > 0 ? fromMatch.ToString(CultureInfo.InvariantCulture)
                 : int.TryParse(fromPgn, NumberStyles.Integer, CultureInfo.InvariantCulture, out int e) && e > 0
                    ? e.ToString(CultureInfo.InvariantCulture) : null;

            yield return $"[Event \"{Get("Event", "Chess Analysis")}\"]";
            yield return $"[Site \"{Get("Site", "chessdroid")}\"]";
            yield return $"[Date \"{Get("Date", now.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture))}\"]";
            yield return $"[Round \"{Get("Round", "?")}\"]";
            yield return $"[White \"{white}\"]";
            yield return $"[Black \"{black}\"]";
            yield return $"[Result \"{result}\"]";
            if (Elo(whiteElo, imported.GetValueOrDefault("WhiteElo")) is { } we) yield return $"[WhiteElo \"{we}\"]";
            if (Elo(blackElo, imported.GetValueOrDefault("BlackElo")) is { } be) yield return $"[BlackElo \"{be}\"]";
        }

        /// <summary>
        /// The move text below <paramref name="root"/>, without the result. <paramref name="token"/>
        /// turns (node, "12. Nf3" / "12... Nf6" / "Nf6") into the full token, annotations included.
        /// </summary>
        public static string MoveText(MoveNode root, Func<MoveNode, string, string> token)
        {
            var sb = new StringBuilder();
            int lineLength = 0;
            // A game that starts with Black to move opens with its number: "3... Nf6".
            AppendSubtree(root, sb, ref lineLength, showMoveNum: true, token);
            return sb.ToString();
        }

        private static void WriteToken(StringBuilder sb, ref int lineLength, string token)
        {
            if (lineLength > 0 && lineLength + token.Length + 1 > 80)
            {
                sb.AppendLine();
                lineLength = 0;
            }
            else if (sb.Length > 0)
            {
                sb.Append(' ');
                lineLength++;
            }
            sb.Append(token);
            lineLength += token.Length;
        }

        // Emits parentNode.Children[0] (the main move) then any sibling variations as (...) then recurses.
        private static void AppendSubtree(MoveNode parentNode, StringBuilder sb, ref int lineLength, bool showMoveNum,
                                          Func<MoveNode, string, string> token)
        {
            if (parentNode.Children.Count == 0) return;
            var main = parentNode.Children[0];

            string cleanSan = PgnText.StripAnnotationSymbols(main.SanMove);
            string moveStr = main.IsWhiteMove
                ? $"{main.MoveNumber}. {cleanSan}"
                : (showMoveNum ? $"{main.MoveNumber}... {cleanSan}" : cleanSan);
            WriteToken(sb, ref lineLength, token(main, moveStr));

            bool hadVariations = parentNode.Children.Count > 1;
            for (int i = 1; i < parentNode.Children.Count; i++)
            {
                WriteToken(sb, ref lineLength, "(");
                AppendVariation(parentNode.Children[i], sb, ref lineLength, token);
                WriteToken(sb, ref lineLength, ")");
            }

            // After a variation block, black's next move needs a move number to re-establish context.
            bool nextNeedsNum = hadVariations && main.Children.Count > 0 && !main.Children[0].IsWhiteMove;
            AppendSubtree(main, sb, ref lineLength, nextNeedsNum, token);
        }

        // Emits a variation starting at varNode (always shows move number, handles nesting).
        private static void AppendVariation(MoveNode varNode, StringBuilder sb, ref int lineLength,
                                            Func<MoveNode, string, string> token)
        {
            string cleanSan = PgnText.StripAnnotationSymbols(varNode.SanMove);
            string moveStr = varNode.IsWhiteMove
                ? $"{varNode.MoveNumber}. {cleanSan}"
                : $"{varNode.MoveNumber}... {cleanSan}";
            WriteToken(sb, ref lineLength, token(varNode, moveStr));

            // The rest of the variation, including alternatives to its next move, is written by
            // AppendSubtree, after the move they replace. (This used to write those alternatives
            // here too, before that move: "2... d5 ( 3. Nc3 ) 3. exd5 ( 3. Nc3 )". The first copy
            // replaced the wrong move, so re-importing it skipped moves.)
            AppendSubtree(varNode, sb, ref lineLength, showMoveNum: false, token);
        }
    }
}
