using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Shared chess utility functions used across multiple services.
    /// Consolidates duplicate code for piece movement, attack detection, and board analysis.
    /// </summary>
    public static class ChessUtilities
    {
        // =============================
        // DIRECTION CONSTANTS (shared to avoid repeated allocations)
        // =============================

        /// <summary>Bishop movement directions (diagonals)</summary>
        public static readonly (int dr, int dc)[] BishopDirections = { (1, 1), (1, -1), (-1, 1), (-1, -1) };

        /// <summary>Rook movement directions (orthogonals)</summary>
        public static readonly (int dr, int dc)[] RookDirections = { (0, 1), (0, -1), (1, 0), (-1, 0) };

        /// <summary>Queen/King movement directions (all 8)</summary>
        public static readonly (int dr, int dc)[] QueenDirections = { (1, 1), (1, -1), (-1, 1), (-1, -1), (0, 1), (0, -1), (1, 0), (-1, 0) };

        /// <summary>Knight movement offsets</summary>
        public static readonly (int dr, int dc)[] KnightOffsets = { (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2) };

        /// <summary>Gets sliding piece directions based on piece type</summary>
        public static (int dr, int dc)[] GetDirectionsForPiece(PieceType pieceType) => pieceType switch
        {
            PieceType.Bishop => BishopDirections,
            PieceType.Rook => RookDirections,
            PieceType.Queen => QueenDirections,
            _ => QueenDirections // King uses same directions but only one step
        };

        // =============================
        // PIECE VALUE AND NAMING
        // =============================

        /// <summary>
        /// Get exchange-evaluation value of piece type. King is deliberately a large
        /// finite value (not 0, not int.MaxValue) so SEE-style exchange math never treats
        /// capturing/losing the king as "free" or overflows — see GetMaterialValue for the
        /// separate, deliberately different King=0 value material-counting code needs.
        /// </summary>
        public static int GetPieceValue(PieceType pieceType)
        {
            return pieceType switch
            {
                PieceType.Pawn => 1,
                PieceType.Knight => 3,
                PieceType.Bishop => 3,
                PieceType.Rook => 5,
                PieceType.Queen => 9,
                PieceType.King => 100,
                _ => 0
            };
        }

        /// <summary>
        /// Get material-counting value of piece type (King=0, excluded from material totals —
        /// deliberately different from GetPieceValue's King=100, which exchange-evaluation
        /// code needs instead; CHESSDROID_AUDIT.md §6.3 flagged these as duplicate methods to
        /// consolidate, but EndgameAnalysis.GetPieceValue and MoveSharpnessAnalyzer.GetPieceValue
        /// both deliberately used King=0 — merging them onto GetPieceValue would have silently
        /// changed king's value from 0 to 100 in material-count contexts).
        /// </summary>
        public static int GetMaterialValue(PieceType pieceType)
        {
            return pieceType switch
            {
                PieceType.Pawn => 1,
                PieceType.Knight => 3,
                PieceType.Bishop => 3,
                PieceType.Rook => 5,
                PieceType.Queen => 9,
                PieceType.King => 0,
                _ => 0
            };
        }

        /// <summary>
        /// Get human-readable name of piece type
        /// </summary>
        public static string GetPieceName(PieceType pieceType)
        {
            return pieceType switch
            {
                PieceType.Pawn => "pawn",
                PieceType.Knight => "knight",
                PieceType.Bishop => "bishop",
                PieceType.Rook => "rook",
                PieceType.Queen => "queen",
                PieceType.King => "king",
                _ => "piece"
            };
        }

        // =============================
        // ATTACK AND DEFENSE DETECTION
        // =============================

        /// <summary>
        /// Check if a piece at (fromRow, fromCol) can attack a square at (toRow, toCol)
        /// </summary>
        public static bool CanAttackSquare(ChessBoard board, int fromRow, int fromCol, char piece, int toRow, int toCol)
        {
            if (fromRow == toRow && fromCol == toCol)
                return false;

            PieceType pieceType = PieceHelper.GetPieceType(piece);

            switch (pieceType)
            {
                case PieceType.Pawn:
                    bool isWhite = char.IsUpper(piece);
                    int direction = isWhite ? -1 : 1;
                    // Pawns attack diagonally
                    return (toRow == fromRow + direction) && Math.Abs(toCol - fromCol) == 1;

                case PieceType.Knight:
                    int rowDiff = Math.Abs(toRow - fromRow);
                    int colDiff = Math.Abs(toCol - fromCol);
                    return (rowDiff == 2 && colDiff == 1) || (rowDiff == 1 && colDiff == 2);

                case PieceType.Bishop:
                    return IsDiagonalClear(board, fromRow, fromCol, toRow, toCol);

                case PieceType.Rook:
                    return IsLineClear(board, fromRow, fromCol, toRow, toCol);

                case PieceType.Queen:
                    return IsDiagonalClear(board, fromRow, fromCol, toRow, toCol) ||
                           IsLineClear(board, fromRow, fromCol, toRow, toCol);

                case PieceType.King:
                    return Math.Abs(toRow - fromRow) <= 1 && Math.Abs(toCol - fromCol) <= 1;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Check if a square is attacked/defended by a specific side
        /// </summary>
        public static bool IsSquareAttackedBy(ChessBoard board, int row, int col, bool byWhite)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != byWhite) continue;

                    if (CanAttackSquare(board, r, c, piece, row, col))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Alias for IsSquareAttackedBy - check if a square is defended by a specific side
        /// </summary>
        public static bool IsSquareDefended(ChessBoard board, int row, int col, bool byWhite)
            => IsSquareAttackedBy(board, row, col, byWhite);

        // CHESSDROID_AUDIT.md §6.3: was an independent copy; redirected onto MoveGenerator's
        // (Phase 4 slice 1, perft-verified) after characterization tests (IsKingInCheckConsistencyTests)
        // confirmed the two already agreed everywhere.
        public static bool IsKingInCheck(ChessBoard board, bool kingIsWhite) => MoveGenerator.IsKingInCheck(board, kingIsWhite);

        /// <summary>
        /// Full checkmate detection: king is in check with no legal move for any piece
        /// (king escapes, captures of attacker, and blocking interpositions).
        /// </summary>
        public static bool IsKingMated(ChessBoard board, bool kingIsWhite)
        {
            var (kingRow, kingCol) = board.GetKingPosition(kingIsWhite);
            if (kingRow < 0) return false;
            if (!IsSquareAttackedBy(board, kingRow, kingCol, !kingIsWhite)) return false;

            // Try every piece of the side in check — if any move removes the check, not mated
            for (int fr = 0; fr < 8; fr++)
            for (int fc = 0; fc < 8; fc++)
            {
                char piece = board.GetPiece(fr, fc);
                if (piece == '.') continue;
                if (char.IsUpper(piece) != kingIsWhite) continue;

                for (int tr = 0; tr < 8; tr++)
                for (int tc = 0; tc < 8; tc++)
                {
                    if (!CanPseudoMove(board, fr, fc, piece, tr, tc, kingIsWhite)) continue;

                    // Apply move on a scratch board and test if king is still in check
                    var test = new ChessBoard(board.GetArray());
                    test.SetPiece(fr, fc, '.');
                    test.SetPiece(tr, tc, piece);

                    int kr = (piece == 'K' || piece == 'k') ? tr : kingRow;
                    int kc = (piece == 'K' || piece == 'k') ? tc : kingCol;
                    if (!IsSquareAttackedBy(test, kr, kc, !kingIsWhite)) return false;
                }
            }
            return true;
        }

        // Returns true if piece at (fr,fc) can pseudo-legally move to (tr,tc)
        // (piece movement rules only — does not check for leaving king in check).
        private static bool CanPseudoMove(ChessBoard board, int fr, int fc, char piece, int tr, int tc, bool isWhite)
        {
            if (tr == fr && tc == fc) return false;
            char target = board.GetPiece(tr, tc);
            if (target != '.' && char.IsUpper(target) == isWhite) return false; // own piece

            char p = char.ToLowerInvariant(piece);
            switch (p)
            {
                case 'p':
                    int dir = isWhite ? -1 : 1;
                    if (tc == fc && target == '.')
                    {
                        if (tr == fr + dir) return true;
                        int startRank = isWhite ? 6 : 1;
                        if (fr == startRank && tr == fr + 2 * dir && board.GetPiece(fr + dir, fc) == '.') return true;
                    }
                    return tr == fr + dir && Math.Abs(tc - fc) == 1 && target != '.';
                case 'n':
                    int dr = Math.Abs(tr - fr), dc = Math.Abs(tc - fc);
                    return (dr == 2 && dc == 1) || (dr == 1 && dc == 2);
                case 'b':
                    return IsDiagonalClear(board, fr, fc, tr, tc);
                case 'r':
                    return IsLineClear(board, fr, fc, tr, tc);
                case 'q':
                    return IsDiagonalClear(board, fr, fc, tr, tc) || IsLineClear(board, fr, fc, tr, tc);
                case 'k':
                    return Math.Abs(tr - fr) <= 1 && Math.Abs(tc - fc) <= 1;
                default:
                    return false;
            }
        }

        // =============================
        // PATH VALIDATION
        // =============================

        /// <summary>
        /// Check if diagonal path is clear between two squares
        /// </summary>
        public static bool IsDiagonalClear(ChessBoard board, int fromRow, int fromCol, int toRow, int toCol)
        {
            int rowDiff = Math.Abs(toRow - fromRow);
            int colDiff = Math.Abs(toCol - fromCol);

            // Not a diagonal
            if (rowDiff != colDiff || rowDiff == 0)
                return false;

            int rowStep = toRow > fromRow ? 1 : -1;
            int colStep = toCol > fromCol ? 1 : -1;

            int r = fromRow + rowStep;
            int c = fromCol + colStep;

            while (r != toRow && c != toCol)
            {
                if (board.GetPiece(r, c) != '.')
                    return false;

                r += rowStep;
                c += colStep;
            }

            return true;
        }

        /// <summary>
        /// Check if straight line path is clear between two squares
        /// </summary>
        public static bool IsLineClear(ChessBoard board, int fromRow, int fromCol, int toRow, int toCol)
        {
            // Must be same row or same column
            if (fromRow != toRow && fromCol != toCol)
                return false;

            if (fromRow == toRow && fromCol == toCol)
                return false;

            int rowStep = 0;
            int colStep = 0;

            if (fromRow == toRow)
            {
                // Horizontal movement
                colStep = toCol > fromCol ? 1 : -1;
            }
            else
            {
                // Vertical movement
                rowStep = toRow > fromRow ? 1 : -1;
            }

            int r = fromRow + rowStep;
            int c = fromCol + colStep;

            while (r != toRow || c != toCol)
            {
                if (board.GetPiece(r, c) != '.')
                    return false;

                r += rowStep;
                c += colStep;
            }

            return true;
        }

        // =============================
        // BOARD ANALYSIS HELPERS
        // =============================

        /// <summary>
        /// Convert row/col indices to algebraic notation (e.g., 0,4 -> "e8")
        /// </summary>
        public static string GetSquareName(int row, int col)
        {
            char file = (char)('a' + col);
            int rank = 8 - row;
            return $"{file}{rank}";
        }

        /// <summary>
        /// Count number of attackers on a square
        /// </summary>
        public static int CountAttackers(ChessBoard board, int row, int col, bool byWhite)
        {
            int count = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != byWhite) continue;

                    if (CanAttackSquare(board, r, c, piece, row, col))
                        count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Count number of defenders of a square (excludes the piece on the square itself)
        /// </summary>
        public static int CountDefenders(ChessBoard board, int row, int col, bool byWhite)
        {
            int count = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (r == row && c == col) continue; // Don't count the piece itself

                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != byWhite) continue;

                    if (CanAttackSquare(board, r, c, piece, row, col))
                        count++;
                }
            }

            return count;
        }

        /// <summary>
        /// True when the opponent can take the forking piece on (row, col) without losing
        /// material: it is attacked and either undefended, or attacked by something worth no
        /// more than it. A fork refuted this way is not a fork (e.g. a knight "forking" a knight
        /// that simply captures it back).
        /// </summary>
        public static bool CanForkerBeSafelyCaptured(ChessBoard board, int row, int col, bool forkerIsWhite)
        {
            if (!IsSquareAttackedBy(board, row, col, !forkerIsWhite)) return false;
            if (!IsSquareAttackedBy(board, row, col, forkerIsWhite)) return true;
            int forkerValue = GetPieceValue(PieceHelper.GetPieceType(board.GetPiece(row, col)));
            return GetLowestAttackerValue(board, row, col, !forkerIsWhite) <= forkerValue;
        }

        /// <summary>
        /// True when the piece on (row, col) can be captured at a material loss for its owner:
        /// it is attacked and either undefended, or attacked by something worth strictly less.
        /// Equal trades are not counted.
        /// </summary>
        public static bool IsPieceEnPrise(ChessBoard board, int row, int col, bool ownerIsWhite)
        {
            char piece = board.GetPiece(row, col);
            if (piece == '.') return false;
            if (!IsSquareAttackedBy(board, row, col, !ownerIsWhite)) return false;
            if (!IsSquareAttackedBy(board, row, col, ownerIsWhite)) return true;
            int value = GetPieceValue(PieceHelper.GetPieceType(piece));
            return GetLowestAttackerValue(board, row, col, !ownerIsWhite) < value;
        }

        /// <summary>
        /// Value of the most valuable piece of <paramref name="ownerIsWhite"/>'s side (excluding
        /// the moved piece on its destination, and the king) that was safe before a move but is
        /// en prise after it — i.e. what the move newly hangs, typically by uncovering a line
        /// (e.g. ...Bd7-e8 opening the d-file onto the queen). Returns 0 if nothing new hangs.
        /// </summary>
        public static int GetNewlyHangingValue(ChessBoard before, ChessBoard after, int destRow, int destCol, bool ownerIsWhite)
            => GetNewlyHangingValue(before, after, destRow, destCol, ownerIsWhite, out _);

        /// <inheritdoc cref="GetNewlyHangingValue(ChessBoard, ChessBoard, int, int, bool)"/>
        /// <param name="hungType">Type of that piece (meaningless when the result is 0).</param>
        public static int GetNewlyHangingValue(ChessBoard before, ChessBoard after, int destRow, int destCol, bool ownerIsWhite, out PieceType hungType)
        {
            int worst = 0;
            hungType = PieceType.Pawn;
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (r == destRow && c == destCol) continue;
                    char p = after.GetPiece(r, c);
                    if (p == '.' || char.IsUpper(p) != ownerIsWhite) continue;
                    PieceType t = PieceHelper.GetPieceType(p);
                    if (t == PieceType.King) continue;
                    if (before.GetPiece(r, c) != p) continue;
                    if (!IsPieceEnPrise(after, r, c, ownerIsWhite)) continue;
                    if (IsPieceEnPrise(before, r, c, ownerIsWhite)) continue;
                    int v = GetPieceValue(t);
                    if (v > worst) { worst = v; hungType = t; }
                }
            }
            return worst;
        }

        /// <summary>
        /// Get the value of the lowest-value attacker of a square
        /// Returns 0 if no attackers
        /// </summary>
        public static int GetLowestAttackerValue(ChessBoard board, int row, int col, bool attackerIsWhite)
        {
            int lowestValue = int.MaxValue;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != attackerIsWhite) continue;

                    if (CanAttackSquare(board, r, c, piece, row, col))
                    {
                        int value = GetPieceValue(PieceHelper.GetPieceType(piece));
                        if (value < lowestValue)
                            lowestValue = value;
                    }
                }
            }

            return lowestValue == int.MaxValue ? 0 : lowestValue;
        }

        // =============================
        // BLOCKING DETECTION
        // =============================

        /// <summary>
        /// Check if a sliding piece attack can be blocked by interposing a piece.
        /// For bishop, rook, and queen attacks, a defender can place a piece between
        /// the attacker and target to block the threat.
        /// </summary>
        /// <param name="board">Current board position</param>
        /// <param name="targetRow">Row of the piece being attacked</param>
        /// <param name="targetCol">Column of the piece being attacked</param>
        /// <param name="defenderIsWhite">Color of the defending side (same as the target piece)</param>
        /// <returns>True if the attack can be blocked</returns>
        public static bool CanBlockSlidingAttack(ChessBoard board, int targetRow, int targetCol, bool defenderIsWhite)
        {
            // Find all attackers of the target square
            var attackers = FindAttackers(board, targetRow, targetCol, !defenderIsWhite);

            foreach (var (attackerRow, attackerCol, attackerPiece) in attackers)
            {
                PieceType attackerType = PieceHelper.GetPieceType(attackerPiece);

                // Only sliding pieces (bishop, rook, queen) can be blocked
                // Knight attacks cannot be blocked
                if (attackerType != PieceType.Bishop && attackerType != PieceType.Rook && attackerType != PieceType.Queen)
                    continue;

                // Get squares between attacker and target
                var blockingSquares = GetSquaresBetween(attackerRow, attackerCol, targetRow, targetCol);

                if (blockingSquares.Count == 0)
                    continue; // Adjacent attack, can't be blocked

                // Check if any defender piece can move to a blocking square
                foreach (var (blockRow, blockCol) in blockingSquares)
                {
                    if (CanDefenderReachSquare(board, blockRow, blockCol, defenderIsWhite))
                    {
                        return true; // Found a way to block this attacker
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Find all pieces of the specified color that attack a given square.
        /// </summary>
        public static List<(int row, int col, char piece)> FindAttackers(ChessBoard board, int targetRow, int targetCol, bool attackerIsWhite)
        {
            var attackers = new List<(int row, int col, char piece)>();

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != attackerIsWhite) continue;

                    if (CanAttackSquare(board, r, c, piece, targetRow, targetCol))
                    {
                        attackers.Add((r, c, piece));
                    }
                }
            }

            return attackers;
        }

        /// <summary>
        /// Get all squares between two points (exclusive of both endpoints).
        /// Only works for straight lines (horizontal, vertical, diagonal).
        /// </summary>
        public static List<(int row, int col)> GetSquaresBetween(int fromRow, int fromCol, int toRow, int toCol)
        {
            var squares = new List<(int, int)>();

            int rowDir = Math.Sign(toRow - fromRow);
            int colDir = Math.Sign(toCol - fromCol);

            // Must be a straight line (rook) or diagonal (bishop)
            int rowDiff = Math.Abs(toRow - fromRow);
            int colDiff = Math.Abs(toCol - fromCol);

            if (rowDiff != colDiff && rowDiff != 0 && colDiff != 0)
                return squares; // Not a valid line

            int r = fromRow + rowDir;
            int c = fromCol + colDir;

            while (r != toRow || c != toCol)
            {
                squares.Add((r, c));
                r += rowDir;
                c += colDir;

                // Safety check to prevent infinite loop
                if (squares.Count > 7) break;
            }

            return squares;
        }

        /// <summary>
        /// Check if any piece of the specified color can move to the given square.
        /// </summary>
        private static bool CanDefenderReachSquare(ChessBoard board, int targetRow, int targetCol, bool defenderIsWhite)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != defenderIsWhite) continue;

                    PieceType pieceType = PieceHelper.GetPieceType(piece);

                    // Don't count the king as a blocker (too valuable/risky)
                    if (pieceType == PieceType.King) continue;

                    // Check if this piece can legally move to the blocking square
                    if (CanPieceMoveToSquare(board, r, c, piece, targetRow, targetCol, defenderIsWhite))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Check if a specific piece can move to a given square (for blocking).
        /// </summary>
        private static bool CanPieceMoveToSquare(ChessBoard board, int fromRow, int fromCol, char piece, int toRow, int toCol, bool pieceIsWhite)
        {
            // Target square must be empty (we're blocking, not capturing)
            if (board.GetPiece(toRow, toCol) != '.')
                return false;

            PieceType pieceType = PieceHelper.GetPieceType(piece);

            switch (pieceType)
            {
                case PieceType.Pawn:
                    int direction = pieceIsWhite ? -1 : 1;
                    int startRank = pieceIsWhite ? 6 : 1;

                    // Single push
                    if (fromCol == toCol && fromRow + direction == toRow)
                        return true;

                    // Double push from starting position
                    if (fromCol == toCol && fromRow == startRank && fromRow + 2 * direction == toRow)
                    {
                        // Check that the intermediate square is empty
                        if (board.GetPiece(fromRow + direction, fromCol) == '.')
                            return true;
                    }
                    return false;

                case PieceType.Knight:
                    int rowDiff = Math.Abs(toRow - fromRow);
                    int colDiff = Math.Abs(toCol - fromCol);
                    return (rowDiff == 2 && colDiff == 1) || (rowDiff == 1 && colDiff == 2);

                case PieceType.Bishop:
                    if (Math.Abs(toRow - fromRow) != Math.Abs(toCol - fromCol))
                        return false;
                    return IsPathClearForBlock(board, fromRow, fromCol, toRow, toCol);

                case PieceType.Rook:
                    if (toRow != fromRow && toCol != fromCol)
                        return false;
                    return IsPathClearForBlock(board, fromRow, fromCol, toRow, toCol);

                case PieceType.Queen:
                    bool isDiagonal = Math.Abs(toRow - fromRow) == Math.Abs(toCol - fromCol);
                    bool isStraight = toRow == fromRow || toCol == fromCol;
                    if (!isDiagonal && !isStraight)
                        return false;
                    return IsPathClearForBlock(board, fromRow, fromCol, toRow, toCol);

                default:
                    return false;
            }
        }

        /// <summary>
        /// Check if the path between two squares is clear (no pieces in the way).
        /// </summary>
        private static bool IsPathClearForBlock(ChessBoard board, int fromRow, int fromCol, int toRow, int toCol)
        {
            int rowDir = Math.Sign(toRow - fromRow);
            int colDir = Math.Sign(toCol - fromCol);

            int r = fromRow + rowDir;
            int c = fromCol + colDir;

            while (r != toRow || c != toCol)
            {
                if (board.GetPiece(r, c) != '.')
                    return false;
                r += rowDir;
                c += colDir;
            }

            return true;
        }

        // =============================
        // CHECK DETECTION
        // =============================

        /// <summary>
        /// Checks if a piece on the given square is giving check to the enemy king.
        /// </summary>
        public static bool IsGivingCheck(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            // Find enemy king - O(1) using cached position
            var (kingRow, kingCol) = board.GetKingPosition(!isWhite);
            if (kingRow < 0) return false;

            return CanAttackSquare(board, pieceRow, pieceCol, piece, kingRow, kingCol);
        }

        // =============================
        // PHANTOM THREAT DETECTION
        // =============================

        /// <summary>
        /// Checks if the moving piece will be immediately recaptured, making tactical threats "phantom".
        /// Two scenarios trigger this:
        /// 1. Piece gives check AND will be recaptured (opponent must deal with check)
        /// 2. Piece captures on a defended square (opponent will recapture to regain material)
        ///
        /// Examples:
        /// - Qxd8+ where queen captures with check but will be recaptured
        /// - Bxc6+ where a pawn can simply recapture - fork on king+knight is phantom
        /// - Bxf3 where bishop captures defended knight - queen/bishop will recapture
        /// </summary>
        public static bool IsPieceImmediatelyRecapturable(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite, ChessBoard? originalBoard = null)
        {
            // Check if our piece can be captured by the opponent
            bool canBeRecaptured = IsSquareDefended(board, pieceRow, pieceCol, !isWhite);
            if (!canBeRecaptured) return false;

            // SCENARIO 1: Check if we're giving check
            bool givesCheck = IsGivingCheck(board, pieceRow, pieceCol, piece, isWhite);

            // SCENARIO 2: Check if we just made a capture on a defended square
            // If originalBoard is provided, check if there was a piece on the destination
            bool madeCapture = false;
            if (originalBoard != null)
            {
                char originalPiece = originalBoard.GetPiece(pieceRow, pieceCol);
                // There was an enemy piece on this square that we captured
                madeCapture = originalPiece != '.' && char.IsUpper(originalPiece) != isWhite;
            }

            // SCENARIO 3: Pawn push to a defended square — pawn will be captured immediately
            // Exception: if the pawn itself creates a tempo attack (attacks a valuable enemy piece),
            // the opponent will likely retreat rather than capture the pawn.
            PieceType movingPieceType = PieceHelper.GetPieceType(piece);
            if (!givesCheck && !madeCapture && movingPieceType == PieceType.Pawn)
            {
                int attackDir = (piece == 'P' || char.IsUpper(piece)) ? -1 : 1; // white pawn attacks upward
                bool attacksValuableEnemy = false;
                for (int dc = -1; dc <= 1; dc += 2)
                {
                    int ar = pieceRow + attackDir;
                    int ac = pieceCol + dc;
                    if (ar < 0 || ar >= 8 || ac < 0 || ac >= 8) continue;
                    char attacked = board.GetPiece(ar, ac);
                    if (attacked == '.') continue;
                    bool attackedIsWhite = char.IsUpper(attacked);
                    if (attackedIsWhite == isWhite) continue; // own piece
                    if (GetPieceValue(PieceHelper.GetPieceType(attacked)) >= 3)
                    {
                        attacksValuableEnemy = true;
                        break;
                    }
                }
                if (!attacksValuableEnemy)
                    return true;
            }

            // If neither giving check nor made a capture, piece might not be recaptured
            // (e.g., moving to a defended square without capturing - opponent might not want to trade)
            if (!givesCheck && !madeCapture) return false;

            // For captures on defended squares (without check), opponent will almost certainly recapture
            // Exception: if our piece is worth much more than theirs, they might not want to trade
            if (madeCapture && !givesCheck)
            {
                // Get the value of our piece
                int ourPieceValue = GetPieceValue(PieceHelper.GetPieceType(piece));

                // Get the lowest value attacker (recapturer)
                int lowestRecapturerValue = GetLowestAttackerValue(board, pieceRow, pieceCol, !isWhite);

                // If they can recapture with equal or lower value piece, they will definitely do it
                // e.g., Bishop (3) captured knight, queen (9) or bishop (3) can recapture - they will
                if (lowestRecapturerValue <= ourPieceValue)
                {
                    return true; // Piece will be recaptured - threats are phantom
                }

                // If recapturer is worth more than our piece, they might still recapture
                // but it's less certain. For now, assume they will if it's a minor piece capturing
                // and they have any defender (tactical complexity often forces recapture)
                // Actually, let's be conservative: if ANY piece can recapture, assume they will
                // because leaving our piece there is usually worse
                return true;
            }

            // From here on, we're giving check - use the more sophisticated logic
            // to determine if opponent MUST recapture (no other way to escape check)

            // IMPORTANT: If a PAWN can recapture, it's almost always going to happen.
            // Pawn recapture is "free" - opponent wins material AND escapes check.
            // This covers cases like Bxc6+ bxc6 where the "fork" is phantom.
            char enemyPawn = isWhite ? 'p' : 'P';
            // Black pawns (capturing white pieces) are ABOVE our piece (lower row index) and capture downward
            // White pawns (capturing black pieces) are BELOW our piece (higher row index) and capture upward
            int pawnCaptureDir = isWhite ? -1 : 1; // Where enemy pawn would be relative to our piece

            // Check if an enemy pawn can capture our piece
            int pawnRow = pieceRow + pawnCaptureDir;
            if (pawnRow >= 0 && pawnRow < 8)
            {
                // Check both diagonal squares where a pawn could be
                for (int dc = -1; dc <= 1; dc += 2)
                {
                    int pawnCol = pieceCol + dc;
                    if (pawnCol >= 0 && pawnCol < 8)
                    {
                        if (board.GetPiece(pawnRow, pawnCol) == enemyPawn)
                        {
                            // A pawn can recapture - this is a phantom threat
                            return true;
                        }
                    }
                }
            }

            // Find enemy king to check escape squares - O(1) using cached position
            var (kingRow, kingCol) = board.GetKingPosition(!isWhite);
            if (kingRow < 0) return false;
            char enemyKing = isWhite ? 'k' : 'K';

            // Check if king can escape to a safe square (not capturing our piece)
            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;
                    int newRow = kingRow + dr;
                    int newCol = kingCol + dc;
                    if (newRow < 0 || newRow >= 8 || newCol < 0 || newCol >= 8) continue;

                    // Skip if this is our piece's square (that would be capturing, not escaping)
                    if (newRow == pieceRow && newCol == pieceCol) continue;

                    char targetSquare = board.GetPiece(newRow, newCol);
                    // Can't move to square with own piece
                    if (targetSquare != '.' && char.IsUpper(targetSquare) == !isWhite) continue;

                    // Check if square is safe (simulate king move)
                    using var pooled = BoardPool.Rent(board);
                    ChessBoard tempBoard = pooled.Board;
                    tempBoard.SetPiece(kingRow, kingCol, '.');
                    tempBoard.SetPiece(newRow, newCol, enemyKing);

                    if (!IsSquareAttackedBy(tempBoard, newRow, newCol, isWhite))
                    {
                        // King has an escape square - our piece might survive
                        return false;
                    }
                }
            }

            // Check if check can be blocked (only matters for sliding pieces)
            PieceType pieceType = PieceHelper.GetPieceType(piece);
            if (pieceType == PieceType.Bishop || pieceType == PieceType.Rook || pieceType == PieceType.Queen)
            {
                // Can a piece block between our piece and their king?
                if (CanBlockSlidingAttack(board, kingRow, kingCol, !isWhite))
                {
                    // Check can be blocked - our piece might survive
                    return false;
                }
            }

            // King can't escape and can't block - must capture our piece
            return true;
        }

        // =============================
        // PIECE ESCAPE ANALYSIS
        // =============================

        /// <summary>
        /// Check if a piece can escape to a safe square.
        /// Used for threat detection and defense analysis.
        /// </summary>
        public static bool CanPieceEscape(ChessBoard board, int pieceRow, int pieceCol, char piece, bool pieceIsWhite)
        {
            var possibleMoves = GetPossibleMovesForPiece(board, pieceRow, pieceCol, piece, pieceIsWhite);
            foreach (var (newRow, newCol) in possibleMoves)
            {
                if (IsSafeEscapeSquare(board, pieceRow, pieceCol, newRow, newCol, piece, pieceIsWhite))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Whether moving <paramref name="piece"/> to (toRow, toCol) gets it out of trouble: nothing
        /// attacks the square, or it's defended and every attacker is worth at least as much as the
        /// piece, so taking there doesn't win anything. Judged with the piece already moved — on its
        /// old square it can "cover" its own escape (…Ne4 covers c5). Before 9.Qxd4 in
        /// Mackenzie–Hosmer, …Nc5 (hit only by the queen, defended by Be7) was ignored and the knight
        /// called trapped.
        /// </summary>
        public static bool IsSafeEscapeSquare(ChessBoard board, int fromRow, int fromCol, int toRow, int toCol, char piece, bool pieceIsWhite)
        {
            using var pooled = BoardPool.Rent(board);
            ChessBoard tempBoard = pooled.Board;
            tempBoard.SetPiece(fromRow, fromCol, '.');
            tempBoard.SetPiece(toRow, toCol, piece);
            if (!IsSquareAttackedBy(tempBoard, toRow, toCol, !pieceIsWhite))
                return true;
            return IsSquareAttackedBy(tempBoard, toRow, toCol, pieceIsWhite) &&
                   GetLowestAttackerValue(tempBoard, toRow, toCol, !pieceIsWhite) >= GetPieceValue(PieceHelper.GetPieceType(piece));
        }

        /// <summary>
        /// Count how many safe squares a piece can move to.
        /// simulateMove determines whether to fully simulate the move or just check if target is defended.
        /// </summary>
        public static int CountSafeSquaresForPiece(ChessBoard board, int pieceRow, int pieceCol, char piece, bool pieceIsWhite, bool simulateMove = false)
        {
            int safeCount = 0;
            var possibleMoves = GetPossibleMovesForPiece(board, pieceRow, pieceCol, piece, pieceIsWhite);
            foreach (var (newRow, newCol) in possibleMoves)
            {
                bool isSafe;
                if (simulateMove)
                {
                    using var pooled = BoardPool.Rent(board);
                    ChessBoard tempBoard = pooled.Board;
                    tempBoard.SetPiece(pieceRow, pieceCol, '.');
                    tempBoard.SetPiece(newRow, newCol, piece);
                    isSafe = !IsSquareAttackedBy(tempBoard, newRow, newCol, !pieceIsWhite);
                }
                else
                {
                    isSafe = !IsSquareDefended(board, newRow, newCol, !pieceIsWhite);
                }
                if (isSafe) safeCount++;
            }
            return safeCount;
        }

        /// <summary>
        /// Get all possible moves for a piece (includes captures and legal moves).
        /// Extracted from ThreatDetection for reuse.
        /// </summary>
        private static List<(int row, int col)> GetPossibleMovesForPiece(ChessBoard board, int row, int col, char piece, bool isWhite)
        {
            var moves = new List<(int, int)>();
            PieceType pieceType = PieceHelper.GetPieceType(piece);

            switch (pieceType)
            {
                case PieceType.Pawn:
                    // Pawns can move forward or capture diagonally
                    int direction = isWhite ? -1 : 1;
                    int newRow = row + direction;
                    if (newRow >= 0 && newRow < 8)
                    {
                        // Forward move
                        if (board.GetPiece(newRow, col) == '.')
                            moves.Add((newRow, col));

                        // Captures
                        for (int dc = -1; dc <= 1; dc += 2)
                        {
                            int nc = col + dc;
                            if (nc >= 0 && nc < 8)
                            {
                                char target = board.GetPiece(newRow, nc);
                                if (target != '.' && char.IsUpper(target) != isWhite)
                                    moves.Add((newRow, nc));
                            }
                        }
                    }
                    break;

                case PieceType.Knight:
                    foreach (var (dR, dC) in KnightOffsets)
                    {
                        int nr = row + dR, nc = col + dC;
                        if (nr >= 0 && nr < 8 && nc >= 0 && nc < 8)
                        {
                            char target = board.GetPiece(nr, nc);
                            if (target == '.' || char.IsUpper(target) != isWhite)
                                moves.Add((nr, nc));
                        }
                    }
                    break;

                case PieceType.King:
                    for (int dr = -1; dr <= 1; dr++)
                    {
                        for (int dc = -1; dc <= 1; dc++)
                        {
                            if (dr == 0 && dc == 0) continue;
                            int nr = row + dr, nc = col + dc;
                            if (nr >= 0 && nr < 8 && nc >= 0 && nc < 8)
                            {
                                char target = board.GetPiece(nr, nc);
                                if (target == '.' || char.IsUpper(target) != isWhite)
                                    moves.Add((nr, nc));
                            }
                        }
                    }
                    break;

                case PieceType.Bishop:
                case PieceType.Rook:
                case PieceType.Queen:
                    var dirs = GetDirectionsForPiece(pieceType);

                    foreach (var (dR, dC) in dirs)
                    {
                        int nr = row + dR, nc = col + dC;
                        while (nr >= 0 && nr < 8 && nc >= 0 && nc < 8)
                        {
                            char target = board.GetPiece(nr, nc);
                            if (target == '.')
                            {
                                moves.Add((nr, nc));
                            }
                            else
                            {
                                if (char.IsUpper(target) != isWhite)
                                    moves.Add((nr, nc));
                                break;
                            }
                            nr += dR;
                            nc += dC;
                        }
                    }
                    break;
            }

            return moves;
        }
    }
}