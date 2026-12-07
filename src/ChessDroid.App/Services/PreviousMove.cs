using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// The move that led to the analysed position, for telling a recapture from a win: the move
    /// tree knows it, the position alone doesn't. <see cref="CapturedOn"/> is the square that move
    /// captured on ("d5"), or null when it captured nothing; <see cref="Captured"/> is the piece
    /// it took ('.' when not known).
    /// </summary>
    public sealed record PreviousMove(string? CapturedOn, char Captured = '.')
    {
        /// <summary>
        /// The move into <paramref name="node"/>, when that node is the position
        /// <paramref name="fen"/>. Null when there is no such move (the game's start, a position
        /// loaded from a FEN) or the node is another position, so callers fall back to guessing.
        /// </summary>
        public static PreviousMove? For(MoveNode? node, string fen)
        {
            if (node?.Parent == null || node.UciMove.Length < 4 || Key(node.FEN) != Key(fen)) return null;
            return Of(node.ParentFEN, node.UciMove);
        }

        /// <summary>The move <paramref name="move"/> (UCI) played in <paramref name="fenBefore"/>.</summary>
        public static PreviousMove Of(string fenBefore, string move)
        {
            var before = ChessBoard.FromFEN(fenBefore);
            int fromRow = '8' - move[1], fromCol = move[0] - 'a';
            int toRow = '8' - move[3], toCol = move[2] - 'a';
            char mover = before.GetPiece(fromRow, fromCol);
            char target = before.GetPiece(toRow, toCol);
            // An opponent's piece on the square (a Chess960 king "taking" its own rook is
            // castling), or a pawn moving diagonally onto an empty square (en passant).
            bool captured = (target != '.' && char.IsUpper(target) != char.IsUpper(mover))
                            || (char.ToLowerInvariant(mover) == 'p' && fromCol != toCol && target == '.');
            if (!captured) return new PreviousMove(CapturedOn: null);
            return new PreviousMove(move.Substring(2, 2), target != '.' ? target : (char.IsUpper(mover) ? 'p' : 'P'));
        }

        // Placement and side to move: the move counters don't make it another position.
        private static string Key(string fen)
        {
            string[] parts = fen.Split(' ');
            return parts.Length >= 2 ? parts[0] + " " + parts[1] : fen;
        }
    }
}
