using System.Globalization;
using ChessDroid.Models;

namespace ChessDroid.Services
{
    /// <summary>
    /// Delegate for applying UCI moves with ref parameters for castling and en passant
    /// </summary>
    public delegate void ApplyUciMoveHandler(ChessBoard board, string uciMove, ref string castlingRights, ref string enPassant);

    /// <summary>
    /// Service for chess notation conversions (UCI to SAN, FEN parsing, etc.)
    /// </summary>
    public class ChessNotationService
    {
        private static readonly char[] SpaceSeparator = { ' ' };
        private static readonly char[] WhitespaceSeparators = { ' ', '\t', '\r', '\n' };

        /// <summary>
        /// Validates if a string is a valid UCI move format
        /// </summary>
        public static bool IsValidUCIMove(string? s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 4)
                return false;
            char a = s[0];
            char b = s[1];
            char c = s[2];
            char d = s[3];
            bool filesOk = (a >= 'a' && a <= 'h') && (c >= 'a' && c <= 'h');
            bool ranksOk = (b >= '1' && b <= '8') && (d >= '1' && d <= '8');
            return filesOk && ranksOk;
        }

        /// <summary>
        /// Converts algebraic notation (e.g., "e4") to board indices
        /// </summary>
        public static (int row, int col) NotationToIndices(string square, bool blackAtBottom)
        {
            // Validate input
            if (string.IsNullOrEmpty(square) || square.Length < 2)
                return (0, 0); // Return default position if invalid

            // Validate characters are in valid range
            if (square[0] < 'a' || square[0] > 'h' || square[1] < '1' || square[1] > '8')
                return (0, 0); // Return default position if invalid

            int fileChar = square[0] - 'a';
            int rank = square[1] - '0';
            if (!blackAtBottom)
            {
                int row = 8 - rank;
                int col = fileChar;
                return (row, col);
            }
            else
            {
                int row = rank - 1;
                int col = 7 - fileChar;
                return (row, col);
            }
        }

        /// <summary>
        /// Extracts position part from FEN (ignores move counters)
        /// </summary>
        public static string GetPositionFromFEN(string fen)
        {
            if (string.IsNullOrEmpty(fen))
                return "";

            var parts = fen.Split(' ');
            if (parts.Length >= 4)
            {
                // Return position + turn + castling + en passant
                return $"{parts[0]} {parts[1]} {parts[2]} {parts[3]}";
            }
            return fen;
        }

        /// <summary>
        /// Generates FEN position string from board array
        /// </summary>
        public static string GenerateFENFromBoard(ChessBoard board)
        {
            List<string> rows = new List<string>();
            for (int row = 0; row < 8; row++)
            {
                int emptyCount = 0;
                string rowFen = "";
                for (int col = 0; col < 8; col++)
                {
                    char piece = board[row, col];
                    if (piece == '.')
                    {
                        emptyCount++;
                    }
                    else
                    {
                        if (emptyCount > 0)
                        {
                            rowFen += emptyCount.ToString(CultureInfo.InvariantCulture);
                            emptyCount = 0;
                        }
                        rowFen += piece;
                    }
                }
                if (emptyCount > 0)
                {
                    rowFen += emptyCount.ToString(CultureInfo.InvariantCulture);
                }
                rows.Add(rowFen);
            }
            return string.Join("/", rows);
        }

        /// <summary>
        /// Converts UCI move (e.g., "e2e4") to Standard Algebraic Notation (e.g., "e4", "Nf3")
        /// </summary>
        public static string ConvertUCIToSAN(string uciMove, string fen, Func<ChessBoard, int, int, char, int, int, bool> canReachSquare,
            Func<ChessBoard, char, bool, int, int, List<(int row, int col)>> findAllPiecesOfSameType)
        {
            // Validate input
            if (string.IsNullOrEmpty(uciMove) || uciMove.Length < 4)
                return uciMove ?? "";

            ChessBoard board = ChessBoard.FromFEN(fen);

            string source = uciMove.Substring(0, 2);
            string dest = uciMove.Substring(2, 2);

            // Validate source and dest
            if (source.Length != 2 || dest.Length != 2)
                return uciMove;
            if (source[0] < 'a' || source[0] > 'h' || source[1] < '1' || source[1] > '8')
                return uciMove;
            if (dest[0] < 'a' || dest[0] > 'h' || dest[1] < '1' || dest[1] > '8')
                return uciMove;

            int srcFile = source[0] - 'a';
            int srcRank = 8 - (source[1] - '0');
            int destFile = dest[0] - 'a';
            int destRank = 8 - (dest[1] - '0');

            char piece = board[srcRank, srcFile];

            // Guard against empty source square (board state may be desynced)
            if (piece == '.' || PieceHelper.GetPieceType(piece) == PieceType.None)
            {
                // Return the UCI move as-is if we can't convert it properly
                // This prevents broken notation like ".b1"
                return uciMove;
            }

            string pieceLetter = "";
            if (PieceHelper.GetPieceType(piece) != PieceType.Pawn)
            {
                pieceLetter = piece.ToString().ToUpperInvariant();
                if (pieceLetter == "K") pieceLetter = "K";
                else if (pieceLetter == "Q") pieceLetter = "Q";
                else if (pieceLetter == "R") pieceLetter = "R";
                else if (pieceLetter == "B") pieceLetter = "B";
                else if (pieceLetter == "N") pieceLetter = "N";
            }

            // En passant: a pawn moving diagonally onto an EMPTY square is still a capture in
            // SAN terms (it removes the pawn on the square behind the destination) — without
            // this, en passant moves lost their "x" and source-file letter entirely (e.g.
            // "d6" instead of "exd6"), which is wrong per SAN and ambiguous on re-import.
            bool isEnPassant = PieceHelper.GetPieceType(piece) == PieceType.Pawn &&
                srcFile != destFile && board[destRank, destFile] == '.';
            bool isCapture = board[destRank, destFile] != '.' || isEnPassant;

            if (PieceHelper.GetPieceType(piece) == PieceType.King && srcRank == destRank)
            {
                char ownRook = char.IsUpper(piece) ? 'R' : 'r';

                // Chess960 castling: king-captures-own-rook encoding (any king starting file).
                // Must be detected before the generic isCapture path — it is NOT a real capture.
                if (board[destRank, destFile] == ownRook)
                    return destFile > srcFile ? "O-O" : "O-O-O";

                // Standard castling: king moves exactly 2 squares to an empty square.
                if (Math.Abs(destFile - srcFile) == 2 && !isCapture)
                    return destFile > srcFile ? "O-O" : "O-O-O";
            }

            // For pawn captures, we need to show source file
            if (PieceHelper.GetPieceType(piece) == PieceType.Pawn && isCapture)
            {
                pieceLetter = source[0].ToString();
            }

            // Disambiguation
            string disambiguator = "";
            if (PieceHelper.GetPieceType(piece) != PieceType.Pawn && PieceHelper.GetPieceType(piece) != PieceType.King)
            {
                char pieceLower = char.ToLowerInvariant(piece);
                bool isWhite = char.IsUpper(piece);
                var sameTypePieces = findAllPiecesOfSameType(board, pieceLower, isWhite, destRank, destFile);

                if (sameTypePieces.Count > 1)
                {
                    bool sameFile = sameTypePieces.Any(p => p.col == srcFile && (p.row != srcRank || p.col != srcFile));
                    bool sameRank = sameTypePieces.Any(p => p.row == srcRank && (p.row != srcRank || p.col != srcFile));

                    if (!sameFile)
                    {
                        disambiguator = source[0].ToString();
                    }
                    else if (!sameRank)
                    {
                        disambiguator = source[1].ToString();
                    }
                    else
                    {
                        disambiguator = source;
                    }
                }
            }

            string captureSymbol = isCapture ? "x" : "";
            string promotion = "";
            if (uciMove.Length > 4)
            {
                promotion = "=" + uciMove[4].ToString().ToUpperInvariant();
            }

            return $"{pieceLetter}{disambiguator}{captureSymbol}{dest}{promotion}";
        }

        /// <summary>
        /// Converts a full PV line (space-separated UCI moves) into SAN sequence
        /// </summary>
        public static string ConvertFullPvToSan(string pv, string startingFen,
            ApplyUciMoveHandler applyUciMove,
            Func<ChessBoard, int, int, char, int, int, bool> canReachSquare,
            Func<ChessBoard, char, bool, int, int, List<(int row, int col)>> findAllPiecesOfSameType)
        {
            if (string.IsNullOrWhiteSpace(pv)) return "";
            var tokens = pv.Split(SpaceSeparator, StringSplitOptions.RemoveEmptyEntries);

            // Parse starting FEN
            string[] fenParts = startingFen.Split(' ');
            string side = fenParts.Length > 1 ? fenParts[1] : "w";
            string castling = fenParts.Length > 2 ? fenParts[2] : "-";
            string ep = fenParts.Length > 3 ? fenParts[3] : "-";

            // Build board using shared parser
            ChessBoard board = ChessBoard.FromFEN(startingFen);

            List<string> sanMoves = new List<string>();
            string currentSide = side;

            foreach (var token in tokens)
            {
                if (!IsValidUCIMove(token))
                {
                    sanMoves.Add(token);
                    continue;
                }

                // Build temporary FEN
                string posFen = GenerateFENFromBoard(board);
                string tempFen = $"{posFen} {currentSide} {castling} {ep} 0 1";

                // Convert to SAN
                string sanMove = ConvertUCIToSAN(token, tempFen, canReachSquare, findAllPiecesOfSameType);

                // Apply move and update state
                applyUciMove(board, token, ref castling, ref ep);
                currentSide = (currentSide == "w") ? "b" : "w";

                // Append check/checkmate suffix
                bool nextMoverIsWhite = currentSide == "w";
                if (ChessUtilities.IsKingInCheck(board, nextMoverIsWhite))
                    sanMove += ChessUtilities.IsKingMated(board, nextMoverIsWhite) ? "#" : "+";

                sanMoves.Add(sanMove);
            }

            return string.Join(" ", sanMoves);
        }

        /// <summary>
        /// Converts PV with fallback to best move
        /// </summary>
        public static string ConvertPvToSan(List<string> pvs, int index, string fallbackMove, string completeFen,
            Func<string, string, string> convertFullPvToSan)
        {
            if (pvs != null && pvs.Count > index && !string.IsNullOrWhiteSpace(pvs[index]))
            {
                return convertFullPvToSan(pvs[index], completeFen);
            }
            return convertFullPvToSan(fallbackMove, completeFen);
        }

        /// <summary>
        /// Converts a single SAN move to UCI notation given the current FEN.
        /// </summary>
        // Chess960 castling is written king-takes-rook (the board and engines expect it):
        // king's square to the castling rook's square, from the position's castling rights.
        private static string? Chess960CastleUci(string fen, bool white, bool kingside)
        {
            var session = new Models.GameSession { Chess960Mode = true };
            session.LoadFen(fen);
            int row = white ? 7 : 0;
            char king = white ? 'K' : 'k';
            int kingFile = Enumerable.Range(0, 8).FirstOrDefault(f => session.Board.GetPiece(row, f) == king, -1);
            if (kingFile < 0) return null;
            bool hasRight = white ? (kingside ? session.WhiteKingsideCastle : session.WhiteQueensideCastle)
                                  : (kingside ? session.BlackKingsideCastle : session.BlackQueensideCastle);
            if (!hasRight) return null;
            int rookFile = white ? (kingside ? session.WhiteKingsideRookFile : session.WhiteQueensideRookFile)
                                 : (kingside ? session.BlackKingsideRookFile : session.BlackQueensideRookFile);
            char rank = white ? '1' : '8';
            return $"{(char)('a' + kingFile)}{rank}{(char)('a' + rookFile)}{rank}";
        }

        public static string? ConvertSanToUci(string san, string fen, bool chess960 = false)
        {
            try
            {
                san = san.Replace("+", "").Replace("#", "").Replace("!", "").Replace("?", "");

                string[] fenParts = fen.Split(' ');
                bool isWhiteToMove = fenParts.Length > 1 && fenParts[1] == "w";
                string enPassantSquare = fenParts.Length > 3 ? fenParts[3] : "-";

                if (chess960 && san is "O-O" or "0-0" or "O-O-O" or "0-0-0")
                    return Chess960CastleUci(fen, isWhiteToMove, kingside: san.Length == 3);

                if (san == "O-O" || san == "0-0")
                    return isWhiteToMove ? "e1g1" : "e8g8";
                if (san == "O-O-O" || san == "0-0-0")
                    return isWhiteToMove ? "e1c1" : "e8c8";

                char pieceType = 'P';
                int idx = 0;
                if (san.Length > 0 && char.IsUpper(san[0]) && san[0] != 'O')
                {
                    pieceType = san[0];
                    idx = 1;
                }

                char? promotion = null;
                if (san.Contains('='))
                {
                    int eqIdx = san.IndexOf('=');
                    if (eqIdx + 1 < san.Length) promotion = char.ToLowerInvariant(san[eqIdx + 1]);
                    san = san[..eqIdx];
                }
                else if (san.Length >= 2 && char.IsUpper(san[^1]) && san[^1] != 'O')
                {
                    promotion = char.ToLowerInvariant(san[^1]);
                    san = san[..^1];
                }

                int destIdx = san.Length - 2;
                while (destIdx >= idx)
                {
                    if (destIdx + 1 < san.Length &&
                        san[destIdx] >= 'a' && san[destIdx] <= 'h' &&
                        san[destIdx + 1] >= '1' && san[destIdx + 1] <= '8')
                        break;
                    destIdx--;
                }
                if (destIdx < idx || destIdx + 1 >= san.Length) return null;

                string destSquare = san.Substring(destIdx, 2);
                int destCol = destSquare[0] - 'a';
                int destRow = 7 - (destSquare[1] - '1');

                char? disambigFile = null;
                char? disambigRank = null;
                if (destIdx > idx)
                {
                    string middle = san.Substring(idx, destIdx - idx).Replace("x", "");
                    foreach (char c in middle)
                    {
                        if (c >= 'a' && c <= 'h') disambigFile = c;
                        else if (c >= '1' && c <= '8') disambigRank = c;
                    }
                }

                var board = ChessBoard.FromFEN(fen);
                char pieceChar = isWhiteToMove ? pieceType : char.ToLowerInvariant(pieceType);
                if (pieceType == 'P') pieceChar = isWhiteToMove ? 'P' : 'p';

                var candidates = ChessRulesService.FindAllPiecesOfSameTypeWithEnPassant(
                    board, char.ToLowerInvariant(pieceChar), isWhiteToMove, destRow, destCol, enPassantSquare);

                // Only a LEGAL move matches the SAN. "Can reach the square" alone picked the back
                // pawn of a doubled pair (…f5 with pawns on f7 and f6 → f7f5, jumping its own
                // pawn) and would pick a pinned piece where the PGN, rightly, didn't disambiguate.
                // Either way the game went wrong from that move on (Djurhuus–Carlsen 2006,
                // Janowsky–Capablanca 1916, Marin–Karpov 2003).
                HashSet<string>? legal = LegalMoves(board, isWhiteToMove, fenParts);

                foreach (var (row, col) in candidates)
                {
                    char fileChar = (char)('a' + col);
                    char rankChar = (char)('1' + (7 - row));
                    if (disambigFile.HasValue && fileChar != disambigFile.Value) continue;
                    if (disambigRank.HasValue && rankChar != disambigRank.Value) continue;

                    if (ChessRulesService.CanReachSquareWithEnPassant(
                            board, row, col, pieceChar, destRow, destCol, enPassantSquare))
                    {
                        string uci = $"{fileChar}{rankChar}{destSquare}";
                        if (promotion.HasValue) uci += promotion.Value;
                        if (legal == null || legal.Contains(uci)) return uci;
                    }
                }
                return null;
            }
            catch { return null; }
        }

        /// <summary>The legal moves (UCI) in the position, or null if they can't be generated.</summary>
        private static HashSet<string>? LegalMoves(ChessBoard board, bool whiteToMove, string[] fenParts)
        {
            try
            {
                string c = fenParts.Length > 2 ? fenParts[2] : "-";
                var castling = new CastlingState(c.Contains('K'), c.Contains('Q'), c.Contains('k'), c.Contains('q'));
                string ep = fenParts.Length > 3 ? fenParts[3] : "-";
                (int Row, int Col)? enPassant = ep.Length == 2 && ep != "-" ? ('8' - ep[1], ep[0] - 'a') : null;
                return new HashSet<string>(MoveGenerator.GetAllLegalMovesUci(board, whiteToMove, castling, enPassant));
            }
            catch
            {
                return null; // fall back to the reachability check alone
            }
        }

        /// <summary>
        /// Applies a SAN move sequence (from ECO book format) to the starting position
        /// and returns the resulting full FEN.
        /// </summary>
        public static string GetFenAfterSanMoves(string sanMoves)
        {
            const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
            var tokens = sanMoves
                .Split(WhitespaceSeparators, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d+\.") &&
                            t != "1-0" && t != "0-1" && t != "1/2-1/2" && t != "*")
                .ToList();

            var    board       = ChessBoard.FromFEN(StartFen);
            string castling    = "KQkq";
            string ep          = "-";
            bool   whiteToMove = true;
            string fen         = StartFen;

            foreach (var san in tokens)
            {
                string? uci = ConvertSanToUci(san, fen);
                if (uci == null) break;
                ChessRulesService.ApplyUciMove(board, uci, ref castling, ref ep);
                whiteToMove = !whiteToMove;
                fen = $"{board.ToFEN()} {(whiteToMove ? "w" : "b")} {castling} {ep} 0 1";
            }
            return fen;
        }

        /// <summary>
        /// Extracts and validates UCI move from PV string
        /// </summary>
        public static string? ExtractValidUciMove(List<string> pvs, int index, string? fallback)
        {
            if (pvs != null && pvs.Count > index && !string.IsNullOrEmpty(pvs[index]))
            {
                var tokens = pvs[index].Split(' ');
                if (tokens.Length > 0 && !string.IsNullOrEmpty(tokens[0]))
                {
                    if (IsValidUCIMove(tokens[0]))
                        return tokens[0];
                }
            }
            return IsValidUCIMove(fallback) ? fallback : null;
        }
    }
}