using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>The PGN result of a game: from its final position, or kept from an import.</summary>
    public static class GameResult
    {
        /// <summary>
        /// "1-0" / "0-1" for checkmate, "1/2-1/2" for stalemate, null if the side to move
        /// still has a legal move (the game may have ended some other way, or not at all).
        /// </summary>
        public static string? FromFinalPosition(string fen, bool chess960 = false)
        {
            var s = new GameSession { Chess960Mode = chess960 };
            s.LoadFen(fen);
            if (s.GetAllLegalMovesUci().Count > 0) return null;
            if (!MoveGenerator.IsKingInCheck(s.Board, s.WhiteToMove)) return "1/2-1/2";
            return s.WhiteToMove ? "0-1" : "1-0";
        }

        /// <summary>
        /// The result to write when exporting or saving. A checkmate or stalemate at the end of
        /// the main line decides it. Otherwise an imported result (e.g. a resignation, 1-0) is
        /// kept while the main line still ends where the imported game did; once the moves
        /// change it can no longer be vouched for, so it is "*".
        /// </summary>
        public static string ForExport(string finalFen, bool chess960, string? importedResult, string? importedFinalFen)
        {
            if (FromFinalPosition(finalFen, chess960) is { } fromBoard) return fromBoard;
            bool decided = importedResult is "1-0" or "0-1" or "1/2-1/2";
            return decided && importedFinalFen != null && SamePosition(importedFinalFen, finalFen)
                ? importedResult! : "*";
        }

        // Same pieces, side to move, castling and en passant (move counters aside).
        private static bool SamePosition(string a, string b)
            => string.Join(' ', a.Trim().Split(' ').Take(4)) == string.Join(' ', b.Trim().Split(' ').Take(4));
    }
}
