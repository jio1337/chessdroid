using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Counts how often each position has occurred, for threefold repetition. Shared by engine
    /// matches, bot games and drill Watch Engines, which used to keep three separate counters
    /// (and engine matches never counted the starting position).
    /// </summary>
    public sealed class RepetitionTracker
    {
        private readonly Dictionary<string, int> _counts = new();

        /// <summary>Starts a new game: forgets everything and counts <paramref name="startFen"/> once.</summary>
        public void Reset(string startFen)
        {
            _counts.Clear();
            Record(startFen);
        }

        /// <summary>Counts the position after a move; returns how often it has now occurred.</summary>
        public int Record(string fen)
        {
            string key = Key(fen);
            _counts.TryGetValue(key, out int count);
            _counts[key] = ++count;
            return count;
        }

        /// <summary>
        /// Uncounts a position whose move was taken back (it never happened in the game).
        /// </summary>
        public void Forget(string fen)
        {
            string key = Key(fen);
            if (!_counts.TryGetValue(key, out int count)) return;
            if (count <= 1) _counts.Remove(key);
            else _counts[key] = count - 1;
        }

        /// <summary>
        /// Position identity under the repetition rule: placement, side to move, castling rights
        /// and the en passant square — the latter only when an en passant capture is actually
        /// legal (FIDE 9.2.3). Every double pawn push writes an en passant square into the FEN,
        /// so without this the position right after one never matched its later repeats.
        /// </summary>
        public static string Key(string fen)
        {
            var parts = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) return fen;
            string castling = parts[2] == "" ? "-" : parts[2];
            string ep = EnPassantCaptureIsLegal(parts[0], parts[1] == "w", parts[3]) ? parts[3] : "-";
            return $"{parts[0]} {parts[1]} {castling} {ep}";
        }

        private static bool EnPassantCaptureIsLegal(string placement, bool whiteToMove, string ep)
        {
            if (ep.Length != 2 || ep[0] < 'a' || ep[0] > 'h' || ep[1] < '1' || ep[1] > '8') return false;
            try
            {
                var board = ChessBoard.FromFEN(placement);
                int row = 8 - (ep[1] - '0'), col = ep[0] - 'a';
                char pawn = whiteToMove ? 'P' : 'p';
                return MoveGenerator.GetAllLegalMovesUci(board, whiteToMove, default, (row, col))
                    .Any(m => m.Substring(2, 2) == ep && board.GetPiece('8' - m[1], m[0] - 'a') == pawn);
            }
            catch
            {
                return true; // unreadable position: keep the square rather than merge positions
            }
        }
    }
}
