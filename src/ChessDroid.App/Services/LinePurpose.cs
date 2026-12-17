using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// What a move is for when no tactic or positional claim says it, read from the engine's line and
    /// the board: "king goes for pawn on a7", "knight heads for d5", "then wins bishop (Qxd6+)". It
    /// stands in for a bare "winning position".
    /// </summary>
    internal static class LinePurpose
    {
        /// <summary>
        /// Up to two facts about the first move of the line, or null. With <paramref name="labelled"/> the
        /// move has a label already ("controls center"), so only what the line gains is worth adding.
        /// </summary>
        public static string? Describe(string fen, string[]? plies, bool labelled)
        {
            try
            {
                if (plies == null || plies.Length == 0 || plies.Any(p => p.Length < 4)) return null;
                var session = new GameSession();
                session.LoadFen(fen);
                if (session.GetAllLegalMovesUci().Count == 1) return labelled ? null : "only legal move";

                var ctx = new Line(fen, plies);
                string? gain = KingCapture(ctx) ?? Gain(ctx) ?? PassedPawnInLine(ctx);
                if (labelled) return gain;
                string? plan = gain?.StartsWith("king goes ", StringComparison.Ordinal) == true ? null : Plan(ctx);
                // "drives king to g7" only when there is nothing better to say.
                plan ??= gain == null ? DrivesKing(ctx) : null;
                return plan == null ? gain : gain == null ? plan : $"{plan}, {gain}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LinePurpose.Describe"); return null; }
        }

        private sealed class Line
        {
            public readonly string Fen;
            public readonly string[] Plies;
            public readonly bool White;
            public readonly ChessBoard Before, After;
            public readonly (int r, int c) From, To;
            public readonly PieceType Type;
            public readonly char Piece;
            public readonly bool Capture, Check, WasInCheck, NoQueens, Endgame, PawnsOnly;

            public Line(string fen, string[] plies)
            {
                Fen = fen; Plies = plies;
                White = fen.Split(' ').ElementAtOrDefault(1) != "b";
                Before = ChessBoard.FromFEN(fen);
                After = At(1);
                From = Square(plies[0], 0); To = Square(plies[0], 2);
                Piece = Before.GetPiece(From.r, From.c);
                Type = PieceHelper.GetPieceType(Piece);
                Capture = Before.GetPiece(To.r, To.c) != '.';
                Check = ChessUtilities.IsKingInCheck(After, !White);
                WasInCheck = ChessUtilities.IsKingInCheck(Before, White);
                int officers = 0; bool queens = false;
                foreach (var (_, _, p) in Pieces(Before))
                {
                    var t = PieceHelper.GetPieceType(p);
                    if (t is PieceType.King or PieceType.Pawn) continue;
                    officers++;
                    queens |= t == PieceType.Queen;
                }
                NoQueens = !queens; PawnsOnly = officers == 0; Endgame = officers <= 4;
            }

            public ChessBoard At(int count) => MovesExplanation.BoardAfter(Fen, Plies, count);
            public bool Ours(char p) => p != '.' && char.IsUpper(p) == White;
        }

        private static (int r, int c) Square(string uci, int at) => ('8' - uci[at + 1], uci[at] - 'a');
        private static string Name((int r, int c) s) => ChessUtilities.GetSquareName(s.r, s.c);
        private static int Distance((int r, int c) a, (int r, int c) b) => Math.Max(Math.Abs(a.r - b.r), Math.Abs(a.c - b.c));
        private static bool IsPawn(char p) => PieceHelper.GetPieceType(p) == PieceType.Pawn;

        private static IEnumerable<(int r, int c, char p)> Pieces(ChessBoard board)
        {
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    if (board.GetPiece(r, c) is var p && p != '.')
                        yield return (r, c, p);
        }

        private static string San(Line l, int ply)
        {
            string san = LineMaterialOutcome.SanAt(string.Join(' ', l.Plies), l.Fen, ply);
            return san == "" ? "" : $" ({san})";
        }

        private static int Net(Line l) => LineMaterialOutcome.LineNet(l.Plies[0], l.Fen, new List<string> { string.Join(' ', l.Plies) }) ?? 0;

        /// <summary>Our king walks to one of their pawns and takes it: Kd5 Ke2 Kc6 Kd3 Kb7 Kxc4 Kxa7.</summary>
        private static string? KingCapture(Line l)
        {
            if (l.Type != PieceType.King || l.Capture || !l.NoQueens) return null;
            var at = l.To;
            for (int i = 2; i < l.Plies.Length && i <= 8; i += 2)
            {
                if (Square(l.Plies[i], 0) != at) return null; // something else moved
                at = Square(l.Plies[i], 2);
                char target = l.At(i).GetPiece(at.r, at.c);
                if (target == '.') continue;
                // The same piece stood there all along: not a recapture or a pawn that walked into it.
                return l.Before.GetPiece(at.r, at.c) == target && Net(l) >= 0
                    ? $"king goes for {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(target))} on {Name(at)}" : null;
            }
            return null;
        }

        /// <summary>"then wins bishop (Qxd6+)": the first capture of ours that puts the line ahead, and it stays ahead.</summary>
        private static string? Gain(Line l)
        {
            if (Net(l) <= 0) return null;
            for (int at = 2; at < l.Plies.Length && at <= (l.Endgame ? 6 : 4); at += 2)
            {
                var board = l.At(at);
                var (tr, tc) = Square(l.Plies[at], 2);
                var (fr, fc) = Square(l.Plies[at], 0);
                char target = board.GetPiece(tr, tc);
                if (target == '.' || l.Ours(target)) continue;
                if (MovesExplanation.GainAt(l.Fen, l.Plies, at, 0, PieceHelper.GetPieceType(target),
                        PieceHelper.GetPieceType(board.GetPiece(fr, fc))) is string won && Stays(l, at))
                {
                    // It had just taken a piece of ours there: Qxh7+ Kxh7 is a queen for a rook.
                    char lost = Square(l.Plies[at - 1], 2) == (tr, tc) ? l.At(at - 1).GetPiece(tr, tc) : '.';
                    int given = lost == '.' ? 0 : ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(lost)), taken = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(target));
                    if (given >= 3 && given >= taken) continue; // an even trade: the gain came before, or comes later
                    if (given >= 3) won = taken == 5 ? "the exchange" : $"{ChessUtilities.GetPieceName(PieceHelper.GetPieceType(target))} for {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(lost))}";
                    return $"then wins {won}{San(l, at)}";
                }
            }
            return null;
        }

        /// <summary>
        /// Whether the line is still ahead after every reply from the capture at ply <paramref name="at"/> to
        /// its end: …c5 bxc5 Rac8 a6 Nxc5 only trades pawns. A line that stops on a capture counts it only
        /// when taking back wouldn't undo it.
        /// </summary>
        private static bool Stays(Line l, int at)
        {
            int start = Balance(l.Before, l.White);
            for (int k = at + 2; k <= l.Plies.Length; k++)
                if (Balance(l.At(k), l.White) - start <= 0) return false;
            int last = l.Plies.Length - 1;
            if (last % 2 == 1) return true;
            var end = l.At(last + 1);
            var (r, c) = Square(l.Plies[last], 2);
            if (l.At(last).GetPiece(r, c) == '.' || !ChessUtilities.IsSquareDefended(end, r, c, !l.White)) return true;
            return Balance(end, l.White) - start - ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(end.GetPiece(r, c))) > 0;
        }

        private static int Balance(ChessBoard board, bool white)
            => Pieces(board).Sum(x => (char.IsUpper(x.p) == white ? 1 : -1) * ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(x.p)));

        /// <summary>"then passed b-pawn (axb4)": one of our next moves leaves a passed pawn on a file that had none, and it isn't taken at once.</summary>
        private static string? PassedPawnInLine(Line l)
        {
            if (!l.Endgame || l.Type != PieceType.Pawn) return null;
            HashSet<int> Files(ChessBoard b) => Passed(b, l.White).Select(p => p.c).ToHashSet();
            var had = Files(l.Before);
            if (Files(l.After).Except(had).Any()) return null; // this move makes it: said elsewhere
            for (int at = 2; at < l.Plies.Length && at <= 4; at += 2)
            {
                if (!IsPawn(l.At(at).GetPiece(Square(l.Plies[at], 0).r, Square(l.Plies[at], 0).c))) continue;
                var now = Files(l.At(at + 1));
                if (at + 1 < l.Plies.Length) now.IntersectWith(Files(l.At(at + 2)));
                now.ExceptWith(had);
                if (now.Count > 0) return $"then passed {(char)('a' + now.Min())}-pawn{San(l, at)}";
            }
            return null;
        }

        private static List<(int r, int c)> Passed(ChessBoard board, bool white)
            => Pieces(board).Where(x => x.p == (white ? 'P' : 'p') && PositionalEvaluation.DetectPassedPawn(board, x.r, x.c, white) != null)
                            .Select(x => (x.r, x.c)).ToList();

        private static string? Plan(Line l) => l.Type switch
        {
            PieceType.King => KingPlan(l),
            PieceType.Pawn => PawnPlan(l),
            _ => TradeOffer(l) ?? BehindPassedPawn(l) ?? MakesWay(l) ?? PreparesPush(l) ?? HeadsFor(l) ?? NewFile(l),
        };

        private static string? KingPlan(Line l)
        {
            if (Distance(l.From, l.To) > 1 || l.Ours(l.Before.GetPiece(l.To.r, l.To.c))) return null; // castling
            if (l.WasInCheck) return null;

            // Their passed pawn would have run with the king where it stood; now it is caught.
            if (l.PawnsOnly)
                foreach (var (r, c) in Passed(l.After, !l.White))
                {
                    int steps = l.White ? 7 - r : r;
                    var queening = (l.White ? 7 : 0, c);
                    if (Distance(l.To, queening) <= steps && Distance(l.From, queening) > steps)
                        return $"king catches {(char)('a' + c)}-pawn";
                }

            if (!l.NoQueens || !l.Endgame) return OffTheLine(l) ?? MakesWay(l);

            var theirs = l.After.GetKingPosition(!l.White);
            if (l.PawnsOnly && ((theirs.row == l.To.r && Math.Abs(theirs.col - l.To.c) == 2) ||
                                (theirs.col == l.To.c && Math.Abs(theirs.row - l.To.r) == 2)) &&
                l.After.GetPiece((theirs.row + l.To.r) / 2, (theirs.col + l.To.c) / 2) == '.')
                return "takes the opposition";

            foreach (var (r, c) in Passed(l.After, l.White))
                if (Distance(l.To, (r, c)) <= 1 && Distance(l.From, (r, c)) > 1)
                    return $"king supports {(char)('a' + c)}-pawn";
            foreach (var (r, c) in Passed(l.After, !l.White))
            {
                bool ahead = l.White ? l.To.r > r : l.To.r < r;
                if (l.To.c == c && ahead && l.From.c != c) return $"king blocks {(char)('a' + c)}-pawn";
            }

            // Where it goes, when the line keeps walking with it.
            var at = l.To; int walked = 0;
            for (int i = 2; i < l.Plies.Length && i <= 6 && Square(l.Plies[i], 0) == at; i += 2) { at = Square(l.Plies[i], 2); walked++; }
            if (walked >= 2 && Distance(l.From, at) >= 3) return $"king heads for {Name(at)}";
            if (Centre(l.To) < Centre(l.From) && Centre(l.To) < 3) return Centre(l.To) < 2 ? "centralizes king" : "activates king";
            return OffTheLine(l);
        }

        private static double Centre((int r, int c) s) => Math.Max(Math.Abs(s.r - 3.5), Math.Abs(s.c - 3.5));

        /// <summary>"king leaves the g-file": a rook, queen or bishop of theirs was trained on the king with at most one piece between.</summary>
        private static string? OffTheLine(Line l)
        {
            foreach (var (r, c, p) in Pieces(l.Before))
            {
                if (l.Ours(p)) continue;
                var type = PieceHelper.GetPieceType(p);
                bool straight = r == l.From.r || c == l.From.c, slanted = Math.Abs(r - l.From.r) == Math.Abs(c - l.From.c);
                if (!((straight && type is PieceType.Rook or PieceType.Queen && straight) || (slanted && type is PieceType.Bishop or PieceType.Queen && slanted))) continue;
                int between = ChessUtilities.GetSquaresBetween(r, c, l.From.r, l.From.c).Count(s => l.Before.GetPiece(s.row, s.col) != '.');
                if (between != 1) continue;
                bool still = straight ? (r == l.From.r ? l.To.r == r : l.To.c == c)
                                      : (l.From.r - r) * (l.To.c - c) == (l.From.c - c) * (l.To.r - r);
                if (still) continue;
                string line = !straight ? $"{ChessUtilities.GetPieceName(type)}'s diagonal" : c == l.From.c ? $"{(char)('a' + c)}-file" : $"{ChessUtilities.GetPieceName(type)}'s rank";
                return $"king leaves the {line}";
            }
            return null;
        }

        private static string? PawnPlan(Line l)
        {
            if (l.Capture || l.Plies[0].Length > 4) return null;
            int ahead = l.To.r + (l.White ? -1 : 1), behind = l.From.r + (l.White ? -1 : 1);
            // Their pawn could have moved up; now ours stands in its way.
            if (ahead is >= 0 and < 8 && l.After.GetPiece(ahead, l.To.c) == (l.White ? 'p' : 'P') && ahead != behind)
                return $"stops {(char)('a' + l.To.c)}-pawn";
            return PositionalEvaluation.DetectPassedPawn(l.Before, l.From.r, l.From.c, l.White) != null
                ? $"pushes passed {(char)('a' + l.To.c)}-pawn" : LetsBishopOut(l);
        }

        /// <summary>A bishop still at home had no move and now has one: e3, …d6.</summary>
        private static string? LetsBishopOut(Line l)
        {
            int home = l.White ? 7 : 0;
            foreach (int c in new[] { 2, 5 })
            {
                char b = l.After.GetPiece(home, c);
                if (!l.Ours(b) || PieceHelper.GetPieceType(b) != PieceType.Bishop) continue;
                bool CanMove(ChessBoard board) => new[] { c - 1, c + 1 }.Any(f => board.GetPiece(home + (l.White ? -1 : 1), f) == '.');
                if (CanMove(l.After) && !CanMove(l.Before)) return "lets bishop out";
            }
            return null;
        }

        /// <summary>"puts rook on the d-file": nothing said it's open, but that's where it goes. Not to escape an attack.</summary>
        private static string? NewFile(Line l)
            => l.Type == PieceType.Rook && !l.Capture && !l.Check && l.From.c != l.To.c &&
               !ChessUtilities.IsSquareAttackedBy(l.Before, l.From.r, l.From.c, !l.White)
                ? $"puts rook on the {(char)('a' + l.To.c)}-file" : null;

        /// <summary>"offers queen trade": the moved piece meets one of the same kind, guarded, and the line doesn't lose it.</summary>
        private static string? TradeOffer(Line l)
        {
            if (l.Capture || Net(l) < 0) return null;
            bool Meets(ChessBoard board, (int r, int c) s) => ChessUtilities.FindAttackers(board, s.r, s.c, !l.White)
                .Any(a => PieceHelper.GetPieceType(a.piece) == l.Type);
            return Meets(l.After, l.To) && !Meets(l.Before, l.From) && ChessUtilities.IsSquareDefended(l.After, l.To.r, l.To.c, l.White) &&
                   !l.Check ? $"offers {ChessUtilities.GetPieceName(l.Type)} trade" : null;
        }

        /// <summary>A rook goes behind a passed pawn, ours or theirs, with nothing between.</summary>
        private static string? BehindPassedPawn(Line l)
        {
            if (l.Type != PieceType.Rook || !l.Endgame || l.From.c == l.To.c) return null;
            foreach (bool white in new[] { l.White, !l.White })
                foreach (var (r, c) in Passed(l.After, white))
                    if (c == l.To.c && (white ? l.To.r > r : l.To.r < r) && ChessUtilities.IsLineClear(l.After, l.To.r, l.To.c, r, c))
                        return $"rook goes behind {(white == l.White ? "" : "their ")}passed {(char)('a' + c)}-pawn";
            return null;
        }

        /// <summary>The next move of ours steps where this piece stood: "makes way for f4".</summary>
        private static string? MakesWay(Line l)
        {
            if (l.Plies.Length < 3) return null;
            var (from, to) = (Square(l.Plies[2], 0), Square(l.Plies[2], 2));
            if (from == l.To || l.Capture) return null;
            char next = l.At(2).GetPiece(from.r, from.c);
            if (l.At(2).GetPiece(to.r, to.c) != '.' || PieceHelper.GetPieceType(next) is PieceType.King or PieceType.Knight) return null;
            bool through = to == l.From || ChessUtilities.GetSquaresBetween(from.r, from.c, to.r, to.c).Contains(l.From);
            return through ? $"makes way for {LineMaterialOutcome.SanAt(string.Join(' ', l.Plies), l.Fen, 2).TrimEnd('+', '#')}" : null;
        }

        /// <summary>The next move of ours is a pawn push to a square this piece now guards: "prepares e5".</summary>
        private static string? PreparesPush(Line l)
        {
            if (l.Plies.Length < 3) return null;
            var (from, to) = (Square(l.Plies[2], 0), Square(l.Plies[2], 2));
            if (from == l.To || from.c != to.c || !IsPawn(l.At(2).GetPiece(from.r, from.c)) || l.Plies[2].Length > 4) return null;
            return ChessUtilities.CanAttackSquare(l.After, l.To.r, l.To.c, l.Piece, to.r, to.c) &&
                   !ChessUtilities.CanAttackSquare(l.Before, l.From.r, l.From.c, l.Piece, to.r, to.c)
                ? $"prepares {Name(to)}" : null;
        }

        /// <summary>The same piece moves on to a free square: "knight heads for d5".</summary>
        private static string? HeadsFor(Line l)
        {
            if (l.Check) return null;
            for (int at = 2; at <= 4 && at < l.Plies.Length; at += 2)
            {
                if (Square(l.Plies[at - 1], 2) == l.To) return null; // taken
                if (Square(l.Plies[at], 0) != l.To) continue;
                var goal = Square(l.Plies[at], 2);
                return goal != l.From && l.At(at).GetPiece(goal.r, goal.c) == '.' &&
                       !ChessUtilities.CanAttackSquare(l.Before, l.From.r, l.From.c, l.Piece, goal.r, goal.c)
                    ? $"{ChessUtilities.GetPieceName(l.Type)} heads for {Name(goal)}" : null;
            }
            return null;
        }

        private static string? DrivesKing(Line l)
        {
            if (!l.Check || l.Plies.Length < 2) return null;
            var king = l.After.GetKingPosition(!l.White);
            return Square(l.Plies[1], 0) == (king.row, king.col) && Distance(Square(l.Plies[1], 0), Square(l.Plies[1], 2)) == 1
                ? $"drives king to {Name(Square(l.Plies[1], 2))}" : null;
        }
    }
}
