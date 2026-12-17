using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// The "Endgame:" section of the analysis: which ending it is, and up to three facts about this very
    /// position. Nothing general ("rook endgame (technical)", removed in 2026-05 for teaching nothing):
    /// each line is worked out from the board, and one that says who wins or draws is left out when the
    /// engine disagrees.
    /// </summary>
    public static class EndgameAnalysis
    {
        public sealed record Report(string Title, IReadOnlyList<string> Notes);

        private const int MaxNotes = 3;

        /// <summary>Count total pieces on the board (excluding kings).</summary>
        public static int CountTotalPieces(ChessBoard board)
        {
            int count = 0;
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    if (board.GetPiece(r, c) is var p && p != '.' && char.ToUpperInvariant(p) != 'K')
                        count++;
            return count;
        }

        /// <summary>Six pieces or fewer besides the kings.</summary>
        public static bool IsEndgame(int pieceCount) => pieceCount <= 6;

        /// <summary>
        /// The ending on the board, or null when it isn't one yet: at most four pieces besides kings and
        /// pawns, and no queen next to other pieces. <paramref name="evaluation"/> is the engine's, White's view.
        /// </summary>
        public static Report? Describe(string fen, string? evaluation)
        {
            try
            {
                string[] parts = fen.Split(' ');
                var pos = new Position(ChessBoard.FromFEN(fen), parts.ElementAtOrDefault(1) != "b", MovesExplanation.ParseEvaluation(evaluation ?? ""));
                if (pos.White.King.r < 0 || pos.Black.King.r < 0 || !pos.IsEnding) return null;
                return new Report(Title(pos), Notes(pos).Take(MaxNotes).ToList());
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "EndgameAnalysis.Describe"); return null; }
        }

        private sealed class Side
        {
            public bool IsWhite;
            public (int r, int c) King = (-1, -1);
            public readonly List<(int r, int c)> Pawns = new(), Passed = new();
            public readonly List<(PieceType type, int r, int c)> Officers = new();
            public string Name => IsWhite ? "White" : "Black";
            public int Forward => IsWhite ? -1 : 1;
            public int QueeningRow => IsWhite ? 0 : 7;
            public int Steps((int r, int c) pawn) => Math.Abs(pawn.r - QueeningRow);
            public int Count(PieceType t) => Officers.Count(o => o.type == t);
            public int Value => Officers.Sum(o => ChessUtilities.GetMaterialValue(o.type));
            public bool Only(PieceType t, int count) => Officers.Count == count && Count(t) == count;
        }

        private sealed class Position
        {
            public readonly ChessBoard Board;
            public readonly Side White = new() { IsWhite = true }, Black = new();
            public readonly bool WhiteToMove;
            public readonly double? Eval;

            public Position(ChessBoard board, bool whiteToMove, double? eval)
            {
                Board = board; WhiteToMove = whiteToMove; Eval = eval;
                for (int r = 0; r < 8; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        char p = board.GetPiece(r, c);
                        if (p == '.') continue;
                        Side side = char.IsUpper(p) ? White : Black;
                        var type = PieceHelper.GetPieceType(p);
                        if (type == PieceType.King) side.King = (r, c);
                        else if (type == PieceType.Pawn) side.Pawns.Add((r, c));
                        else side.Officers.Add((type, r, c));
                    }
                foreach (var s in new[] { White, Black })
                    s.Passed.AddRange(s.Pawns.Where(p => PositionalEvaluation.DetectPassedPawn(board, p.r, p.c, s.IsWhite) != null &&
                                                         !s.Pawns.Any(q => q.c == p.c && s.Steps(q) < s.Steps(p)))); // the front one of doubled pawns
            }

            public Side Other(Side s) => s.IsWhite ? Black : White;
            public bool ToMove(Side s) => s.IsWhite == WhiteToMove;
            public IEnumerable<Side> Sides => new[] { White, Black };

            public bool IsEnding
            {
                get
                {
                    if (White.Officers.Count + Black.Officers.Count > 4 || White.Officers.Count + White.Pawns.Count + Black.Officers.Count + Black.Pawns.Count == 0) return false;
                    return Sides.All(s => s.Count(PieceType.Queen) == 0 || s.Officers.Count == 1);
                }
            }

            /// <summary>The engine doesn't contradict a win for this side.</summary>
            public bool MayWin(Side s) => Eval is not double e || (s.IsWhite ? e : -e) >= 1.5;
            /// <summary>The engine doesn't contradict a draw.</summary>
            public bool MayDraw => Eval is not double e || Math.Abs(e) < 1.5;
        }

        private static int Distance((int r, int c) a, (int r, int c) b) => Math.Max(Math.Abs(a.r - b.r), Math.Abs(a.c - b.c));
        private static char File(int c) => (char)('a' + c);
        private static string Name((int r, int c) s) => ChessUtilities.GetSquareName(s.r, s.c);
        private static bool IsLight(int r, int c) => (r + c) % 2 == 0; // a8 (0,0) is light
        private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
        private static string Word(int n) => n switch { 1 => "a pawn", 2 => "two pawns", 3 => "three pawns", 4 => "four pawns", _ => $"{n} pawns" };

        // ── The ending's name ────────────────────────────────────────────────

        private static string Title(Position pos)
        {
            Side w = pos.White, b = pos.Black;
            string pawns = w.Pawns.Count == b.Pawns.Count
                ? w.Pawns.Count == 0 ? "" : $", {Count(w.Pawns.Count, "pawn")} each"
                : $", {(w.Pawns.Count > b.Pawns.Count ? w : b).Name} {Word(Math.Abs(w.Pawns.Count - b.Pawns.Count))} up";
            string unequal = w.Pawns.Count + b.Pawns.Count == 0 ? "" : $", pawns {w.Pawns.Count}–{b.Pawns.Count}";

            string Pieces(Side s) => s.Officers.Count == 0
                ? s.Pawns.Count switch { 0 => "king", 1 => "pawn", var n => Count(n, "pawn") }
                : string.Join(" and ", s.Officers.GroupBy(o => o.type).OrderByDescending(g => ChessUtilities.GetMaterialValue(g.Key)).ThenBy(g => g.Key)
                    .Select(g => g.Count() == 1 ? ChessUtilities.GetPieceName(g.Key) : $"two {ChessUtilities.GetPieceName(g.Key)}s"));

            if (w.Officers.Count == 0 && b.Officers.Count == 0) return $"pawn ending{pawns}";
            string ws = Pieces(w), bs = Pieces(b);
            if (ws == bs)
            {
                if (w.Only(PieceType.Bishop, 1))
                    return (SameBishops(w, b) ? "same-coloured bishops" : "opposite-coloured bishops") + pawns;
                string name = w.Officers.Count == 1 ? $"{ws} ending"
                    : w.Only(PieceType.Rook, 2) ? "double-rook ending" : $"{ws} each";
                return name + pawns;
            }
            // The stronger side first: "rook against bishop, pawns 2–3".
            bool whiteFirst = w.Value != b.Value ? w.Value > b.Value : true;
            string first = whiteFirst ? ws : bs, second = whiteFirst ? bs : ws;
            Side strong = whiteFirst ? w : b, weak = whiteFirst ? b : w;
            if (weak.Officers.Count == 0)
                return strong.Pawns.Count == 0 ? $"{first} against {second}" : $"{first} and {(strong.Pawns.Count == 1 ? "pawn" : Count(strong.Pawns.Count, "pawn"))} against {(weak.Pawns.Count == 0 ? "king" : second)}";
            return $"{first} against {second}{(w.Value == b.Value ? pawns : unequal)}";
        }

        private static bool SameBishops(Side w, Side b)
        {
            var (x, y) = (w.Officers.First(o => o.type == PieceType.Bishop), b.Officers.First(o => o.type == PieceType.Bishop));
            return IsLight(x.r, x.c) == IsLight(y.r, y.c);
        }

        // ── Facts about the position, the most telling first ─────────────────

        private static IEnumerable<string> Notes(Position pos)
        {
            if (KingAndPawn(pos) is { } kpk) { foreach (string n in kpk) yield return n; yield break; }
            if (BareKing(pos) is string mate) { yield return mate; yield break; }
            if ((WrongBishop(pos) ?? RookAndPawn(pos) ?? QueenAgainstPawn(pos)) is string known) { yield return known; yield break; }
            foreach (var note in new[] { PawnRace(pos), Opposition(pos), OppositeBishops(pos) })
                if (note != null) yield return note;
            if (pos.White.Pawns.Count + pos.Black.Pawns.Count == 1) yield break; // the only pawn: everyone sees it
            foreach (string n in PassedPawns(pos)) yield return n;
            if (Majority(pos) is string majority) yield return majority;
            if (BishopPawns(pos) is string bad) yield return bad;
        }

        /// <summary>King and pawn against king, from the solved table; and whether the result hangs on the move.</summary>
        private static List<string>? KingAndPawn(Position pos)
        {
            if (pos.White.Officers.Count + pos.Black.Officers.Count > 0 || pos.White.Pawns.Count + pos.Black.Pawns.Count != 1) return null;
            Side s = pos.White.Pawns.Count == 1 ? pos.White : pos.Black, d = pos.Other(s);
            var pawn = s.Pawns[0];
            int Square((int r, int c) x) => (s.IsWhite ? 7 - x.r : x.r) * 8 + x.c;
            bool? now = KpkTable.Wins(pos.ToMove(s), Square(s.King), Square(d.King), Square(pawn));
            bool? other = KpkTable.Wins(!pos.ToMove(s), Square(s.King), Square(d.King), Square(pawn));
            if (now is not bool wins) return null;

            var notes = new List<string>();
            bool rookPawn = pawn.c is 0 or 7;
            string corner = Name((s.QueeningRow, pawn.c));
            if (wins)
            {
                string why = PawnCantBeCaught(pos, s, pawn) ? $"the pawn can't be caught, it promotes in {Count(s.Steps(pawn) - (DoubleStep(pos, s, pawn) ? 1 : 0), "move")}"
                    : rookPawn ? $"{d.Name}'s king can't hold {corner}"
                    : KeySquares(s, pawn).Contains(s.King) ? $"the king is on a key square ({string.Join(", ", KeySquares(s, pawn).OrderBy(k => k.r * (s.IsWhite ? 1 : -1)).ThenBy(k => k.c).Select(Name).Take(6))})"
                    : "the king gets in front of the pawn";
                notes.Add($"{s.Name} wins: {why}");
            }
            else
                notes.Add("draw: " + (rookPawn ? $"{d.Name}'s king holds {corner}, or shuts {s.Name}'s in front of the pawn"
                    : Distance(d.King, pawn) == 1 && pos.ToMove(d) && Distance(s.King, pawn) > 1 ? "the pawn falls"
                    : $"{d.Name}'s king stays in front of the pawn"));
            if (other is bool turned && turned != wins)
                notes.Add($"the move decides: with {(pos.ToMove(s) ? d : s).Name} to move, {(turned ? $"{s.Name} would win" : "it would be a draw")}");
            return notes;
        }

        /// <summary>The squares from which the king forces the pawn home: two ranks ahead of it on three files; from the fifth rank on, one rank ahead too.</summary>
        private static List<(int r, int c)> KeySquares(Side s, (int r, int c) pawn)
        {
            var squares = new List<(int r, int c)>();
            int advanced = 7 - s.Steps(pawn); // 1 on its home rank, 6 a step from promoting
            foreach (int ahead in advanced >= 4 ? new[] { 1, 2 } : new[] { 2 })
                for (int c = pawn.c - 1; c <= pawn.c + 1; c++)
                {
                    int r = pawn.r + ahead * s.Forward;
                    if (r is >= 0 and < 8 && c is >= 0 and < 8) squares.Add((r, c));
                }
            return squares;
        }

        /// <summary>One side has nothing but its king, the other no pawns: whether mate can be forced.</summary>
        private static string? BareKing(Position pos)
        {
            foreach (var s in pos.Sides)
            {
                Side d = pos.Other(s);
                if (d.Officers.Count + d.Pawns.Count > 0 || s.Pawns.Count > 0 || s.Officers.Count == 0) continue;
                // A piece left hanging changes everything.
                if (pos.ToMove(d) && s.Officers.Any(o => Distance(d.King, (o.r, o.c)) == 1 && !ChessUtilities.IsSquareDefended(pos.Board, o.r, o.c, s.IsWhite))) return null;
                if (s.Count(PieceType.Queen) + s.Count(PieceType.Rook) > 0)
                    return !pos.MayWin(s) ? null : s.Only(PieceType.Queen, 1) ? $"{s.Name} mates in 10 moves at most: drive the king to the edge, but always leave it a move"
                        : s.Only(PieceType.Rook, 1) ? $"{s.Name} mates in 16 moves at most: the rook shuts the king in and the king helps drive it to the edge"
                        : null;
                if (s.Officers.Count == 1) return $"draw: a lone {ChessUtilities.GetPieceName(s.Officers[0].type)} can't mate";
                if (s.Only(PieceType.Knight, 2)) return "draw: two knights can't force mate";
                var bishops = s.Officers.Where(o => o.type == PieceType.Bishop).Select(o => IsLight(o.r, o.c)).ToList();
                if (s.Count(PieceType.Knight) == 0 && bishops.Distinct().Count() == 1) return "draw: bishops on one colour can't mate";
                if (!pos.MayWin(s)) return null;
                if (s.Officers.Count == 2 && bishops.Count == 2) return $"{s.Name} mates in 19 moves at most: the bishops drive the king into a corner";
                if (s.Officers.Count == 2 && bishops.Count == 1) return $"{s.Name} mates in 33 moves at most, only in a corner of the bishop's colour ({(bishops[0] ? "a8 or h1" : "a1 or h8")})";
            }
            return null;
        }

        /// <summary>Rook pawns and a bishop that doesn't cover their queening square, against a lone king.</summary>
        private static string? WrongBishop(Position pos)
        {
            foreach (var s in pos.Sides)
            {
                Side d = pos.Other(s);
                if (d.Officers.Count + d.Pawns.Count > 0 || s.Pawns.Count == 0 || s.Officers.Count == 0 || s.Officers.Any(o => o.type != PieceType.Bishop)) continue;
                int file = s.Pawns[0].c;
                if (file is not (0 or 7) || s.Pawns.Any(p => p.c != file)) continue;
                var corner = (s.QueeningRow, file);
                if (s.Officers.Any(o => IsLight(o.r, o.c) == IsLight(corner.QueeningRow, file))) continue;
                int away = Distance(d.King, corner);
                string king = away == 0 ? $"{d.Name}'s king is there: draw" : away == 1 && pos.ToMove(d) ? $"{d.Name}'s king gets there: draw"
                    : $"a draw once {d.Name}'s king gets there ({Count(away, "move")} away)";
                return $"wrong bishop: it doesn't cover {Name(corner)}; {king}";
            }
            return null;
        }

        /// <summary>Rook and pawn against rook: Lucena, Philidor, or what stands between the king and the pawn.</summary>
        private static string? RookAndPawn(Position pos)
        {
            if (!pos.White.Only(PieceType.Rook, 1) || !pos.Black.Only(PieceType.Rook, 1) || pos.White.Pawns.Count + pos.Black.Pawns.Count != 1) return null;
            Side s = pos.White.Pawns.Count == 1 ? pos.White : pos.Black, d = pos.Other(s);
            var pawn = s.Pawns[0];
            var queening = (r: s.QueeningRow, pawn.c);
            var (ours, theirs) = (s.Officers[0], d.Officers[0]);
            int gap = d.King.c - pawn.c;
            bool rookPawn = pawn.c is 0 or 7;
            bool cutOff = Math.Abs(gap) >= 2 && Math.Sign(ours.c - pawn.c) == Math.Sign(gap) && Math.Abs(ours.c - pawn.c) < Math.Abs(gap);

            if (!rookPawn && s.Steps(pawn) == 1 && s.King == queening && cutOff && pos.MayWin(s))
                return $"Lucena position: {s.Name} wins with the bridge, the rook goes to the {(s.IsWhite ? "4th" : "5th")} rank to block the side checks";
            int third = s.QueeningRow - 2 * s.Forward; // three ranks in from the defender's edge
            bool Below((int r, int c) x) => (x.r - third) * -s.Forward > 0;
            if (!rookPawn && Distance(d.King, queening) <= 1 && theirs.r == third && Below(pawn) && Below(s.King) && pos.MayDraw)
                return $"Philidor position: {d.Name} draws, keeping the rook on the {(s.IsWhite ? "6th" : "3rd")} rank until the pawn gets there, then checking from behind";
            if (cutOff) return $"{d.Name}'s king is cut off from the pawn by the rook on the {File(ours.c)}-file, {Count(Math.Abs(gap), "file")} away";
            if (Math.Abs(gap) <= 1 && (d.King.r - pawn.r) * s.Forward > 0)
                return $"{d.Name}'s king stands in the pawn's way";
            return null;
        }

        /// <summary>Queen against a pawn a step from promoting: the file decides.</summary>
        private static string? QueenAgainstPawn(Position pos)
        {
            foreach (var s in pos.Sides)
            {
                Side d = pos.Other(s);
                if (!s.Only(PieceType.Queen, 1) || s.Pawns.Count > 0 || d.Officers.Count > 0 || d.Pawns.Count != 1) continue;
                var pawn = d.Pawns[0];
                if (d.Steps(pawn) != 1 || Distance(d.King, pawn) > 1) continue;
                if (pawn.c is 0 or 2 or 5 or 7)
                    return pos.Eval == null ? null : pos.MayWin(s) ? $"{s.Name} wins: the king is close enough to help the queen" : pos.MayDraw
                        ? $"draw: on the {File(pawn.c)}-file the pawn is saved by stalemate, and {s.Name}'s king is too far away" : null;
                return pos.Eval != null && pos.MayWin(s) ? $"{s.Name} wins: checks force the king in front of the pawn, and each time {s.Name}'s king comes a step closer" : null;
            }
            return null;
        }

        private static bool DoubleStep(Position pos, Side s, (int r, int c) pawn) => pawn.r == (s.IsWhite ? 6 : 1);

        /// <summary>
        /// The rule of the square: no pieces against the pawn, its way free, and their king too far from the
        /// queening square even with the move.
        /// </summary>
        private static bool PawnCantBeCaught(Position pos, Side s, (int r, int c) pawn)
        {
            Side d = pos.Other(s);
            if (d.Officers.Count > 0) return false;
            for (int r = pawn.r + s.Forward; r is >= 0 and < 8; r += s.Forward)
                if (pos.Board.GetPiece(r, pawn.c) != '.') return false;
            int moves = s.Steps(pawn) - (DoubleStep(pos, s, pawn) ? 1 : 0);
            return Distance(d.King, (s.QueeningRow, pawn.c)) > moves + (pos.ToMove(d) ? 1 : 0);
        }

        /// <summary>"White's b-pawn can't be caught: it promotes in 3 moves"; with both sides running, who is first.</summary>
        private static string? PawnRace(Position pos)
        {
            (Side s, int file, int moves)? Runner(Side s)
            {
                var best = s.Passed.Where(p => PawnCantBeCaught(pos, s, p)).Select(p => (p.c, n: s.Steps(p) - (DoubleStep(pos, s, p) ? 1 : 0))).OrderBy(x => x.n).ToList();
                return best.Count == 0 ? null : (s, best[0].c, best[0].n);
            }
            var runners = pos.Sides.Select(Runner).Where(r => r != null).Select(r => r!.Value)
                .OrderBy(r => 2 * r.moves - (pos.ToMove(r.s) ? 1 : 0)).ToList();
            if (runners.Count == 0) return null;
            var first = runners[0];
            string text = $"{first.s.Name}'s {File(first.file)}-pawn can't be caught: it promotes in {Count(first.moves, "move")}";
            return runners.Count == 1 ? text : $"{text}, {runners[1].s.Name}'s {File(runners[1].file)}-pawn in {runners[1].moves}";
        }

        /// <summary>Pawn ending, the kings face each other with one square between: the side not to move has the opposition.</summary>
        private static string? Opposition(Position pos)
        {
            if (pos.White.Officers.Count + pos.Black.Officers.Count > 0) return null;
            var (w, b) = (pos.White.King, pos.Black.King);
            if (!((w.c == b.c && Math.Abs(w.r - b.r) == 2) || (w.r == b.r && Math.Abs(w.c - b.c) == 2))) return null;
            if (pos.Board.GetPiece((w.r + b.r) / 2, (w.c + b.c) / 2) != '.') return null;
            Side mover = pos.WhiteToMove ? pos.White : pos.Black, holder = pos.Other(mover);
            // A pawn move would pass the turn back; one that just drops the pawn doesn't count.
            bool Taken(int r, int c) => holder.Pawns.Any(q => q.r + holder.Forward == r && Math.Abs(q.c - c) == 1);
            bool tempo = mover.Pawns.Any(p =>
                (p.r + mover.Forward is >= 0 and < 8 && pos.Board.GetPiece(p.r + mover.Forward, p.c) == '.' && !Taken(p.r + mover.Forward, p.c)) ||
                holder.Pawns.Any(q => q.r == p.r + mover.Forward && Math.Abs(q.c - p.c) == 1));
            return tempo ? $"{holder.Name} has the opposition, but {mover.Name} still has a pawn move to hand it back"
                : $"{holder.Name} has the opposition: {mover.Name}'s king has to give way";
        }

        private static string? OppositeBishops(Position pos)
        {
            if (!pos.White.Only(PieceType.Bishop, 1) || !pos.Black.Only(PieceType.Bishop, 1) || SameBishops(pos.White, pos.Black)) return null;
            int up = pos.White.Pawns.Count - pos.Black.Pawns.Count;
            if (up == 0 || Math.Abs(up) > 2 || !pos.MayDraw) return null;
            Side s = up > 0 ? pos.White : pos.Black, d = pos.Other(s);
            var bishop = d.Officers[0];
            return $"{Word(Math.Abs(up))} up may not be enough: {d.Name} blocks on the {(IsLight(bishop.r, bishop.c) ? "light" : "dark")} squares, which {s.Name}'s bishop can't touch";
        }

        /// <summary>The most advanced passed pawn of each side, what kind it is, and who is behind or in front of it.</summary>
        private static IEnumerable<string> PassedPawns(Position pos)
        {
            var sides = pos.Sides.Where(s => s.Passed.Count > 0).OrderBy(s => s.Passed.Min(s.Steps)).ToList();
            foreach (var s in sides)
            {
                Side d = pos.Other(s);
                if (PawnCantBeCaught(pos, s, s.Passed.OrderBy(s.Steps).First())) continue; // the race said it
                var pawn = s.Passed.OrderBy(s.Steps).First();
                bool guarded = s.Pawns.Any(p => p.r == pawn.r - s.Forward && Math.Abs(p.c - pawn.c) == 1);
                bool connected = s.Passed.Any(p => Math.Abs(p.c - pawn.c) == 1 && Math.Abs(p.r - pawn.r) <= 1);
                var others = s.Pawns.Concat(d.Pawns).Where(p => p.c != pawn.c).ToList();
                bool outside = others.Count > 0 && others.All(p => Math.Abs(p.c - pawn.c) >= 3);
                string around = Around(pos, s, d, pawn);
                int steps = s.Steps(pawn);
                // Just "a passed pawn", far from promotion: plain to see.
                if (!connected && !guarded && !outside && around == "" && steps > 2) continue;
                string kind = connected ? "connected passed pawns" : $"{(guarded ? "a protected" : outside ? "an outside" : "a")} passed {File(pawn.c)}-pawn";
                string far = steps > 4 ? "" : connected ? $", the {File(pawn.c)}-pawn {Count(steps, "step")} from promotion" : $", {Count(steps, "step")} from promotion";
                yield return $"{s.Name} has {kind}{far}{around}";
            }
        }

        private static string Around(Position pos, Side s, Side d, (int r, int c) pawn)
        {
            (bool ahead, bool behind) Rook(Side x)
            {
                foreach (var o in x.Officers.Where(o => o.type == PieceType.Rook && o.c == pawn.c))
                    if (ChessUtilities.IsLineClear(pos.Board, o.r, o.c, pawn.r, pawn.c))
                        return ((o.r - pawn.r) * s.Forward > 0, (o.r - pawn.r) * s.Forward < 0);
                return (false, false);
            }
            var front = (r: pawn.r + s.Forward, pawn.c);
            char blocker = front.r is >= 0 and < 8 ? pos.Board.GetPiece(front.r, front.c) : '.';
            if (blocker != '.' && char.IsUpper(blocker) == d.IsWhite)
                return $", blocked by {d.Name}'s {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(blocker))} on {Name(front)}";
            var (own, foe) = (Rook(s), Rook(d));
            if (own.behind) return ", its rook behind it";
            if (foe.behind) return own.ahead ? $", its rook stuck in front of it and {d.Name}'s behind it" : $", {d.Name}'s rook behind it";
            int away = Distance(d.King, (s.QueeningRow, pawn.c));
            return away > s.Steps(pawn) + 1 ? $"; {d.Name}'s king is {away} moves from {Name((s.QueeningRow, pawn.c))}" : "";
        }

        /// <summary>No passed pawn yet: the wing where one side can make one.</summary>
        private static string? Majority(Position pos)
        {
            if (pos.White.Passed.Count + pos.Black.Passed.Count > 0) return null;
            var found = new List<string>();
            foreach (var s in pos.Sides)
                foreach (bool queenside in new[] { true, false })
                {
                    int mine = s.Pawns.Count(p => p.c < 4 == queenside), theirs = pos.Other(s).Pawns.Count(p => p.c < 4 == queenside);
                    if (mine > theirs && mine - theirs == 1 && mine >= 2) found.Add($"{s.Name} {mine}–{theirs} on the {(queenside ? "queenside" : "kingside")}");
                }
            return found.Count == 0 ? null : $"pawn majority: {string.Join(", ", found)}";
        }

        /// <summary>A lone bishop whose own pawns nearly all stand on its colour.</summary>
        private static string? BishopPawns(Position pos)
        {
            foreach (var s in pos.Sides)
            {
                if (s.Count(PieceType.Bishop) != 1 || s.Pawns.Count < 4) continue;
                var bishop = s.Officers.First(o => o.type == PieceType.Bishop);
                int same = s.Pawns.Count(p => IsLight(p.r, p.c) == IsLight(bishop.r, bishop.c));
                int held = s.Pawns.Count(p => IsLight(p.r, p.c) == IsLight(bishop.r, bishop.c) && pos.Board.GetPiece(p.r + s.Forward, p.c) != '.');
                if (same * 4 >= s.Pawns.Count * 3 && held >= 2)
                    return $"{(same == s.Pawns.Count ? "all" : $"{same} of")} {s.Name}'s {s.Pawns.Count} pawns stand on its bishop's colour and limit it";
            }
            return null;
        }
    }
}
