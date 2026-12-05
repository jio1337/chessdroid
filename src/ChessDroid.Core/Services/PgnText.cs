using System.Text.RegularExpressions;
using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// PGN text helpers: headers, move-text tokens, annotation symbols and NAGs, check marks.
    /// Pure; moved from the App's PgnImportService (which forwards here) so PGN reading and
    /// writing can live in Core.
    /// </summary>
    public static class PgnText
    {
        private static readonly Regex PgnMoveNumberRegex   = new(@"^\d+\.+$", RegexOptions.Compiled);
        private static readonly Regex PgnAttachedMoveRegex = new(@"^\d+\.+(.+)$", RegexOptions.Compiled);
        private static readonly string[] Symbols = { "!!", "??", "!?", "?!", "!", "?" };

        public static Dictionary<string, string> ParseHeaders(string pgn)
        {
            var headers = new Dictionary<string, string>();
            foreach (var line in pgn.Split('\n'))
            {
                string l = line.Trim();
                if (!l.StartsWith('[') || !l.EndsWith(']')) continue;
                int keyEnd = l.IndexOf(' ');
                if (keyEnd <= 1) continue;
                string key = l.Substring(1, keyEnd - 1);
                int vs = l.IndexOf('"') + 1;
                int ve = l.LastIndexOf('"');
                if (vs > 0 && ve > vs)
                    headers[key] = l.Substring(vs, ve - vs);
            }
            return headers;
        }

        /// <summary>
        /// The game's length in moves, numbered as a move list numbers them (a game ending
        /// 36.Qxf6+ has 36; one set up from a position counts the moves played from there).
        /// Counts the main line's moves without replaying them (fast enough for a whole
        /// library); null when there are none.
        /// </summary>
        public static int? MainLineMoveCount(string pgn)
        {
            var headers = ParseHeaders(pgn);
            bool blackStarts = headers.TryGetValue("FEN", out var fen)
                               && fen.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } fields
                               && fields[1] == "b";

            // The move text: what follows the header lines.
            var lines = pgn.Split('\n');
            int start = 0;
            while (start < lines.Length && (lines[start].Trim() is var l && (l.Length == 0 || (l.StartsWith('[') && l.EndsWith(']')))))
                start++;

            int plies = 0, depth = 0;
            foreach (var (type, _) in TokenizeMoveText(string.Join('\n', lines, start, lines.Length - start)))
            {
                if (type == '(') depth++;
                else if (type == ')') depth = Math.Max(0, depth - 1);
                else if (type == 'M' && depth == 0) plies++;
            }
            if (plies == 0) return null;
            return blackStarts ? plies / 2 + 1 : (plies + 1) / 2;
        }

        // Returns tokens: 'M'=move, 'N'=NAG ($3 etc), 'C'=comment text, '(' and ')' = variation bounds
        public static List<(char type, string value)> TokenizeMoveText(string moveText)
        {
            var tokens = new List<(char, string)>();
            int i = 0, len = moveText.Length;
            while (i < len)
            {
                char c = moveText[i];
                if (c == '{')
                {
                    int end = moveText.IndexOf('}', i + 1);
                    if (end < 0) end = len;   // never closed: it runs to the end of the text
                    // A comment can span lines; it reads as one line of text.
                    tokens.Add(('C', moveText.Substring(i + 1, end - i - 1).Replace('\r', ' ').Replace('\n', ' ').Trim()));
                    i = end + 1;
                }
                else if (c == '(')
                {
                    tokens.Add(('(', ""));
                    i++;
                }
                else if (c == ')')
                {
                    tokens.Add((')', ""));
                    i++;
                }
                else if (c == ';')
                {
                    while (i < len && moveText[i] != '\n') i++;
                }
                else if (c == '$')
                {
                    int start = i++;
                    while (i < len && char.IsDigit(moveText[i])) i++;
                    tokens.Add(('N', moveText.Substring(start, i - start)));
                }
                else if (char.IsWhiteSpace(c))
                {
                    i++;
                }
                else
                {
                    int start = i;
                    while (i < len && !char.IsWhiteSpace(moveText[i]) &&
                           moveText[i] != '{' && moveText[i] != '(' && moveText[i] != ')' &&
                           moveText[i] != '$' && moveText[i] != ';')
                        i++;
                    string token = moveText.Substring(start, i - start);
                    if (token == "1-0" || token == "0-1" || token == "1/2-1/2" || token == "*")
                        continue;
                    if (PgnMoveNumberRegex.IsMatch(token)) continue;
                    var am = PgnAttachedMoveRegex.Match(token);
                    if (am.Success) token = am.Groups[1].Value.TrimStart('.');
                    if (!string.IsNullOrEmpty(token))
                        tokens.Add(('M', token));
                }
            }
            return tokens;
        }

        public static string StripAnnotationSymbols(string san)
        {
            if (string.IsNullOrEmpty(san)) return san;
            foreach (var symbol in Symbols)
            {
                if (san.EndsWith(symbol, StringComparison.Ordinal))
                {
                    san = san.Substring(0, san.Length - symbol.Length);
                    break;
                }
            }
            return san;
        }

        public static string GetInlineSymbol(string san)
        {
            if (string.IsNullOrEmpty(san)) return "";
            foreach (var s in Symbols)
                if (san.EndsWith(s, StringComparison.Ordinal)) return s;
            return "";
        }

        public static string GetNagForSymbol(string symbol) => symbol switch
        {
            "!!" => "$3", "!" => "$1", "!?" => "$5",
            "?!" => "$6", "?" => "$2", "??" => "$4",
            _ => ""
        };

        public static string GetSymbolForNag(string nag) => nag switch
        {
            "$3" => "!!", "$1" => "!", "$5" => "!?",
            "$6" => "?!", "$2" => "?", "$4" => "??",
            _ => ""
        };

        /// <summary>
        /// The SAN as written, with its check mark set from the position it leads to:
        /// "#" for mate, "+" for check, none otherwise; annotation symbols ("!", "?!"…) are kept.
        /// Old game records often mark mate with a plain "+" (Bock–Mackenzie 1874, 13...Rxd4+),
        /// and some PGNs leave checks unmarked.
        /// </summary>
        public static string NormalizeCheckSuffix(string san, string fenAfter)
        {
            try
            {
                if (string.IsNullOrEmpty(san)) return san;
                string symbol = GetInlineSymbol(san);
                string core = StripAnnotationSymbols(san).TrimEnd('+', '#');

                string[] parts = fenAfter.Split(' ');
                var board = ChessBoard.FromFEN(fenAfter);
                bool sideToMoveWhite = parts.Length > 1 && parts[1] == "w";
                if (!MoveGenerator.IsKingInCheck(board, sideToMoveWhite)) return core + symbol;

                (int Row, int Col)? ep = parts.Length > 3 && parts[3].Length == 2 && parts[3] != "-"
                    ? ('8' - parts[3][1], parts[3][0] - 'a') : null;
                bool hasMove = MoveGenerator.GetAllLegalMovesUci(board, sideToMoveWhite,
                    new CastlingState(false, false, false, false), ep).Count > 0;
                return core + (hasMove ? "+" : "#") + symbol;
            }
            catch
            {
                return san; // keep the PGN's own text if the position can't be read
            }
        }
    }
}
