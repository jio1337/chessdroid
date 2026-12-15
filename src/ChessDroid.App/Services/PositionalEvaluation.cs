using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Positional evaluation inspired by Ethereal chess engine
    /// Analyzes pawn structure, piece activity, king safety, and space control
    /// </summary>
    public class PositionalEvaluation
    {
        // =============================
        // POSITIONAL EVALUATION FEATURES
        // Inspired by Ethereal's evaluate.c
        // =============================

        #region Pawn Structure Analysis

        /// <summary>
        /// Detect isolated pawns (no friendly pawns on adjacent files)
        /// Weakness: Can't be defended by other pawns
        /// </summary>
        public static string? DetectIsolatedPawn(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
        {
            try
            {
                // Check adjacent files for friendly pawns
                bool hasLeftSupport = false;
                bool hasRightSupport = false;

                if (pawnCol > 0) // Check left file
                {
                    for (int r = 0; r < 8; r++)
                    {
                        char piece = board.GetPiece(r, pawnCol - 1);
                        if (piece == (isWhite ? 'P' : 'p'))
                        {
                            hasLeftSupport = true;
                            break;
                        }
                    }
                }

                if (pawnCol < 7) // Check right file
                {
                    for (int r = 0; r < 8; r++)
                    {
                        char piece = board.GetPiece(r, pawnCol + 1);
                        if (piece == (isWhite ? 'P' : 'p'))
                        {
                            hasRightSupport = true;
                            break;
                        }
                    }
                }

                if (!hasLeftSupport && !hasRightSupport)
                {
                    // File names for explanation
                    string file = ((char)('a' + pawnCol)).ToString();
                    return $"creates isolated {file}-pawn";
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Detect doubled pawns (two or more pawns on same file)
        /// Weakness: Less mobile, can't defend each other
        /// </summary>
        public static string? DetectDoubledPawns(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
        {
            try
            {
                char pawnChar = isWhite ? 'P' : 'p';
                int pawnCount = 0;

                for (int r = 0; r < 8; r++)
                {
                    if (board.GetPiece(r, pawnCol) == pawnChar)
                        pawnCount++;
                }

                if (pawnCount >= 2)
                {
                    string file = ((char)('a' + pawnCol)).ToString();
                    return $"creates doubled {file}-pawns";
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Detect backward pawns (can't advance safely, no friendly pawns behind on adjacent files)
        /// Weakness: Stuck, can become a target
        /// </summary>
        public static string? DetectBackwardPawn(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
        {
            try
            {
                int direction = isWhite ? -1 : 1; // White moves up (decreasing row), Black moves down
                int nextRow = pawnRow + direction;

                // Can't advance if blocked
                if (nextRow >= 0 && nextRow < 8 && board.GetPiece(nextRow, pawnCol) != '.')
                    return null;

                // Check if this pawn is behind all adjacent pawns (backward)
                bool isBehind = false;

                // Check left and right files
                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int adjacentFile = pawnCol + fileOffset;
                    if (adjacentFile < 0 || adjacentFile >= 8) continue;

                    for (int r = 0; r < 8; r++)
                    {
                        char piece = board.GetPiece(r, adjacentFile);
                        if (piece == (isWhite ? 'P' : 'p'))
                        {
                            // Check if this adjacent pawn is ahead of our pawn
                            if (isWhite && r < pawnRow) // Adjacent pawn more advanced (lower row)
                                isBehind = true;
                            else if (!isWhite && r > pawnRow) // Adjacent pawn more advanced (higher row)
                                isBehind = true;
                        }
                    }
                }

                if (isBehind)
                {
                    // Check if the square in front is attacked by enemy pawns
                    if (nextRow >= 0 && nextRow < 8)
                    {
                        bool underAttack = IsPawnAttacked(board, nextRow, pawnCol, !isWhite);
                        if (underAttack)
                            return "creates backward pawn";
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Detect connected pawns (pawns on adjacent files that DEFEND each other)
        /// Definition: "Connected pawns are two or more pawns of the same color on adjacent files
        /// that defend each other, forming a strong defensive unit or pawn chain."
        /// Strength: Mutually supporting, strong pawn chain
        /// </summary>
        public static string? DetectConnectedPawns(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
            => IsInChain(board, pawnRow, pawnCol, isWhite) ? "creates connected pawns" : null;

        /// <summary>
        /// The pawn has a pawn of its own on an adjacent file beside it or one rank away: side
        /// by side, or in a chain. A move only creates connected pawns when the pawn had none.
        /// </summary>
        public static bool HasConnectedNeighbour(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
        {
            char pawnChar = isWhite ? 'P' : 'p';
            for (int dr = -1; dr <= 1; dr++)
                foreach (int dc in new[] { -1, 1 })
                {
                    int r = pawnRow + dr, c = pawnCol + dc;
                    if (r >= 0 && r < 8 && c >= 0 && c < 8 && board.GetPiece(r, c) == pawnChar) return true;
                }
            return false;
        }

        private static bool IsInChain(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
        {
            try
            {
                char pawnChar = isWhite ? 'P' : 'p';

                // Connected pawns MUST defend each other
                // A pawn defends a square diagonally in front of it
                // For white: defends diagonally upward (lower row numbers)
                // For black: defends diagonally downward (higher row numbers)

                // Check if THIS pawn is defended by another pawn (pawn behind and diagonal)
                int supportDirection = isWhite ? 1 : -1; // Direction our pawns come FROM
                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int supportRow = pawnRow + supportDirection;
                    int supportCol = pawnCol + fileOffset;

                    if (supportRow >= 0 && supportRow < 8 && supportCol >= 0 && supportCol < 8)
                    {
                        if (board.GetPiece(supportRow, supportCol) == pawnChar)
                        {
                            // Found a pawn that DEFENDS this pawn - truly connected
                            return true;
                        }
                    }
                }

                // Also check if THIS pawn defends another pawn (pawn ahead and diagonal)
                int defendDirection = isWhite ? -1 : 1; // Direction we attack
                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int defendRow = pawnRow + defendDirection;
                    int defendCol = pawnCol + fileOffset;

                    if (defendRow >= 0 && defendRow < 8 && defendCol >= 0 && defendCol < 8)
                    {
                        if (board.GetPiece(defendRow, defendCol) == pawnChar)
                        {
                            // This pawn defends another pawn - truly connected
                            return true;
                        }
                    }
                }

                // Pawns on same rank but adjacent files are NOT connected unless they can defend each other
                // (which they can't since pawns only capture diagonally forward)
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Detect fianchetto preparation: g3/b3 (white) or g6/b6 (black) with the adjacent bishop
        /// still undeveloped on its starting square and the fianchetto square empty.
        /// </summary>
        public static string? DetectFianchetto(ChessBoard board, int destRank, int destFile, bool isWhite)
        {
            try
            {
                int backRank = isWhite ? 7 : 0;
                int pawnRank = isWhite ? 5 : 2; // g3/b3 for white (row 5), g6/b6 for black (row 2)
                if (destRank != pawnRank) return null;

                char bishop = isWhite ? 'B' : 'b';

                // Kingside fianchetto: g3 / g6
                if (destFile == 6)
                {
                    if (board.GetPiece(backRank, 5) != bishop) return null; // f1/f8 bishop still home
                    return isWhite ? "prepares fianchetto Bg2" : "prepares fianchetto Bg7";
                }

                // Queenside fianchetto: b3 / b6
                if (destFile == 1)
                {
                    if (board.GetPiece(backRank, 2) != bishop) return null; // c1/c8 bishop still home
                    return isWhite ? "prepares fianchetto Bb2" : "prepares fianchetto Bb7";
                }

                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "PositionalEvaluation.DetectFianchetto"); return null; }
        }

        /// <summary>
        /// Detect prophylactic pawn moves: a quiet pawn step that takes away a square an opponent
        /// bishop or knight wanted. "Wanted" means the piece could go there now, the square wasn't
        /// already covered by one of our pawns, and from there it would do something: give check,
        /// hit one of our pieces (minor or bigger), or hit a square next to our king (h3 vs …Bg4
        /// pinning Nf3, …h6 vs Ng5 eyeing f7/h7). A capture or a push that itself attacks a piece
        /// has a more direct purpose, so it is never called prophylactic.
        /// </summary>
        public static string? DetectProphylacticMove(ChessBoard board, int srcRank, int srcFile, int destRank, int destFile, bool isWhite)
        {
            try
            {
                // Only single-step advances are prophylactic; double pushes (d4, e4) are center occupation
                if (Math.Abs(destRank - srcRank) != 1) return null;

                // A capture (…dxc4 "prevents Bd3") denies squares only as a by-product of winning material
                if (srcFile != destFile) return null;

                // d and e pawns advance for center control/development, never primarily for prevention
                if (destFile == 3 || destFile == 4) return null;

                int attackDir = isWhite ? -1 : 1;
                char ownPawn = isWhite ? 'P' : 'p';

                var after = new ChessBoard(board.GetArray());
                after.SetPiece(destRank, destFile, ownPawn);
                after.SetPiece(srcRank, srcFile, '.');

                // The push attacks a piece: that's a threat, not prophylaxis
                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int r = destRank + attackDir, c = destFile + fileOffset;
                    if (r < 0 || r >= 8 || c < 0 || c >= 8) continue;
                    char target = after.GetPiece(r, c);
                    if (target != '.' && char.IsUpper(target) != isWhite && char.ToUpperInvariant(target) != 'P')
                        return null;
                }

                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int controlledRank = destRank + attackDir;
                    int controlledFile = destFile + fileOffset;
                    if (controlledRank < 0 || controlledRank >= 8 || controlledFile < 0 || controlledFile >= 8) continue;
                    if (!after.IsEmpty(controlledRank, controlledFile)) continue;
                    if (CoveredByPawn(board, controlledRank, controlledFile, isWhite)) continue;

                    // Only bishops and knights — queens are too flexible; preventing one square is not prophylaxis
                    for (int r = 0; r < 8; r++)
                    {
                        for (int c = 0; c < 8; c++)
                        {
                            char p = board.GetPiece(r, c);
                            bool isTarget = isWhite
                                ? (p == 'b' || p == 'n')
                                : (p == 'B' || p == 'N');
                            if (!isTarget) continue;

                            if (ChessUtilities.CanAttackSquare(board, r, c, p, controlledRank, controlledFile)
                                && WouldBeActive(after, r, c, p, controlledRank, controlledFile, isWhite))
                            {
                                string pieceAbbr = char.ToUpperInvariant(p) == 'B' ? "B" : "N";
                                char sqFile = (char)('a' + controlledFile);
                                int sqRank = 8 - controlledRank;
                                return $"prophylactic — prevents {pieceAbbr}{sqFile}{sqRank}";
                            }
                        }
                    }
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "PositionalEvaluation.DetectProphylacticMove"); return null; }
        }

        /// <summary>
        /// "prepares d5": a quiet pawn step that newly supports a neighbouring pawn's advance
        /// square, one the opponent contests — …c6 for …d5, c3 for d4, …h6 for …g5 against a
        /// pawn on h4. The square must be empty, the push not already supported by a pawn, and
        /// the pushed pawn must then hit something (a pawn break or a piece kick).
        /// With two such pushes, the one the engine's line plays; else the one nearer the centre: c3
        /// against …c5 prepares d4, not b4. A push the line plays counts even when a pawn supported it already.
        /// </summary>
        public static string? DetectPreparesPawnPush(ChessBoard board, int srcRank, int srcFile, int destRank, int destFile, bool isWhite,
            string[]? plies = null)
        {
            try
            {
                if (srcFile != destFile || Math.Abs(destRank - srcRank) != 1) return null; // quiet single step

                int fwd = isWhite ? -1 : 1;
                char ownPawn = isWhite ? 'P' : 'p';
                int supportedRank = destRank + fwd; // the squares the moved pawn now defends
                if (supportedRank < 0 || supportedRank >= 8) return null;

                var after = new ChessBoard(board.GetArray());
                after.SetPiece(srcRank, srcFile, '.');
                after.SetPiece(destRank, destFile, ownPawn);

                // When the line pushes that file's pawn onto the supported square, within our next three
                // moves: later than that it's another plan.
                int PlayedAt(int file)
                {
                    for (int i = 2; plies != null && i < plies.Length && i <= 6; i += 2)
                        if (plies[i].Length >= 4 && plies[i][0] == 'a' + file && plies[i][2] == plies[i][0] && plies[i][3] == '8' - supportedRank)
                            return i;
                    return int.MaxValue;
                }

                string? prepares = null;
                foreach (int file in new[] { destFile - 1, destFile + 1 }.OrderBy(PlayedAt).ThenBy(f => Math.Abs(f - 3.5)))
                {
                    if (file < 0 || file >= 8 || !after.IsEmpty(supportedRank, file)) continue;

                    // A pawn of ours on that file that can reach the square: one step, or two from home
                    int oneBack = supportedRank - fwd, twoBack = supportedRank - 2 * fwd;
                    int homeRank = isWhite ? 6 : 1;
                    bool oneStep = oneBack >= 0 && oneBack < 8 && after.GetPiece(oneBack, file) == ownPawn;
                    bool twoStep = !oneStep && twoBack == homeRank && after.IsEmpty(oneBack, file) &&
                                   after.GetPiece(twoBack, file) == ownPawn;
                    if (!oneStep && !twoStep) continue;

                    if (CoveredByPawn(board, supportedRank, file, isWhite) && PlayedAt(file) == int.MaxValue) continue; // already supported
                    if (!ChessUtilities.IsSquareAttackedBy(after, supportedRank, file, !isWhite)) continue; // nothing to prepare against

                    // The push must do something once there: hit a pawn (a break, …g5 against h4)
                    // or a piece (a kick, …b5 against Bc4). Otherwise it's no plan (h3 "prepares g4"
                    // with nothing on f5/h5).
                    int hitRank = supportedRank + fwd;
                    bool hits = false;
                    if (hitRank >= 0 && hitRank < 8)
                        foreach (int hf in new[] { file - 1, file + 1 })
                        {
                            if (hf < 0 || hf >= 8) continue;
                            char target = after.GetPiece(hitRank, hf);
                            if (target != '.' && char.IsUpper(target) != isWhite && char.ToUpperInvariant(target) != 'K') hits = true;
                        }
                    if (!hits) continue;

                    prepares = $"prepares {(char)('a' + file)}{8 - supportedRank}";
                    break;
                }
                return prepares;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "PositionalEvaluation.DetectPreparesPawnPush"); return null; }
        }

        /// <summary>Is (row, col) already attacked by one of our (the mover's) pawns?</summary>
        private static bool CoveredByPawn(ChessBoard board, int row, int col, bool isWhite)
        {
            int pawnRow = isWhite ? row + 1 : row - 1;
            char ownPawn = isWhite ? 'P' : 'p';
            if (pawnRow < 0 || pawnRow >= 8) return false;
            return (col > 0 && board.GetPiece(pawnRow, col - 1) == ownPawn)
                || (col < 7 && board.GetPiece(pawnRow, col + 1) == ownPawn);
        }

        /// <summary>
        /// Placed on (toRow, toCol), would the opponent's piece give check, hit one of our pieces
        /// worth a minor or more, or hit a square next to our king? Judged on the board after our push.
        /// </summary>
        private static bool WouldBeActive(ChessBoard after, int fromRow, int fromCol, char piece, int toRow, int toCol, bool isWhite)
        {
            var probe = new ChessBoard(after.GetArray());
            probe.SetPiece(fromRow, fromCol, '.');
            probe.SetPiece(toRow, toCol, piece);

            char ownKing = isWhite ? 'K' : 'k';
            int kingRow = -1, kingCol = -1;
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                {
                    char q = probe.GetPiece(r, c);
                    if (q == '.' || char.IsUpper(q) != isWhite) continue;
                    if (q == ownKing) { kingRow = r; kingCol = c; }
                    // Minor or bigger; the king's exchange value is large, so a check counts too
                    if (ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(q)) >= 3 &&ChessUtilities.CanAttackSquare(probe, toRow, toCol, piece, r, c))
                        return true;
                }

            if (kingRow < 0) return false;
            for (int dr = -1; dr <= 1; dr++)
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;
                    int r = kingRow + dr, c = kingCol + dc;
                    if (r < 0 || r >= 8 || c < 0 || c >= 8) continue;
                    if (ChessUtilities.CanAttackSquare(probe, toRow, toCol, piece, r, c))
                        return true;
                }
            return false;
        }

        /// <summary>
        /// Detect passed pawns (no enemy pawns ahead on same file or adjacent files)
        /// Strength: Can advance freely toward promotion
        /// </summary>
        public static string? DetectPassedPawn(ChessBoard board, int pawnRow, int pawnCol, bool isWhite)
        {
            try
            {
                char enemyPawn = isWhite ? 'p' : 'P';
                int direction = isWhite ? -1 : 1; // Direction toward promotion

                // Check this file and adjacent files ahead
                for (int fileOffset = -1; fileOffset <= 1; fileOffset++)
                {
                    int checkFile = pawnCol + fileOffset;
                    if (checkFile < 0 || checkFile >= 8) continue;

                    // Scan from pawn position toward promotion rank
                    int row = pawnRow + direction;
                    while (row >= 0 && row < 8)
                    {
                        if (board.GetPiece(row, checkFile) == enemyPawn)
                            return null; // Enemy pawn blocking, not passed

                        row += direction;
                    }
                }

                // No enemy pawns ahead - it's a passed pawn
                int distanceToPromotion = isWhite ? pawnRow : (7 - pawnRow);
                string pawnFile = ((char)('a' + pawnCol)).ToString();

                if (distanceToPromotion <= 2)
                    return $"creates dangerous passed {pawnFile}-pawn";
                else
                    return $"creates passed {pawnFile}-pawn";
            }
            catch
            {
                return null;
            }
        }

        #endregion Pawn Structure Analysis

        #region Piece Activity Analysis

        /// <summary>
        /// Detect outpost (piece on square enemy pawns can't attack)
        /// Definition: "An outpost is a strategically secure square, typically on the 4th, 5th, or 6th rank,
        /// that is defended by a friendly pawn and CANNOT BE ATTACKED BY ANY of the opponent's pawns."
        /// Key: No enemy pawn on adjacent files can ever advance to attack this square
        /// Strength: Stable, strong square especially for knights
        /// </summary>
        public static string? DetectOutpost(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);

                // Outposts are most valuable for knights and bishops
                if (pieceType != PieceType.Knight && pieceType != PieceType.Bishop)
                    return null;

                // First check: Must be on 4th, 5th, or 6th rank (row 2, 3, or 4 for white; row 3, 4, or 5 for black)
                // For white: ranks 4-6 are rows 4, 3, 2 (0-indexed from white's perspective)
                // For black: ranks 4-6 are rows 3, 4, 5
                bool onCorrectRank = isWhite ? (pieceRow >= 2 && pieceRow <= 4) : (pieceRow >= 3 && pieceRow <= 5);
                if (!onCorrectRank)
                    return null;

                // Second check: MUST be supported by our pawn
                bool supportedByPawn = IsPawnSupported(board, pieceRow, pieceCol, isWhite);
                if (!supportedByPawn)
                    return null;

                // Third check (CRITICAL): No enemy pawn on adjacent files can EVER attack this square
                // This means checking the ENTIRE adjacent file from the enemy's starting rank up to our square
                char enemyPawn = isWhite ? 'p' : 'P';

                // Check both adjacent files (left and right)
                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int adjacentFile = pieceCol + fileOffset;
                    if (adjacentFile < 0 || adjacentFile >= 8) continue;

                    // For white outpost: check if any black pawn on the adjacent file
                    // is positioned such that it could advance to attack our square
                    // Black pawns move DOWN (increasing row numbers), attack diagonally
                    // So a black pawn at row R attacks squares at row R+1, files +/-1
                    // Our piece is at (pieceRow, pieceCol). For a pawn to attack it from adjacentFile,
                    // the pawn must be at row (pieceRow - 1) for black (attacking down-diagonal)
                    // BUT any black pawn ABOVE that row (lower row number) could advance to attack

                    if (isWhite)
                    {
                        // Black pawns start at row 1, move toward row 7
                        // A black pawn at row R can attack our square if R < pieceRow (and on adjacent file)
                        // because it can advance to row (pieceRow - 1) and then attack diagonally
                        for (int r = 1; r < pieceRow; r++) // Check from black's second rank down to just above our piece
                        {
                            if (board.GetPiece(r, adjacentFile) == enemyPawn)
                            {
                                // This pawn could potentially advance to attack our square
                                // Check if the path is clear for it to reach the attacking position
                                bool pathClear = true;
                                for (int checkRow = r + 1; checkRow < pieceRow; checkRow++)
                                {
                                    if (board.GetPiece(checkRow, adjacentFile) != '.')
                                    {
                                        pathClear = false;
                                        break;
                                    }
                                }
                                if (pathClear)
                                    return null; // Enemy pawn can advance to attack - NOT an outpost
                            }
                        }
                    }
                    else
                    {
                        // White pawns start at row 6, move toward row 0
                        // A white pawn at row R can attack our square if R > pieceRow
                        for (int r = 6; r > pieceRow; r--) // Check from white's second rank up to just below our piece
                        {
                            if (board.GetPiece(r, adjacentFile) == enemyPawn)
                            {
                                // This pawn could potentially advance to attack our square
                                bool pathClear = true;
                                for (int checkRow = r - 1; checkRow > pieceRow; checkRow--)
                                {
                                    if (board.GetPiece(checkRow, adjacentFile) != '.')
                                    {
                                        pathClear = false;
                                        break;
                                    }
                                }
                                if (pathClear)
                                    return null; // Enemy pawn can advance to attack - NOT an outpost
                            }
                        }
                    }
                }

                // All checks passed - this is a true outpost
                return $"{ChessUtilities.GetPieceName(pieceType)} outpost on {ChessUtilities.GetSquareName(pieceRow, pieceCol)}";
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The moved piece is highly mobile on its new square, and more mobile than it was:
        /// a rook sliding a4-a6 with fewer squares doesn't "maximize" anything.
        /// </summary>
        public static string? DetectHighMobility(ChessBoard before, int srcRow, int srcCol,
            ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);

                // Only evaluate mobility for knights, bishops, rooks, queens
                if (pieceType == PieceType.Pawn || pieceType == PieceType.King)
                    return null;

                int moveCount = CountPossibleMoves(board, pieceRow, pieceCol, piece, isWhite);

                // Mobility thresholds (inspired by Ethereal)
                int highMobilityThreshold = pieceType switch
                {
                    PieceType.Knight => 6,  // Knight has max 8 moves
                    PieceType.Bishop => 10, // Bishop diagonal moves
                    PieceType.Rook => 12,   // Rook file/rank moves
                    PieceType.Queen => 20,  // Queen combines both
                    _ => 0
                };

                if (moveCount >= highMobilityThreshold &&
                    moveCount > CountPossibleMoves(before, srcRow, srcCol, piece, isWhite))
                    return $"activates {ChessUtilities.GetPieceName(pieceType)}";

                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Detect long diagonal control for bishops (Ethereal bonus)
        /// Bishops controlling both central squares on long diagonals
        /// </summary>
        public static string? DetectLongDiagonalControl(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                if (pieceType != PieceType.Bishop) return null;

                // Check if bishop is on a long diagonal (a1-h8 or a8-h1)
                bool onLongDiagonal = (pieceRow == pieceCol) || (pieceRow + pieceCol == 7);

                if (!onLongDiagonal) return null;

                // Check if bishop controls both central squares (d4, e4, d5, e5)
                List<(int, int)> centralSquares = new List<(int, int)>
                {
                    (4, 3), // d4
                    (4, 4), // e4
                    (3, 3), // d5
                    (3, 4)  // e5
                };

                int controlledCentralSquares = 0;
                foreach (var (r, c) in centralSquares)
                {
                    if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c))
                        controlledCentralSquares++;
                }

                if (controlledCentralSquares >= 2)
                    return "bishop controls long diagonal";

                return null;
            }
            catch
            {
                return null;
            }
        }

        #endregion Piece Activity Analysis

        #region King Safety Analysis

        /// <summary>
        /// Evaluate king shelter (friendly pawn shield)
        /// Inspired by Ethereal's king safety evaluation
        /// </summary>
        public static string? DetectKingShelter(ChessBoard board, int kingRow, int kingCol, bool isWhite)
        {
            try
            {
                char friendlyPawn = isWhite ? 'P' : 'p';
                int pawnShieldRow = isWhite ? kingRow + 1 : kingRow - 1;

                if (pawnShieldRow < 0 || pawnShieldRow >= 8) return null;

                int pawnShield = 0;

                // Check three files in front of king
                for (int fileOffset = -1; fileOffset <= 1; fileOffset++)
                {
                    int checkFile = kingCol + fileOffset;
                    if (checkFile < 0 || checkFile >= 8) continue;

                    if (board.GetPiece(pawnShieldRow, checkFile) == friendlyPawn)
                        pawnShield++;
                }

                if (pawnShield == 0)
                    return "exposes king (no pawn shield)";
                else if (pawnShield == 1)
                    return "weakens king safety";

                // Good pawn shield (2-3 pawns)
                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Detect weak squares near king
        /// Squares attacked by opponent but only defended by queen/king
        /// </summary>
        public static string? DetectWeakKingSquares(ChessBoard board, int kingRow, int kingCol, bool isWhite)
        {
            try
            {
                int weakSquareCount = 0;

                // Check squares around king
                for (int dr = -1; dr <= 1; dr++)
                {
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        if (dr == 0 && dc == 0) continue;

                        int r = kingRow + dr;
                        int c = kingCol + dc;

                        if (r < 0 || r >= 8 || c < 0 || c >= 8) continue;

                        // Is this square attacked by enemy?
                        bool attackedByEnemy = ChessUtilities.IsSquareDefended(board, r, c, !isWhite);

                        // Is it only defended by our king or queen?
                        bool poorlyDefended = !IsSquareWellDefended(board, r, c, isWhite);

                        if (attackedByEnemy && poorlyDefended)
                            weakSquareCount++;
                    }
                }

                if (weakSquareCount >= 3)
                    return "creates weak squares near king";

                return null;
            }
            catch
            {
                return null;
            }
        }

        #endregion King Safety Analysis

        #region Space Control

        /// <summary>
        /// How many of d4, e4, d5, e5 the piece on (<paramref name="pieceRow"/>,
        /// <paramref name="pieceCol"/>) attacks.
        /// </summary>
        public static int CentralSquaresAttacked(ChessBoard board, int pieceRow, int pieceCol, char piece)
        {
            try
            {
                // Central squares: d4, e4, d5, e5
                List<(int row, int col)> centralSquares = new List<(int, int)>
                {
                    (4, 3), // d4
                    (4, 4), // e4
                    (3, 3), // d5
                    (3, 4)  // e5
                };

                int controlledSquares = 0;
                foreach (var (r, c) in centralSquares)
                {
                    if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c))
                        controlledSquares++;
                }

                return controlledSquares;
            }
            catch
            {
                return 0;
            }
        }

        #endregion Space Control

        #region Helper Methods

        private static bool IsPawnAttacked(ChessBoard board, int row, int col, bool byWhite)
        {
            char pawn = byWhite ? 'P' : 'p';
            int attackDirection = byWhite ? 1 : -1; // Direction pawns attack FROM

            // Check two diagonal attack positions
            for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
            {
                int attackRow = row + attackDirection;
                int attackCol = col + fileOffset;

                if (attackRow >= 0 && attackRow < 8 && attackCol >= 0 && attackCol < 8)
                {
                    if (board.GetPiece(attackRow, attackCol) == pawn)
                        return true;
                }
            }

            return false;
        }

        private static bool IsPawnSupported(ChessBoard board, int row, int col, bool isWhite)
        {
            char pawn = isWhite ? 'P' : 'p';
            int supportDirection = isWhite ? 1 : -1; // Direction our pawns come FROM

            // Check two diagonal positions behind the piece
            for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
            {
                int supportRow = row + supportDirection;
                int supportCol = col + fileOffset;

                if (supportRow >= 0 && supportRow < 8 && supportCol >= 0 && supportCol < 8)
                {
                    if (board.GetPiece(supportRow, supportCol) == pawn)
                        return true;
                }
            }

            return false;
        }

        private static int CountPossibleMoves(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            int moveCount = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (r == pieceRow && c == pieceCol) continue;

                    if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c))
                    {
                        char targetPiece = board.GetPiece(r, c);
                        // Can move to empty squares or enemy pieces
                        if (targetPiece == '.' || char.IsUpper(targetPiece) != isWhite)
                            moveCount++;
                    }
                }
            }

            return moveCount;
        }

        private static bool IsSquareWellDefended(ChessBoard board, int row, int col, bool byWhite)
        {
            int defenderCount = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != byWhite) continue;

                    PieceType type = PieceHelper.GetPieceType(piece);

                    // Don't count king or queen as "good" defenders
                    if (type == PieceType.King || type == PieceType.Queen)
                        continue;

                    if (ChessUtilities.CanAttackSquare(board, r, c, piece, row, col))
                        defenderCount++;
                }
            }

            return defenderCount >= 1;
        }

        #endregion Helper Methods
    }
}