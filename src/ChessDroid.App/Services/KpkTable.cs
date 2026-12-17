namespace ChessDroid.Services
{
    /// <summary>
    /// King and pawn against king, solved: every position worked out once, backwards from promotions,
    /// captures and stalemates. Squares are 0-63 from a1 (a1=0, h1=7, a8=56) with White as the pawn's side.
    /// </summary>
    internal static class KpkTable
    {
        private const byte Unknown = 0, Win = 1, Draw = 2, Invalid = 4;
        private static readonly Lazy<byte[]> Table = new(Solve);

        private static int Index(bool whiteToMove, int wk, int bk, int pawn) => ((((whiteToMove ? 0 : 1) * 64 + wk) * 64 + bk) * 48) + pawn - 8;

        /// <summary>Whether the side with the pawn wins; null when the position isn't legal.</summary>
        public static bool? Wins(bool whiteToMove, int wk, int bk, int pawn)
        {
            if (pawn < 8 || pawn >= 56) return null;
            byte result = Table.Value[Index(whiteToMove, wk, bk, pawn)];
            return result == Invalid ? null : result == Win;
        }

        private static int Distance(int a, int b) => Math.Max(Math.Abs(a % 8 - b % 8), Math.Abs(a / 8 - b / 8));

        private static bool PawnAttacks(int pawn, int square) => square / 8 == pawn / 8 + 1 && Math.Abs(square % 8 - pawn % 8) == 1;

        private static byte[] Solve()
        {
            var moves = Enumerable.Range(0, 64).Select(s => Enumerable.Range(0, 64).Where(t => t != s && Distance(s, t) == 1).ToArray()).ToArray();
            var table = new byte[2 * 64 * 64 * 48];

            for (int wk = 0; wk < 64; wk++)
                for (int bk = 0; bk < 64; bk++)
                    for (int p = 8; p < 56; p++)
                        foreach (bool white in new[] { true, false })
                            table[Index(white, wk, bk, p)] = Start(white, wk, bk, p, moves);

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int wk = 0; wk < 64; wk++)
                    for (int bk = 0; bk < 64; bk++)
                        for (int p = 8; p < 56; p++)
                            foreach (bool white in new[] { true, false })
                            {
                                int i = Index(white, wk, bk, p);
                                if (table[i] != Unknown) continue;
                                byte result = white ? WhiteMoves(table, wk, bk, p, moves) : BlackMoves(table, wk, bk, p, moves);
                                if (result == Unknown) continue;
                                table[i] = result;
                                changed = true;
                            }
            }
            // What never got decided goes round in circles.
            for (int i = 0; i < table.Length; i++)
                if (table[i] == Unknown) table[i] = Draw;
            return table;
        }

        private static byte Start(bool whiteToMove, int wk, int bk, int p, int[][] moves)
        {
            if (Distance(wk, bk) <= 1 || wk == p || bk == p || (whiteToMove && PawnAttacks(p, bk))) return Invalid;
            if (whiteToMove)
            {
                int queening = p + 8;
                return p / 8 == 6 && wk != queening && bk != queening && (Distance(bk, queening) > 1 || Distance(wk, queening) == 1) ? Win : Unknown;
            }
            if (Distance(bk, p) == 1 && Distance(wk, p) > 1) return Draw;                       // takes the pawn
            return moves[bk].Any(t => Distance(t, wk) > 1 && !PawnAttacks(p, t)) ? Unknown : Draw; // stalemate
        }

        private static byte WhiteMoves(byte[] table, int wk, int bk, int p, int[][] moves)
        {
            bool open = false;
            bool Leads(int nextKing, int nextPawn)
            {
                byte r = table[Index(false, nextKing, bk, nextPawn)];
                if (r == Unknown) open = true;
                return r == Win;
            }
            foreach (int t in moves[wk])
                if (t != p && Leads(t, p)) return Win;
            int up = p + 8;
            if (p / 8 < 6 && up != wk && up != bk)
            {
                if (Leads(wk, up)) return Win;
                if (p / 8 == 1 && up + 8 != wk && up + 8 != bk && Leads(wk, up + 8)) return Win;
            }
            return open ? Unknown : Draw;
        }

        private static byte BlackMoves(byte[] table, int wk, int bk, int p, int[][] moves)
        {
            bool open = false;
            foreach (int t in moves[bk])
            {
                if (t == p || PawnAttacks(p, t)) continue; // a guarded pawn; an unguarded one was settled at the start
                byte r = table[Index(true, wk, t, p)];
                if (r == Draw) return Draw;
                if (r == Unknown) open = true;
            }
            return open ? Unknown : Win;
        }
    }
}
