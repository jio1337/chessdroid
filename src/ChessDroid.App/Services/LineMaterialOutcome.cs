using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Reads a candidate line's own engine continuation to see whether the move simply loses
    /// material. The tactical detectors each look at one position and keep missing losses the
    /// engine already shows a ply or two later — a piece that's just taken (…Nb5 Bxb5), a
    /// capture that costs more than it wins (…Qxf1+ Qxf1), or a discovered tactic one move on
    /// (…Bxe6 Bh7+ Kh8 Rxd8). Found by the corpus audit in
    /// tests/ChessDroid.Tests.App/ExplanationAudit.
    /// </summary>
    public static class LineMaterialOutcome
    {
        private const int WindowPlies = 5;          // mover, reply, mover, reply, mover
        private const int MaxPlies = 8;             // hard cap when extending through a capture sequence
        private const int MinLoss = 2;              // net material, judged after the mover's own replies
        private const double CompensatedAbove = -0.5; // engine still has the mover ~equal or better: a sound sacrifice

        /// <summary>
        /// Returns e.g. "loses queen for rook and pawn (Rxd8)" when <paramref name="move"/>'s PV
        /// loses at least <see cref="MinLoss"/> of material within <see cref="WindowPlies"/>
        /// plies and the engine doesn't consider it compensated; "still loses …" when the best
        /// line loses as much (the loss is unavoidable, not this move's fault); otherwise null.
        /// </summary>
        public static string? Describe(string move, string fen, List<string>? pvs, string? lineEval, string? bestEval)
        {
            try
            {
                if (string.IsNullOrEmpty(move) || pvs == null || pvs.Count == 0) return null;
                string? pv = pvs.FirstOrDefault(p => p.Split(' ')[0] == move);
                if (pv == null) return null;
                if (IsMate(lineEval) || IsMate(bestEval)) return null; // mating lines are explained elsewhere

                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                double? line = MovesExplanation.ParseEvaluation(lineEval ?? "");
                if (!line.HasValue) return null;
                double lineForMover = moverWhite ? line.Value : -line.Value;
                if (lineForMover >= CompensatedAbove && !FarBelowBest(lineForMover, bestEval, moverWhite))
                    return DescribeCompensated(move, pv, fen, lineForMover, moverWhite);

                var outcome = Simulate(pv, fen, moverWhite);
                if (outcome == null) return null;
                if (outcome.Value.net > -MinLoss) return lineForMover < CompensatedAbove ? DescribeAgainstBest(move, pv, fen, pvs, outcome.Value, moverWhite) : null;
                var (net, lost, gained, worst, promoPly) = outcome.Value;
                if (worst.piece == '.')
                {
                    // Nothing left after cancelling swaps: the loss is an opponent promotion
                    // (28.Rxc1? bxc1=Q — the rook "trade" hides a pawn becoming a queen).
                    if (promoPly < 0) return null;
                    string promo = SanAt(pv, fen, promoPly);
                    return promo != "" ? $"allows promotion ({promo})" : "allows promotion";
                }

                // Material given for a forced draw: 36.Qg5 Rxd3 Qd8+ Kf7 Qc7+ Kf8 Qd8+ (0.00,
                // MacDonnell–Mackenzie 1862) gives up the rook to check forever — say that.
                if (Math.Abs(lineForMover) <= 0.10 && ChecksToTheEnd(pv, fen, moverWhite))
                    return $"gives up {Name(worst.piece)} for perpetual check";

                int sameKind = lost.Count(l => SameKind(l.piece, worst.piece));
                string desc = sameKind >= 2 ? $"loses two {Name(worst.piece)}s" : $"loses {Name(worst.piece)}";
                var forWhat = gained.OrderByDescending(Value).Take(2).Select(Name).ToList();
                if (forWhat.Count == 2 && forWhat[0] == forWhat[1]) desc += $" for two {forWhat[0]}s";
                else if (forWhat.Count > 0) desc += " for " + string.Join(" and ", forWhat);

                // Unavoidable? If the top line loses as much (or the same piece), this move isn't
                // what drops it — say "still loses" rather than pin the loss on it.
                string bestPv = pvs[0];
                bool isBest = bestPv.Split(' ')[0] == move;
                if (isBest || (Simulate(bestPv, fen, moverWhite) is { } b &&
                               (b.net <= net || (b.worst.piece != '.' && SameKind(b.worst.piece, worst.piece)))))
                    desc = "still " + desc;

                string san = SanAt(pv, fen, worst.ply);
                return san != "" ? $"{desc} ({san})" : desc;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// A line the engine still rates fine for the mover can give material on purpose: say what
        /// goes, neutrally. Only when the opponent's very next move takes a piece other than the
        /// one just moved (taking the moved piece is a sacrifice, worded elsewhere). 19...Rad8
        /// "saves rook" — Nxe8 Rxe8, the knight forked both rooks (CCRL Blitz): "gives up the
        /// exchange (Nxe8)". A forced draw by checks reads "gives up rook for perpetual check".
        /// </summary>
        private static string? DescribeCompensated(string move, string pv, string fen, double lineForMover, bool moverWhite)
        {
            // Judged right after the mover's answer too: 19...Rad8 Nxe8 Rxe8 e5 dxe5 wins a pawn back
            // later, but the exchange is still gone.
            if (Simulate(pv, fen, moverWhite) is not { } o || o.worst.piece == '.' ||
                o.net >= 0 || Math.Min(o.net, NetAfterPlies(pv, fen, moverWhite, 3)) > -MinLoss) return null;

            // Material given for a forced draw: 36.Qg5 Rxd3 Qd8+ Kf7 Qc7+ Kf8 Qd8+ (0.00,
            // MacDonnell–Mackenzie 1862) gives up the rook to check forever — say that.
            if (Math.Abs(lineForMover) <= 0.10 && ChecksToTheEnd(pv, fen, moverWhite))
                return $"gives up {Name(o.worst.piece)} for perpetual check";

            var plies = pv.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (o.worst.ply != 1 || plies.Length < 2 || plies[1].Substring(2, 2) == move.Substring(2, 2)) return null;
            if (Value(o.worst.piece) < 3) return null; // a pawn or two in a good position: not worth a line

            string san = SanAt(pv, fen, 1);
            string desc;
            if (char.ToLowerInvariant(o.worst.piece) == 'r' && o.lost.Count(l => Value(l.piece) >= 3) == 1 &&
                o.gained.Count(g => Value(g) >= 3) == 1 && o.gained.Any(g => Value(g) == 3))
                desc = "gives up the exchange";
            else
            {
                desc = $"gives up {Name(o.worst.piece)}";
                var forWhat = o.gained.OrderByDescending(Value).Take(2).Select(Name).ToList();
                if (forWhat.Count == 2 && forWhat[0] == forWhat[1]) desc += $" for two {forWhat[0]}s";
                else if (forWhat.Count > 0) desc += " for " + string.Join(" and ", forWhat);
            }
            return san != "" ? $"{desc} ({san})" : desc;
        }

        /// <summary>
        /// A line that comes out level or ahead can still throw material away next to the best
        /// line: 12...Nd3+ Bxd3 Qxa8 wins back the rook like 12...Qxa8 does, but gives the knight
        /// on the way (Berserk–Ethereal, chessdroid match 2026). Pieces both lines win or lose
        /// cancel; what's left is the cost of this move. Only for lines the engine rates bad for
        /// the mover — a sacrifice that keeps a winning attack isn't a loss.
        /// </summary>
        private static string? DescribeAgainstBest(string move, string pv, string fen, List<string> pvs,
            (int net, List<(char piece, int ply)> lost, List<char> gained, (char piece, int ply) worst, int promoPly) line,
            bool moverWhite)
        {
            string bestPv = pvs[0];
            if (bestPv.Split(' ')[0] == move) return null;
            if (Simulate(bestPv, fen, moverWhite) is not { } best || best.net - line.net < MinLoss) return null;

            var lost = line.lost.ToList();
            var gained = line.gained.ToList();
            foreach (var (piece, _) in best.lost)
            {
                int i = lost.FindIndex(l => SameKind(l.piece, piece));
                if (i >= 0) lost.RemoveAt(i);
            }
            foreach (char g in best.gained)
            {
                int i = gained.FindIndex(x => SameKind(x, g));
                if (i >= 0) gained.RemoveAt(i);
            }
            if (lost.Count == 0) return null;

            var worst = lost.OrderByDescending(l => Value(l.piece)).ThenBy(l => l.ply).First();
            if (Value(worst.piece) < MinLoss) return null; // pawns: leave to the evaluation wording
            // "loses rook for queen" reads as nonsense: what's left must be a real loss.
            if (lost.Sum(l => Value(l.piece)) - gained.Sum(Value) < MinLoss) return null;
            int sameKind = lost.Count(l => SameKind(l.piece, worst.piece));
            string desc = sameKind >= 2 ? $"loses two {Name(worst.piece)}s" : $"loses {Name(worst.piece)}";
            var forWhat = gained.OrderByDescending(Value).Take(2).Select(Name).ToList();
            if (forWhat.Count == 2 && forWhat[0] == forWhat[1]) desc += $" for two {forWhat[0]}s";
            else if (forWhat.Count > 0) desc += " for " + string.Join(" and ", forWhat);
            string san = SanAt(pv, fen, worst.ply);
            return san != "" ? $"{desc} ({san})" : desc;
        }

        /// <summary>
        /// The engine's reply to <paramref name="move"/> when it's a capture: the capturing piece's
        /// name, the captured piece's name and the square the capturer came from ("rook", "rook",
        /// "c8" for …Rxc1 taking a rook); null when the reply captures nothing or there's no PV.
        /// </summary>
        public static (string capturer, string captured, string from)? ReplyCapture(string move, string fen, List<string>? pvs)
        {
            try
            {
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                var plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 2 || plies[1].Length < 4) return null;
                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-";
                string ep = parts.Length > 3 ? parts[3] : "-";
                ChessRulesService.ApplyUciMove(board, move, ref castling, ref ep);
                string reply = plies[1];
                char capturer = board.GetPiece('8' - reply[1], reply[0] - 'a');
                char captured = Victim(board, reply);
                if (capturer == '.' || captured == '.') return null;
                return (Name(capturer), Name(captured), reply[..2]);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.ReplyCapture"); return null; }
        }

        /// <summary>
        /// Every move the mover makes after the first gives check, at least two of them, to the
        /// end of the line — with a 0.00 eval, a perpetual. (Engine PVs carry no "+", so the
        /// checks are read off the board.)
        /// </summary>
        private static bool ChecksToTheEnd(string pv, string fen, bool moverWhite)
        {
            var plies = pv.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] parts = fen.Split(' ');
            var board = ChessBoard.FromFEN(fen);
            string castling = parts.Length > 2 ? parts[2] : "-";
            string ep = parts.Length > 3 ? parts[3] : "-";
            int checks = 0;
            for (int i = 0; i < plies.Length; i++)
            {
                ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                if (i == 0 || i % 2 == 1) continue; // the mover's later moves only
                if (!ChessUtilities.IsKingInCheck(board, !moverWhite)) return false;
                checks++;
            }
            return checks >= 2; // the engine cuts a repeating line short: Nf6+ Kf8 Nh7+ is enough
        }

        /// <summary>
        /// The line is a Game Review Mistake or worse next to the best line (win-probability drop
        /// of at least <see cref="MoveQualityAnalyzer.MistakeDrop"/>); false for mate scores or
        /// unreadable evals.
        /// </summary>
        public static bool IsMistakeNextToBest(string? lineEval, string? bestEval, string fen)
        {
            if (IsMate(lineEval) || IsMate(bestEval)) return false;
            double? line = MovesExplanation.ParseEvaluation(lineEval ?? "");
            if (!line.HasValue) return false;
            bool moverWhite = fen.Split(' ').ElementAtOrDefault(1) == "w";
            return FarBelowBest(moverWhite ? line.Value : -line.Value, bestEval, moverWhite);
        }

        /// <summary>
        /// A line still "equal or better" can throw a lot away: 51.Ra7?? hangs the c6 bishop and
        /// goes from +5.41 to 0.00 (Carlsen–Vachier-Lagrave, Shamkir 2015), yet read "saves rook".
        /// Material it loses isn't compensated when the line is a Game Review "mistake" next to
        /// the best line — a win-probability drop of at least <see cref="MoveQualityAnalyzer.MistakeDrop"/>.
        /// </summary>
        private static bool FarBelowBest(double lineForMover, string? bestEval, bool moverWhite)
        {
            double? best = MovesExplanation.ParseEvaluation(bestEval ?? "");
            if (!best.HasValue) return false;
            double bestForMover = moverWhite ? best.Value : -best.Value;
            return MoveQualityAnalyzer.WinProbability(bestForMover) - MoveQualityAnalyzer.WinProbability(lineForMover)
                   >= MoveQualityAnalyzer.MistakeDrop;
        }

        /// <summary>
        /// True/false when <paramref name="move"/>'s PV is available: does it net at least
        /// <see cref="MinLoss"/> of material down within the window? Null without a usable PV.
        /// </summary>
        public static bool? PvLosesMaterial(string move, string fen, List<string>? pvs)
        {
            try
            {
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                if (pv == null) return null;
                string[] parts = fen.Split(' ');
                var outcome = Simulate(pv, fen, parts.Length > 1 && parts[1] == "w");
                return outcome == null ? null : outcome.Value.net <= -MinLoss;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.PvLosesMaterial"); return null; }
        }

        /// <summary>
        /// The material <paramref name="move"/>'s line nets for the mover over the window (pawns;
        /// a capture the line gives back nets 0). Null without a usable PV.
        /// </summary>
        public static int? LineNet(string move, string fen, List<string>? pvs)
        {
            try
            {
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                if (pv == null) return null;
                string[] parts = fen.Split(' ');
                return Simulate(pv, fen, parts.Length > 1 && parts[1] == "w")?.net;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.LineNet"); return null; }
        }

        /// <summary>
        /// The moved piece can be won where it lands (undefended, or attacked by something
        /// cheaper) and — when the line's PV is known — the reply actually takes it. The PV
        /// check keeps a pinned or otherwise unusable attacker from counting.
        /// </summary>
        public static bool MovedPieceIsTaken(string move, string fen, List<string>? pvs)
        {
            try
            {
                if (string.IsNullOrEmpty(move) || move.Length < 4) return false;
                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-";
                string ep = parts.Length > 3 ? parts[3] : "-";
                ChessRulesService.ApplyUciMove(board, move, ref castling, ref ep);
                int row = '8' - move[3], col = move[2] - 'a';
                string dest = move.Substring(2, 2);
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                var plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool replyTakes = plies != null && plies.Length >= 2 && plies[1].Length >= 4 && plies[1].Substring(2, 2) == dest;

                if (!ChessUtilities.IsPieceEnPrise(board, row, col, moverWhite))
                {
                    // Defended on paper, but the line takes it and the mover neither takes back on
                    // that square (next move or the one after — Nc4 Bxc4 Nf5+ Kd8 Qxc4 is a trade)
                    // nor wins something else straight away (…Ndb4 Nxb4 Kxg7): 15.c3 is covered by
                    // Qe1, yet …Nxc3 wins it since Qxc3 drops the queen (Whitaker–Capablanca 1913).
                    return replyTakes && KeptByOpponent(plies!, fen, moverWhite);
                }

                if (plies == null || plies.Length < 2) return true; // no PV: trust the static check
                return replyTakes;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.MovedPieceIsTaken"); return false; }
        }

        /// <summary>
        /// The PV's reply takes the moved piece and the opponent keeps it: no retake on that
        /// square within the mover's next two moves and the mover still down material after the
        /// next one. 2.f4 exf4 Bc4 (King's Gambit) — the pawn is gone; e4 dxe4 Nxe4 is a trade.
        /// </summary>
        public static bool MovedPieceIsLost(string move, string fen, List<string>? pvs)
        {
            try
            {
                if (string.IsNullOrEmpty(move) || move.Length < 4) return false;
                var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 2 || plies[1].Length < 4 || plies[1].Substring(2, 2) != move.Substring(2, 2))
                    return false;
                string[] parts = fen.Split(' ');
                return KeptByOpponent(plies, fen, parts.Length > 1 && parts[1] == "w");
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.MovedPieceIsLost"); return false; }
        }

        // plies[1] has taken the piece plies[0] moved: not retaken (Nc4 Bxc4 Nf5+ Kd8 Qxc4 is a
        // trade) and not made up for straight away (…Ndb4 Nxb4 Kxg7).
        private static bool KeptByOpponent(string[] plies, string fen, bool moverWhite)
        {
            if (plies.Length < 3) return false;
            string dest = plies[0].Substring(2, 2);
            bool retaken = plies[2].Substring(2, 2) == dest || (plies.Length > 4 && plies[4].Substring(2, 2) == dest);
            if (retaken) return false;
            string[] parts = fen.Split(' ');
            var b = ChessBoard.FromFEN(fen);
            string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
            int start = Balance(b, moverWhite);
            for (int i = 0; i < 3; i++) ChessRulesService.ApplyUciMove(b, plies[i], ref castling, ref ep);
            return Balance(b, moverWhite) < start;
        }

        // The mover's next move in the line leaves them level or ahead of where they started.
        /// <summary>
        /// The line's reply takes the piece <paramref name="move"/> moved and the mover doesn't win
        /// it back at once: Rxe4 fxe4 is given, Rxd3 exd3 Rxe6 is not (the e-file opens).
        /// </summary>
        public static bool GivenForGood(string move, string fen, List<string>? pvs)
        {
            try
            {
                var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 2 || plies[1].Length < 4 || plies[1].Substring(2, 2) != move.Substring(2, 2))
                    return false;
                return !MadeUpAtOnce(move, fen, pvs);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.GivenForGood"); return false; }
        }

        // Not when that capture was there anyway and the engine prefers another move: 18...Be2+
        // Nxe2 hxg6 is level, but 18...hxg6 at once keeps the bishop (Smith–Mackenzie 1871) —
        // it's thrown in. The engine's own choice is played for a reason (…Ne2+ Rxe2 Bxh6,
        // Annemasse 2026); and a capture the move makes possible (…Ne5+ Qxe5 dxe5) is won back.
        private static bool MadeUpAtOnce(string move, string fen, List<string>? pvs)
        {
            var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (plies == null || plies.Length < 3) return false;
            string[] parts = fen.Split(' ');
            bool moverWhite = parts.Length > 1 && parts[1] == "w";
            if (pvs![0].Split(' ')[0] != move)
            {
                var session = new GameSession();
                session.LoadFen(fen);
                if (session.GetAllLegalMovesUci().Contains(plies[2])) return false;
            }
            return NetAfterPlies(string.Join(' ', plies), fen, moverWhite, SettledPlies(plies)) >= 0;
        }

        /// <summary>"sacrifices knight" for the piece <paramref name="move"/> moves, when the engine
        /// still rates the line ~equal or better for the mover; otherwise null. With the engine
        /// lines (<paramref name="pvs"/>), not when the captures on that square leave the mover level
        /// or ahead: 35.Rxf2 Bxf2 Qxf2 gives the rook for two minor pieces.</summary>
        public static string? DescribeSacrifice(string move, string fen, string? lineEval, List<string>? pvs = null)
        {
            try
            {
                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                double? line = MovesExplanation.ParseEvaluation(lineEval ?? "");
                bool sound = IsMate(lineEval) ? !lineEval!.Contains('-') == moverWhite
                    : line.HasValue && (moverWhite ? line.Value : -line.Value) >= CompensatedAbove;
                if (!sound) return null;
                var board = ChessBoard.FromFEN(fen);
                char piece = board.GetPiece('8' - move[1], move[0] - 'a');
                if (piece == '.') return null;
                // Taking something worth about as much (Bxc6 dxc6) is a trade, not a sacrifice.
                char captured = board.GetPiece('8' - move[3], move[2] - 'a');
                if (captured != '.' && Value(captured) >= Value(piece) - 1) return null;
                if (ExchangeOnSquare(move, fen, pvs) is >= 0) return null;
                // Won back at once is a combination, not a sacrifice: …Qxa1 Rxa1 Rxb5 takes the
                // queen back and a rook with it.
                if (MadeUpAtOnce(move, fen, pvs)) return null;
                return $"sacrifices {Name(piece)}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.DescribeSacrifice"); return null; }
        }

        /// <summary>
        /// The mover's material change once the line's captures on the square <paramref name="move"/>
        /// lands on stop: 35.Rxf2 Bxf2 Qxf2 is +1 (rook for knight and bishop), Bxb6 axb6 is -2.
        /// Null without a line for the move.
        /// </summary>
        private static int? ExchangeOnSquare(string move, string fen, List<string>? pvs)
        {
            var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (plies == null || plies.Length == 0) return null;
            string[] parts = fen.Split(' ');
            bool moverWhite = parts.Length > 1 && parts[1] == "w";
            var b = ChessBoard.FromFEN(fen);
            string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
            int start = Balance(b, moverWhite);
            string dest = move.Substring(2, 2);
            ChessRulesService.ApplyUciMove(b, plies[0], ref castling, ref ep);
            for (int i = 1; i < plies.Length && plies[i].Length >= 4 && plies[i].Substring(2, 2) == dest; i++)
                ChessRulesService.ApplyUciMove(b, plies[i], ref castling, ref ep);
            return Balance(b, moverWhite) - start;
        }

        /// <summary>"gives up pawn (Bxc4)": the moved piece and the reply that takes it.</summary>
        public static string? DescribeGivenUp(string move, string fen, List<string>? pvs)
        {
            try
            {
                char piece = ChessBoard.FromFEN(fen).GetPiece('8' - move[1], move[0] - 'a');
                if (piece == '.') return null;
                // Nothing given up when it's won back at once (…Ne2+ Rxe2 Bxh6).
                if (MadeUpAtOnce(move, fen, pvs)) return null;
                // Nor when it's traded for about as much there: Nd5 Nxd5 cxd5 Bxd5 drops a pawn, not a knight.
                if (Value(piece) >= 3 && ExchangeOnSquare(move, fen, pvs) is >= -1) return null;
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                string san = pv != null ? SanAt(pv, fen, 1) : "";
                return san != "" ? $"gives up {Name(piece)} ({san})" : $"gives up {Name(piece)}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.DescribeGivenUp"); return null; }
        }

        /// <summary>MovesExplanation's evaluation wording for the position after <paramref name="move"/>.</summary>
        public static string? DescribeEvaluationAfter(string move, string fen, string evaluation)
        {
            try
            {
                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-";
                string ep = parts.Length > 3 ? parts[3] : "-";
                ChessRulesService.ApplyUciMove(board, move, ref castling, ref ep);
                return MovesExplanation.DescribeEvaluation(board, evaluation, parts.Length > 1 && parts[1] == "w");
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.DescribeEvaluationAfter"); return null; }
        }

        /// <summary>The mover's material change once the mover has answered the reply (three plies
        /// of <paramref name="move"/>'s line). Null without a usable PV.</summary>
        public static int? NetAfterMoversNextMove(string move, string fen, List<string>? pvs)
        {
            try
            {
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                if (pv == null || pv.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3) return null;
                string[] parts = fen.Split(' ');
                return NetAfterPlies(pv, fen, parts.Length > 1 && parts[1] == "w", 3);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.NetAfterMoversNextMove"); return null; }
        }

        /// <summary>
        /// The mover's material change once they've answered the reply and any recaptures on the
        /// square of that answer are done: …Qxa1 Rxa1 Bxc2 Kxc2 is +2 (rook and queen for queen
        /// and bishop). Null without a line of three moves.
        /// </summary>
        public static int? NetOnceSettled(string move, string fen, List<string>? pvs)
        {
            try
            {
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                var plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 3) return null;
                string[] parts = fen.Split(' ');
                return NetAfterPlies(pv!, fen, parts.Length > 1 && parts[1] == "w", SettledPlies(plies));
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.NetOnceSettled"); return null; }
        }

        /// <summary>The mover's material change after the first <paramref name="plyCount"/> plies of
        /// <paramref name="move"/>'s line; null without a line that long.</summary>
        public static int? NetAfter(string move, string fen, List<string>? pvs, int plyCount)
        {
            try
            {
                string? pv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move);
                if (pv == null || pv.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < plyCount) return null;
                string[] parts = fen.Split(' ');
                return NetAfterPlies(pv, fen, parts.Length > 1 && parts[1] == "w", plyCount);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "LineMaterialOutcome.NetAfter"); return null; }
        }

        // Three plies, then on while each next move takes on the square the previous one landed.
        private static int SettledPlies(string[] plies)
        {
            int count = 3;
            while (count < plies.Length && plies[count].Length >= 4 && plies[count - 1].Length >= 4 &&
                   plies[count].Substring(2, 2) == plies[count - 1].Substring(2, 2))
                count++;
            return count;
        }

        /// <summary>The mover's material change after the first <paramref name="count"/> plies of the line.</summary>
        private static int NetAfterPlies(string pv, string fen, bool moverWhite, int count)
        {
            var plies = pv.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] parts = fen.Split(' ');
            var board = ChessBoard.FromFEN(fen);
            string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
            int start = Balance(board, moverWhite);
            foreach (var m in plies.Take(count)) ChessRulesService.ApplyUciMove(board, m, ref castling, ref ep);
            return Balance(board, moverWhite) - start;
        }

        private static bool SameKind(char a, char b) => char.ToLowerInvariant(a) == char.ToLowerInvariant(b);
        /// <summary>
        /// The piece <paramref name="uci"/> captures, or '.'. Not whatever stands on the
        /// destination: a Chess960 castle is written as the king taking its own rook (O-O-O
        /// read as a rook won, "loses bishop for rook"), and en passant lands on an empty square.
        /// </summary>
        private static char Victim(ChessBoard board, string uci)
        {
            int fr = '8' - uci[1], fc = uci[0] - 'a', tr = '8' - uci[3], tc = uci[2] - 'a';
            char mover = board.GetPiece(fr, fc);
            char target = board.GetPiece(tr, tc);
            if (mover == '.') return '.';
            if (target != '.') return char.IsUpper(target) != char.IsUpper(mover) ? target : '.';
            if (char.ToUpperInvariant(mover) == 'P' && fc != tc)
            {
                char passed = board.GetPiece(fr, tc);
                if (passed == (char.IsUpper(mover) ? 'p' : 'P')) return passed;
            }
            return '.';
        }


        /// <summary>
        /// Plays the PV window. Returns the mover's net material change, the pieces lost and
        /// gained after cancelling like-for-like swaps, and the most valuable remaining loss.
        /// </summary>
        private static (int net, List<(char piece, int ply)> lost, List<char> gained, (char piece, int ply) worst, int promoPly)?
            Simulate(string pv, string fen, bool moverWhite)
        {
            var all = pv.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (all.Length < 2) return null;

            string[] parts = fen.Split(' ');
            var board = ChessBoard.FromFEN(fen);
            string castling = parts.Length > 2 ? parts[2] : "-";
            string ep = parts.Length > 3 ? parts[3] : "-";
            int promoPly = -1;
            var lost = new List<(char, int)>();
            var gained = new List<char>();

            // Pass 1 — play the window, recording each ply. WindowPlies, extended while captures
            // continue (up to MaxPlies) so a trade isn't cut off between capture and recapture.
            var plies = new List<(string uci, char victim, int delta)>();
            bool lastWasCapture = false;
            for (int i = 0; i < all.Length && i < MaxPlies && (i < WindowPlies || lastWasCapture); i++)
            {
                string uci = all[i];
                if (uci.Length < 4) return null;
                char victim = Victim(board, uci);
                lastWasCapture = victim != '.';
                if (i % 2 == 1 && uci.Length == 5 && promoPly < 0) promoPly = i; // opponent promotes
                int before = Balance(board, moverWhite);
                ChessRulesService.ApplyUciMove(board, uci, ref castling, ref ep);
                plies.Add((uci, victim, Balance(board, moverWhite) - before));
            }

            // Pass 2 — leave out the mover's own LATER decisions: a piece the mover moves on a
            // later turn that the opponent then takes (…Qc6 Qg4 Qd6 Rxg7 Bxg2 Kxg2: the bishop
            // is lost to Black's own 3rd-move choice deep in the engine's guess, not to Qc6).
            // Losses this move causes — something already there won (Rxd8), or the moved piece
            // itself taken (…Nb5 Bxb5) — are unaffected.
            // Only when that later pair is itself a loss for the mover (Bxg2 Kxg2: bishop for a
            // pawn) and NOT a recapture on the square the opponent just used — exchange chains
            // (fxe4 Bxe4 Bxe4 Qxe4) and combinations that win back material (Rxg4 Rxg4+ after
            // Qxf8+ Nxf8) are part of what this move sets in motion.
            // The line is read only up to that decision: everything after it (recaptures,
            // follow-ups) hangs on a choice this move didn't make.
            for (int i = 2; i + 1 < plies.Count; i += 2)
            {
                string dest = plies[i].uci.Substring(2, 2);
                bool takenNext = plies[i + 1].uci.Substring(2, 2) == dest;
                bool isRecapture = plies[i - 1].uci.Substring(2, 2) == dest;
                bool pairLoses = plies[i].delta + plies[i + 1].delta < 0;
                if (takenNext && !isRecapture && pairLoses)
                {
                    plies.RemoveRange(i, plies.Count - i);
                    break;
                }
            }

            int net = 0, running = 0;
            for (int i = 0; i < plies.Count; i++)
            {
                var p = plies[i];
                running += p.delta;
                if (i % 2 == 0) net = running; // judged after our own replies
                if (p.victim != '.')
                {
                    if (i % 2 == 0) gained.Add(p.victim);
                    else lost.Add((p.victim, i));
                }
            }
            // A PV ending on the opponent's capture: judge after it too (we may not get a reply in).
            if (plies.Count % 2 == 0) net = Math.Min(net, running);

            // Cancel like-for-like swaps so "rook for rook" doesn't hide a knight-for-pawn loss.
            // Cancel the LATEST matching loss: a later trade (Bxd5 cxd5) answers its own capture,
            // so the earlier one (axb4) is the real loss to cite.
            foreach (char g in gained.ToList())
            {
                int i = lost.FindLastIndex(l => SameKind(l.Item1, g));
                if (i >= 0) { lost.RemoveAt(i); gained.Remove(g); }
            }
            // Then knight-for-bishop swaps: 17...Be7 Nxe4 Qc7 Nc5+ Bxc5 dxc5 (Club12) gives one
            // bishop away and trades the other for the knight, so it loses a bishop, not "two
            // bishops for knight".
            foreach (char g in gained.ToList())
            {
                int i = lost.FindLastIndex(l => Value(l.Item1) == 3 && Value(g) == 3);
                if (i >= 0) { lost.RemoveAt(i); gained.Remove(g); }
            }
            var worst = lost.Count == 0 ? ('.', -1)
                : lost.OrderByDescending(l => Value(l.Item1)).ThenBy(l => l.Item2).First();
            return (net, lost, gained, worst, promoPly);
        }

        private static bool IsMate(string? eval) => Score.TryParse(eval, out var score) && score.IsMate;

        private static string Name(char piece) => ChessUtilities.GetPieceName(PieceHelper.GetPieceType(piece));

        private static int Value(char piece) => char.ToLowerInvariant(piece) switch
        {
            'p' => 1, 'n' => 3, 'b' => 3, 'r' => 5, 'q' => 9, _ => 0,
        };

        private static int Balance(ChessBoard board, bool forWhite)
        {
            int sum = 0;
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                {
                    char p = board.GetPiece(r, c);
                    if (p == '.') continue;
                    sum += char.IsUpper(p) == forWhite ? Value(p) : -Value(p);
                }
            return sum;
        }

        internal static string SanAt(string pv, string fen, int ply)
        {
            if (ply < 0) return "";
            string prefix = string.Join(' ', pv.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(ply + 1));
            string san = ChessNotationService.ConvertFullPvToSan(prefix, fen, ChessRulesService.ApplyUciMove,
                ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
            var tokens = san.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return tokens.Length > ply ? tokens[ply] : "";
        }
    }
}
