using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>One move's PGN annotation as written: its NAG ("$3") and last comment.</summary>
    public sealed record PgnMoveAnnotation(MoveNode Node, string Nag, string Comment);

    /// <summary>A game read from PGN text.</summary>
    public sealed class PgnGame
    {
        public Dictionary<string, string> Headers { get; init; } = new();
        public string StartFen { get; init; } = GameSession.StartingFen;
        public bool Chess960 { get; init; }
        /// <summary>The moves; CurrentNode is wherever reading ended (call GoToStart to rewind).</summary>
        public MoveTree Tree { get; init; } = new(GameSession.StartingFen);
        /// <summary>Every applied move in reading order, with its NAG and comment ("" if none).</summary>
        public List<PgnMoveAnnotation> Annotations { get; } = new();
        /// <summary>chessdroid's cached engine analysis ("[%cda ...]" comments), per move.</summary>
        public List<(MoveNode Node, string Comment)> CachedAnalysisComments { get; } = new();
        public int SkippedMoves { get; set; }
        /// <summary>The first few moves that could not be read.</summary>
        public List<string> SkippedSamples { get; } = new();
        public bool HasAnnotations => Annotations.Any(a => a.Nag.Length > 0 || a.Comment.Length > 0);
    }

    /// <summary>
    /// Reads a PGN game (headers, main line, nested variations, NAGs, comments) into a
    /// <see cref="MoveTree"/>. Pure, moved out of AnalysisBoardForm.ImportPgn with the same
    /// rules: a move whose SAN cannot be converted is skipped (and counted), check marks are
    /// set from the position, a Chess960 game is recognised from [Variant] or its FEN.
    /// </summary>
    public static class PgnReader
    {
        public static PgnGame Read(string pgn)
        {
            // Headers: the bracketed lines before the move text.
            var headers = new Dictionary<string, string>();
            var lines = pgn.Split('\n');
            int moveTextStart = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    int keyEnd = line.IndexOf(' ');
                    if (keyEnd > 1)
                    {
                        string key = line.Substring(1, keyEnd - 1);
                        int valueStart = line.IndexOf('"') + 1;
                        int valueEnd = line.LastIndexOf('"');
                        if (valueStart > 0 && valueEnd > valueStart)
                            headers[key] = line.Substring(valueStart, valueEnd - valueStart);
                    }
                    moveTextStart = i + 1;
                }
                else if (!string.IsNullOrWhiteSpace(line))
                {
                    moveTextStart = i;
                    break;
                }
            }

            string startFen = headers.TryGetValue("FEN", out var fenValue) ? fenValue : GameSession.StartingFen;

            // Chess960 game (Lichess/Chess.com write [Variant "Chess960"]): castling is read from
            // the real king/rook squares.
            bool chess960 = (headers.TryGetValue("Variant", out var variant) &&
                             (variant.Contains("960", StringComparison.Ordinal) ||
                              variant.Contains("fischer", StringComparison.OrdinalIgnoreCase))) ||
                            Chess960Service.IsChess960Position(startFen);

            var game = new PgnGame { Headers = headers, StartFen = startFen, Chess960 = chess960, Tree = new MoveTree(startFen) };
            var tree = game.Tree;

            // Line breaks are kept: a ";" comment runs to the end of its line. (The lines used to
            // be joined with spaces first, so one ";" comment swallowed the rest of the game.)
            string moveText = string.Join("\n", lines.Skip(moveTextStart)).Replace("\r", " ");
            string currentFen = startFen;
            MoveNode? lastAppliedNode = null;
            // Variation stack: tree position when entering ( ... ) blocks
            var variationStack = new Stack<(MoveNode node, string fen, MoveNode? lastNode)>();

            foreach (var (type, value) in PgnText.TokenizeMoveText(moveText))
            {
                if (type == '(')
                {
                    // A variation starts from the position before the last move.
                    variationStack.Push((tree.CurrentNode, currentFen, lastAppliedNode));
                    if (tree.CurrentNode.Parent != null)
                    {
                        tree.GoToNode(tree.CurrentNode.Parent);
                        currentFen = tree.CurrentNode.FEN;
                    }
                    lastAppliedNode = null;
                    continue;
                }
                if (type == ')')
                {
                    if (variationStack.Count > 0)
                    {
                        var (savedNode, savedFen, savedLast) = variationStack.Pop();
                        tree.GoToNode(savedNode);
                        currentFen = savedFen;
                        lastAppliedNode = savedLast;
                    }
                    continue;
                }
                if (type == 'M')
                {
                    string? uciMove = ChessNotationService.ConvertSanToUci(value, currentFen, chess960);
                    if (uciMove == null)
                    {
                        game.SkippedMoves++;
                        if (game.SkippedSamples.Count < 5) game.SkippedSamples.Add(value);
                        continue;
                    }
                    var session = new GameSession { Chess960Mode = chess960 };
                    session.LoadFen(currentFen);
                    session.ExecuteMove(uciMove);
                    string newFen = session.GetFen();
                    // Check mark from the position, not the PGN's text (old records write mate as "+").
                    tree.AddMove(uciMove, PgnText.NormalizeCheckSuffix(value, newFen), newFen);
                    currentFen = newFen;
                    lastAppliedNode = tree.CurrentNode;
                    game.Annotations.Add(new PgnMoveAnnotation(lastAppliedNode, "", ""));
                }
                else if (type == 'N' && lastAppliedNode != null && game.Annotations.Count > 0)
                {
                    game.Annotations[^1] = game.Annotations[^1] with { Nag = value };
                }
                else if (type == 'C' && lastAppliedNode != null && game.Annotations.Count > 0)
                {
                    if (value.StartsWith("[%cda ", StringComparison.Ordinal))
                        game.CachedAnalysisComments.Add((lastAppliedNode, value));
                    else
                        game.Annotations[^1] = game.Annotations[^1] with { Comment = value };
                }
            }
            return game;
        }
    }
}
