using ChessDroid.Models;
using System.Diagnostics;

namespace ChessDroid.Services
{
    /// <summary>
    /// Chess move explanation engine with tactical and positional analysis.
    ///
    /// Implemented tactics: Fork, Pin, Skewer, Discovered Attack, Double Check,
    /// Hanging Piece, Trapped Piece, Removal of Defender, Double Attack, Deflection,
    /// Decoy, Overloading, X-Ray Attack, Back Rank Mate, Smothered Mate,
    /// Promotion Tactics, Perpetual Check, Tempo Attack, Zwischenzug.
    ///
    /// Also includes: SEE for captures, positional evaluation, endgame analysis.
    /// </summary>
    public class MovesExplanation
    {

        // Get material value of a piece (standard chess values)
        // Helper methods moved to ChessUtilities for code reuse

        // Generate a brief explanation for why the move is best
        public static string GenerateMoveExplanation(string bestMove, string fen, List<string> pvs, string evaluation)
        {
            try
            {
                // Forced mate detection (only for "Mate in X", not "Mated in X")
                if (Score.TryParse(evaluation, out var evalScore) && evalScore.Mate is int mateIn)
                {
                    // The engine's sign is White's point of view; the count alone is what matters
                    // here ("mate in -10" read oddly for Black's own mate).
                    string count = $"mate in {Math.Abs(mateIn)}";
                    string mate = $"forced checkmate ({count})";
                    bool moverWhite = fen.Split(' ') is { Length: > 1 } f && f[1] == "w";
                    bool moverMates = moverWhite != (mateIn < 0); // eval is White's view
                    // The side to move is the one getting mated (17...Kxh6 against Mason read
                    // "forced checkmate (mate in +5)").
                    if (!moverMates)
                        return $"can't avoid checkmate ({count})";
                    if (bestMove != null && bestMove.Length >= 4 && bestMove[2] is >= 'a' and <= 'h' && bestMove[3] is >= '1' and <= '8')
                    {
                        string[]? plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        // The mate the line ends in is a smothered one: name it. The knight
                        // check below only sees the move itself, and mating lines return here.
                        if (EndsInMatePattern(fen, plies, Math.Abs(mateIn), moverWhite) is string pattern)
                            mate = $"forced checkmate ({pattern} in {Math.Abs(mateIn)})";
                        // A mating line returned here before the double/discovered check below ran:
                        // Nf6# read only "forced checkmate (mate in 1)".
                        if (RevealedCheck(fen, bestMove) is string checkKind)
                            mate = $"{checkKind}, {mate}";
                        if (DetectDecoy(fen, plies, '8' - bestMove[3], bestMove[2] - 'a', moverWhite, forcedMate: true) != null)
                        {
                            string name = PieceHelper.GetPieceType(ChessBoard.FromFEN(fen).GetPiece('8' - bestMove[1], bestMove[0] - 'a')) switch
                            {
                                PieceType.Queen => "queen", PieceType.Rook => "rook", PieceType.Bishop => "bishop",
                                PieceType.Knight => "knight", _ => "pawn"
                            };
                            mate = $"decoy sacrifice ({name}), {mate}";
                        }
                        // Not given away, but the king is still drawn there to be mated: Rxf8+ Kxf8 Qf7#.
                        else if (KingDrawnAt(fen, plies, 0) is string drawn)
                            mate = $"decoys king to {drawn}, {mate}";
                        // What the first move does for the mate: Qxf7+ Rxf7 Rd8# takes the rook off d8.
                        if (DeflectionAt(fen, plies, 0, mates: true) is { } deflection)
                            mate = $"{deflection.Text}, {mate}";
                        // …or out of whose way it gets: Nf3+ gxf3 Qh2#.
                        // A decoy or a double check says enough.
                        else if (!mate.StartsWith("decoy", StringComparison.Ordinal) && !mate.StartsWith("double check", StringComparison.Ordinal) &&
                                 !mate.StartsWith("discovered check", StringComparison.Ordinal) && ClearanceInLine(fen, plies, mates: true) is string clearance)
                            mate = $"{clearance}, {mate}";
                        // …or the same a move or two later: Rc8+ Kh7 Rh8+ Kxh8 Qf8+.
                        if (Math.Abs(mateIn) <= 5 && !mate.Contains("decoy", StringComparison.Ordinal) &&
                            (KingDrawnAt(fen, plies, 2) ?? KingDrawnAt(fen, plies, 4)) is string drawnLater)
                            mate += $", decoys king to {drawnLater}";
                        // …or what backs it up through their piece: Rxb1+ Rxb1 Rxb1#.
                        if (Math.Abs(mateIn) <= 4 && Enumerable.Range(0, 3).Select(i => XRayAt(fen, plies, 2 * i, mates: true)).FirstOrDefault(x => x != null) is string xray)
                            mate += $", {xray}";
                        // A pawn that promotes on the way, or mates by it: Qh7+ Kxh7 g8=Q#.
                        if (Math.Abs(mateIn) <= 4 && PromotionInMate(fen, plies) is string promotes)
                            mate += $", {promotes}";
                        // …or why it can't be taken.
                        else if (!mate.StartsWith("deflects", StringComparison.Ordinal) && Math.Abs(mateIn) <= 3 && PinnedCantTake(fen, pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove), mates: true) is { } cantTakeIt)
                            mate += $", {cantTakeIt.Text}";
                        // An en passant capture, a double check or a discovered one on the way: Qh7+ Kf8 Nf6#.
                        if (Math.Abs(mateIn) <= 5 && EnPassantInLine(fen, plies, mates: true) is string takesPassing)
                            mate += $", {takesPassing}";
                        if (Math.Abs(mateIn) <= 5 && !mate.Contains("discovered check", StringComparison.Ordinal) &&
                            !mate.Contains("double check", StringComparison.Ordinal) && RevealedCheckInLine(fen, plies, mates: true) is string revealed)
                            mate += $", {revealed}";
                    }
                    return mate;
                }

                ChessBoard board = ChessBoard.FromFEN(fen);

                if (string.IsNullOrEmpty(bestMove) || bestMove.Length < 4)
                    return "";

                string source = bestMove.Substring(0, 2);
                string dest = bestMove.Substring(2, 2);

                // Validate source and dest strings
                if (source.Length != 2 || dest.Length != 2)
                    return "";

                // Validate that characters are in valid range
                if (source[0] < 'a' || source[0] > 'h' || source[1] < '1' || source[1] > '8')
                    return "";
                if (dest[0] < 'a' || dest[0] > 'h' || dest[1] < '1' || dest[1] > '8')
                    return "";

                int srcFile = source[0] - 'a';
                int srcRank = 8 - (source[1] - '0');
                int destFile = dest[0] - 'a';
                int destRank = 8 - (dest[1] - '0');

                // Double-check bounds
                if (srcFile < 0 || srcFile >= 8 || srcRank < 0 || srcRank >= 8)
                    return "";
                if (destFile < 0 || destFile >= 8 || destRank < 0 || destRank >= 8)
                    return "";

                char piece = board.GetPiece(srcRank, srcFile);
                char targetPiece = board.GetPiece(destRank, destFile);
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                bool isWhite = char.IsUpper(piece);
                // The side still has a castling right (KQkq, or Chess960's AHah/file letters).
                string castlingField = fen.Split(' ') is { Length: > 2 } fenParts ? fenParts[2] : "-";
                bool canStillCastle = castlingField.Any(ch => ch != '-' && char.IsUpper(ch) == isWhite);

                // Castling: the king moves two squares (e1g1), or — as Chess960 engines write it,
                // and from any file — "takes" its own rook (c1b1, c1f1). Was only recognised with
                // the king on e1/e8, so 960 castling read "wins rook".
                bool takesOwnRook = targetPiece != '.' && char.IsUpper(targetPiece) == isWhite &&
                                    PieceHelper.GetPieceType(targetPiece) == PieceType.Rook;
                if (pieceType == PieceType.King && srcRank == destRank &&
                    (takesOwnRook || Math.Abs(destFile - srcFile) == 2))
                {
                    bool kingside = destFile > srcFile;
                    return kingside ? "castles kingside, activates rook" : "castles queenside, activates rook";
                }

                // En passant: the pawn lands on an empty square and takes the pawn beside it. Put
                // that pawn on the landing square so the rest reads it as the capture it is (it
                // used to say "advances passed pawn").
                bool enPassant = false;
                if (pieceType == PieceType.Pawn && srcFile != destFile && targetPiece == '.')
                {
                    char passed = board.GetPiece(srcRank, destFile);
                    if (passed == (isWhite ? 'p' : 'P'))
                    {
                        enPassant = true;
                        board.SetPiece(srcRank, destFile, '.');
                        board.SetPiece(destRank, destFile, passed);
                        targetPiece = passed;
                    }
                }

                List<string> reasons = new List<string>();

                // Create a temporary board with the move applied to check for tactics (using pooling)
                using var pooled = BoardPool.Rent(board);
                ChessBoard tempBoard = pooled.Board;
                // What stands on the destination afterwards: the new piece for a promotion. It used
                // to be the pawn, so e8=Q+ "checked" and "forked" nothing.
                char landed = piece;
                if (pieceType == PieceType.Pawn && bestMove.Length > 4 && "qrbn".Contains(char.ToLowerInvariant(bestMove[4])))
                    landed = isWhite ? char.ToUpperInvariant(bestMove[4]) : char.ToLowerInvariant(bestMove[4]);
                PieceType landedType = PieceHelper.GetPieceType(landed);
                tempBoard.SetPiece(destRank, destFile, landed);
                tempBoard.SetPiece(srcRank, srcFile, '.');

                // Check if piece will be immediately recaptured (gives check OR captures on defended square)
                // If so, most threats are "phantom" - they won't materialize
                bool pieceWillBeRecaptured = IsPieceImmediatelyRecapturable(tempBoard, destRank, destFile, landed, isWhite, board);

                // Uncovered blunder: the move leaves a piece of ours (other than the mover) newly en
                // prise, e.g. ...Bd7-e8 opening the d-file so Rd1xd8 wins the queen. Not reported when
                // the move gives check (the opponent must answer it first) or captures at least as
                // much as it leaves hanging (that's a trade, not a blunder).
                string? hangsInfo = DetectUncoveredHangingPiece(board, tempBoard, destRank, destFile, targetPiece, isWhite);
                // …unless the line loses nothing: then it took a slot the formatter frees too late
                // (…Nxe4 Bxd8 Nxd2 "hangs queen" hid that the queen comes straight back).
                if (hangsInfo != null && LineMaterialOutcome.PvLosesMaterial(bestMove, fen, pvs) != false)
                    reasons.Add(hangsInfo);

                // Singular move detection
                bool isSingular = false;
                if (pvs != null && pvs.Count >= 2 && !string.IsNullOrEmpty(evaluation))
                {
                    // Try to get second-best evaluation from PV line
                    string secondEval = pvs.Count >= 2 ? ExtractEvalFromPV(pvs[1]) : "";
                    isSingular = StockfishFeatures.IsSingularMove(pvs, evaluation, secondEval);

                    if (isSingular)
                        reasons.Add("only good move");
                }

                bool isForced = StockfishFeatures.IsForcedMove(board, isWhite);
                if (isForced && reasons.Count < 2)
                    reasons.Add("forced move");

                // TACTICAL ANALYSIS (controlled by ShowTacticalAnalysis toggle)
                if (ExplanationFormatter.Features.ShowTacticalAnalysis)
                {
                    // Desperado: a piece ALREADY under attack extracts value by capturing before being taken
                    // NOT a normal trade — the piece must have been hanging, AND must NOT be capturing
                    // the very piece that was threatening it (that's just a normal recapture/exchange)
                    if (pieceWillBeRecaptured && targetPiece != '.' && reasons.Count < 2)
                    {
                        bool wasAlreadyUnderAttack = ChessUtilities.IsSquareDefended(board, srcRank, srcFile, !isWhite);
                        if (wasAlreadyUnderAttack)
                        {
                            // Piece must be TRULY in danger — not just attacked but adequately defended.
                            // "Truly in danger" = undefended, OR lowest attacker < piece value
                            // (e.g. queen attacked by equal-value queen + defended by pawn = NOT a desperado)
                            bool isDefended = ChessUtilities.IsSquareDefended(board, srcRank, srcFile, isWhite);
                            bool trulyInDanger;
                            if (!isDefended)
                            {
                                trulyInDanger = true;
                            }
                            else
                            {
                                int lowestAttacker = ChessUtilities.GetLowestAttackerValue(board, srcRank, srcFile, !isWhite);
                                int movingValue = ChessUtilities.GetPieceValue(pieceType);
                                trulyInDanger = lowestAttacker < movingValue;
                            }

                            // Desperado also requires the piece to be TRAPPED — no safe square to flee to.
                            // If it can simply retreat, Bxe7 is just a trade, not a desperado.
                            if (trulyInDanger && !HasSafeRetreat(board, srcRank, srcFile, piece, isWhite))
                            {
                                // Exclude: capturing the piece that was attacking us (Nxe5 when knight on e5 attacked us)
                                bool capturingOurAttacker = ChessUtilities.CanAttackSquare(
                                    board, destRank, destFile, targetPiece, srcRank, srcFile);
                                if (!capturingOurAttacker)
                                {
                                    // A desperado sells a doomed piece for something worth no more
                                    // than itself; taking more than it's worth (a pawn taking a rook)
                                    // simply wins material.
                                    PieceType capturedType = PieceHelper.GetPieceType(targetPiece);
                                    int capturedValue = ChessUtilities.GetPieceValue(capturedType);
                                    if (capturedValue >= 3 && capturedValue <= ChessUtilities.GetPieceValue(pieceType))
                                        reasons.Add($"desperado — captures {ChessUtilities.GetPieceName(capturedType)} before recapture");
                                }
                            }
                        }
                    }

                    // Threat creation (skip if piece will be recaptured)
                    if (reasons.Count < 2 && !pieceWillBeRecaptured)
                    {
                        string? threatCreation = StockfishFeatures.DetectThreatCreation(
                            board, tempBoard, destRank, destFile, landed, isWhite);

                        if (!string.IsNullOrEmpty(threatCreation))
                            reasons.Add(threatCreation);
                    }

                    // Check for tactical patterns SECOND (after singular/threat detection)
                    // Pass both original board and temp board for discovered attack detection
                    string[]? movePlies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    string? tacticalPattern = DetectTacticalPattern(board, tempBoard, srcRank, srcFile, destRank, destFile, landed, landedType, isWhite, fen, movePlies);
                    if (!string.IsNullOrEmpty(tacticalPattern))
                    {
                        reasons.Add(tacticalPattern);
                    }

                    // Overloading: our quiet move threatens a piece whose only defender is already guarding something else
                    if (reasons.Count < 2 && targetPiece == '.')
                    {
                        string? overloadInfo = DetectOverloading(board, tempBoard, destRank, destFile, landed, isWhite);
                        if (!string.IsNullOrEmpty(overloadInfo))
                            reasons.Add(overloadInfo);
                    }

                    // Perpetual check: the point of the move, so it leads.
                    if (DetectPerpetualCheck(fen, movePlies) is string perpetual)
                        reasons.Insert(0, perpetual);

                    // Sacrifice detection
                    // With a line, only when it takes the rook for good: Rxd5 Qg7 leaves the rook
                    // alone, Rxd3 exd3 Rxe6 wins a rook back at once.
                    string? exchangeSacInfo = DetectExchangeSacrifice(board, srcRank, srcFile, destRank, destFile, piece, targetPiece, evaluation);
                    if (exchangeSacInfo != null && movePlies is { Length: >= 2 } &&
                        !LineMaterialOutcome.GivenForGood(bestMove, fen, pvs))
                        exchangeSacInfo = null;
                    if (!string.IsNullOrEmpty(exchangeSacInfo))
                    {
                        reasons.Add(exchangeSacInfo);
                    }

                    // Clearance: opens a line for a friendly slider that couldn't reach a target before
                    if (reasons.Count < 2 && !pieceWillBeRecaptured)
                    {
                        string? clearanceInfo = DetectClearance(board, tempBoard, srcRank, srcFile, piece, isWhite);
                        if (!string.IsNullOrEmpty(clearanceInfo))
                            reasons.Add(clearanceInfo);
                    }
                }

                // Capture evaluation with SEE
                // En passant is named as such: the move text (exf6) doesn't show it.
                if (enPassant && reasons.Count < 2)
                    reasons.Add("takes en passant");
                // Taking a piece outranks claims that say less: Nxe4 Bxd8 Nxd2 read only "creates threat
                // on queen" when "hangs queen" and that had filled the slots. Tactics keep their place.
                else if (targetPiece != '.' && (reasons.Count < 2 ||
                         (ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(targetPiece)) >= 3 &&
                          !reasons.Any(r => System.Text.RegularExpressions.Regex.IsMatch(r,
                              "fork|pin|skewer|discovered|decoy|deflect|sacrific|exchange|zwischenzug|desperado|trap|removes|wins|captures|trades|double|overload|interference|promot|check|mate")))))
                {
                    int before = reasons.Count;
                    // Use SEE to determine if capture wins material
                    string? seeInfo = MoveEvaluation.DetectWinningCapture(board, srcRank, srcFile,
                        destRank, destFile, piece, targetPiece, isWhite);

                    if (!string.IsNullOrEmpty(seeInfo))
                    {
                        // Taking back what the opponent just took isn't winning it: 9.Qxd4 after
                        // 8...Nxd4, 11.axb3 after 10...Nxb3 (Mackenzie–Hosmer) only level the material.
                        string capturedName = ChessUtilities.GetPieceName(PieceHelper.GetPieceType(targetPiece));
                        if (seeInfo == $"wins {capturedName}" && IsRecapture(board, targetPiece, isWhite))
                            seeInfo = $"recaptures {capturedName}";
                        reasons.Add(seeInfo);
                    }
                    else
                    {
                        // Fallback to simple capture description
                        string capturedPiece = ChessUtilities.GetPieceName(PieceHelper.GetPieceType(targetPiece));
                        reasons.Add($"captures {capturedPiece}");
                    }
                    if (before >= 2)
                    {
                        string said = reasons[^1];
                        reasons.RemoveAt(reasons.Count - 1);
                        reasons.Insert(0, said);
                    }
                }

                // Check for pawn advances
                if (pieceType == PieceType.Pawn)
                {
                    int advancement = char.IsUpper(piece) ? srcRank - destRank : destRank - srcRank;
                    if (advancement == 2)
                    {
                        reasons.Add($"advances {(char)('a' + destFile)}-pawn");
                    }

                    // Check for promotion
                    if (bestMove.Length > 4)
                    {
                        reasons.Add("promotes to " + bestMove[4].ToString().ToUpperInvariant());
                    }

                    // Pawn break: advance creates new tension against an enemy pawn
                    if (reasons.Count < 2)
                    {
                        string? pawnBreak = DetectPawnBreak(board, srcRank, srcFile, destRank, destFile, isWhite);
                        if (!string.IsNullOrEmpty(pawnBreak))
                            reasons.Add(pawnBreak);
                    }
                }

                // POSITIONAL ANALYSIS (controlled by ShowPositionalAnalysis toggle)
                if (ExplanationFormatter.Features.ShowPositionalAnalysis)
                {
                    // Pawn structure analysis
                    if (pieceType == PieceType.Pawn && reasons.Count < 2)
                    {
                        // Prophylactic: pawn advance denies a key square to an opponent piece
                        string? prophylactic = PositionalEvaluation.DetectProphylacticMove(board, srcRank, srcFile, destRank, destFile, isWhite);
                        if (!string.IsNullOrEmpty(prophylactic))
                            reasons.Add(prophylactic);

                        // Prepares a neighbour's push: …c6 for …d5, …h6 for …g5. Not when the step is
                        // luft for a castled king — that's what it's for.
                        if (reasons.Count < 2 && targetPiece == '.' &&
                            string.IsNullOrEmpty(DetectLuft(board, srcRank, srcFile, destRank, destFile, isWhite, canStillCastle)))
                        {
                            string? prepares = PositionalEvaluation.DetectPreparesPawnPush(board, srcRank, srcFile, destRank, destFile, isWhite,
                                pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)?.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                            if (!string.IsNullOrEmpty(prepares))
                                reasons.Add(prepares);
                        }

                        // Fianchetto preparation: g3/b3 or g6/b6 with bishop still home
                        if (reasons.Count < 2)
                        {
                            string? fianchetto = PositionalEvaluation.DetectFianchetto(board, destRank, destFile, isWhite);
                            if (!string.IsNullOrEmpty(fianchetto))
                                reasons.Add(fianchetto);
                        }

                        string? passedPawnInfo = PositionalEvaluation.DetectPassedPawn(tempBoard, destRank, destFile, isWhite);
                        // A promotion has no pawn left to be passed
                        if (!string.IsNullOrEmpty(passedPawnInfo) && bestMove.Length == 4)
                        {
                            // A pawn that was already passed isn't "created" by pushing it: …h6-h5 with no
                            // enemy pawns on the g/h files just advances it.
                            if (PositionalEvaluation.DetectPassedPawn(board, srcRank, srcFile, isWhite) != null)
                            {
                                string fileName = $"{(char)('a' + destFile)}-pawn";
                                reasons.Remove($"advances {fileName}");
                                passedPawnInfo = $"advances passed {fileName}";
                            }
                            if (!reasons.Contains("advances passed pawn"))
                                reasons.Add(passedPawnInfo);
                        }

                        // Only a pawn that had no neighbour (side by side or in a chain) is newly
                        // connected: …h7-h6 next to g7 was connected before and after.
                        string? connectedInfo = PositionalEvaluation.HasConnectedNeighbour(board, srcRank, srcFile, isWhite)
                            ? null
                            : PositionalEvaluation.DetectConnectedPawns(tempBoard, destRank, destFile, isWhite);
                        if (!string.IsNullOrEmpty(connectedInfo) && reasons.Count < 2)
                            reasons.Add(connectedInfo);

                        // Luft: quiet advance near castled king creates breathing room
                        if (reasons.Count < 2 && targetPiece == '.')
                        {
                            string? luft = DetectLuft(board, srcRank, srcFile, destRank, destFile, isWhite, canStillCastle);
                            if (!string.IsNullOrEmpty(luft))
                                reasons.Add(luft);
                        }
                    }

                    // Check if capture creates pawn weaknesses for opponent
                    if (targetPiece != '.' && reasons.Count < 2)
                    {
                        string[]? linePlies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        string? opponentWeakness = DetectOpponentPawnWeakness(board, tempBoard, destRank, destFile, !isWhite, linePlies);
                        if (!string.IsNullOrEmpty(opponentWeakness))
                            reasons.Add(opponentWeakness);
                    }

                    // Piece activity analysis — skip entirely if piece will be recaptured
                    // (positional labels like 'controls long diagonal' are meaningless if the piece is exchanged off)
                    if (reasons.Count < 2 && !pieceWillBeRecaptured &&
                        (pieceType == PieceType.Knight || pieceType == PieceType.Bishop ||
                         pieceType == PieceType.Rook || pieceType == PieceType.Queen))
                    {
                        // Outpost detection (very strong positional feature)
                        string? outpostInfo = PositionalEvaluation.DetectOutpost(tempBoard, destRank, destFile, piece, isWhite);
                        if (!string.IsNullOrEmpty(outpostInfo))
                            reasons.Add(outpostInfo);

                        // Long diagonal control (bishops), when the bishop didn't already hold it
                        // from where it stood (…Bc3-b2 stays on the same diagonal).
                        if (pieceType == PieceType.Bishop && reasons.Count < 2 &&
                            PositionalEvaluation.DetectLongDiagonalControl(board, srcRank, srcFile, piece, isWhite) == null)
                        {
                            string? diagonalInfo = PositionalEvaluation.DetectLongDiagonalControl(tempBoard, destRank, destFile, piece, isWhite);
                            if (!string.IsNullOrEmpty(diagonalInfo))
                                reasons.Add(diagonalInfo);
                        }

                        // High mobility (active pieces)
                        if (reasons.Count < 2)
                        {
                            string? mobilityInfo = PositionalEvaluation.DetectHighMobility(board, srcRank, srcFile, tempBoard, destRank, destFile, piece, isWhite);
                            if (!string.IsNullOrEmpty(mobilityInfo))
                                reasons.Add(mobilityInfo);
                        }

                        // Rook-specific: open/half-open file and 7th rank
                        if (pieceType == PieceType.Rook && reasons.Count < 2)
                        {
                            // Only claim "seizes open file" if the rook moved TO a new file —
                            // sliding up/down the same file means it was already there.
                            string? openFileInfo = srcFile != destFile
                                ? DetectRookOnOpenFile(tempBoard, destRank, destFile, isWhite)
                                : null;
                            if (!string.IsNullOrEmpty(openFileInfo))
                                reasons.Add(openFileInfo);

                            // Same for the 7th rank: a rook sliding along it was already there.
                            if (reasons.Count < 2 && destRank == (isWhite ? 1 : 6) && srcRank != destRank)
                                reasons.Add("rook penetrates to 7th rank");
                        }

                        // Battery: two friendly heavy pieces aligned on same file, rank, or diagonal
                        if (reasons.Count < 2)
                        {
                            string? batteryInfo = DetectBattery(tempBoard, srcRank, srcFile, destRank, destFile, piece, isWhite);
                            if (!string.IsNullOrEmpty(batteryInfo))
                                reasons.Add(batteryInfo);
                        }

                        // Central control
                        if (reasons.Count < 2)
                        {
                            // Only when the move adds to the piece's hold on the centre: a queen
                            // that already hit d5 and e4 from b7 doesn't "control" it from a8.
                            int centralBefore = PositionalEvaluation.CentralSquaresAttacked(board, srcRank, srcFile, piece);
                            int centralAfter = PositionalEvaluation.CentralSquaresAttacked(tempBoard, destRank, destFile, piece);
                            if (centralAfter >= 2 && centralAfter > centralBefore)
                                reasons.Add("controls center");
                        }
                    }

                    // King safety analysis (only report improvements), while the opponent still
                    // has a queen: in a queenless ending the king walks up to be active, and a
                    // pawn in front of it isn't shelter (Gukesh-Sindarov 2026, 38.Kf3).
                    if (pieceType == PieceType.King && reasons.Count < 2 && HasPiece(tempBoard, isWhite ? 'q' : 'Q'))
                    {
                        int beforeShelter = CountPawnShield(board, srcRank, srcFile, isWhite);
                        int afterShelter = CountPawnShield(tempBoard, destRank, destFile, isWhite);
                        if (afterShelter > beforeShelter)
                            reasons.Add("improves king safety");
                    }
                }

                // Tempo attack detection (tactical)
                if (ExplanationFormatter.Features.ShowTacticalAnalysis && reasons.Count < 2 && !pieceWillBeRecaptured)
                {
                    string? tempoAttack = DetectTempoAttack(board, tempBoard, srcRank, srcFile, destRank, destFile, piece, pieceType, isWhite);
                    if (!string.IsNullOrEmpty(tempoAttack))
                        reasons.Add(tempoAttack);
                }

                // After positional labels, check if the move also newly attacks an undefended pawn —
                // a threat worth mentioning even when the piece isn't being recaptured
                if (ExplanationFormatter.Features.ShowTacticalAnalysis && reasons.Count < 2 && !pieceWillBeRecaptured)
                {
                    string? pawnAttack = DetectNewUndefendedPawnAttack(board, tempBoard, destRank, destFile, landed, isWhite);
                    if (!string.IsNullOrEmpty(pawnAttack))
                        reasons.Add(pawnAttack);
                }

                // Development moves - skip if piece will be immediately recaptured
                if (ExplanationFormatter.Features.ShowPositionalAnalysis && reasons.Count < 2 && !pieceWillBeRecaptured &&
                    srcRank == (isWhite ? 7 : 0) && (pieceType == PieceType.Knight || pieceType == PieceType.Bishop))
                {
                    reasons.Add("develops");
                }

                // Fianchetto: bishop settles on b2/g2/b7/g7 — skip if immediately recaptured
                if (ExplanationFormatter.Features.ShowPositionalAnalysis && pieceType == PieceType.Bishop &&
                    reasons.Count < 2 && !pieceWillBeRecaptured)
                {
                    // ...and a pawn of ours one square in front of it (b3/g3, b6/g6): without it a
                    // bishop on g2 is no fianchetto (…Bb7 after …b5; Bg2 with a knight on g3).
                    bool isFianchetto = ((isWhite && destRank == 6) || (!isWhite && destRank == 1)) &&
                                        (destFile == 1 || destFile == 6) &&
                                        tempBoard.GetPiece(destRank + (isWhite ? -1 : 1), destFile) == (isWhite ? 'P' : 'p');
                    if (isFianchetto)
                        reasons.Add($"fianchettoes bishop on {ChessUtilities.GetSquareName(destRank, destFile)}");
                }

                // OPENING ANALYSIS (controlled by ShowOpeningPrinciples toggle)
                if (ExplanationFormatter.Features.ShowOpeningPrinciples && reasons.Count < 2)
                {
                    string? openingInfo = AdvancedAnalysis.GetOpeningMoveDescription(bestMove, PlyOf(fen), piece);
                    if (!string.IsNullOrEmpty(openingInfo) && !reasons.Contains(openingInfo))
                        reasons.Add(openingInfo);
                }

                // Evaluation context fallback
                int materialCount = EndgameAnalysis.CountTotalPieces(tempBoard);
                string? evalFiller = null;
                if (reasons.Count == 0 && DescribeEvaluation(tempBoard, evaluation, isWhite) is string evalDesc)
                    reasons.Add(evalFiller = evalDesc);

                // A promotion a few moves down the line: the pawn runs through (h6 … h7 … h8=Q), or
                // the move clears its way (Rxg7 Kxg7 e1=Q). It leads, being the point of the move.
                // It takes no slot from the claims already there (Bxg1+ Rxg1 e1=Q keeps "wins rook"),
                // and replaces the same pawn's plain advance ("h-pawn break", "advances passed pawn").
                bool promotionAdded = false;
                if (!reasons.Any(r => r.Contains("promot", StringComparison.Ordinal)) &&
                    PromotionInLine(fen, pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)) is string promotion)
                {
                    char f = promotion.StartsWith("lets ", StringComparison.Ordinal) ? promotion[5] : promotion[0];
                    if (!promotion.StartsWith("lets ", StringComparison.Ordinal))
                        reasons.RemoveAll(r => r == $"{f}-pawn break" || r == $"advances {f}-pawn" ||
                                               r == $"advances passed {f}-pawn" || r == "advances passed pawn");
                    reasons.RemoveAll(r => r == evalFiller);
                    reasons.Insert(0, promotion);
                    promotionAdded = true;
                }

                // Interference: the reply puts a piece between one of theirs and the square it
                // guarded, and the next move takes there. It leads, being the point of the move.
                if (!promotionAdded && InterferenceInLine(fen, pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)) is string interference)
                {
                    reasons.Insert(0, interference);
                    promotionAdded = true;
                }

                // A skewer, fork or discovery a forcing move or two later, when this move isn't one itself.
                if (!promotionAdded && !reasons.Any(r => r.StartsWith("skewers ", StringComparison.Ordinal) ||
                                                         r.StartsWith("discovered ", StringComparison.Ordinal) ||
                                                         r.StartsWith("double check", StringComparison.Ordinal)) &&
                    SetupInLine(fen, pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)) is string setup &&
                    // Ng6+ Kxh7 Nxf8+ is a fork that happens to uncover a check.
                    !((setup.StartsWith("sets up discovered check", StringComparison.Ordinal) ||
                       setup.StartsWith("sets up double check", StringComparison.Ordinal) ||
                       setup.StartsWith("sets up fork", StringComparison.Ordinal)) && reasons.Any(r => r.Contains("fork", StringComparison.Ordinal))) &&
                    !(setup.StartsWith("sets up pin", StringComparison.Ordinal) && reasons.Any(r => r.StartsWith("pins ", StringComparison.Ordinal))) &&
                    // A later deflection is only worth saying when this move has no tactic of its own.
                    !((setup.StartsWith("sets up deflection", StringComparison.Ordinal) || setup.StartsWith("sets up trap", StringComparison.Ordinal)) && reasons.Any(r =>
                        System.Text.RegularExpressions.Regex.IsMatch(r, "fork|deflect|decoy|overload|removes defender|trap|^wins (pinned|queen|rook|bishop|knight)"))))
                {
                    reasons.RemoveAll(r => r == evalFiller);
                    // It leads, unless this move already does something of its own ("captures queen").
                    bool second = reasons.Count > 0 && System.Text.RegularExpressions.Regex.IsMatch(reasons[0],
                        "^((captures|wins) (queen|rook|bishop|knight)|zwischenzug|promotes|sacrific|gives up|decoy|exchange sacrifice)");
                    reasons.Insert(second ? 1 : 0, setup);
                    promotionAdded = true; // like a promotion, it takes no slot from the others
                }

                // A capture backed up through the piece that takes back (Nxc1+ Rxc1 Rxc1), our piece cutting
                // a defender's line (Re4 Nd4 Rxh4), or the way opened for the next move: they explain why the
                // move works, so they take no slot.
                string[]? linePv = pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (string? why in new[] { XRayAt(fen, linePv, 0), CutsDefence(fen, linePv),
                             // these say it already, or say more
                             reasons.Any(r => System.Text.RegularExpressions.Regex.IsMatch(r, "^clears |discovered |decoy")) ? null : ClearanceInLine(fen, linePv) })
                {
                    if (why == null) continue;
                    reasons.RemoveAll(r => r == evalFiller);
                    // After the move's own tactic; "creates threat on queen" before it may still go (a fork says it).
                    int main = reasons.Count > 1 && reasons[0].StartsWith("creates threat on ", StringComparison.Ordinal) ? 2 : 1;
                    main = Math.Max(main, reasons.FindIndex(r => r.StartsWith("sets up ", StringComparison.Ordinal)) + 1);
                    reasons.Insert(Math.Min(reasons.Count, main), why);
                    promotionAdded = true;
                    break;
                }

                // Why the move is safe: the piece that would take it is pinned to its king (Qxg6, the
                // f7-pawn pinned by Bb3). It explains the move rather than adding to it, so it takes no slot.
                if (!reasons.Any(r => r.Contains("pinned", StringComparison.Ordinal)) &&
                    PinnedCantTake(fen, pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)) is { } cantTake &&
                    !reasons.Any(r => r.StartsWith($"pins {cantTake.Piece}", StringComparison.Ordinal)))
                {
                    reasons.RemoveAll(r => r == evalFiller);
                    reasons.Add(cantTake.Text);
                    promotionAdded = true;
                }

                // An en passant capture a move or two later: the move text never shows it (Rf3 f5 exf6).
                if (!reasons.Any(r => r.Contains("en passant", StringComparison.Ordinal)) &&
                    EnPassantInLine(fen, linePv) is string later)
                {
                    reasons.RemoveAll(r => r == evalFiller);
                    reasons.Add(later);
                    promotionAdded = true; // takes no slot from the others
                }

                // A double or discovered check a move or two later, when nothing above names it: Nf7+ Kg8 Nxg5+.
                // Not when the mover is worse: there it only softens a losing line.
                if ((isWhite ? 1 : -1) * (ParseEvaluation(evaluation) ?? 0) > -0.5 &&
                    !reasons.Any(r => r.Contains("discovered check", StringComparison.Ordinal) || r.Contains("double check", StringComparison.Ordinal)) &&
                    RevealedCheckInLine(fen, linePv) is string revealedLater)
                {
                    reasons.RemoveAll(r => r == evalFiller);
                    // On its own, it's what the move is for.
                    if (reasons.Count == 0) revealedLater = "sets up" + revealedLater["then".Length..];
                    reasons.Add(revealedLater);
                    promotionAdded = true; // takes no slot from the others
                }

                // A promotion the line gets to that isn't this move's doing: Kxf5 Kc2 h7 b3 h8=Q. Not when
                // the mover is worse: there it only softens a losing line.
                if ((isWhite ? 1 : -1) * (ParseEvaluation(evaluation) ?? 0) > -0.5 &&
                    !reasons.Any(r => r.Contains("promot", StringComparison.Ordinal)) &&
                    LaterPromotion(fen, pvs?.FirstOrDefault(p => p.Split(' ')[0] == bestMove)) is string laterPromotion)
                {
                    reasons.RemoveAll(r => r == evalFiller);
                    reasons.Insert(Math.Min(reasons.Count, 2), laterPromotion);
                    promotionAdded = true; // takes no slot from the others
                }

                // Ultimate fallback
                if (reasons.Count == 0)
                {
                    // Context-aware generic response
                    if (EndgameAnalysis.IsEndgame(materialCount))
                        return "improves endgame position";
                    else
                        return "improves position";
                }

                // "creates threat on rook" already says "attacks rook": drop the plain repeat so the
                // second slot can hold something new.
                reasons.RemoveAll(r => r.StartsWith("attacks ", StringComparison.Ordinal)
                    && reasons.Contains("creates threat on " + r["attacks ".Length..]));
                // …and a fork, skewer or pin of that piece says it too: "forks king and rook", not
                // "creates threat on rook, forks king and rook".
                reasons.RemoveAll(r => r.StartsWith("creates threat on ", StringComparison.Ordinal) &&
                    reasons.Any(o => System.Text.RegularExpressions.Regex.IsMatch(o,
                        $@"^(?:forks .*\b|(?:royal|family) fork \(.*\b|skewers |pins |traps ){r["creates threat on ".Length..]}\b")));

                // "prepares c5, prepares fianchetto Bb7" → "prepares c5 and fianchetto Bb7"
                int push = reasons.FindIndex(r => System.Text.RegularExpressions.Regex.IsMatch(r, "^prepares [a-h][1-8]$"));
                int fian = reasons.FindIndex(r => r.StartsWith("prepares fianchetto ", StringComparison.Ordinal));
                if (push >= 0 && fian >= 0)
                {
                    reasons[push] = $"{reasons[push]} and {reasons[fian]["prepares ".Length..]}";
                    reasons.RemoveAt(fian);
                }

                return string.Join(", ", reasons.Take(promotionAdded ? 3 : 2)); // Limit to 2 reasons for brevity
            }
            catch
            {
                return "best move by engine";
            }
        }

        // Parse evaluation string to numeric value for comparison
        public static double? ParseEvaluation(string evalStr)
        {
            if (string.IsNullOrEmpty(evalStr)) return null;

            if (!Score.TryParse(evalStr, out var score)) return null;
            // A mate is a very high advantage: 100 pawns.
            if (score.Mate is int mate) return mate < 0 ? -100.0 : 100.0;
            return score.Pawns;
        }

        // Extract evaluation from PV line (format: "e4 e5 Nf3 (+0.5)")
        /// <summary>
        /// Evaluation wording used when no concrete reason applies, on the same ladder as the
        /// "Position:" header so the two never disagree: "clear advantage", "equal position",
        /// "slight disadvantage". From the mover's side. Public so the line composer can fall back
        /// to it after dropping refuted claims. <paramref name="afterMove"/> is unused; kept for callers.
        /// </summary>
        public static string? DescribeEvaluation(ChessBoard afterMove, string evaluation, bool isWhite)
        {
            double? eval = ParseEvaluation(evaluation);
            if (!eval.HasValue) return null;
            return WDLUtilities.Describe(isWhite ? eval.Value : -eval.Value);
        }

        private static string ExtractEvalFromPV(string pvLine)
        {
            try
            {
                if (string.IsNullOrEmpty(pvLine)) return "";

                // Look for evaluation in parentheses at end
                int lastParen = pvLine.LastIndexOf('(');
                if (lastParen >= 0)
                {
                    int closeParen = pvLine.IndexOf(')', lastParen);
                    if (closeParen > lastParen)
                    {
                        string evalPart = pvLine.Substring(lastParen + 1, closeParen - lastParen - 1).Trim();
                        return evalPart;
                    }
                }

                return "";
            }
            catch
            {
                return "";
            }
        }

        /// <summary>
        /// Counts the number of safe escape squares for a king
        /// </summary>
        private static int CountKingEscapeSquares(ChessBoard board, int kingRow, int kingCol, bool kingIsWhite)
        {
            int escapeSquares = 0;
            char king = kingIsWhite ? 'K' : 'k';

            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;

                    int newRow = kingRow + dr;
                    int newCol = kingCol + dc;

                    if (newRow < 0 || newRow >= 8 || newCol < 0 || newCol >= 8) continue;

                    char target = board.GetPiece(newRow, newCol);

                    // Can't move to square occupied by own piece
                    if (target != '.' && char.IsUpper(target) == kingIsWhite) continue;

                    // Check if square is attacked by opponent
                    using var pooledKing = BoardPool.Rent(board);
                    ChessBoard tempBoard = pooledKing.Board;
                    tempBoard.SetPiece(kingRow, kingCol, '.');
                    tempBoard.SetPiece(newRow, newCol, king);

                    if (!ChessUtilities.IsSquareAttackedBy(tempBoard, newRow, newCol, !kingIsWhite))
                    {
                        escapeSquares++;
                    }
                }
            }

            return escapeSquares;
        }

        /// <summary>
        /// Converts a UCI move to SAN notation for display
        /// </summary>
        /// <summary>
        /// Plies played before this position, from the FEN's move number and side to move;
        /// int.MaxValue when the FEN has no move number, so nothing counts as the opening.
        /// </summary>
        internal static int PlyOf(string fen)
        {
            string[] f = fen.Split(' ');
            if (f.Length < 6 || !int.TryParse(f[5], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int move) || move < 1)
                return int.MaxValue;
            return 2 * (move - 1) + (f[1] == "b" ? 1 : 0);
        }

        private static bool HasPiece(ChessBoard board, char piece)
        {
            for (int r = 0; r < 8; r++)
                for (int f = 0; f < 8; f++)
                    if (board.GetPiece(r, f) == piece) return true;
            return false;
        }

        private static string ConvertUciToSan(string uciMove, string fen)
        {
            try
            {
                return ChessNotationService.ConvertUCIToSAN(uciMove, fen,
                    ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
            }
            catch
            {
                // Fallback to UCI if conversion fails
                return uciMove;
            }
        }

        // Delegate to ChessUtilities
        private static bool IsPieceImmediatelyRecapturable(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite, ChessBoard? originalBoard = null)
            => ChessUtilities.IsPieceImmediatelyRecapturable(board, pieceRow, pieceCol, piece, isWhite, originalBoard);

        // Returns true if the piece on (fromRow,fromCol) can move to at least one empty square
        // that is not attacked by the opponent — i.e. it is NOT trapped and has a safe retreat.
        private static bool HasSafeRetreat(ChessBoard board, int fromRow, int fromCol, char piece, bool isWhite)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (r == fromRow && c == fromCol) continue;
                    if (board.GetPiece(r, c) != '.') continue; // retreats only (empty squares)
                    if (!ChessRulesService.CanReachSquare(board, fromRow, fromCol, piece, r, c)) continue;
                    if (!ChessUtilities.IsSquareAttackedBy(board, r, c, !isWhite))
                        return true; // found at least one safe square to flee to
                }
            }
            return false;
        }

        // Detect tactical patterns like forks, pins, skewers, discovered attacks
        private static string? DetectTacticalPattern(ChessBoard originalBoard, ChessBoard board, int srcRow, int srcCol, int pieceRow, int pieceCol, char piece, PieceType pieceType, bool isWhite, string fen, string[]? movePlies)
        {
            try
            {
                // Validate piece position
                if (pieceRow < 0 || pieceRow >= 8 || pieceCol < 0 || pieceCol >= 8)
                    return null;

                // Check if piece will be recaptured (phantom threat detection)
                bool pieceWillBeRecaptured = IsPieceImmediatelyRecapturable(board, pieceRow, pieceCol, piece, isWhite, originalBoard);

                List<(int row, int col, PieceType type)> attackedPieces = new List<(int, int, PieceType)>();

                // Find all enemy pieces this piece attacks
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char target = board.GetPiece(r, c);
                        if (target == '.') continue;
                        if (char.IsUpper(target) == isWhite) continue; // Same color

                        // Check if our piece attacks this square
                        if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c))
                        {
                            attackedPieces.Add((r, c, PieceHelper.GetPieceType(target)));
                        }
                    }
                }

                var doubleCheckInfo = DetectDoubleCheck(board, pieceRow, pieceCol, piece, isWhite);
                if (!string.IsNullOrEmpty(doubleCheckInfo))
                {
                    return doubleCheckInfo;
                }

                var discoveredAttackInfo = DetectDiscoveredAttack(originalBoard, board, srcRow, srcCol, pieceRow, pieceCol, piece, isWhite);
                string? lineDiscovery = DiscoveryAt(fen, movePlies, 0) is { } uncovered ? $"discovered attack on {uncovered.Target}" : null;
                // The line knows best which piece it takes; a board guess stands unless the line gains
                // nothing by it (an attacked queen has to move either way).
                if (discoveredAttackInfo != null && !discoveredAttackInfo.StartsWith("discovered check", StringComparison.Ordinal))
                {
                    if (lineDiscovery != null)
                        discoveredAttackInfo = lineDiscovery;
                    // The attacked piece gets away by taking something: no claim, so that what the
                    // line does win gets named (…Nxd4 Qxb4 Nc2+, a fork).
                    else if (movePlies is { Length: >= 2 } && LineMaterialOutcome.ReplyCapture(movePlies[0], fen,
                                 new List<string> { string.Join(' ', movePlies) })?.capturer is string capturer &&
                             discoveredAttackInfo == $"discovered attack on {capturer}")
                        discoveredAttackInfo = null;
                    else if (discoveredAttackInfo != "discovered attack on queen" && movePlies is { Length: >= 3 } &&
                             LineMaterialOutcome.NetOnceSettled(movePlies[0], fen, new List<string> { string.Join(' ', movePlies) }) is <= 0)
                        discoveredAttackInfo = null;
                }
                // The opened line may reach the king and a piece both: e3+ Kg5 Bxh1 is a check first.
                if (discoveredAttackInfo?.StartsWith("discovered check", StringComparison.Ordinal) != true && movePlies is { Length: > 0 } &&
                    RevealedCheckAt(fen, movePlies, 0) == "discovered check")
                    discoveredAttackInfo = DiscoveredCheckAt(fen, movePlies, 0) is string checkWins ? $"discovered check, wins {checkWins}" : "discovered check";
                if (!string.IsNullOrEmpty(discoveredAttackInfo))
                {
                    return discoveredAttackInfo;
                }

                // A skewer the line plays out (Rd8+ Ke7 Rxg8): certain, so it goes before the board's guesses.
                // A pawn won that way doesn't outrank a capture (Rxc2 Bd3 Rxf2 wins a rook).
                if (SkewerAt(fen, movePlies, 0) is { } lineSkewer &&
                    (lineSkewer.Won != "pawn" || originalBoard.GetPiece(pieceRow, pieceCol) == '.'))
                    return $"skewers {lineSkewer.Front}, winning {lineSkewer.Won}";

                // A pinning piece that gets taken still pins when the pinned piece itself takes it
                // and loses: Bb5 against a queen pinned to its king, …Qxb5 Qxb5+.
                bool pinnedTakesAtALoss(int r, int c) => movePlies is { Length: >= 3 } &&
                    movePlies[1].Length >= 4 && movePlies[1].Substring(0, 2) == ChessUtilities.GetSquareName(r, c) &&
                    movePlies[1].Substring(2, 2) == ChessUtilities.GetSquareName(pieceRow, pieceCol) &&
                    LineMaterialOutcome.NetOnceSettled(movePlies[0], fen, new List<string> { string.Join(' ', movePlies) }) is > 0;
                foreach (var pin in FindPins(board, pieceRow, pieceCol, piece, isWhite))
                    if ((!pieceWillBeRecaptured || pinnedTakesAtALoss(pin.Row, pin.Col)) && !AlreadyPinned(originalBoard, pin.Row, pin.Col, isWhite))
                        // …Bc5 Qxc5 Qxc5 pins the f2-pawn too, but the queen is the point.
                        return pin.Text.StartsWith("pins pawn", StringComparison.Ordinal) && TrapAt(fen, movePlies, 0) is { } won
                            ? $"traps {won.Piece}" : pin.Text;

                // Zwischenzug detection - intermediate forcing move instead of "obvious" recapture
                var zwischenzugInfo = DetectZwischenzug(originalBoard, board, srcRow, srcCol, pieceRow, pieceCol, piece, isWhite);
                // Not over a decoy the line plays out: Bg7+ Kxg7 Qg5+ also leaves a capture for later, and the
                // guess is thrown out afterwards (a real one is found again from the previous move).
                if (!string.IsNullOrEmpty(zwischenzugInfo) &&
                    DetectDecoy(fen, movePlies, pieceRow, pieceCol, isWhite) == null && DetectLure(fen, movePlies, isWhite) == null)
                {
                    return zwischenzugInfo;
                }

                // A discovery only the line shows: Nxe5 Qxe5 Bxg4, its target defended until the reply.
                // After the zwischenzug, which names …Bxf4+ exf4 Rxd3 better when Rxd3 was due anyway.
                if (lineDiscovery != null)
                    return lineDiscovery;

                if (!pieceWillBeRecaptured)
                {
                    var skewerInfo = DetectSkewer(originalBoard, board, pieceRow, pieceCol, piece, isWhite, fen, movePlies);
                    if (!string.IsNullOrEmpty(skewerInfo))
                    {
                        return skewerInfo;
                    }
                }

                // Fork detection: first one the line cashes in, even if the forker gets taken at a loss
                // (Nc7+ Qxc7 Bxc7)…
                if (ForkAt(fen, movePlies, 0) is { } lineFork)
                    return lineFork.Text;

                // …then one seen on the board.
                if (attackedPieces.Count >= 2 && !pieceWillBeRecaptured &&
                    !ChessUtilities.CanForkerBeSafelyCaptured(board, pieceRow, pieceCol, isWhite))
                {
                    bool hasKing = attackedPieces.Any(p => p.type == PieceType.King);

                    // Royal fork: Knight forks king and valuable piece
                    if (hasKing && pieceType == PieceType.Knight)
                    {
                        foreach (var other in attackedPieces.Where(p => p.type != PieceType.King))
                        {
                            if (other.type == PieceType.Queen)
                                return "royal fork (king and queen)";
                            if (other.type == PieceType.Rook)
                                return "forks king and rook";
                            if (other.type == PieceType.Bishop || other.type == PieceType.Knight)
                            {
                                bool isDefended = ChessUtilities.IsSquareDefended(board, other.row, other.col, !isWhite);
                                if (!isDefended)
                                    return $"forks king and {ChessUtilities.GetPieceName(other.type)}";
                                int safeSquares = CountSafeSquaresForPiece(board, other.row, other.col,
                                    board.GetPiece(other.row, other.col), !isWhite);
                                if (safeSquares == 0)
                                    return $"forks king and {ChessUtilities.GetPieceName(other.type)}";
                            }
                        }
                    }

                    // Family fork
                    if (attackedPieces.Count >= 3 && hasKing &&
                        attackedPieces.Any(p => p.type == PieceType.Queen) &&
                        attackedPieces.Any(p => p.type == PieceType.Rook))
                    {
                        return "family fork (king, queen, and rook)";
                    }

                    // Regular fork: winnable pieces (undefended or worth more than attacker)
                    var valuableTargets = attackedPieces
                        .Where(p => ChessUtilities.GetPieceValue(p.type) >= 3)
                        .OrderByDescending(p => ChessUtilities.GetPieceValue(p.type))
                        .Take(2)
                        .ToList();

                    if (valuableTargets.Count >= 2)
                    {
                        int forkingPieceValue = ChessUtilities.GetPieceValue(pieceType);
                        var winnableTargets = new List<(int row, int col, PieceType type)>();

                        foreach (var target in valuableTargets)
                        {
                            if (target.type == PieceType.King)
                            {
                                winnableTargets.Add(target);
                                continue;
                            }
                            bool isDefended = ChessUtilities.IsSquareDefended(board, target.row, target.col, !isWhite);
                            int targetValue = ChessUtilities.GetPieceValue(target.type);
                            if (!isDefended || targetValue > forkingPieceValue)
                                winnableTargets.Add(target);
                        }

                        bool hasKingTarget = winnableTargets.Any(t => t.type == PieceType.King);
                        var nonKingWinnable = winnableTargets.Where(t => t.type != PieceType.King).ToList();
                        bool isRealFork = (hasKingTarget && nonKingWinnable.Count >= 1) ||
                                          (!hasKingTarget && winnableTargets.Count >= 2);

                        if (isRealFork)
                        {
                            var piecesToReport = hasKingTarget
                                ? new[] { winnableTargets.First(t => t.type == PieceType.King) }.Concat(nonKingWinnable.Take(1))
                                : winnableTargets.Take(2);
                            string pieces = string.Join(" and ", piecesToReport.Select(p => ChessUtilities.GetPieceName(p.type)));
                            return $"forks {pieces}";
                        }
                    }
                }

                var pinnedInfo = DetectAttackOnPinnedPiece(originalBoard, board, pieceRow, pieceCol, piece, isWhite, movePlies, fen);
                if (!string.IsNullOrEmpty(pinnedInfo))
                    return pinnedInfo;

                var removalInfo = DetectRemovalOfDefender(originalBoard, board, pieceRow, pieceCol, isWhite, movePlies, fen);
                // A pawn won that way is the last resort, below.
                bool pawnRemoval = removalInfo != null && removalInfo.StartsWith("removes defender of pawn", StringComparison.Ordinal);
                if (!string.IsNullOrEmpty(removalInfo) && !pawnRemoval)
                    return removalInfo;

                // A trap counts when the line wins the piece, even if the trapped piece takes our
                // attacker first, at a loss: Bg5 Qxg5 Qxg5.
                if (DetectTrappedPiece(board, pieceRow, pieceCol, isWhite, originalBoard, movePlies) is { } trapped &&
                    (!pieceWillBeRecaptured || pinnedTakesAtALoss(trapped.Row, trapped.Col)))
                    return trapped.Text;

                // …or one the line shows, wherever the trapped piece stands: …Bd4 Qxa1+ Bxa1.
                if (TrapAt(fen, movePlies, 0) is { } lineTrap)
                    return $"traps {lineTrap.Piece}";

                // A deflection the line plays out (h6+ Kxh6 Rxf8) is certain: it goes before the guesses
                // below. A decoy or a lure that is one too says both: where the piece went, and from what
                // (a pawn isn't worth it there).
                if (DetectDeflection(fen, movePlies) is string deflectionInfo)
                    return (DetectDecoy(fen, movePlies, pieceRow, pieceCol, isWhite) ?? DetectLure(fen, movePlies, isWhite)) is string bait
                        ? deflectionInfo.EndsWith(" pawn", StringComparison.Ordinal) ? bait : $"{bait}, {deflectionInfo}"
                        : deflectionInfo;

                // A decoy is meant to be taken (…Qxd4+ Kxd4 Bg7+): judged from the line itself,
                // never skipped because the piece gets recaptured. Before the guesses too: Rg5+ Qxg5 Nf3+
                // lost its decoy to a claim about the rook that gets taken.
                var decoyInfo = DetectDecoy(fen, movePlies, pieceRow, pieceCol, isWhite);
                if (!string.IsNullOrEmpty(decoyInfo))
                    return decoyInfo;

                var lureInfo = DetectLure(fen, movePlies, isWhite);
                if (!string.IsNullOrEmpty(lureInfo))
                    return lureInfo;

                // Skip phantom threats if piece will be recaptured
                if (!pieceWillBeRecaptured)
                {
                    var hangingInfo = DetectHangingPiece(attackedPieces, board, isWhite, pieceType, pieceRow, pieceCol, originalBoard, movePlies);
                    if (!string.IsNullOrEmpty(hangingInfo))
                        return hangingInfo;

                    var backRankInfo = DetectBackRankThreat(board, pieceRow, pieceCol, piece, isWhite);
                    if (!string.IsNullOrEmpty(backRankInfo))
                        return backRankInfo;
                }

                var promotionInfo = DetectPromotionThreat(board, pieceRow, pieceCol, piece, isWhite);
                if (!string.IsNullOrEmpty(promotionInfo))
                    return promotionInfo;

                var smotheredMateInfo = DetectSmotheredMate(board, pieceRow, pieceCol, piece, isWhite);
                if (!string.IsNullOrEmpty(smotheredMateInfo))
                    return smotheredMateInfo;

                if (!pieceWillBeRecaptured)
                {
                    var doubleAttackInfo = DetectDoubleAttack(board, pieceRow, pieceCol, piece, isWhite);
                    if (!string.IsNullOrEmpty(doubleAttackInfo))
                        return doubleAttackInfo;

                    var xrayInfo = DetectXRayAttack(board, pieceRow, pieceCol, piece, isWhite, originalBoard, srcRow, srcCol, movePlies);
                    if (!string.IsNullOrEmpty(xrayInfo))
                        return xrayInfo;
                }

                if (pawnRemoval)
                    return removalInfo;

                // Check detection - only return specific tactical patterns, not generic "gives check"
                // ThreatDetection already handles "gives check" and "attacks X" in the threats section
                if (IsGivingCheck(board, pieceRow, pieceCol, piece, isWhite))
                {
                    // Check for Greek Gift Sacrifice (Bxh7+ or Bxh2+) - this is a specific named tactic
                    char capturedPiece = originalBoard.GetPiece(pieceRow, pieceCol);
                    var greekGiftInfo = DetectGreekGiftSacrifice(board, pieceRow, pieceCol, piece, isWhite, capturedPiece);
                    if (!string.IsNullOrEmpty(greekGiftInfo))
                        return greekGiftInfo;

                    // Don't return generic "gives check" or "check with attack"
                    // These are shown by ThreatDetection in the threats section
                }

                return null;
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "DetectTacticalPattern", fen);
                return null;
            }
        }

        /// <summary>Detect if this piece is pinning an enemy piece to a more valuable piece behind.</summary>
        /// <summary>
        /// Every pin the piece on (<paramref name="pieceRow"/>, <paramref name="pieceCol"/>)
        /// makes: the claim and the pinned piece's square.
        /// </summary>
        private static List<(string Text, int Row, int Col)> FindPins(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            var pins = new List<(string Text, int Row, int Col)>();
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                int pinnerValue = ChessUtilities.GetPieceValue(pieceType);

                // Only sliding pieces (Queen, Rook, Bishop) can pin
                if (pieceType != PieceType.Bishop && pieceType != PieceType.Rook && pieceType != PieceType.Queen)
                    return pins;

                // Check all directions for this piece type
                var directions = ChessUtilities.GetDirectionsForPiece(pieceType);

                foreach (var (dR, dF) in directions)
                {
                    int r = pieceRow + dR;
                    int c = pieceCol + dF;

                    char? firstPiece = null;
                    int firstPieceRow = -1, firstPieceCol = -1;

                    // Scan along the direction
                    while (r >= 0 && r < 8 && c >= 0 && c < 8)
                    {
                        char target = board.GetPiece(r, c);
                        if (target != '.')
                        {
                            if (firstPiece == null)
                            {
                                // Found first piece - must be enemy
                                if (char.IsUpper(target) != isWhite) // Enemy piece
                                {
                                    firstPiece = target;
                                    firstPieceRow = r;
                                    firstPieceCol = c;
                                }
                                else
                                {
                                    break; // Blocked by own piece
                                }
                            }
                            else
                            {
                                // Found second piece behind the first
                                if (char.IsUpper(target) != isWhite) // Enemy piece
                                {
                                    PieceType pinnedPieceType = PieceHelper.GetPieceType(firstPiece.Value);
                                    PieceType behindPieceType = PieceHelper.GetPieceType(target);

                                    int pinnedValue = ChessUtilities.GetPieceValue(pinnedPieceType);
                                    int behindValue = ChessUtilities.GetPieceValue(behindPieceType);

                                    // A pawn pinned along its file still pushes along the pin, so that
                                    // pin costs it nothing. On a rank or a diagonal it can't push at all —
                                    // worth saying when the king is behind it (Qc4 against f7/g8). (Diagonals
                                    // "behind" the pawn used to be skipped as moves it can't make, but its
                                    // push is exactly what the pin forbids; such pins read "x-ray attack on
                                    // king".) A pawn "pinned" to a knight or rook is rarely worth a mention.
                                    if (pinnedPieceType == PieceType.Pawn && (dF == 0 || behindPieceType != PieceType.King))
                                        break;

                                    // Not pinned in any useful sense if it can just take the pinner —
                                    // Bg5 "pinning" Bf6 to Kd8 (Bxg5) — unless taking would lose material
                                    // (a queen pinned by a defended rook really is stuck).
                                    if (ChessUtilities.CanAttackSquare(board, firstPieceRow, firstPieceCol, firstPiece.Value, pieceRow, pieceCol))
                                    {
                                        bool pinnerDefended = ChessUtilities.IsSquareAttackedBy(board, pieceRow, pieceCol, isWhite);
                                        if (!pinnerDefended || ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(firstPiece.Value)) <= pinnerValue)
                                            break;
                                    }

                                    // ABSOLUTE PIN: The piece behind is the King - always report
                                    if (behindPieceType == PieceType.King)
                                    {
                                        { pins.Add(($"pins {ChessUtilities.GetPieceName(pinnedPieceType)} to king (absolute)", firstPieceRow, firstPieceCol)); break; }
                                    }

                                    // RELATIVE PIN: The piece behind must be more valuable than the pinned piece
                                    // BUT we need to check if exploiting the pin is actually profitable
                                    if (behindValue > pinnedValue)
                                    {
                                        // Check if the piece behind is defended
                                        int defendersOfBehind = CountDefenders(board, r, c, !isWhite);

                                        // Calculate material gain if we capture the behind piece after pinned piece moves
                                        // If behind piece is defended, we'd lose our pinner after capturing
                                        int materialGain = behindValue - (defendersOfBehind > 0 ? pinnerValue : 0);

                                        // Only report pin if:
                                        // 1. Behind piece is undefended (free capture), OR
                                        // 2. Material gain is significant (e.g., win Queen for Rook = +4)
                                        if (defendersOfBehind == 0)
                                        {
                                            // Undefended - definite exploitable pin
                                            { pins.Add(($"pins {ChessUtilities.GetPieceName(pinnedPieceType)} to {ChessUtilities.GetPieceName(behindPieceType)}", firstPieceRow, firstPieceCol)); break; }
                                        }
                                        else if (materialGain >= 4)
                                        {
                                            // Defended but still very profitable to capture (e.g., Queen behind, we'd get +6)
                                            // Only report as "winning" if we gain at least 4 points (significant advantage)
                                            { pins.Add(($"pins {ChessUtilities.GetPieceName(pinnedPieceType)} to {ChessUtilities.GetPieceName(behindPieceType)}", firstPieceRow, firstPieceCol)); break; }
                                        }
                                        // If defended and gain is small, don't report - pinned piece can just move
                                    }
                                }
                                break;
                            }
                        }

                        r += dR;
                        c += dF;
                    }
                }

                return pins;
            }
            catch
            {
                return pins;
            }
        }

        /// <summary>
        /// The move attacks an enemy piece pinned to its king, which can't step away, and the line
        /// takes it there for profit: "wins pinned knight". A pin the move itself makes is named
        /// as a pin above.
        /// </summary>
        private static string? DetectAttackOnPinnedPiece(ChessBoard before, ChessBoard board, int pieceRow, int pieceCol,
            char piece, bool isWhite, string[]? plies, string fen)
        {
            try
            {
                if (plies is not { Length: >= 3 }) return null;
                var (kingR, kingC) = board.GetKingPosition(!isWhite);
                if (kingR < 0 || ChessUtilities.IsSquareAttackedBy(board, kingR, kingC, isWhite)) return null; // a check comes first
                var line = new List<string> { string.Join(' ', plies) };
                for (int r = 0; r < 8; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        char t = board.GetPiece(r, c);
                        if (t == '.' || char.IsUpper(t) == isWhite) continue;
                        PieceType type = PieceHelper.GetPieceType(t);
                        if (type == PieceType.King || ChessUtilities.GetPieceValue(type) < 3) continue;
                        if (!ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c)) continue;
                        using var pooled = BoardPool.Rent(board);
                        pooled.Board.SetPiece(r, c, '.');
                        if (!ChessUtilities.IsSquareAttackedBy(pooled.Board, kingR, kingC, isWhite)) continue; // not pinned
                        if (!LineTakesOn(before, plies, r, c, t)) continue;
                        // …and comes out ahead: Rxa8 dxe2 Rxd8+ Kxd8 takes the pinned queen, for ours.
                        if (LineMaterialOutcome.LineNet(plies[0], fen, line) is not > 0) continue;
                        // Taking it must win something itself: Bb4 O-O-O Bxd2+ Nxd2 is a bishop trade.
                        if (!PinnedCaptureWins(before, plies, r, c, t)) continue;
                        return $"wins pinned {ChessUtilities.GetPieceName(type)}";
                    }
                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Our capture of <paramref name="piece"/> on (row, col) in the line (ply 2 or 4) isn't
        /// answered by a recapture there, or the piece is worth more than the one that took it.
        /// </summary>
        private static bool PinnedCaptureWins(ChessBoard before, string[] plies, int row, int col, char piece)
        {
            string square = ChessUtilities.GetSquareName(row, col);
            var board = new ChessBoard(before.GetArray());
            string castling = "-", ep = "-";
            for (int i = 0; i < plies.Length && i <= 4; i++)
            {
                if (plies[i].Length < 4) return false;
                if (i % 2 == 0 && i > 0 && plies[i].Substring(2, 2) == square && board.GetPiece(row, col) == piece)
                {
                    char taker = board.GetPiece('8' - plies[i][1], plies[i][0] - 'a');
                    bool retaken = i + 1 < plies.Length && plies[i + 1].Length >= 4 && plies[i + 1].Substring(2, 2) == square;
                    return !retaken || ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(piece)) >
                                       ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(taker));
                }
                ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
            }
            return false;
        }

        /// <summary>
        /// The piece on (<paramref name="row"/>, <paramref name="col"/>) was already pinned by one
        /// of our pieces before the move: keeping or doubling a pin doesn't make one (…Qb6-c5
        /// along the same diagonal, Rh7-g7 behind f7).
        /// </summary>
        private static bool AlreadyPinned(ChessBoard before, int row, int col, bool isWhite)
        {
            for (int r = 0; r < 8; r++)
                for (int f = 0; f < 8; f++)
                {
                    char p = before.GetPiece(r, f);
                    if (p == '.' || char.IsUpper(p) != isWhite) continue;
                    if (FindPins(before, r, f, p, isWhite).Any(pin => pin.Row == row && pin.Col == col)) return true;
                }
            return false;
        }

        /// <summary>
        /// Detect Zwischenzug (intermediate move) - playing an unexpected forcing move
        /// instead of an "obvious" recapture or expected response.
        /// A zwischenzug is detected when:
        /// 1. There's an obvious capture available (hanging piece or recapture opportunity)
        /// 2. The best move is NOT that capture
        /// 3. The best move gives check or attacks something more valuable
        /// </summary>
        private static string? DetectZwischenzug(ChessBoard originalBoard, ChessBoard afterMoveBoard,
            int srcRow, int srcCol, int destRow, int destCol, char piece, bool isWhite)
        {
            try
            {
                // Get the piece we're capturing (if any) with the best move
                char capturedPiece = originalBoard.GetPiece(destRow, destCol);
                bool isCapture = capturedPiece != '.' && char.IsUpper(capturedPiece) != isWhite;

                // Check if our move gives check
                bool givesCheck = IsGivingCheck(afterMoveBoard, destRow, destCol, piece, isWhite);

                // If we're not giving check, this isn't a zwischenzug (the key feature is the forcing intermediate move)
                if (!givesCheck)
                    return null;

                // Now check if there was an "obvious" capture we ignored
                // Look for hanging enemy pieces we could have captured instead
                var obviousCaptures = FindObviousCaptures(originalBoard, isWhite, destRow, destCol);

                if (obviousCaptures.Count == 0)
                    return null; // No obvious capture was available, so this isn't a zwischenzug

                // Find the most valuable obvious capture we're ignoring
                var bestIgnoredCapture = obviousCaptures
                    .OrderByDescending(c => ChessUtilities.GetPieceValue(c.pieceType))
                    .First();

                int ignoredCaptureValue = ChessUtilities.GetPieceValue(bestIgnoredCapture.pieceType);

                // Only report zwischenzug if we're ignoring a significant capture (3+ points = minor piece or better)
                if (ignoredCaptureValue < 3)
                    return null;

                // If we ARE capturing something, only call it zwischenzug if we're ignoring something more valuable
                if (isCapture)
                {
                    int captureValue = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(capturedPiece));
                    // If we're capturing something equally or more valuable, not a zwischenzug
                    if (captureValue >= ignoredCaptureValue)
                        return null;
                }

                // This is a zwischenzug! Instead of recapturing/taking the obvious piece, we give check first
                string ignoredPieceName = ChessUtilities.GetPieceName(bestIgnoredCapture.pieceType);
                return $"zwischenzug (check before recapturing {ignoredPieceName})";
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Find all "obvious" captures available for a side - undefended pieces or pieces we can win.
        /// Excludes the actual destination square of the move being analyzed.
        /// </summary>
        private static List<(int row, int col, PieceType pieceType)> FindObviousCaptures(
            ChessBoard board, bool forWhite, int excludeRow, int excludeCol)
        {
            var captures = new List<(int row, int col, PieceType pieceType)>();

            // Find all enemy pieces
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    // Skip the square we're actually moving to
                    if (r == excludeRow && c == excludeCol)
                        continue;

                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite == forWhite) continue; // Same color - not a capture target

                    PieceType pieceType = PieceHelper.GetPieceType(piece);
                    if (pieceType == PieceType.King) continue; // Can't capture king

                    // Check if this piece is attacked by us
                    bool isAttacked = ChessUtilities.IsSquareAttackedBy(board, r, c, forWhite);
                    if (!isAttacked) continue;

                    // Check if this is a "free" or winning capture
                    bool isDefended = ChessUtilities.IsSquareAttackedBy(board, r, c, !forWhite);
                    int pieceValue = ChessUtilities.GetPieceValue(pieceType);

                    if (!isDefended)
                    {
                        // Undefended piece - obvious capture
                        captures.Add((r, c, pieceType));
                    }
                    else
                    {
                        // Defended, but check if we can capture profitably
                        // (our lowest attacker value < piece value)
                        int lowestAttackerValue = ChessUtilities.GetLowestAttackerValue(board, r, c, forWhite);
                        if (lowestAttackerValue > 0 && lowestAttackerValue < pieceValue)
                        {
                            // We win material even if defended
                            captures.Add((r, c, pieceType));
                        }
                    }
                }
            }

            return captures;
        }

        // Detect if this piece is skewering enemy pieces
        // SKEWER: A long-range piece attacking TWO pieces in a line, where the MORE VALUABLE piece
        // is in FRONT and forced to move, exposing a LESS VALUABLE piece behind it to capture
        /// <summary>
        /// True if <paramref name="sideIsWhite"/> has a legal move landing strictly between
        /// (fromRow, fromCol) and (toRow, toCol) on their straight line, made by a piece other than
        /// the one on (toRow, toCol) — i.e. it can block the line instead of moving the front piece.
        /// </summary>
        private static bool CanInterpose(ChessBoard board, int fromRow, int fromCol, int toRow, int toCol, bool sideIsWhite)
        {
            int dR = Math.Sign(toRow - fromRow), dC = Math.Sign(toCol - fromCol);
            var between = new HashSet<(int, int)>();
            for (int r = fromRow + dR, c = fromCol + dC; (r, c) != (toRow, toCol); r += dR, c += dC)
                between.Add((r, c));
            if (between.Count == 0) return false;

            var noCastling = new CastlingState(false, false, false, false);
            foreach (string uci in MoveGenerator.GetAllLegalMovesUci(board, sideIsWhite, noCastling, null))
            {
                int fr = '8' - uci[1], fc = uci[0] - 'a', tr = '8' - uci[3], tc = uci[2] - 'a';
                if ((fr, fc) == (toRow, toCol)) continue; // the front piece itself moving
                if (between.Contains((tr, tc))) return true;
            }
            return false;
        }

        private static string? DetectSkewer(ChessBoard originalBoard, ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite, string fen, string[]? plies)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);

                // Only sliding pieces (Queen, Rook, Bishop) can skewer
                if (pieceType != PieceType.Bishop && pieceType != PieceType.Rook && pieceType != PieceType.Queen)
                    return null;

                // A skewer the opponent answers by simply taking the skewering piece (at no loss)
                // isn't one — e.g. …Bxe3+ "skewering" Kf2 to Rg1 when the king just plays Kxe3.
                // Same gate as forks (CanForkerBeSafelyCaptured).
                if (ChessUtilities.CanForkerBeSafelyCaptured(board, pieceRow, pieceCol, isWhite))
                    return null;

                // Check all directions for this piece type
                var directions = ChessUtilities.GetDirectionsForPiece(pieceType);

                foreach (var (dR, dF) in directions)
                {
                    int r = pieceRow + dR;
                    int c = pieceCol + dF;

                    char? frontPiece = null;
                    int frontRow = -1, frontCol = -1;

                    // Scan along the direction
                    while (r >= 0 && r < 8 && c >= 0 && c < 8)
                    {
                        char target = board.GetPiece(r, c);
                        if (target != '.')
                        {
                            if (frontPiece == null)
                            {
                                // Found first piece - must be enemy
                                if (char.IsUpper(target) != isWhite) // Enemy piece
                                {
                                    frontPiece = target;
                                    frontRow = r;
                                    frontCol = c;
                                }
                                else
                                {
                                    break; // Blocked by own piece
                                }
                            }
                            else
                            {
                                // Found second piece behind the first
                                if (char.IsUpper(target) != isWhite) // Enemy piece
                                {
                                    PieceType frontPieceType = PieceHelper.GetPieceType(frontPiece.Value);
                                    PieceType behindPieceType = PieceHelper.GetPieceType(target);
                                    int frontValue = ChessUtilities.GetPieceValue(frontPieceType);
                                    int behindValue = ChessUtilities.GetPieceValue(behindPieceType);

                                    // CRITICAL: SKEWER requires front piece MORE valuable than behind piece
                                    // King is always considered most valuable for skewers (even against Queen)
                                    bool isSkewerPattern = false;

                                    if (frontPieceType == PieceType.King)
                                    {
                                        // King in front is ALWAYS a skewer (must move, exposes piece behind)
                                        isSkewerPattern = true;
                                    }
                                    else if (frontValue > behindValue)
                                    {
                                        // Front piece more valuable than behind piece
                                        isSkewerPattern = true;
                                    }

                                    if (isSkewerPattern)
                                    {
                                        // CRITICAL: A skewer only works if the front piece is FORCED to move
                                        // - King: Always forced to move (absolute skewer)
                                        // - Other pieces: Must be undefended OR attacked by lower-value piece
                                        bool frontPieceForcedToMove = false;

                                        if (frontPieceType == PieceType.King)
                                        {
                                            // King is always forced to move when attacked
                                            frontPieceForcedToMove = true;
                                        }
                                        else
                                        {
                                            // Check if front piece is defended
                                            bool frontDefended = ChessUtilities.IsSquareDefended(board, frontRow, frontCol, !isWhite);

                                            if (!frontDefended)
                                            {
                                                // Undefended - must move or be captured
                                                frontPieceForcedToMove = true;
                                            }
                                            else
                                            {
                                                // Defended - only forced if our attacker is worth less
                                                // (e.g., queen attacked by rook - queen should move)
                                                int attackerValue = ChessUtilities.GetPieceValue(pieceType);
                                                if (attackerValue < frontValue)
                                                {
                                                    // Attacking with lower-value piece, front piece should move
                                                    frontPieceForcedToMove = true;
                                                }
                                                // If defended by equal or lower value piece, front piece can just stay
                                            }
                                        }

                                        if (!frontPieceForcedToMove)
                                        {
                                            // Front piece is not forced to move - not a real skewer
                                            break;
                                        }

                                        // …unless the opponent can simply block the line: 6...Bg4+ in
                                        // Bock–Mackenzie "skewered" Ke2 to Qd1, but Nf3 (or f3)
                                        // interposes and the queen is never exposed.
                                        if (CanInterpose(board, pieceRow, pieceCol, frontRow, frontCol, !isWhite))
                                            break;

                                        // The line must bear it out: Rc3+ Kg2 Rxh3 Kxh3 only trades rooks, and
                                        // Qf4 … Qxe4 takes the bishop in front, not the pawn behind it.
                                        if (!LineBearsOutSkewer(originalBoard, plies, fen, (frontRow, frontCol, frontPiece.Value), (r, c, target)))
                                            break;

                                        // Front piece IS forced to move - check if we can win the piece behind
                                        bool behindDefended = ChessUtilities.IsSquareDefended(board, r, c, !isWhite);

                                        if (!behindDefended)
                                        {
                                            // Undefended - clean skewer, guaranteed win
                                            if (frontPieceType == PieceType.King)
                                                return $"skewers king, winning {ChessUtilities.GetPieceName(behindPieceType)}";
                                            else
                                                return $"skewers {ChessUtilities.GetPieceName(frontPieceType)}, winning {ChessUtilities.GetPieceName(behindPieceType)}";
                                        }
                                        else
                                        {
                                            // Behind piece is defended - check if we still win material
                                            int attackerValue = ChessUtilities.GetPieceValue(pieceType);

                                            // Only report if capturing behind piece is profitable
                                            // (our piece value < behind piece value)
                                            if (attackerValue < behindValue)
                                            {
                                                if (frontPieceType == PieceType.King)
                                                    return $"skewers king, wins material";
                                                else
                                                    return $"skewers {ChessUtilities.GetPieceName(frontPieceType)}, wins material";
                                            }
                                        }
                                    }
                                }
                                break;
                            }
                        }

                        r += dR;
                        c += dF;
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
        /// A skewer seen on the board holds when our next moves in the line take the piece behind, or
        /// the one in front when both are pieces (the opponent chose which to lose), and material is
        /// won by it. A pawn behind counts only when the line skewers it outright (SkewerAt). With no
        /// line to judge by, the board's word stands.
        /// </summary>
        private static bool LineBearsOutSkewer(ChessBoard before, string[]? plies, string fen,
            (int Row, int Col, char Piece) front, (int Row, int Col, char Piece) behind)
        {
            if (plies == null || plies.Length < 3) return true;
            if (ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(behind.Piece)) < 3) return false;
            bool takes = LineTakesOn(before, plies, behind.Row, behind.Col, behind.Piece) ||
                         LineTakesOn(before, plies, front.Row, front.Col, front.Piece);
            return takes && LineMaterialOutcome.NetOnceSettled(plies[0], fen, new List<string> { string.Join(' ', plies) }) is > 0;
        }

        /// <summary>
        /// The skewer played at ply <paramref name="at"/> of the line: our rook, bishop or queen
        /// attacks a piece, that piece steps aside, and ours takes a lesser one behind it on the same
        /// line, coming out ahead (a recapture counted): Rd8+ Ke7 Rxg8. Won names the gain: "rook",
        /// "the exchange", "queen for rook".
        /// </summary>
        private static (string Front, string Won)? SkewerAt(string fen, string[]? plies, int at)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                string skewer = plies[at], reply = plies[at + 1], capture = plies[at + 2];
                string from = skewer.Substring(2, 2), taken = capture.Substring(2, 2), front = reply.Substring(0, 2);
                if (capture.Substring(0, 2) != from || reply.Substring(2, 2) == taken) return null;
                int sr = '8' - from[1], sc = from[0] - 'a', tr = '8' - taken[1], tc = taken[0] - 'a';
                int fr = '8' - front[1], fc = front[0] - 'a';
                if (!IsSquareOnLineBetween(sr, sc, tr, tc, fr, fc)) return null;

                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                for (int i = 0; i <= at; i++)
                    ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                if (PieceHelper.GetPieceType(board.GetPiece(sr, sc)) is not (PieceType.Queen or PieceType.Rook or PieceType.Bishop)) return null;
                char frontPiece = board.GetPiece(fr, fc), won = board.GetPiece(tr, tc);
                if (won == '.' || char.IsUpper(won) != char.IsUpper(frontPiece)) return null;
                PieceType frontType = PieceHelper.GetPieceType(frontPiece), wonType = PieceHelper.GetPieceType(won);
                if (frontType != PieceType.King && ChessUtilities.GetPieceValue(frontType) <= ChessUtilities.GetPieceValue(wonType)) return null;

                return GainAt(fen, plies, at + 2, at, wonType, PieceHelper.GetPieceType(board.GetPiece(sr, sc))) is string gain
                    ? (ChessUtilities.GetPieceName(frontType), gain)
                    : null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.SkewerAt"); return null; }
        }

        /// <summary>
        /// What the capture at ply <paramref name="capture"/> wins, a recapture counted: "rook", "the
        /// exchange", "queen for rook". Null unless the line is ahead by then, the capture itself gains,
        /// and the tactic that began after <paramref name="before"/> plies gains too (Nxd4 Bxd4 Bxg4:
        /// the knights come off, the bishop is won).
        /// </summary>
        internal static string? GainAt(string fen, string[] plies, int capture, int before, PieceType won, PieceType ours)
        {
            var line = new List<string> { string.Join(' ', plies) };
            bool retaken = plies.Length > capture + 1 && plies[capture + 1].Length >= 4 &&
                           plies[capture + 1].Substring(2, 2) == plies[capture].Substring(2, 2);
            if (LineMaterialOutcome.NetAfter(plies[0], fen, line, capture + (retaken ? 2 : 1)) is not int net || net <= 0 ||
                (LineMaterialOutcome.NetAfter(plies[0], fen, line, capture) ?? 0) >= net ||
                (before > 0 && (LineMaterialOutcome.NetAfter(plies[0], fen, line, before) ?? 0) >= net)) return null;
            if (retaken && won == PieceType.Rook && ours is PieceType.Bishop or PieceType.Knight) return "the exchange";
            if (retaken && won == PieceType.Queen && ours != PieceType.Queen) return $"queen for {ChessUtilities.GetPieceName(ours)}";
            return ChessUtilities.GetPieceName(won);
        }

        /// <summary>
        /// The discovered attack played at ply <paramref name="at"/> of the line: the move uncovers our
        /// rook, bishop or queen, which takes a piece (not a pawn) on the opened line next, coming out
        /// ahead: f6+ Kxf6 Qxg4. Not a check; see DiscoveredCheckAt.
        /// </summary>
        internal static (string Target, string Won)? DiscoveryAt(string fen, string[]? plies, int at)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                string opener = plies[at], capture = plies[at + 2];
                string hidden = capture.Substring(0, 2), taken = capture.Substring(2, 2);
                // The uncovered piece itself takes, and not just what took our piece or moved there.
                if (hidden == opener.Substring(2, 2) || taken == opener.Substring(2, 2) || taken == plies[at + 1].Substring(2, 2)) return null;
                int hr = '8' - hidden[1], hc = hidden[0] - 'a', tr = '8' - taken[1], tc = taken[0] - 'a';
                if (!IsSquareOnLineBetween(hr, hc, tr, tc, '8' - opener[1], opener[0] - 'a')) return null;

                var board = BoardAfter(fen, plies, at + 1);
                char slider = board.GetPiece(hr, hc), target = board.GetPiece(tr, tc);
                if (slider == '.' || target == '.' || char.IsUpper(slider) == char.IsUpper(target)) return null;
                PieceType ours = PieceHelper.GetPieceType(slider), won = PieceHelper.GetPieceType(target);
                if (ours is not (PieceType.Queen or PieceType.Rook or PieceType.Bishop) || ChessUtilities.GetPieceValue(won) < 3) return null;
                if (!ChessUtilities.CanAttackSquare(board, hr, hc, slider, tr, tc)) return null; // opened by the reply, not by us
                return GainAt(fen, plies, at + 2, at, won, ours) is string gain ? (ChessUtilities.GetPieceName(won), gain) : null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DiscoveryAt"); return null; }
        }

        /// <summary>
        /// The discovered check played at ply <paramref name="at"/>, and what it wins: the piece the
        /// move takes itself (Nf7+ Kg8 Nxg5+) or the one taken next (Bd1+ Ka1 Bxe2). Null when it wins
        /// nothing worth a name.
        /// </summary>
        private static string? DiscoveredCheckAt(string fen, string[]? plies, int at)
        {
            try
            {
                if (plies == null || plies.Length < at + 1 || plies.Take(at + 1).Any(m => m.Length < 4)) return null;
                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                var before = BoardAfter(fen, plies, at);
                var after = BoardAfter(fen, plies, at + 1);
                var (kr, kc) = after.GetKingPosition(!moverWhite);
                int toRow = '8' - plies[at][3], toCol = plies[at][2] - 'a';
                if (kr < 0 || !ChessUtilities.FindAttackers(after, kr, kc, moverWhite).Any(a => (a.row, a.col) != (toRow, toCol))) return null;

                string? Won(ChessBoard board, int ply)
                {
                    char target = board.GetPiece('8' - plies[ply][3], plies[ply][2] - 'a');
                    if (target == '.' || ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(target)) < 3) return null;
                    return GainAt(fen, plies, ply, at, PieceHelper.GetPieceType(target),
                        PieceHelper.GetPieceType(board.GetPiece('8' - plies[ply][1], plies[ply][0] - 'a')));
                }
                if (Won(before, at) is string now) return now;
                if (plies.Length < at + 3 || plies[at + 1].Length < 4 || plies[at + 2].Length < 4 ||
                    plies[at + 2].Substring(2, 2) == plies[at + 1].Substring(2, 2)) return null; // only taking what blocked or took
                return Won(BoardAfter(fen, plies, at + 2), at + 2);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DiscoveredCheckAt"); return null; }
        }

        /// <summary>
        /// The fork played at ply <paramref name="at"/> of the line: our piece attacks two of theirs
        /// (the king, one worth more than it, or an undefended one; no pawns) and next takes one of
        /// them where it stands, or a forked piece takes ours and is retaken, coming out ahead:
        /// Ne3+ Kh3 Nxf5, Nc7+ Qxc7 Bxc7.
        /// </summary>
        private static (string Text, string Won)? ForkAt(string fen, string[]? plies, int at)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                string from = plies[at].Substring(2, 2), reply = plies[at + 1], capture = plies[at + 2];
                bool retakes = reply.Substring(2, 2) == from && capture.Substring(2, 2) == from;
                if (!retakes && (capture.Substring(0, 2) != from || capture.Substring(2, 2) == reply.Substring(2, 2))) return null;
                string victim = retakes ? reply.Substring(0, 2) : capture.Substring(2, 2);

                var board = BoardAfter(fen, plies, at + 1);
                int fr = '8' - from[1], fc = from[0] - 'a';
                char forker = board.GetPiece(fr, fc);
                if (forker == '.') return null;
                bool white = char.IsUpper(forker);
                int value = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(forker));

                PieceType? won = null;
                var others = new List<PieceType>();
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char target = board.GetPiece(r, c);
                        if (target == '.' || char.IsUpper(target) == white ||
                            !ChessUtilities.CanAttackSquare(board, fr, fc, forker, r, c)) continue;
                        PieceType type = PieceHelper.GetPieceType(target);
                        if (type == PieceType.Pawn) continue;
                        // The piece the line wins is at risk by definition; the other must be too.
                        if (ChessUtilities.GetSquareName(r, c) == victim) won = type;
                        else if (type == PieceType.King || ChessUtilities.GetPieceValue(type) > value ||
                                 !ChessUtilities.IsSquareDefended(board, r, c, !white)) others.Add(type);
                    }
                }
                if (won == null || won == PieceType.King || others.Count == 0) return null;
                // Taking the forker must cost them: Qxd4+ Qxd4 Nxd4 is a queen trade, not a fork.
                if (retakes && ChessUtilities.GetPieceValue(won.Value) <= value) return null;

                PieceType ours = retakes
                    ? PieceHelper.GetPieceType(BoardAfter(fen, plies, at + 2).GetPiece('8' - capture[1], capture[0] - 'a'))
                    : PieceHelper.GetPieceType(forker);
                if (GainAt(fen, plies, at + 2, at, won.Value, ours) is not string gain) return null;

                static int Rank(PieceType t) => t == PieceType.King ? 100 : ChessUtilities.GetPieceValue(t);
                var pair = new[] { won.Value, others.OrderByDescending(Rank).First() }.OrderByDescending(Rank).ToArray();
                string text = PieceHelper.GetPieceType(forker) == PieceType.Knight && pair[0] == PieceType.King && pair[1] == PieceType.Queen
                    ? "royal fork (king and queen)"
                    : $"forks {ChessUtilities.GetPieceName(pair[0])} and {ChessUtilities.GetPieceName(pair[1])}";
                return (text, gain);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.ForkAt"); return null; }
        }

        /// "then takes en passant (exf6+)" when one of our next two moves in the line takes en passant
        /// and it's part of the play: the pawn's double step answered our check (Bd3+ f5 exf6+) or gave
        /// one, or the capture gives check. Otherwise the double step was the opponent's own choice.
        /// A mating line is forced throughout.
        /// </summary>
        private static string? EnPassantInLine(string fen, string[]? plies, bool mates = false)
        {
            try
            {
                if (plies == null) return null;
                for (int at = 2; at <= (mates ? 8 : 4) && at < plies.Length; at += 2)
                {
                    if (plies.Take(at + 1).Any(m => m.Length < 4)) return null;
                    var board = BoardAfter(fen, plies, at);
                    string m = plies[at];
                    bool pawn = PieceHelper.GetPieceType(board.GetPiece('8' - m[1], m[0] - 'a')) == PieceType.Pawn;
                    if (pawn && m[0] != m[2] && board.GetPiece('8' - m[3], m[2] - 'a') == '.')
                    {
                        bool white = board.GetPiece('8' - m[1], m[0] - 'a') == 'P';
                        bool check = ChessUtilities.IsKingInCheck(BoardAfter(fen, plies, at + 1), !white);
                        bool forced = ChessUtilities.IsKingInCheck(BoardAfter(fen, plies, at - 1), !white);
                        bool checksUs = ChessUtilities.IsKingInCheck(board, white);
                        if (!mates && !check && !forced && !checksUs) return null;
                        string san = LineMaterialOutcome.SanAt(string.Join(' ', plies), fen, at);
                        string with = RevealedCheckAt(fen, plies, at) is string kind ? $" with {kind}" : "";
                        return $"then takes en passant{with}{(san != "" ? $" ({san})" : "")}";
                    }
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.EnPassantInLine"); return null; }
        }

        /// <summary>
        /// The double or discovered check one of our next moves gives, the double one first: "then double
        /// check (Ne4+)", "mates with discovered check (Rg4#)". Outside a mating line only within two
        /// moves, and only when forcing moves lead there or the line comes out ahead.
        /// </summary>
        private static string? RevealedCheckInLine(string fen, string[]? plies, bool mates = false)
        {
            try
            {
                if (plies == null) return null;
                (int at, string kind)? found = null;
                bool forcing = true;
                for (int at = 2; at <= (mates ? 8 : 4) && at < plies.Length; at += 2)
                {
                    if (plies.Take(at + 1).Any(m => m.Length < 4)) break;
                    if (!mates && forcing)
                    {
                        string ours = plies[at - 2];
                        forcing = BoardAfter(fen, plies, at - 2).GetPiece('8' - ours[3], ours[2] - 'a') != '.' ||
                                  ChessUtilities.IsKingInCheck(BoardAfter(fen, plies, at - 1), fen.Split(' ').ElementAtOrDefault(1) != "w");
                    }
                    if (!mates && !forcing &&
                        LineMaterialOutcome.NetOnceSettled(plies[0], fen, new List<string> { string.Join(' ', plies) }) is not > 0) break;
                    if (RevealedCheckAt(fen, plies, at) is not string kind) continue;
                    if (found == null || kind == "double check") found = (at, kind);
                    if (kind == "double check") break;
                }
                if (found is not { } f) return null;
                string san = LineMaterialOutcome.SanAt(string.Join(' ', plies), fen, f.at);
                return $"{(mates && f.at == plies.Length - 1 ? "mates with" : "then")} {f.kind}{(san != "" ? $" ({san})" : "")}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.RevealedCheckInLine"); return null; }
        }

        /// <summary>
        /// The moved piece stands where an enemy piece attacks it, and that piece can't take because it's
        /// pinned to its king: "pinned pawn on f7 can't take back". Only when taking would otherwise pay
        /// (the moved piece is worth more, or nothing of ours guards it), the line doesn't take, and the
        /// line comes out ahead.
        /// </summary>
        private static (string Text, string Piece)? PinnedCantTake(string fen, string? pv, bool mates = false)
        {
            try
            {
                string[]? plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < (mates ? 1 : 2) || plies.Take(2).Any(m => m.Length < 4)) return null;
                bool moverWhite = fen.Split(' ').ElementAtOrDefault(1) == "w";
                var before = ChessBoard.FromFEN(fen);
                var board = BoardAfter(fen, plies, 1);
                int dr = '8' - plies[0][3], dc = plies[0][2] - 'a';
                char moved = board.GetPiece(dr, dc);
                if (moved == '.' || char.IsUpper(moved) != moverWhite || PieceHelper.GetPieceType(moved) == PieceType.King) return null;
                // Another piece's check comes first; the moved piece's own could be answered by taking it.
                var (kr, kc) = board.GetKingPosition(!moverWhite);
                if (kr < 0 || ChessUtilities.FindAttackers(board, kr, kc, moverWhite).Any(a => (a.row, a.col) != (dr, dc))) return null;
                if (plies.Length > 1 && plies[1].Substring(2, 2) == plies[0].Substring(2, 2)) return null; // the line takes it anyway
                bool capture = before.GetPiece(dr, dc) != '.';
                int movedValue = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(moved));
                bool guarded = ChessUtilities.IsSquareDefended(board, dr, dc, moverWhite);
                if (!guarded && Math.Abs(kr - dr) <= 1 && Math.Abs(kc - dc) <= 1) return null; // the king can take it
                for (int r = 0; r < 8; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        char e = board.GetPiece(r, c);
                        if (e == '.' || char.IsUpper(e) == moverWhite || PieceHelper.GetPieceType(e) == PieceType.King) continue;
                        if (!ChessUtilities.CanAttackSquare(board, r, c, e, dr, dc)) continue;
                        if (!mates && guarded && ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(e)) >= movedValue) continue;
                        var after = ChessBoard.FromFEN(board.ToFEN());
                        after.SetPiece(dr, dc, e);
                        after.SetPiece(r, c, '.');
                        if (!ChessUtilities.IsKingInCheck(after, !moverWhite)) return null; // this one can take
                        if (!mates && LineMaterialOutcome.LineNet(plies[0], fen, new List<string> { pv! }) is not > 0) return null;
                        string name = ChessUtilities.GetPieceName(PieceHelper.GetPieceType(e));
                        return ($"pinned {name} on {ChessUtilities.GetSquareName(r, c)} can't take{(capture ? " back" : "")}", name);
                    }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.PinnedCantTake"); return null; }
        }

        /// <summary>The board after the first <paramref name="count"/> plies of the line.</summary>
        internal static ChessBoard BoardAfter(string fen, string[] plies, int count)
        {
            string[] parts = fen.Split(' ');
            var board = ChessBoard.FromFEN(fen);
            string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
            for (int i = 0; i < count; i++)
                ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
            return board;
        }

        /// <summary>
        /// A skewer, fork or discovery one or two moves on, reached by checks, captures and bait only: Qh8+ Kf7 Qg7+
        /// Ke8 Qxc7 "sets up skewer (wins queen)", Qc8+ Kg7 f6+ Kxf6 Qxg4 "sets up discovered attack
        /// (wins queen)". Pawns won that way aren't worth the words.
        /// </summary>
        private static string? SetupInLine(string fen, string? pv)
        {
            try
            {
                string[]? plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 3) return null;
                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                // A deflection or a trap is the least telling of them: Rxe7+ Kxe7 Nxc6+ is a fork first.
                string? deflection = null;
                for (int at = 2; at <= 4; at += 2)
                {
                    if (plies.Length < at + 1 || plies[at - 2].Length < 4 || plies[at - 1].Length < 4) return deflection;
                    bool forcing = board.GetPiece('8' - plies[at - 2][3], plies[at - 2][2] - 'a') != '.';
                    ChessRulesService.ApplyUciMove(board, plies[at - 2], ref castling, ref ep);
                    forcing |= plies[at - 1].Substring(2, 2) == plies[at - 2].Substring(2, 2); // bait they take: Bb5 Qxb5 Nc7+
                    forcing |= ChessUtilities.IsKingInCheck(board, !moverWhite);
                    // A quiet first move counts when the tactic needs it: Nd6 Rgf8 Nxf7+ (the knight it moved),
                    // Rah8 Rg2 Rh1+ (the rook behind it). Checked below by taking the quiet move back.
                    if (!forcing && at != 2) return deflection;
                    // After a quiet move, a reply that takes something changes the position on its own.
                    bool replyTakes = board.GetPiece('8' - plies[at - 1][3], plies[at - 1][2] - 'a') != '.';
                    ChessRulesService.ApplyUciMove(board, plies[at - 1], ref castling, ref ep);
                    if (!forcing)
                    {
                        if (!replyTakes && TacticAt(fen, plies, at) is string quietTactic
                            && !WorksWithoutQuietMove(board, plies, moverWhite)) return quietTactic;
                        // A chase: the move hits a piece and the next one traps it where it went (Bg5 Qg6
                        // Nh4 h6 Nxg6).
                        var hit = BoardAfter(fen, plies, 1);
                        int mr = '8' - plies[0][3], mc = plies[0][2] - 'a';
                        return !replyTakes && TrapAt(fen, plies, at) is { } chased && chased.Square == plies[1].Substring(2, 2) &&
                               ChessUtilities.CanAttackSquare(hit, mr, mc, hit.GetPiece(mr, mc), '8' - plies[1][1], plies[1][0] - 'a')
                            ? $"sets up trap (wins {chased.Won})" : null;
                    }
                    if (TacticAt(fen, plies, at) is string tactic) return tactic;
                    // Not when the move only takes back: the opponent began that exchange.
                    bool takesBack = replyTakes && plies.Length > at && plies[at].Length >= 4 &&
                                     plies[at].Substring(2, 2) == plies[at - 1].Substring(2, 2);
                    if (deflection == null && TrapAt(fen, plies, at) is { } trap)
                        deflection = $"sets up trap (wins {trap.Won})";
                    if (deflection == null && !takesBack &&
                        DeflectionAt(fen, plies, at) is { Won: { } wins } && wins != "pawn")
                        deflection = $"sets up deflection (wins {wins})";
                }
                return deflection;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.SetupInLine"); return null; }
        }

        /// <summary>The skewer, fork or discovery the line plays at ply <paramref name="at"/>, worth more than a pawn.</summary>
        private static string? TacticAt(string fen, string[] plies, int at)
        {
            if (SkewerAt(fen, plies, at) is { } skewer && skewer.Won != "pawn")
                return $"sets up skewer (wins {skewer.Won})";
            if (DiscoveredCheckAt(fen, plies, at) is string won)
                return $"sets up {RevealedCheckAt(fen, plies, at) ?? "discovered check"} (wins {won})";
            if (ForkAt(fen, plies, at) is { } fork)
                return $"sets up fork (wins {fork.Won})";
            if (DiscoveryAt(fen, plies, at) is { } discovery)
                return $"sets up discovered attack (wins {discovery.Won})";
            if (PinAt(fen, plies, at) is string pinned)
                return $"sets up pin (wins {pinned})";
            return null;
        }

        /// <summary>
        /// The move at ply <paramref name="at"/> pins a piece (not a pawn) to its king, and our next
        /// move or the one after takes it where it stands, coming out ahead: Qh8+ Kxh8 ... Rb1 Rc8 Rxc1.
        /// Returns what that wins. Not a check, and not a pin that was there already.
        /// </summary>
        private static string? PinAt(string fen, string[] plies, int at)
        {
            try
            {
                if (plies.Length < at + 3 || plies.Take(at + 1).Any(m => m.Length < 4)) return null;
                var before = BoardAfter(fen, plies, at);
                var board = BoardAfter(fen, plies, at + 1);
                int pr = '8' - plies[at][3], pc = plies[at][2] - 'a';
                char pinner = board.GetPiece(pr, pc);
                if (PieceHelper.GetPieceType(pinner) is not (PieceType.Queen or PieceType.Rook or PieceType.Bishop)) return null;
                bool white = char.IsUpper(pinner);
                if (ChessUtilities.IsKingInCheck(board, !white)) return null; // a check, not a pin
                var (kr, kc) = board.GetKingPosition(!white);
                if (kr < 0) return null;
                int dr = Math.Sign(kr - pr), dc = Math.Sign(kc - pc);
                if (!(pr == kr || pc == kc || Math.Abs(kr - pr) == Math.Abs(kc - pc))) return null;
                if ((dr != 0 && dc != 0) != (PieceHelper.GetPieceType(pinner) != PieceType.Rook) &&
                    PieceHelper.GetPieceType(pinner) != PieceType.Queen) return null;
                // Exactly one piece of theirs between the pinner and the king.
                int er = -1, ec = -1;
                for (int r = pr + dr, c = pc + dc; (r, c) != (kr, kc); r += dr, c += dc)
                {
                    char q = board.GetPiece(r, c);
                    if (q == '.') continue;
                    if (er >= 0 || char.IsUpper(q) == white) return null;
                    (er, ec) = (r, c);
                }
                if (er < 0) return null;
                char pinned = board.GetPiece(er, ec);
                PieceType type = PieceHelper.GetPieceType(pinned);
                if (ChessUtilities.GetPieceValue(type) < 3) return null;
                // New: before the move, taking that piece away didn't uncover a check.
                using (var pooled = BoardPool.Rent(before))
                {
                    pooled.Board.SetPiece(er, ec, '.');
                    if (ChessUtilities.IsKingInCheck(pooled.Board, !white)) return null;
                }
                string square = ChessUtilities.GetSquareName(er, ec);
                // The pinned piece takes the pinner and is retaken, at a loss: Bb4 Qxb4+ Rxb4.
                if (plies[at + 1].Length >= 4 && plies[at + 1].StartsWith(square, StringComparison.Ordinal) &&
                    plies[at + 1].Substring(2, 2) == plies[at].Substring(2, 2) &&
                    plies[at + 2].Length >= 4 && plies[at + 2].Substring(2, 2) == plies[at].Substring(2, 2))
                    return ChessUtilities.GetPieceValue(type) > ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(pinner)) &&
                           GainAt(fen, plies, at + 2, at, type, PieceHelper.GetPieceType(pinner)) != null
                        ? $"{ChessUtilities.GetPieceName(type)} for {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(pinner))}" : null;
                for (int k = at + 2; k <= at + 4 && k < plies.Length; k += 2)
                {
                    if (plies[k].Length < 4 || plies[k - 1].Length < 4) return null;
                    var pre = BoardAfter(fen, plies, k);
                    if (pre.GetPiece(er, ec) != pinned) return null; // it got away, or was traded off
                    if (plies[k].Substring(2, 2) != square) continue;
                    PieceType ours = PieceHelper.GetPieceType(pre.GetPiece('8' - plies[k][1], plies[k][0] - 'a'));
                    return GainAt(fen, plies, k, at, type, ours);
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.PinAt"); return null; }
        }

        /// <summary>
        /// Whether the tactic at ply 2 would work just as well had the first (quiet) move not been played:
        /// the piece goes back to its square on the board after the reply. If so, the tactic was there anyway
        /// and isn't the point of the move. Castling and squares the reply took over count as needed.
        /// </summary>
        private static bool WorksWithoutQuietMove(ChessBoard afterReply, string[] plies, bool moverWhite)
        {
            string first = plies[0];
            if (first.Length != 4) return false;
            int fr = '8' - first[1], fc = first[0] - 'a', tr = '8' - first[3], tc = first[2] - 'a';
            char piece = afterReply.GetPiece(tr, tc);
            if (piece == '.' || char.IsUpper(piece) != moverWhite || afterReply.GetPiece(fr, fc) != '.') return false;
            if (PieceHelper.GetPieceType(piece) == PieceType.King && Math.Abs(tc - fc) > 1) return false;
            var alt = ChessBoard.FromFEN(afterReply.ToFEN());
            alt.SetPiece(fr, fc, piece);
            alt.SetPiece(tr, tc, '.');
            string altFen = $"{alt.ToFEN()} {(moverWhite ? "w" : "b")} - - 0 1";
            return TacticAt(altFen, plies[2..], 0) != null;
        }

        // Check if this piece is giving check to enemy king
        // Delegate to ChessUtilities
        private static bool IsGivingCheck(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
            => ChessUtilities.IsGivingCheck(board, pieceRow, pieceCol, piece, isWhite);

        // Detect discovered attack: when moving a piece reveals an attack from another piece
        private static string? DetectDiscoveredAttack(ChessBoard originalBoard, ChessBoard newBoard, int srcRow, int srcCol, int destRow, int destCol, char movedPiece, bool isWhite)
        {
            try
            {
                // Check all friendly pieces that could potentially create a discovered attack
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        if (r == destRow && c == destCol) continue; // Skip the piece that just moved (at new position)

                        char piece = newBoard.GetPiece(r, c);
                        if (piece == '.') continue;
                        if (char.IsUpper(piece) != isWhite) continue; // Only check friendly pieces

                        PieceType pieceType = PieceHelper.GetPieceType(piece);

                        // Only sliding pieces can create discovered attacks
                        if (pieceType != PieceType.Bishop && pieceType != PieceType.Rook && pieceType != PieceType.Queen)
                            continue;

                        // Check if the moved piece was blocking this piece's line of attack
                        // Find enemy pieces that this sliding piece now attacks (on NEW board)
                        for (int targetR = 0; targetR < 8; targetR++)
                        {
                            for (int targetC = 0; targetC < 8; targetC++)
                            {
                                char target = newBoard.GetPiece(targetR, targetC);
                                if (target == '.') continue;
                                if (char.IsUpper(target) == isWhite) continue; // Must be enemy

                                // Check if this piece can attack the target on the NEW board (after move)
                                bool canAttackNow = ChessUtilities.CanAttackSquare(newBoard, r, c, piece, targetR, targetC);

                                // Check if this piece could NOT attack the target on ORIGINAL board (was blocked)
                                bool wasBlockedBefore = !ChessUtilities.CanAttackSquare(originalBoard, r, c, piece, targetR, targetC);

                                // DISCOVERED ATTACK: Could not attack before (blocked), can attack now (revealed)
                                if (canAttackNow && wasBlockedBefore)
                                {
                                    // Verify the moved piece was on the line between attacker and target
                                    if (WasOnLine(r, c, targetR, targetC, srcRow, srcCol))
                                    {
                                        PieceType targetType = PieceHelper.GetPieceType(target);
                                        PieceType movingPieceType = PieceHelper.GetPieceType(movedPiece);

                                        if (targetType == PieceType.King)
                                        {
                                            // Check if the moving piece also attacks something valuable
                                            // Example: Bh3+ (discovered check) and the bishop also attacks the rook on h1
                                            for (int attR = 0; attR < 8; attR++)
                                            {
                                                for (int attC = 0; attC < 8; attC++)
                                                {
                                                    char attackedPiece = newBoard.GetPiece(attR, attC);
                                                    if (attackedPiece == '.' || char.IsUpper(attackedPiece) == isWhite) continue;

                                                    if (ChessUtilities.CanAttackSquare(newBoard, destRow, destCol, movedPiece, attR, attC))
                                                    {
                                                        PieceType attackedType = PieceHelper.GetPieceType(attackedPiece);
                                                        if (ChessUtilities.GetPieceValue(attackedType) >= 5) // Rook or Queen
                                                        {
                                                            return $"discovered check, wins {ChessUtilities.GetPieceName(attackedType)}";
                                                        }
                                                    }
                                                }
                                            }
                                            return "discovered check";
                                        }
                                        else if (ChessUtilities.GetPieceValue(targetType) >= 3) // Minor piece or better
                                        {
                                            // Only report if the target is genuinely at risk:
                                            // undefended (free capture) OR revealed piece outvalues the target (profitable trade)
                                            char revealedPiece = newBoard.GetPiece(r, c);
                                            int revealedValue = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(revealedPiece));
                                            bool targetDefended = ChessUtilities.IsSquareDefended(newBoard, targetR, targetC, !isWhite);
                                            if (!targetDefended || revealedValue < ChessUtilities.GetPieceValue(targetType))
                                                return $"discovered attack on {ChessUtilities.GetPieceName(targetType)}";
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // Check if a point is on the line between two other points
        private static bool WasOnLine(int fromR, int fromC, int toR, int toC, int pointR, int pointC)
        {
            // Check if point is between from and to
            int dR = Math.Sign(toR - fromR);
            int dC = Math.Sign(toC - fromC);

            int r = fromR + dR;
            int c = fromC + dC;

            while (r != toR || c != toC)
            {
                if (r == pointR && c == pointC)
                    return true;

                r += dR;
                c += dC;
            }

            return false;
        }

        // Detect double check: moving piece gives check AND reveals check from another piece
        private static string? DetectDoubleCheck(ChessBoard board, int movedRow, int movedCol, char movedPiece, bool isWhite)
        {
            try
            {
                // First, check if the moved piece itself gives check
                if (!IsGivingCheck(board, movedRow, movedCol, movedPiece, isWhite))
                    return null;

                // Now check if there's also a discovered check
                // Find enemy king - O(1) using cached position
                var (kingR, kingC) = board.GetKingPosition(!isWhite);
                if (kingR < 0) return null;

                // Check if any other friendly piece is also giving check
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        if (r == movedRow && c == movedCol) continue;

                        char piece = board.GetPiece(r, c);
                        if (piece == '.') continue;
                        if (char.IsUpper(piece) != isWhite) continue;

                        if (ChessUtilities.CanAttackSquare(board, r, c, piece, kingR, kingC))
                        {
                            return "double check!";
                        }
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // Detect removal of defender: capturing a piece that was defending something important
        private static string? DetectRemovalOfDefender(ChessBoard originalBoard, ChessBoard board, int pieceRow, int pieceCol, bool isWhite,
            string[]? plies, string? fen = null)
        {
            try
            {
                // The captured piece and its defensive duties must be read from the PRE-move
                // board. On the post-move board the destination holds our own piece, and the
                // capturer's origin square is empty — which opens lines the capturer itself was
                // blocking (e.g. Bf5xc2 "revealing" that the queen on c2 defended h7, when the
                // f5 bishop sat between them the whole time).
                char targetPiece = originalBoard.GetPiece(pieceRow, pieceCol);
                if (targetPiece == '.') return null;
                if (char.IsUpper(targetPiece) == isWhite) return null; // Can't capture own piece

                string? pawn = null;
                bool capturerSafe = !ChessUtilities.IsSquareAttackedBy(board, pieceRow, pieceCol, !isWhite);

                // Check what this enemy piece is defending
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char defendedPiece = board.GetPiece(r, c);
                        if (defendedPiece == '.') continue;
                        if (char.IsUpper(defendedPiece) == isWhite) continue; // Must be enemy piece

                        // Check if target piece defended this square before it was captured
                        if (ChessUtilities.CanAttackSquare(originalBoard, pieceRow, pieceCol, targetPiece, r, c))
                        {
                            // Only a tactic if we can actually go on to win the piece: something
                            // other than the capturer attacks it, or the capturer does and can't
                            // be recaptured. Otherwise it's just a trade.
                            bool canWinIt = false;
                            foreach (var attacker in ChessUtilities.FindAttackers(board, r, c, isWhite))
                            {
                                if (attacker.row != pieceRow || attacker.col != pieceCol || capturerSafe)
                                {
                                    canWinIt = true;
                                    break;
                                }
                            }
                            if (!canWinIt) continue;

                            // Check if the defended piece would be hanging after removal
                            // Count defenders after removing this piece
                            int defenderCount = 0;
                            for (int dr = 0; dr < 8; dr++)
                            {
                                for (int dc = 0; dc < 8; dc++)
                                {
                                    if (dr == pieceRow && dc == pieceCol) continue; // Skip piece being removed

                                    char defender = board.GetPiece(dr, dc);
                                    if (defender == '.') continue;
                                    if (char.IsUpper(defender) == isWhite) continue; // Must be enemy

                                    if (ChessUtilities.CanAttackSquare(board, dr, dc, defender, r, c))
                                        defenderCount++;
                                }
                            }

                            // Still defended: a removal of the defender only if the line takes it at once
                            // and comes out ahead, the recaptures done — the other defender is the one
                            // that takes back on the first square and leaves its post (...Bxf3 Bxf3
                            // Bxd4; Qxc8 Rxc8 Rxd7+). A defender that simply takes back is a trade.
                            if (defenderCount > 0 && fen != null && plies is { Length: >= 3 } &&
                                plies[2].Length >= 4 && plies[2].Substring(2, 2) == ChessUtilities.GetSquareName(r, c) &&
                                StandsThereBeforePly(originalBoard, plies, 2, r, c, defendedPiece) && // and is taken there
                                ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(defendedPiece)) >= 3 &&
                                FollowUpWins(plies, fen))
                            {
                                return $"removes defender of {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(defendedPiece))}";
                            }

                            // A pawn too, when the line takes it at once and keeps it: …Bxf3 gxf3 Nxe5.
                            if (PieceHelper.GetPieceType(defendedPiece) == PieceType.Pawn && fen != null && plies is { Length: >= 3 } &&
                                ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(targetPiece)) >= 3 &&
                                plies[1].Length >= 4 && plies[1].Substring(2, 2) == plies[0].Substring(2, 2) &&
                                plies[2].Length >= 4 && plies[2].Substring(2, 2) == ChessUtilities.GetSquareName(r, c) &&
                                FollowUpWins(plies, fen) &&
                                // the first exchange was even: next to a rook won, the pawn isn't the point
                                LineMaterialOutcome.NetAfter(plies[0], fen, new List<string> { string.Join(' ', plies) }, 2) is <= 0 &&
                                LineMaterialOutcome.LineNet(plies[0], fen, new List<string> { string.Join(' ', plies) }) is > 0)
                                pawn ??= $"removes defender of pawn on {ChessUtilities.GetSquareName(r, c)}";

                            if (defenderCount == 0) // Would be undefended
                            {
                                PieceType defendedType = PieceHelper.GetPieceType(defendedPiece);
                                // …and the line must actually win it. The opponent moves next and can
                                // simply move the piece away: 1.Qxa1 took the queen guarding Rb2,
                                // and …Re2 ended the "removal of the defender" (found in live testing).
                                if (ChessUtilities.GetPieceValue(defendedType) >= 3 && LineTakesOn(originalBoard, plies, r, c, defendedPiece))
                                {
                                    return $"removes defender of {ChessUtilities.GetPieceName(defendedType)}";
                                }
                            }
                        }
                    }
                }

                return pawn;
            }
            catch
            {
                return null;
            }
        }

        // The capture after the reply wins material of its own, its recaptures done: ...Bxf3
        // Bxf3 Bxd4 (+3). Bxc4 b3 Bxb5 Nxb5 is a pawn up from the first capture, nothing more.
        private static bool FollowUpWins(string[] plies, string fen)
        {
            var line = new List<string> { string.Join(' ', plies) };
            return LineMaterialOutcome.NetOnceSettled(plies[0], fen, line) is int settled &&
                   LineMaterialOutcome.NetAfter(plies[0], fen, line, 2) is int afterReply &&
                   settled - afterReply > 0;
        }

        /// <summary>
        /// Whether <paramref name="piece"/> still stands on (row, col) when ply
        /// <paramref name="ply"/> of the line is played (it hasn't moved away and back).
        /// </summary>
        private static bool StandsThereBeforePly(ChessBoard before, string[] plies, int ply, int row, int col, char piece)
        {
            var board = new ChessBoard(before.GetArray());
            string castling = "-", ep = "-";
            for (int i = 0; i < ply; i++)
            {
                if (plies[i].Length < 4) return false;
                ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                if (board.GetPiece(row, col) != piece) return false;
            }
            return true;
        }

        /// <summary>
        /// Whether one of our next two moves in the line (plies 2 and 4) captures
        /// <paramref name="piece"/>, still standing on (row, col) when it does.
        /// </summary>
        private static bool LineTakesOn(ChessBoard before, string[]? plies, int row, int col, char piece)
        {
            if (plies == null) return false;
            string square = ChessUtilities.GetSquareName(row, col);
            var board = new ChessBoard(before.GetArray());
            string castling = "-", ep = "-";
            for (int i = 0; i < plies.Length && i <= 4; i++)
            {
                if (plies[i].Length < 4) return false;
                if (i % 2 == 0 && i > 0 && plies[i].Substring(2, 2) == square && board.GetPiece(row, col) == piece)
                    return true;
                ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
            }
            return false;
        }

        /// <summary>
        /// The reply moves the piece behind away (row, col) and our next move takes the blocker,
        /// still on its square: …Ba6 Qe1 Nxc4.
        /// </summary>
        private static bool DrivesOffAndTakesBlocker(ChessBoard before, string[]? plies, int behindRow, int behindCol,
            int blockerRow, int blockerCol, char blocker)
        {
            if (plies is not { Length: >= 3 } || plies[1].Length < 4 || plies[2].Length < 4) return false;
            return plies[1].Substring(0, 2) == ChessUtilities.GetSquareName(behindRow, behindCol) &&
                   plies[2].Substring(2, 2) == ChessUtilities.GetSquareName(blockerRow, blockerCol) &&
                   StandsThereBeforePly(before, plies, 2, blockerRow, blockerCol, blocker);
        }

        // Detect trapped piece: an enemy piece with no safe squares
        // NOTE: This check is only meaningful if our move is what CAUSED the trap
        // We should only look at pieces that are:
        // 1. Directly attacked by our moved piece, OR
        // 2. Very close to our moved piece (within 2 squares)
        private static (string Text, int Row, int Col)? DetectTrappedPiece(ChessBoard board, int pieceRow, int pieceCol, bool isWhite,
            ChessBoard originalBoard, string[]? plies)
        {
            try
            {
                // Only check pieces near our moved piece (within 2-3 squares)
                // This prevents false positives where we report trapping a piece on the other side of the board
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char targetPiece = board.GetPiece(r, c);
                        if (targetPiece == '.') continue;
                        if (char.IsUpper(targetPiece) == isWhite) continue; // Must be enemy

                        PieceType targetType = PieceHelper.GetPieceType(targetPiece);

                        // Check high-value pieces (not pawns). A king with no squares is in check, not
                        // "trapped" (Qh5+ read "traps king").
                        if (targetType == PieceType.King || ChessUtilities.GetPieceValue(targetType) < 3) continue;

                        // CRITICAL FIX: Only check pieces that are close to our moved piece
                        // Calculate Manhattan distance (sum of row and column differences)
                        int distance = Math.Abs(r - pieceRow) + Math.Abs(c - pieceCol);

                        // Only check pieces within 3 squares (Manhattan distance)
                        // This ensures we only report trapping if our move is likely involved
                        if (distance > 3) continue;

                        // Count safe AND profitable escape squares for this piece
                        int safeSquares = 0;
                        int targetPieceValue = ChessUtilities.GetPieceValue(targetType);

                        // Check all possible moves for the potentially trapped piece
                        for (int dr = -7; dr <= 7; dr++)
                        {
                            for (int dc = -7; dc <= 7; dc++)
                            {
                                if (dr == 0 && dc == 0) continue;

                                int newR = r + dr;
                                int newC = c + dc;

                                if (newR < 0 || newR >= 8 || newC < 0 || newC >= 8) continue;

                                // Check if piece can move to this square
                                if (ChessUtilities.CanAttackSquare(board, r, c, targetPiece, newR, newC))
                                {
                                    char destPiece = board.GetPiece(newR, newC);

                                    // Can't move to square with friendly piece (same color as trapped piece)
                                    if (destPiece != '.' && char.IsUpper(destPiece) == char.IsUpper(targetPiece))
                                        continue;

                                    // Check if square would be safe (not attacked by our pieces) with the
                                    // piece moved there: squares behind it on the attacker's line are hit
                                    // once it steps off (Qf6-e7 against Bg5).
                                    bool isSquareSafe;
                                    using (var moved = BoardPool.Rent(board))
                                    {
                                        moved.Board.SetPiece(r, c, '.');
                                        moved.Board.SetPiece(newR, newC, targetPiece);
                                        isSquareSafe = !ChessUtilities.IsSquareAttackedBy(moved.Board, newR, newC, isWhite);
                                    }

                                    if (isSquareSafe)
                                    {
                                        // Square is safe - piece can escape for free
                                        safeSquares++;
                                    }
                                    else
                                    {
                                        // Square is attacked - check if it's a favorable/equal trade
                                        // Example: Bishop can capture pawn on b6, but bishop (3) for pawn (1) is a losing trade
                                        if (destPiece != '.')
                                        {
                                            int capturedValue = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(destPiece));
                                            // Only count as escape if the trade is favorable or equal
                                            // (capturing piece worth >= our piece value)
                                            if (capturedValue >= targetPieceValue)
                                            {
                                                safeSquares++;
                                            }
                                        }
                                        // An empty square the attackers can only take at a loss is
                                        // still a way out: …Nc5, hit by the queen but defended by Be7.
                                        else if (ChessUtilities.IsSafeEscapeSquare(board, r, c, newR, newC, targetPiece, !isWhite))
                                        {
                                            safeSquares++;
                                        }
                                    }
                                }
                            }
                        }

                        // CRITICAL: A piece is only "trapped" if:
                        // 1. It has no safe escape squares, AND
                        // 2. It's actually under attack (threatened)
                        // A well-defended piece with no mobility is NOT trapped
                        if (safeSquares == 0 && targetType != PieceType.Pawn)
                        {
                            // Check if the piece is actually under attack
                            bool isUnderAttack = ChessUtilities.IsSquareDefended(board, r, c, isWhite);

                            if (isUnderAttack)
                            {
                                // Now check if it's adequately defended
                                // If defenders >= attackers, it's not really trapped
                                int defenders = CountDefenders(board, r, c, !isWhite);
                                int attackers = CountDefenders(board, r, c, isWhite);

                                // Only report as trapped if:
                                // - Under attack AND
                                // - Either undefended OR attackers outnumber defenders
                                // A cheaper attacker wins it however well it's defended: a queen hit by
                                // a bishop. And the line must win it, wherever it goes (Bg5 Qxg5 Qxg5).
                                bool cheaperAttacker = ChessUtilities.FindAttackers(board, r, c, isWhite).Any(a =>
                                    ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(board.GetPiece(a.row, a.col))) < targetPieceValue);
                                if ((defenders == 0 || attackers > defenders || cheaperAttacker) && LineWinsPiece(originalBoard, plies, r, c, targetPiece))
                                {
                                    return ($"traps {ChessUtilities.GetPieceName(targetType)}", r, c);
                                }
                            }
                        }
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
        /// The move at ply <paramref name="at"/> traps a piece (not a pawn): it's attacked, has no way out
        /// that doesn't lose it, wasn't in that state before the move, and one of our next two moves takes
        /// it, wherever it goes, coming out ahead: …Bd4 Qxa1+ Bxa1, c4 Bxc4 bxc4. Not a check: the piece
        /// falls because the check comes first. Won names the gain, Square is where the piece stood when trapped.
        /// </summary>
        private static (string Piece, string Won, string Square)? TrapAt(string fen, string[]? plies, int at)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                var before = BoardAfter(fen, plies, at);
                var board = BoardAfter(fen, plies, at + 1);
                bool white = char.IsUpper(board.GetPiece('8' - plies[at][3], plies[at][2] - 'a'));
                if (ChessUtilities.IsKingInCheck(board, !white) || ChessUtilities.IsKingInCheck(before, white)) return null;
                for (int k = at + 2; k <= at + 4 && k < plies.Length; k += 2)
                {
                    if (plies.Take(k + 1).Any(m => m.Length < 4)) return null;
                    // Where the piece we take stood right after the move.
                    string square = plies[k].Substring(2, 2);
                    var pre = BoardAfter(fen, plies, k);
                    char piece = pre.GetPiece('8' - square[1], square[0] - 'a');
                    if (piece == '.') continue;
                    for (int i = k - 1; i > at; i -= 2)
                        if (plies[i].Substring(2, 2) == square) square = plies[i].Substring(0, 2);
                    int r = '8' - square[1], c = square[0] - 'a';
                    PieceType type = PieceHelper.GetPieceType(piece);
                    if (board.GetPiece(r, c) != piece || ChessUtilities.GetPieceValue(type) < 3 || type == PieceType.King) continue;
                    if (!IsTrapped(board, r, c, white) || (before.GetPiece(r, c) == piece && IsTrapped(before, r, c, white))) continue;
                    PieceType ours = PieceHelper.GetPieceType(pre.GetPiece('8' - plies[k][1], plies[k][0] - 'a'));
                    if (GainAt(fen, plies, k, at, type, ours) is string gain) return (ChessUtilities.GetPieceName(type), gain, square);
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.TrapAt"); return null; }
        }

        /// <summary>
        /// The enemy piece on (row, col) would be lost where it stands (a cheaper attacker, or more attackers
        /// than defenders) and every move it has loses it too, or takes less than it's worth.
        /// </summary>
        private static bool IsTrapped(ChessBoard board, int row, int col, bool byWhite)
        {
            char piece = board.GetPiece(row, col);
            int value = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(piece));
            var attackers = ChessUtilities.FindAttackers(board, row, col, byWhite).ToList();
            if (attackers.Count == 0) return false;
            int defenders = CountDefenders(board, row, col, !byWhite);
            if (defenders > 0 && attackers.Count <= defenders && !attackers.Any(a =>
                    ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(board.GetPiece(a.row, a.col))) < value)) return false;
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                {
                    if ((r, c) == (row, col) || !ChessUtilities.CanAttackSquare(board, row, col, piece, r, c)) continue;
                    char there = board.GetPiece(r, c);
                    if (there != '.' && char.IsUpper(there) != byWhite) continue;
                    if (there != '.' && ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(there)) >= value) return false;
                    if (ChessUtilities.IsSafeEscapeSquare(board, row, col, r, c, piece, !byWhite)) return false;
                }
            return true;
        }

        /// <summary>
        /// One of our next two moves in the line (plies 2 and 4) captures <paramref name="piece"/>,
        /// followed from (row, col) through the opponent's moves: …Qxg5 Bxg5 takes the queen where
        /// it went.
        /// </summary>
        private static bool LineWinsPiece(ChessBoard before, string[]? plies, int row, int col, char piece)
        {
            if (plies == null || plies.Length < 3) return false;
            var board = new ChessBoard(before.GetArray());
            string castling = "-", ep = "-";
            string square = ChessUtilities.GetSquareName(row, col);
            for (int i = 0; i < plies.Length && i <= 4; i++)
            {
                if (plies[i].Length < 4) return false;
                if (i % 2 == 0 && i > 0 && plies[i].Substring(2, 2) == square &&
                    board.GetPiece('8' - square[1], square[0] - 'a') == piece)
                    return true;
                ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                if (i == 0 && board.GetPiece(row, col) != piece) return false; // our move took it: no trap
                if (i % 2 == 1 && plies[i].Substring(0, 2) == square) square = plies[i].Substring(2, 2);
            }
            return false;
        }

        // Detect hanging piece: winning an undefended valuable piece
        // NOTE: This method is called AFTER the move is made on tempBoard, so we check the destination square
        private static string? DetectHangingPiece(List<(int row, int col, PieceType type)> attackedPieces,
            ChessBoard board, bool isWhite, PieceType attackerType, int attackerRow, int attackerCol,
            ChessBoard originalBoard, string[]? plies)
        {
            try
            {
                int attackerValue = ChessUtilities.GetPieceValue(attackerType);

                foreach (var target in attackedPieces)
                {
                    int targetValue = ChessUtilities.GetPieceValue(target.type);

                    // Only report if we're winning material (target worth more or equal and undefended)
                    if (targetValue >= attackerValue || targetValue >= 3)
                    {
                        // Check if target is defended
                        bool isDefended = ChessUtilities.IsSquareDefended(board, target.row, target.col, !isWhite);

                        if (!isDefended && target.type != PieceType.King)
                        {
                            // CRITICAL: Check if our attacking piece can be recaptured at its NEW position
                            // This prevents false positives like "wins undefended knight" when we can be recaptured
                            bool weCanBeRecaptured = ChessUtilities.IsSquareDefended(board, attackerRow, attackerCol, !isWhite);

                            // ADDITIONAL CHECK: Can the target piece escape to a safe square?
                            // Example: Knight attacked by pawn, but knight has safe squares to retreat to
                            char targetPiece = board.GetPiece(target.row, target.col);
                            int safeEscapeSquares = CountSafeSquaresForPiece(board, target.row, target.col, targetPiece, !isWhite);

                            // Also check if the attack can be blocked (for sliding piece attacks)
                            bool canBlock = ChessUtilities.CanBlockSlidingAttack(board, target.row, target.col, !isWhite);

                            // Only report as "wins undefended piece" if:
                            // 1. Target has NO safe escape squares (trapped), AND
                            // 2. Attack cannot be blocked, AND
                            // 3. Either we can't be recaptured OR we're winning the trade
                            // …and the line takes it: Nb6 Bxb6 axb6 never wins the "undefended rook".
                            if (safeEscapeSquares == 0 && !canBlock && LineWinsPiece(originalBoard, plies, target.row, target.col, targetPiece))
                            {
                                if (weCanBeRecaptured)
                                {
                                    // We can be recaptured, so only report if we're winning the trade
                                    if (targetValue > attackerValue)
                                    {
                                        return $"wins undefended {ChessUtilities.GetPieceName(target.type)}";
                                    }
                                }
                                else
                                {
                                    // We can't be recaptured, so it's a free piece
                                    return $"wins undefended {ChessUtilities.GetPieceName(target.type)}";
                                }
                            }
                            // If target has escape squares or attack can be blocked, it's not really hanging
                        }
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // Detect back rank threat: rook/queen on back rank with trapped king
        private static string? DetectBackRankThreat(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);

                // Only rooks and queens can deliver back rank threats
                if (pieceType != PieceType.Rook && pieceType != PieceType.Queen)
                    return null;

                // Check if we're on the enemy's back rank
                int enemyBackRank = isWhite ? 0 : 7;
                if (pieceRow != enemyBackRank)
                    return null;

                // Find enemy king - O(1) using cached position
                var (kingRow, kingCol) = board.GetKingPosition(!isWhite);
                if (kingRow != enemyBackRank) return null; // King must be on back rank

                // Check if king is trapped (no escape squares on rank 2/7)
                int escapeRank = isWhite ? 1 : 6;
                int safeEscapes = 0;

                for (int dc = -1; dc <= 1; dc++)
                {
                    int checkCol = kingCol + dc;
                    if (checkCol < 0 || checkCol >= 8) continue;

                    char escapeSquare = board.GetPiece(escapeRank, checkCol);
                    // Empty or enemy piece, and not defended
                    if ((escapeSquare == '.' || char.IsUpper(escapeSquare) == isWhite) &&
                        !ChessUtilities.IsSquareDefended(board, escapeRank, checkCol, isWhite))
                    {
                        safeEscapes++;
                    }
                }

                if (safeEscapes != 0) return null;

                // A check is no threat: the opponent has to answer it now, and when it can't be
                // answered the engine already says "forced checkmate". …Rd1+ met by Rxd1 used to
                // read "back rank mate threat".
                if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, kingRow, kingCol))
                    return null;

                // The threat must be real: given another move, we would mate.
                var noCastling = new CastlingState(false, false, false, false);
                foreach (string uci in MoveGenerator.GetAllLegalMovesUci(board, isWhite, noCastling, null))
                {
                    using var pooled = BoardPool.Rent(board);
                    string c = "-", ep = "-";
                    ChessRulesService.ApplyUciMove(pooled.Board, uci, ref c, ref ep);
                    if (ChessUtilities.IsKingMated(pooled.Board, !isWhite))
                        return "back rank mate threat";
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        // Detect promotion threat: pawn close to queening
        private static string? DetectPromotionThreat(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                if (pieceType != PieceType.Pawn) return null;

                // Check how far from promotion
                int promotionRank = isWhite ? 0 : 7;
                int distanceToPromotion = Math.Abs(promotionRank - pieceRow);

                if (distanceToPromotion == 1)
                {
                    // Only if it can get there: the square ahead free, or a capture onto the last rank.
                    int ahead = pieceRow + (isWhite ? -1 : 1);
                    bool canPromote = board.GetPiece(ahead, pieceCol) == '.';
                    foreach (int dc in new[] { -1, 1 })
                    {
                        int c = pieceCol + dc;
                        if (c < 0 || c > 7) continue;
                        char t = board.GetPiece(ahead, c);
                        if (t != '.' && char.IsUpper(t) != isWhite && PieceHelper.GetPieceType(t) != PieceType.King)
                            canPromote = true;
                    }
                    return canPromote ? "threatens promotion" : null;
                }
                else if (distanceToPromotion == 2)
                {
                    // Check if path is clear AND pawn is actually passed (no enemy pawns on same/adjacent files ahead)
                    int direction = isWhite ? -1 : 1;
                    int nextRow = pieceRow + direction;

                    if (board.GetPiece(nextRow, pieceCol) == '.' &&
                        PositionalEvaluation.DetectPassedPawn(board, pieceRow, pieceCol, isWhite) != null)
                    {
                        return "advances passed pawn";
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // TEMPO ATTACK - Piece moves to a better square while attacking an equal/higher value piece
        // This creates "tempo" because the opponent must respond to the threat
        // Example: Nc4 attacks Bb6 - knight centralizes AND threatens the bishop
        /// <summary>
        /// Returns "attacks pawn on X" when the moved piece newly attacks an undefended enemy pawn.
        /// Only fires when the attack did not exist before the move and the pawn has no defender.
        /// </summary>
        private static string? DetectNewUndefendedPawnAttack(ChessBoard before, ChessBoard after,
            int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char target = after.GetPiece(r, c);
                    if (target == '.') continue;
                    if (char.IsUpper(target) == isWhite) continue;
                    if (PieceHelper.GetPieceType(target) != PieceType.Pawn) continue;
                    if (!ChessUtilities.CanAttackSquare(after, pieceRow, pieceCol, piece, r, c)) continue;

                    bool wasAttackedBefore = ChessUtilities.IsSquareAttackedBy(before, r, c, isWhite);
                    if (wasAttackedBefore) continue;

                    bool isDefended = ChessUtilities.IsSquareAttackedBy(after, r, c, !isWhite);
                    if (isDefended) continue;

                    return $"attacks pawn on {ChessUtilities.GetSquareName(r, c)}";
                }
            }
            return null;
        }

        private static string? DetectTempoAttack(ChessBoard originalBoard, ChessBoard newBoard,
            int srcRow, int srcCol, int destRow, int destCol, char piece, PieceType pieceType, bool isWhite)
        {
            try
            {
                int ourPieceValue = ChessUtilities.GetPieceValue(pieceType);

                // Find the highest value enemy piece we're now attacking (that we weren't attacking before)
                (int row, int col, PieceType type, int value) bestTarget = (-1, -1, PieceType.Pawn, 0);

                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char targetPiece = newBoard.GetPiece(r, c);
                        if (targetPiece == '.' || char.IsWhiteSpace(targetPiece)) continue;
                        bool targetIsWhite = char.IsUpper(targetPiece);
                        if (targetIsWhite == isWhite) continue; // Skip own pieces

                        PieceType targetType = PieceHelper.GetPieceType(targetPiece);
                        int targetValue = ChessUtilities.GetPieceValue(targetType);

                        // Skip pawns - attacking a pawn is rarely exciting enough to report
                        if (targetType == PieceType.Pawn) continue;

                        // Skip kings - check is already reported separately
                        if (targetType == PieceType.King) continue;

                        // Only consider attacks on pieces of EQUAL or GREATER value
                        // Knight (3) attacking bishop (3) = yes
                        // Knight (3) attacking rook (5) = yes
                        // Knight (3) attacking pawn (1) = no (already skipped)
                        if (targetValue < ourPieceValue) continue;

                        // Check if we're now attacking this piece
                        if (!ChessUtilities.CanAttackSquare(newBoard, destRow, destCol, piece, r, c))
                            continue;

                        // Check if we were ALREADY attacking it before the move (from original position)
                        // If so, this isn't a NEW threat
                        if (ChessUtilities.CanAttackSquare(originalBoard, srcRow, srcCol, piece, r, c))
                            continue;

                        // Track the highest value target
                        if (targetValue > bestTarget.value)
                        {
                            bestTarget = (r, c, targetType, targetValue);
                        }
                    }
                }

                // If we found a valid target, check if our piece improved its position
                if (bestTarget.value > 0)
                {
                    bool positionImproved = false;

                    // Check 1: Did we centralize? (moved closer to center)
                    int oldCenterDist = Math.Abs(srcRow - 3) + Math.Abs(srcCol - 3); // Distance from d4/d5
                    int newCenterDist = Math.Abs(destRow - 3) + Math.Abs(destCol - 3);
                    if (newCenterDist < oldCenterDist)
                        positionImproved = true;

                    // Check 2: Did we move to a strong central square? (c3-f3 to c6-f6)
                    if (destCol >= 2 && destCol <= 5 && destRow >= 2 && destRow <= 5)
                        positionImproved = true;

                    // Check 3: Did we develop from back rank?
                    if ((srcRow == 0 || srcRow == 7) && (pieceType == PieceType.Knight || pieceType == PieceType.Bishop))
                        positionImproved = true;

                    // Check 4: Rook to open file or 7th rank
                    if (pieceType == PieceType.Rook)
                    {
                        // Check if moving to 7th rank (2nd rank for black, row index 1; 7th rank for white, row index 6)
                        int seventhRank = isWhite ? 1 : 6;
                        if (destRow == seventhRank)
                            positionImproved = true;
                    }

                    // Check 5: Knight/Bishop to outpost or good square
                    if (pieceType == PieceType.Knight || pieceType == PieceType.Bishop)
                    {
                        // Always consider it an improvement if we're attacking something valuable
                        // from a reasonable square (not the back rank)
                        if (destRow != 0 && destRow != 7)
                            positionImproved = true;
                    }

                    if (positionImproved)
                    {
                        string targetName = ChessUtilities.GetPieceName(bestTarget.type);
                        return $"attacks {targetName}";
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // DOUBLE ATTACK - Attack two or more pieces simultaneously (general case, not just forks)
        private static string? DetectDoubleAttack(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                var attackedPieces = new List<(int row, int col, PieceType type)>();

                // Find all pieces this piece attacks
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char targetPiece = board.GetPiece(r, c);
                        if (targetPiece == '.' || char.IsWhiteSpace(targetPiece)) continue;
                        bool targetIsWhite = char.IsUpper(targetPiece);
                        if (targetIsWhite == isWhite) continue; // Skip own pieces

                        if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c))
                        {
                            attackedPieces.Add((r, c, PieceHelper.GetPieceType(targetPiece)));
                        }
                    }
                }

                // Check for double attack (2+ pieces attacked) with different threats.
                // Not a double attack if the opponent can just take the attacking piece.
                if (attackedPieces.Count >= 2 &&
                    !ChessUtilities.CanForkerBeSafelyCaptured(board, pieceRow, pieceCol, isWhite))
                {
                    // Check if one threat is checkmate and another is material
                    bool hasCheckThreat = attackedPieces.Any(p => p.type == PieceType.King);
                    // Exclude king itself from material threat — king value (100) would otherwise
                    // always satisfy >= 3, producing false positives on any check+pawn fork
                    bool hasMaterialThreat = attackedPieces.Any(p => p.type != PieceType.King && ChessUtilities.GetPieceValue(p.type) >= 3);

                    if (hasCheckThreat && hasMaterialThreat)
                    {
                        // Material piece must be genuinely at risk (undefended or worth more than attacker)
                        // — otherwise the king can escape to a square that defends it
                        int attackerVal = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(piece));
                        bool materialAtRisk = attackedPieces.Any(p =>
                            p.type != PieceType.King &&
                            ChessUtilities.GetPieceValue(p.type) >= 3 &&
                            (!ChessUtilities.IsSquareDefended(board, p.row, p.col, !isWhite) ||
                             ChessUtilities.GetPieceValue(p.type) > attackerVal));
                        if (materialAtRisk)
                            return "double attack: check and wins material";
                    }

                    // Two valuable pieces attacked — mirror the at-risk filter from DetectForks:
                    // both must be undefended or worth more than the forking piece, otherwise
                    // the opponent can defuse the fork (e.g. queen trade removes both threats)
                    if (attackedPieces.Count(p => ChessUtilities.GetPieceValue(p.type) >= 3) >= 2)
                    {
                        int forkingValue = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(piece));
                        int atRiskCount = attackedPieces.Count(p =>
                            ChessUtilities.GetPieceValue(p.type) >= 3 &&
                            (!ChessUtilities.IsSquareDefended(board, p.row, p.col, !isWhite) ||
                             ChessUtilities.GetPieceValue(p.type) > forkingValue));
                        if (atRiskCount >= 2)
                            return "double attack on multiple pieces";
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // DECOY SACRIFICE - Intentionally sacrifice a piece to lure an opponent's piece
        // to a vulnerable square, setting up a decisive blow (fork, pin, checkmate)
        // Definition: "Forces the opponent's piece to move to a 'poisoned' square, making it
        // a target for greater material gain or a winning attack"
        // NOTE: This is a complex tactic that requires looking ahead in the PV line.
        // Current implementation is conservative to avoid false positives.
        //
        // Judged from the engine line, not a static guess: the old version imagined an enemy
        // piece capturing ours and called it "traps piece" whenever the capturer then had no
        // safe squares and our square was defended — but that is just a recapture. A queen
        // offering a queen trade (Qe1 against Qh4, Bock–Mackenzie 1874) read as a decoy.
        // Now: the bait must be taken in the line (reply captures on its square), and the next
        // move must punish the piece that took it — check the king that took it (…Qxd4+ Kxd4
        // Bg7+).
        //
        // In a forced mate the engine's line often shows the bait declined (11...Qxd4+ 12.Kd2,
        // Thompson–Mackenzie 1868) because taking it only mates sooner. There the offer itself
        // counts: <paramref name="forcedMate"/> lets a piece the king can legally take, where
        // taking it walks into a check (12.Kxd4 Bg7+, as played), be called a decoy.
        internal static string? DetectDecoy(string fen, string[]? plies, int pieceRow, int pieceCol, bool isWhite,
            bool forcedMate = false)
        {
            try
            {
                if (plies == null || plies.Length < 2 || plies[0].Length < 4) return null;
                string baitSquare = $"{(char)('a' + pieceCol)}{8 - pieceRow}";

                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-";
                string ep = parts.Length > 3 ? parts[3] : "-";

                // It must give something away: a trade (Rxf8+ Kxf8, Qxd7+ Kxd7) is not a decoy.
                int taken = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(board.GetPiece(pieceRow, pieceCol)));
                ChessRulesService.ApplyUciMove(board, plies[0], ref castling, ref ep);
                PieceType baitType = PieceHelper.GetPieceType(board.GetPiece(pieceRow, pieceCol));
                int bait = ChessUtilities.GetPieceValue(baitType);
                if (taken == 0 && baitType == PieceType.Pawn && plies[0][0] != plies[0][2]) taken = 1; // en passant
                if (bait <= taken) return null;

                bool baitTaken = plies[1].Length >= 4 && plies[1].Substring(2, 2) == baitSquare;
                if (baitTaken)
                {
                    if (plies.Length < 3 || plies[2].Length < 4) return null;
                    ChessRulesService.ApplyUciMove(board, plies[1], ref castling, ref ep);
                    char capturer = board.GetPiece(pieceRow, pieceCol);
                    if (capturer == '.' || char.IsUpper(capturer) == isWhite) return null;

                    // The king was drawn onto the bait square and is checked straight away.
                    // (Other decoys — a piece lured onto a fork or pin square — aren't recognised;
                    // better silent than the old trade-as-trap claims.)
                    if (PieceHelper.GetPieceType(capturer) != PieceType.King) return null;
                    ChessRulesService.ApplyUciMove(board, plies[2], ref castling, ref ep);
                    return ChessUtilities.IsKingInCheck(board, !isWhite) ? "decoy sacrifice" : null;
                }

                if (!forcedMate) return null;

                // Declined in the line: could the king take it, and would that walk into check?
                var noCastling = new CastlingState(false, false, false, false);
                string? kingTakes = MoveGenerator.GetAllLegalMovesUci(board, !isWhite, noCastling, null)
                    .FirstOrDefault(m => m.Substring(2, 2) == baitSquare &&
                        PieceHelper.GetPieceType(board.GetPiece('8' - m[1], m[0] - 'a')) == PieceType.King);
                if (kingTakes == null) return null;
                ChessRulesService.ApplyUciMove(board, kingTakes, ref castling, ref ep);

                foreach (string reply in MoveGenerator.GetAllLegalMovesUci(board, isWhite, noCastling, null))
                {
                    using var pooled = BoardPool.Rent(board);
                    string c2 = "-", ep2 = "-";
                    ChessRulesService.ApplyUciMove(pooled.Board, reply, ref c2, ref ep2);
                    if (ChessUtilities.IsKingInCheck(pooled.Board, !isWhite)) return "decoy sacrifice";
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// In a mating line: their king takes our piece at ply <paramref name="at"/> + 1 and our next move
        /// checks it on that square. Returns the square.
        /// </summary>
        private static string? KingDrawnAt(string fen, string[]? plies, int at)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                string square = plies[at].Substring(2, 2);
                if (plies[at + 1].Substring(2, 2) != square || plies[at + 2].Substring(2, 2) == square) return null;
                var taken = BoardAfter(fen, plies, at + 2);
                char king = taken.GetPiece('8' - square[1], square[0] - 'a');
                if (PieceHelper.GetPieceType(king) != PieceType.King) return null;
                return ChessUtilities.IsKingInCheck(BoardAfter(fen, plies, at + 3), char.IsUpper(king)) ? square : null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.KingDrawnAt"); return null; }
        }

        /// <summary>
        /// A decoy that needn't be a sacrifice (Lichess's "attraction"): a king, queen or rook takes our
        /// piece, the next move attacks it on that square, and the line comes out ahead by it: a king
        /// drawn into a fork (…Rxc2 Kxc2 Ne3+ … Nxd1), a queen or rook taken where it landed (…Qxg5 Qxg5
        /// Nf3+ … Nxg5). "decoys queen to g5".
        /// </summary>
        private static string? DetectLure(string fen, string[]? plies, bool isWhite)
        {
            try
            {
                if (plies == null || plies.Length < 5 || plies.Take(5).Any(m => m.Length < 4)) return null;
                string square = plies[0].Substring(2, 2);
                if (plies[1].Substring(2, 2) != square) return null;
                int row = '8' - square[1], col = square[0] - 'a';

                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                ChessRulesService.ApplyUciMove(board, plies[0], ref castling, ref ep);
                ChessRulesService.ApplyUciMove(board, plies[1], ref castling, ref ep);
                PieceType lured = PieceHelper.GetPieceType(board.GetPiece(row, col));
                if (lured is not (PieceType.King or PieceType.Queen or PieceType.Rook)) return null;
                if (plies[2].Substring(2, 2) == square) return null; // just taking back

                // The next move attacks it there…
                ChessRulesService.ApplyUciMove(board, plies[2], ref castling, ref ep);
                int ar = '8' - plies[2][3], ac = plies[2][2] - 'a';
                if (!ChessUtilities.CanAttackSquare(board, ar, ac, board.GetPiece(ar, ac), row, col)) return null;
                if (lured == PieceType.King)
                {
                    // …as a fork: the same piece then takes another one it hit with the check. After an
                    // even trade a plain check gives nothing away (Rxf8+ Kxf8 Rf1+ Qf7 Rxf7+ wins the
                    // piece that blocked); a sacrifice is judged by DetectDecoy.
                    int vr = '8' - plies[4][3], vc = plies[4][2] - 'a';
                    char victim = board.GetPiece(vr, vc);
                    if (plies[4].Substring(0, 2) != plies[2].Substring(2, 2) || victim == '.' || char.IsUpper(victim) == isWhite ||
                        ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(victim)) < 3 ||
                        // …or a skewer, the piece standing behind the king: Qxf6+ Kxf6 Bh4+ Ke5 Bxe7.
                        (!ChessUtilities.CanAttackSquare(board, ar, ac, board.GetPiece(ar, ac), vr, vc) && SkewerAt(fen, plies, 2) == null)) return null;
                }
                // …and a queen or rook is then taken on that square.
                else if (plies[4].Substring(2, 2) != square) return null;

                // The line must gain by it, a recapture on the last square counted.
                var line = new List<string> { string.Join(' ', plies) };
                int through = plies.Length > 5 && plies[5].Length >= 4 && plies[5].Substring(2, 2) == plies[4].Substring(2, 2) ? 6 : 5;
                if (LineMaterialOutcome.NetAfter(plies[0], fen, line, through) is not int net || net <= 0 ||
                    LineMaterialOutcome.NetAfter(plies[0], fen, line, 2) is not int afterBait || net <= afterBait) return null;
                return $"decoys {ChessUtilities.GetPieceName(lured)} to {square}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DetectLure"); return null; }
        }

        /// <summary>
        /// The move deflects an enemy piece and the line wins what it guarded: Rd7+ Kxd7 Qxc5 "deflects
        /// king from defending queen", Rxe2 Kxe2 d1=Q "deflects king from guarding d1".
        /// </summary>
        internal static string? DetectDeflection(string fen, string[]? plies)
            => DeflectionAt(fen, plies, 0)?.Text;

        /// <summary>
        /// The deflection played at ply <paramref name="at"/> of the line: the move forces an enemy piece
        /// off its post (a check it must answer, or bait it takes) and our next move takes what that piece
        /// was guarding, promotes on a square it guarded, or mates there. Judged from the line: the piece
        /// guarded the square before its reply and no longer does after it. Won is what that gains, null
        /// for a promotion or a mate.
        /// </summary>
        private static (string Text, string? Won)? DeflectionAt(string fen, string[]? plies, int at, bool mates = false)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                string move = plies[at], reply = plies[at + 1], next = plies[at + 2];
                var board = BoardAfter(fen, plies, at + 1);
                var after = BoardAfter(fen, plies, at + 2);
                int fromRow = '8' - reply[1], fromCol = reply[0] - 'a', toRow = '8' - reply[3], toCol = reply[2] - 'a';
                int tRow = '8' - next[3], tCol = next[2] - 'a';
                char deflected = board.GetPiece(fromRow, fromCol);
                if (deflected == '.') return null;
                bool moverWhite = !char.IsUpper(deflected);
                bool check = ChessUtilities.IsKingInCheck(board, !moverWhite);
                bool bait = reply.Substring(2, 2) == move.Substring(2, 2);
                if (!check && !bait) return null;
                if (next.Substring(2, 2) == reply.Substring(2, 2)) return null; // just taking it, or taking back

                if (!ChessUtilities.CanAttackSquare(board, fromRow, fromCol, deflected, tRow, tCol) ||
                    ChessUtilities.CanAttackSquare(after, toRow, toCol, after.GetPiece(toRow, toCol), tRow, tCol)) return null;
                char target = board.GetPiece(tRow, tCol);
                if (after.GetPiece(tRow, tCol) != target || (target != '.' && char.IsUpper(target) == moverWhite)) return null;

                PieceType type = PieceHelper.GetPieceType(deflected);
                string name = ChessUtilities.GetPieceName(type), square = next.Substring(2, 2);
                string guarding = target == '.' || PieceHelper.GetPieceType(target) == PieceType.Pawn
                    ? $"deflects {name} from guarding {square}"
                    : $"deflects {name} from defending {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(target))}";
                if (mates)
                {
                    // Every mate in the line gives up some square; only the one the mating move lands on counts,
                    // or a piece taken on the way. A king just stepping aside isn't worth the words.
                    if (type == PieceType.King && !bait && (target == '.' || PieceHelper.GetPieceType(target) == PieceType.Pawn)) return null;
                    return target != '.' || plies.Length == at + 3 ? (guarding, null) : null;
                }
                if (next.Length > 4)
                    return LineMaterialOutcome.NetOnceSettled(plies[0], fen, new List<string> { string.Join(' ', plies) }) is > 0
                        ? ($"deflects {name} from guarding {square}", null) : null;
                if (target == '.') return null;
                // A pawn won through a recapture is an ordinary trade or pawn break (c5 dxc5 fxe5);
                // for a pawn the guard must be driven off by a check (Ne5+ Ke7 Nxg6+).
                if (PieceHelper.GetPieceType(target) == PieceType.Pawn && !check) return null;
                string victim = ChessUtilities.GetPieceName(PieceHelper.GetPieceType(target));
                if (at == 0)
                {
                    if (!FollowUpWins(plies, fen)) return null;
                    // …and pays for itself: Qxe5 dxe5 Bxc5 deflects the pawn, for a queen.
                    if (LineMaterialOutcome.NetOnceSettled(plies[0], fen, new List<string> { string.Join(' ', plies) }) is not >= 0)
                        return null;
                    return ($"deflects {name} from defending {victim}", victim);
                }
                return GainAt(fen, plies, at + 2, at, PieceHelper.GetPieceType(target),
                    PieceHelper.GetPieceType(after.GetPiece('8' - next[1], next[0] - 'a'))) is string gain
                    ? ($"deflects {name} from defending {victim}", gain)
                    : null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DeflectionAt"); return null; }
        }

        // X-RAY ATTACK - An indirect attack or defense where a long-range piece exerts influence
        // THROUGH an intervening piece, like "Superman vision"
        // Key: The intervening piece could move, revealing the attack on the piece behind
        // IMPORTANT: Only report if we would actually WIN the piece behind (not just attack it)
        private static bool XRayExistedBefore(ChessBoard originalBoard, int srcRow, int srcCol,
            int firstRow, int firstCol, int secondRow, int secondCol)
        {
            int dR = Math.Sign(firstRow - srcRow);
            int dF = Math.Sign(firstCol - srcCol);
            if (dR == 0 && dF == 0) return false;
            // Must be on the same rank, file, or diagonal
            if (dR != 0 && dF != 0 && Math.Abs(firstRow - srcRow) != Math.Abs(firstCol - srcCol)) return false;
            // secondPiece must continue in the same direction beyond firstPiece
            if (Math.Sign(secondRow - firstRow) != dR || Math.Sign(secondCol - firstCol) != dF) return false;
            // Scan from src toward firstPiece — path must be unobstructed
            for (int step = 1; step < 8; step++)
            {
                int r = srcRow + dR * step;
                int c = srcCol + dF * step;
                if (r < 0 || r >= 8 || c < 0 || c >= 8) return false;
                if (r == firstRow && c == firstCol) return true;
                char p = originalBoard.GetPiece(r, c);
                if (p != '.' && !char.IsWhiteSpace(p)) return false;
            }
            return false;
        }

        private static string? DetectXRayAttack(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite,
            ChessBoard? originalBoard = null, int srcRow = -1, int srcCol = -1, string[]? plies = null)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                int attackerValue = ChessUtilities.GetPieceValue(pieceType);

                // Only sliding pieces can create x-ray attacks
                if (pieceType != PieceType.Bishop && pieceType != PieceType.Rook && pieceType != PieceType.Queen)
                    return null;

                // Check all directions this piece can move
                var directions = ChessUtilities.GetDirectionsForPiece(pieceType);

                foreach (var (dR, dF) in directions)
                {
                    int firstPieceRow = -1, firstPieceCol = -1;
                    int secondPieceRow = -1, secondPieceCol = -1;
                    char firstPiece = '.', secondPiece = '.';

                    // Scan along the line
                    for (int step = 1; step < 8; step++)
                    {
                        int r = pieceRow + dR * step;
                        int c = pieceCol + dF * step;
                        if (r < 0 || r >= 8 || c < 0 || c >= 8) break;

                        char targetPiece = board.GetPiece(r, c);
                        if (targetPiece != '.' && !char.IsWhiteSpace(targetPiece))
                        {
                            if (firstPieceRow == -1)
                            {
                                firstPieceRow = r;
                                firstPieceCol = c;
                                firstPiece = targetPiece;
                            }
                            else
                            {
                                secondPieceRow = r;
                                secondPieceCol = c;
                                secondPiece = targetPiece;
                                break;
                            }
                        }
                    }

                    // CRITICAL: X-ray attack is very specific
                    // Pattern 1: Our piece → Enemy piece → Enemy piece (x-ray attack)
                    // Pattern 2: Our piece → Our piece → Enemy piece (x-ray defense)
                    // The key is that the FIRST piece could move, revealing the attack/defense
                    if (secondPieceRow != -1 && firstPieceRow != -1)
                    {
                        bool firstIsWhite = char.IsUpper(firstPiece);
                        bool secondIsWhite = char.IsUpper(secondPiece);

                        // Pattern 1: X-ray ATTACK through enemy piece
                        // Both pieces are enemy, and if first piece moves, second is attacked
                        if (firstIsWhite != isWhite && secondIsWhite != isWhite)
                        {
                            PieceType firstType = PieceHelper.GetPieceType(firstPiece);
                            PieceType secondType = PieceHelper.GetPieceType(secondPiece);

                            int firstValue = ChessUtilities.GetPieceValue(firstType);
                            int secondValue = ChessUtilities.GetPieceValue(secondType);

                            // A pawn blocking a FILE can never clear it: its pushes stay on the file,
                            // and if another of our pieces captures it, that piece just takes over the
                            // block. 22...Qc5 (Mackenzie–Bird) "x-rayed" Rc1 through Pc4 because Na5
                            // attacks c4 — but Nxc4 leaves the knight on c4, still in the way. On a
                            // diagonal or rank the pawn's push does leave the line (…Ba6 vs Pc4/Qe2).
                            if (firstType == PieceType.Pawn && dF == 0)
                                continue;

                            // Nothing x-rayed through a piece that just takes the x-raying one (Bg5
                            // against Bf6 and Kd8: Bxg5), unless taking would lose material.
                            if (ChessUtilities.CanAttackSquare(board, firstPieceRow, firstPieceCol, firstPiece, pieceRow, pieceCol) &&
                                (!ChessUtilities.IsSquareAttackedBy(board, pieceRow, pieceCol, isWhite) || firstValue <= attackerValue))
                                continue;

                            // Skip if this x-ray already existed before the move
                            if (originalBoard != null && srcRow >= 0 &&
                                XRayExistedBefore(originalBoard, srcRow, srcCol, firstPieceRow, firstPieceCol, secondPieceRow, secondPieceCol))
                                continue;

                            // X-ray attack only meaningful if:
                            // 1. Second piece is the KING (absolute - illegal to leave in check)
                            // 2. OR we would WIN the second piece if first piece moved
                            // The blocking piece must be attacked by something OTHER than the
                            // x-raying piece. Checking "attacked by my color" is circular: the
                            // piece that just moved always attacks the first piece on its own line
                            // of sight. Without another attacker the blocker can sit there forever
                            // and the x-ray never materializes — e.g. 3...Qa5 in the Scandinavian
                            // (a2 pawn shielding a1), or 4...Bxb4 in the Evans Gambit (d2 pawn
                            // shielding e1), both of which used to be reported as x-rays.
                            bool firstPieceAttacked = false;
                            foreach (var attacker in ChessUtilities.FindAttackers(board, firstPieceRow, firstPieceCol, isWhite))
                            {
                                if (attacker.row != pieceRow || attacker.col != pieceCol)
                                {
                                    firstPieceAttacked = true;
                                    break;
                                }
                            }

                            if (secondType == PieceType.King)
                            {
                                if (firstPieceAttacked)
                                {
                                    return "x-ray attack on king";
                                }
                            }
                            else if (secondValue >= 5)
                            {
                                if (firstPieceAttacked && firstValue <= secondValue)
                                {
                                    // Create a temp board to see if we'd win the second piece (using pooling)
                                    using var pooledXray = BoardPool.Rent(board);
                                    ChessBoard tempBoard = pooledXray.Board;
                                    tempBoard.SetPiece(firstPieceRow, firstPieceCol, '.'); // Remove blocking piece

                                    // Check if the second piece would be defended after blocking piece moves
                                    bool secondPieceDefended = ChessUtilities.IsSquareDefended(tempBoard, secondPieceRow, secondPieceCol, !isWhite);

                                    // …and the line must cash it in: take the piece behind, still standing
                                    // there, or drive it off and take the blocker (…Ba6 Qe1 Nxc4). The board
                                    // alone over-promises: Qxh6 Qd3+ Ka2 never takes anything.
                                    if (originalBoard == null ||
                                        (!LineTakesOn(originalBoard, plies, secondPieceRow, secondPieceCol, secondPiece) &&
                                         !DrivesOffAndTakesBlocker(originalBoard, plies, secondPieceRow, secondPieceCol, firstPieceRow, firstPieceCol, firstPiece)))
                                        continue;

                                    // Only report x-ray if we'd actually win the piece
                                    // Either: piece is undefended, OR we trade up (our value < their value)
                                    if (!secondPieceDefended)
                                    {
                                        return $"x-ray attack on {ChessUtilities.GetPieceName(secondType)}";
                                    }
                                    else if (secondValue > attackerValue)
                                    {
                                        // We'd trade up (e.g., our rook for their queen)
                                        return $"x-ray attack on {ChessUtilities.GetPieceName(secondType)}";
                                    }
                                    // If defended by piece of equal or lesser value, NOT a real x-ray threat
                                }
                            }
                        }

                        // Pattern 2: X-ray DEFENSE through own piece
                        // First piece is ours, second is enemy - we defend through our own piece
                        // This is VERY rare and usually only notable if defending against mate threat
                        // For now, we'll skip this pattern to avoid false positives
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
        /// X-ray support: the move at ply <paramref name="at"/> goes to a square, their queen, rook or bishop
        /// takes there, and ours takes back along the same line, through where that piece stood:
        /// Rxb1+ Rxb1 Rxb1. "x-ray support through rook". Only when it wins something, or mates.
        /// </summary>
        private static string? XRayAt(string fen, string[]? plies, int at, bool mates = false)
        {
            try
            {
                if (plies == null || plies.Length < at + 3 || plies.Take(at + 3).Any(m => m.Length < 4)) return null;
                string square = plies[at].Substring(2, 2), reply = plies[at + 1], back = plies[at + 2];
                if (reply.Substring(2, 2) != square || back.Substring(2, 2) != square) return null;
                if (!IsSquareOnLineBetween('8' - back[1], back[0] - 'a', '8' - square[1], square[0] - 'a', '8' - reply[1], reply[0] - 'a')) return null;
                var before = BoardAfter(fen, plies, at + 1);
                PieceType through = PieceHelper.GetPieceType(before.GetPiece('8' - reply[1], reply[0] - 'a'));
                PieceType ours = PieceHelper.GetPieceType(before.GetPiece('8' - back[1], back[0] - 'a'));
                // A pawn that takes back leaves a diagonal open: worth saying only in a mate (Bxc6+ bxc6 Qxc6#).
                if (through is PieceType.King || (through is PieceType.Pawn && !mates) || ours is not (PieceType.Queen or PieceType.Rook or PieceType.Bishop)) return null;
                if (!mates && GainAt(fen, plies, at + 2, at, through, ours) == null) return null;
                return $"x-ray support through {ChessUtilities.GetPieceName(through)}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.XRayAt"); return null; }
        }

        /// <summary>
        /// The move gets out of the way of our queen, rook or bishop, which next goes through the square it
        /// left, or to it: "clears h-file for queen", "clears e4 for queen". Only when that next move mates,
        /// starts a tactic, or wins material, and it needed the way open.
        /// </summary>
        private static string? ClearanceInLine(string fen, string[]? plies, bool mates = false)
        {
            try
            {
                if (plies == null || plies.Length < 3 || plies.Take(3).Any(m => m.Length < 4) || plies[0].Length != 4) return null;
                string left = plies[0].Substring(0, 2), next = plies[2];
                string from = next.Substring(0, 2), to = next.Substring(2, 2);
                if (from == plies[0].Substring(2, 2) || to == plies[0].Substring(2, 2) || to == plies[1].Substring(2, 2)) return null;
                int lr = '8' - left[1], lc = left[0] - 'a', fr = '8' - from[1], fc = from[0] - 'a', tr = '8' - to[1], tc = to[0] - 'a';
                bool landsThere = to == left;
                if (!landsThere && !IsSquareOnLineBetween(fr, fc, tr, tc, lr, lc)) return null;

                var start = ChessBoard.FromFEN(fen);
                bool white = fen.Split(' ').ElementAtOrDefault(1) == "w";
                PieceType slider = PieceHelper.GetPieceType(start.GetPiece(fr, fc));
                if (slider is not (PieceType.Queen or PieceType.Rook or PieceType.Bishop)) return null;
                if (PieceHelper.GetPieceType(start.GetPiece(lr, lc)) == PieceType.King) return null; // castling, king walks
                // A capture that gains by itself isn't made to clear anything.
                var line = new List<string> { string.Join(' ', plies) };
                if (LineMaterialOutcome.NetAfter(plies[0], fen, line, 2) is > 0) return null;

                var after = BoardAfter(fen, plies, 3);
                bool mate = mates && plies.Length == 3 && ChessUtilities.IsKingInCheck(after, !white);
                bool wins = BoardAfter(fen, plies, 2).GetPiece(tr, tc) is var target && target != '.' &&
                            ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(target)) >= 3 &&
                            GainAt(fen, plies, 2, 0, PieceHelper.GetPieceType(target), slider) != null;
                if (!mate && !wins && TacticAt(fen, plies, 2) == null) return null;

                string way = landsThere ? left
                    : fr == tr ? $"rank {8 - fr}"
                    : fc == tc ? $"{(char)('a' + fc)}-file"
                    : $"{(tr < fr == tc > fc ? (fr < tr ? to : from) : (fc < tc ? from : to))}-{(tr < fr == tc > fc ? (fr < tr ? from : to) : (fc < tc ? to : from))} diagonal";
                return $"clears {way} for {ChessUtilities.GetPieceName(slider)}";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.ClearanceInLine"); return null; }
        }

        /// <summary>
        /// Our move lands between a piece of theirs and the queen, rook or bishop that guards it, and the
        /// next move takes that piece: Re4 Nd4 Rxh4 "cuts queen off from bishop".
        /// </summary>
        private static string? CutsDefence(string fen, string[]? plies)
        {
            try
            {
                if (plies == null || plies.Length < 3 || plies.Take(3).Any(m => m.Length < 4)) return null;
                bool white = fen.Split(' ').ElementAtOrDefault(1) == "w";
                int mr = '8' - plies[0][3], mc = plies[0][2] - 'a', tr = '8' - plies[2][3], tc = plies[2][2] - 'a';
                if (plies[2].Substring(2, 2) == plies[1].Substring(2, 2) || plies[1].Substring(2, 2) == plies[0].Substring(2, 2)) return null;
                var before = ChessBoard.FromFEN(fen);
                var board = BoardAfter(fen, plies, 1);
                char target = before.GetPiece(tr, tc);
                if (target == '.' || char.IsUpper(target) == white || board.GetPiece(tr, tc) != target) return null;
                PieceType won = PieceHelper.GetPieceType(target);
                if (ChessUtilities.GetPieceValue(won) < 3) return null;
                foreach (var d in ChessUtilities.FindAttackers(before, tr, tc, !white))
                {
                    PieceType defender = PieceHelper.GetPieceType(before.GetPiece(d.row, d.col));
                    if (defender is not (PieceType.Queen or PieceType.Rook or PieceType.Bishop) ||
                        !IsSquareOnLineBetween(d.row, d.col, tr, tc, mr, mc) ||
                        ChessUtilities.IsSquareDefended(board, tr, tc, !white)) continue;
                    PieceType ours = PieceHelper.GetPieceType(BoardAfter(fen, plies, 2).GetPiece('8' - plies[2][1], plies[2][0] - 'a'));
                    return GainAt(fen, plies, 2, 0, won, ours) != null
                        ? $"cuts {ChessUtilities.GetPieceName(defender)} off from {ChessUtilities.GetPieceName(won)}" : null;
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.CutsDefence"); return null; }
        }

        /// <summary>
        /// Interference, as Lichess has it: the reply moves a piece onto the line between a long-range
        /// defender and the square it guarded, and our next move takes on that square, winning
        /// material by it: "forces interference (king blocks rook's defence)": Rh5+ Ke6 Rxh6+.
        /// </summary>
        private static string? InterferenceInLine(string fen, string? pv)
        {
            try
            {
                string[]? plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 3 || plies.Take(3).Any(m => m.Length < 4)) return null;
                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                ChessRulesService.ApplyUciMove(board, plies[0], ref castling, ref ep);
                // The reply must be forced into the way: a check it answers, or our piece it takes.
                // A free developing move that happens to block (…Be7, dxe5) interferes with nothing.
                if (!ChessUtilities.IsKingInCheck(board, !moverWhite) && plies[1].Substring(2, 2) != plies[0].Substring(2, 2)) return null;

                int sr = '8' - plies[2][3], sc = plies[2][2] - 'a';       // where we take
                int br = '8' - plies[1][3], bc = plies[1][2] - 'a';       // where their piece went
                if (plies[2].Substring(2, 2) == plies[1].Substring(2, 2)) return null; // taking the piece itself
                char target = board.GetPiece(sr, sc);
                if (target == '.' || char.IsUpper(target) == moverWhite) return null;

                // A long-range defender of that square, before the reply, whose line the reply blocks.
                (int r, int c, char p)? cut = null;
                foreach (var d in ChessUtilities.FindAttackers(board, sr, sc, !moverWhite))
                {
                    char dp = board.GetPiece(d.row, d.col);
                    if (PieceHelper.GetPieceType(dp) is PieceType.Queen or PieceType.Rook or PieceType.Bishop &&
                        IsSquareOnLineBetween(d.row, d.col, sr, sc, br, bc))
                    { cut = (d.row, d.col, dp); break; }
                }
                if (cut is not { } defender) return null;

                ChessRulesService.ApplyUciMove(board, plies[1], ref castling, ref ep);
                char blocker = board.GetPiece(br, bc);
                if (blocker == '.' || char.IsUpper(blocker) == moverWhite) return null;
                if (board.GetPiece(defender.r, defender.c) != defender.p) return null; // the defender itself moved
                if (!FollowUpWins(plies, fen)) return null;
                return $"forces interference ({ChessUtilities.GetPieceName(PieceHelper.GetPieceType(blocker))} blocks " +
                       $"{ChessUtilities.GetPieceName(PieceHelper.GetPieceType(defender.p))}'s defence)";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.InterferenceInLine"); return null; }
        }

        /// <summary>
        /// The mover promotes on one of its next moves in the line and the new piece isn't taken at
        /// once (f8=Q Bxf8 is no promotion): "h-pawn promotes in 3" for the pawn this move pushed
        /// (plies 2-10), "lets e-pawn promote" when this forcing move — a check or a capture — makes
        /// way for it on the very next move (Rxg7 Kxg7 e1=Q). A king stepping aside while a pawn
        /// promotes later anyway causes nothing.
        /// </summary>
        private static string? PromotionInLine(string fen, string? pv)
        {
            try
            {
                string[]? plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null || plies.Length < 3 || plies[0].Length < 4) return null;
                var board = ChessBoard.FromFEN(fen);
                string[] parts = fen.Split(' ');
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                bool pushedPawn = PieceHelper.GetPieceType(board.GetPiece('8' - plies[0][1], plies[0][0] - 'a')) == PieceType.Pawn;
                string pawnSquare = plies[0].Substring(2, 2); // where the pushed pawn stands
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                bool forcing = board.GetPiece('8' - plies[0][3], plies[0][2] - 'a') != '.';
                for (int i = 0; i < plies.Length && i <= 10; i++)
                {
                    if (plies[i].Length < 4) return null;
                    // A race both sides win, or the opponent wins, isn't worth announcing that far ahead.
                    if (i % 2 == 1 && plies[i].Length == 5 && i > 5) return null;
                    if (i % 2 == 0 && i > 0)
                    {
                        bool ours = pushedPawn && plies[i].Substring(0, 2) == pawnSquare;
                        if (plies[i].Length == 5 &&
                            PieceHelper.GetPieceType(board.GetPiece('8' - plies[i][1], plies[i][0] - 'a')) == PieceType.Pawn)
                        {
                            bool taken = i + 1 < plies.Length && plies[i + 1].Length >= 4 && plies[i + 1].Substring(2, 2) == plies[i].Substring(2, 2);
                            if (taken) return null;
                            if (ours)
                                return i <= 6 || PromotionStands(fen, plies, i) ? $"{plies[i][0]}-pawn promotes in {i / 2 + 1}" : null;
                            return i == 2 && forcing ? $"lets {plies[i][0]}-pawn promote" : null;
                        }
                        if (ours) pawnSquare = plies[i].Substring(2, 2);
                    }
                    ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                    if (i == 0 && ChessUtilities.IsKingInCheck(board, !moverWhite)) forcing = true;
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.PromotionInLine"); return null; }
        }

        /// <summary>
        /// The promotion at ply <paramref name="at"/> decides something: the opponent hasn't promoted by the
        /// next ply, and the line is ahead once the new piece stands there.
        /// </summary>
        private static bool PromotionStands(string fen, string[] plies, int at)
            => !plies.Take(at + 2).Where((m, i) => i % 2 == 1 && m.Length == 5).Any() &&
               LineMaterialOutcome.NetAfter(plies[0], fen, new List<string> { string.Join(' ', plies) }, Math.Min(plies.Length, at + 2)) is > 0;

        /// <summary>
        /// "then h-pawn promotes (h8=Q)" when the line promotes a pawn on one of our next three moves,
        /// whatever this move does: Kxf5 Kc2 h7 b3 h8=Q; or on the fourth, when the line has kept pushing
        /// it. Further off, the moves between are the engine's guess. Within two moves, "then promotion wins rook (h8=Q)" when the
        /// new piece is taken by a piece that is taken in turn: Rf8+ Kb7 h8=Q Rxh8 Rxh8.
        /// </summary>
        private static string? LaterPromotion(string fen, string? pv)
        {
            try
            {
                string[]? plies = pv?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (plies == null) return null;
                for (int i = 2; i < plies.Length && i <= 8; i += 2)
                {
                    if (plies.Take(i + 1).Any(m => m.Length < 4)) return null;
                    if (plies[i].Length != 5) continue;
                    string square = plies[i].Substring(2, 2), san = LineMaterialOutcome.SanAt(pv!, fen, i);
                    string shown = san != "" ? $" ({san})" : "";
                    bool taken = i + 1 < plies.Length && plies[i + 1].Length >= 4 && plies[i + 1].Substring(2, 2) == square;
                    if (!taken)
                    {
                        // Back along the pawn's own moves: the squares it came from.
                        string from = plies[i].Substring(0, 2);
                        int pushes = 0;
                        for (int k = i - 2; k > 0; k -= 2)
                            if (plies[k].Substring(2, 2) == from) { from = plies[k].Substring(0, 2); pushes++; }
                        if (i > 6 && pushes < 2) return null;
                        return PromotionStands(fen, plies, i) ? $"then {plies[i][0]}-pawn promotes{shown}" : null;
                    }
                    if (i > 4 || i + 2 >= plies.Length || plies[i + 2].Length < 4 || plies[i + 2].Substring(2, 2) != square) return null;
                    PieceType taker = PieceHelper.GetPieceType(BoardAfter(fen, plies, i + 1).GetPiece('8' - plies[i + 1][1], plies[i + 1][0] - 'a'));
                    PieceType ours = PieceHelper.GetPieceType(BoardAfter(fen, plies, i + 2).GetPiece('8' - plies[i + 2][1], plies[i + 2][0] - 'a'));
                    return ChessUtilities.GetPieceValue(taker) >= 3 && GainAt(fen, plies, i + 2, i, taker, ours) is string gain
                        ? $"then promotion wins {gain}{shown}" : null;
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.LaterPromotion"); return null; }
        }

        /// <summary>
        /// "g-pawn promotes with mate" when the mating move is a promotion, "f-pawn promotes" when one
        /// comes earlier in the mating line and the new piece isn't taken at once.
        /// </summary>
        private static string? PromotionInMate(string fen, string[]? plies)
        {
            if (plies == null) return null;
            for (int i = 0; i < plies.Length; i += 2)
            {
                if (plies[i].Length != 5) continue;
                if (i + 1 < plies.Length)
                {
                    if (plies[i + 1].Length >= 4 && plies[i + 1].Substring(2, 2) == plies[i].Substring(2, 2)) continue;
                    return $"{plies[i][0]}-pawn promotes";
                }
                bool white = fen.Split(' ').ElementAtOrDefault(1) == "w";
                var board = BoardAfter(fen, plies, i + 1);
                return ChessUtilities.IsKingInCheck(board, !white) ? $"{plies[i][0]}-pawn promotes with mate" : null;
            }
            return null;
        }

        /// "double check" when the move checks with two pieces, "discovered check" when the check
        /// comes only from a piece behind the one that moved; otherwise null.
        /// </summary>
        private static string? RevealedCheck(string fen, string move) => RevealedCheckAt(fen, new[] { move }, 0);

        /// <summary>The same for the move at ply <paramref name="at"/> of the line. Castling reveals nothing.</summary>
        private static string? RevealedCheckAt(string fen, string[] plies, int at)
        {
            try
            {
                string move = plies[at];
                var before = BoardAfter(fen, plies, at);
                char piece = before.GetPiece('8' - move[1], move[0] - 'a'), onto = before.GetPiece('8' - move[3], move[2] - 'a');
                bool white = char.IsUpper(piece);
                if (PieceHelper.GetPieceType(piece) == PieceType.King &&
                    (Math.Abs(move[0] - move[2]) > 1 || (onto != '.' && char.IsUpper(onto) == white))) return null;
                var board = BoardAfter(fen, plies, at + 1);
                var (kingR, kingC) = board.GetKingPosition(!white);
                if (kingR < 0) return null;
                var checkers = ChessUtilities.FindAttackers(board, kingR, kingC, white).ToList();
                if (checkers.Count >= 2) return "double check";
                int toRow = '8' - move[3], toCol = move[2] - 'a';
                return checkers.Count == 1 && (checkers[0].row != toRow || checkers[0].col != toCol) ? "discovered check" : null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.RevealedCheckAt"); return null; }
        }

        /// <summary>
        /// The named mate the line ends in, played through to the mover's <paramref name="mateIn"/>-th
        /// move: "smothered mate", a knight mating a king boxed in by its own pieces (…Nf2#, Qg8+ Rxg8
        /// Nf7#), or "back-rank mate", a rook or queen mating along the king's home rank while its own
        /// pieces block the way out (Qxd8+ Rxd8 Rxd8#).
        /// </summary>
        private static string? EndsInMatePattern(string fen, string[]? plies, int mateIn, bool moverWhite)
        {
            try
            {
                int last = 2 * mateIn - 2; // the mover's last move
                if (plies == null || mateIn < 1 || plies.Length <= last) return null;
                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                for (int i = 0; i <= last; i++)
                {
                    if (plies[i].Length < 4) return null;
                    ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                }
                int row = '8' - plies[last][3], col = plies[last][2] - 'a';
                char mater = board.GetPiece(row, col);
                if (DetectSmotheredMate(board, row, col, mater, moverWhite) != null) return "smothered mate";
                if (IsBackRankMate(board, row, col, mater, moverWhite)) return "back-rank mate";
                return NamedMate(board, row, col, mater, moverWhite);
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.EndsInMatePattern"); return null; }
        }

        /// <summary>
        /// The other mates Lichess's tagger names, in its order and by its rules (cook.py):
        /// Anastasia's, hook, Arabian, Boden's or double-bishop, dovetail. (row, col) is where the
        /// mating piece <paramref name="mater"/> landed; the board is the final, mated position.
        /// </summary>
        private static string? NamedMate(ChessBoard board, int row, int col, char mater, bool moverWhite)
        {
            var (kr, kc) = board.GetKingPosition(!moverWhite);
            if (kr < 0) return null;
            PieceType type = PieceHelper.GetPieceType(mater);
            static int Dist(int r1, int c1, int r2, int c2) => Math.Max(Math.Abs(r1 - r2), Math.Abs(c1 - c2));
            bool Ours(char p) => p != '.' && char.IsUpper(p) == moverWhite;
            bool Theirs(char p) => p != '.' && char.IsUpper(p) != moverWhite;
            List<(int row, int col)> OurAttackers(int r, int c) =>
                ChessUtilities.FindAttackers(board, r, c, moverWhite).Select(a => (a.row, a.col)).ToList();

            // Anastasia's: king on an edge file (not a corner rank), mated along that file by a rook or
            // queen, its own piece beside it, our knight three files in (Kh7, g7, Ne7).
            if ((kc == 0 || kc == 7) && kr != 0 && kr != 7 && col == kc && type is PieceType.Queen or PieceType.Rook)
            {
                int dir = kc == 0 ? 1 : -1;
                char knight = board.GetPiece(kr, kc + 3 * dir);
                if (Theirs(board.GetPiece(kr, kc + dir)) && Ours(knight) && PieceHelper.GetPieceType(knight) == PieceType.Knight)
                    return "Anastasia's mate";
            }

            // Hook: a rook mates next to the king, guarded by a knight that stands next to the king
            // and is itself guarded by a pawn.
            if (type == PieceType.Rook && Dist(row, col, kr, kc) == 1)
                foreach (var (dr, dc) in OurAttackers(row, col))
                    if (PieceHelper.GetPieceType(board.GetPiece(dr, dc)) == PieceType.Knight && Dist(dr, dc, kr, kc) == 1 &&
                        OurAttackers(dr, dc).Any(a => PieceHelper.GetPieceType(board.GetPiece(a.row, a.col)) == PieceType.Pawn))
                        return "hook mate";

            // Arabian: king in a corner, a rook mating beside it, guarded by a knight two squares
            // diagonally from the king.
            if ((kc == 0 || kc == 7) && (kr == 0 || kr == 7) && type == PieceType.Rook && Dist(row, col, kr, kc) == 1 &&
                OurAttackers(row, col).Any(a => PieceHelper.GetPieceType(board.GetPiece(a.row, a.col)) == PieceType.Knight &&
                                                Math.Abs(a.row - kr) == 2 && Math.Abs(a.col - kc) == 2))
                return "Arabian mate";

            // Boden's or double-bishop: only bishops cover the king and its squares. Boden's when two
            // bishops come from opposite sides of the king's file (criss-cross), otherwise double-bishop.
            // (Squares listed a1, b1, … h8, as Lichess lists them.)
            var bishops = new List<(int row, int col)>();
            for (int r = 7; r >= 0; r--)
                for (int c = 0; c < 8; c++)
                    if (Ours(board.GetPiece(r, c)) && PieceHelper.GetPieceType(board.GetPiece(r, c)) == PieceType.Bishop)
                        bishops.Add((r, c));
            if (bishops.Count >= 2)
            {
                bool onlyBishops = true;
                for (int r = kr - 1; r <= kr + 1 && onlyBishops; r++)
                    for (int c = kc - 1; c <= kc + 1; c++)
                        if (r is >= 0 and < 8 && c is >= 0 and < 8 &&
                            OurAttackers(r, c).Any(a => PieceHelper.GetPieceType(board.GetPiece(a.row, a.col)) != PieceType.Bishop))
                        { onlyBishops = false; break; }
                if (onlyBishops)
                    return (bishops[0].col < kc) == (bishops[1].col > kc) ? "Boden's mate" : "double-bishop mate";
            }

            // Dovetail: a queen mates from a square diagonally beside a king off the edge; every other
            // square around the king is either covered by the queen alone and empty, or uncovered.
            if (kc is > 0 and < 7 && kr is > 0 and < 7 && type == PieceType.Queen &&
                row != kr && col != kc && Dist(row, col, kr, kc) == 1)
            {
                bool alone = true;
                for (int r = kr - 1; r <= kr + 1 && alone; r++)
                    for (int c = kc - 1; c <= kc + 1 && alone; c++)
                    {
                        if ((r == kr && c == kc) || (r == row && c == col)) continue;
                        var attackers = OurAttackers(r, c);
                        alone = attackers.Count == 0 || (attackers.Count == 1 && attackers[0] == (row, col) && board.GetPiece(r, c) == '.');
                    }
                if (alone) return "dovetail mate";
            }
            return DescribedMate(board, row, col, type, moverWhite, kr, kc);
        }

        /// <summary>
        /// Mates Lichess names but only describes (lila's puzzle themes); rules written from those
        /// descriptions and checked against its tags.
        /// </summary>
        private static string? DescribedMate(ChessBoard board, int row, int col, PieceType type, bool moverWhite, int kr, int kc)
        {
            static int Dist(int r1, int c1, int r2, int c2) => Math.Max(Math.Abs(r1 - r2), Math.Abs(c1 - c2));
            bool Theirs(char p) => p != '.' && char.IsUpper(p) != moverWhite;
            PieceType At(int r, int c) => PieceHelper.GetPieceType(board.GetPiece(r, c));
            List<(int row, int col)> OurAttackers(int r, int c) =>
                ChessUtilities.FindAttackers(board, r, c, moverWhite).Select(a => (a.row, a.col)).ToList();
            var around = new List<(int r, int c)>();
            for (int r = kr - 1; r <= kr + 1; r++)
                for (int c = kc - 1; c <= kc + 1; c++)
                    if (r is >= 0 and < 8 && c is >= 0 and < 8 && !(r == kr && c == kc) && !(r == row && c == col))
                        around.Add((r, c));
            bool edge = kr == 0 || kr == 7 || kc == 0 || kc == 7;
            bool orthogonal = row == kr || col == kc;
            bool CoversEmpty(PieceType t) => around.Any(s => board.GetPiece(s.r, s.c) == '.' &&
                OurAttackers(s.r, s.c).Any(a => (a.row, a.col) != (row, col) && At(a.row, a.col) == t));

            bool Own(int r, int c, PieceType t) => r is >= 0 and < 8 && c is >= 0 and < 8 && At(r, c) == t && !Theirs(board.GetPiece(r, c));
            // Not one of the king's own pieces there, so it's a way out unless covered.
            bool CoversFree(int pr, int pc) => around.Any(s => !Theirs(board.GetPiece(s.r, s.c)) && OurAttackers(s.r, s.c).Contains((pr, pc)));

            // Blind swine: a rook mates beside the king, guarded by the other rook right next to both.
            if (type == PieceType.Rook && Dist(row, col, kr, kc) == 1 &&
                OurAttackers(row, col).Any(a => At(a.row, a.col) == PieceType.Rook && Dist(a.row, a.col, row, col) == 1 && Dist(a.row, a.col, kr, kc) == 1))
                return "blind swine mate";
            // Triangle: a queen mates beside the king, guarded along the line by a rook that is also beside
            // it, one square apart.
            if (type == PieceType.Queen && Dist(row, col, kr, kc) == 1 &&
                OurAttackers(row, col).Any(a => At(a.row, a.col) == PieceType.Rook && Dist(a.row, a.col, kr, kc) == 1 && Dist(a.row, a.col, row, col) == 2))
                return "triangle mate";
            // Kill box: rook and queen on opposite corners of a 3x3 box with the king inside, one of them
            // mating and the other covering its ways out.
            if (type is PieceType.Rook or PieceType.Queen)
                foreach (var (dr, dc) in new[] { (2, 2), (2, -2), (-2, 2), (-2, -2) })
                    if (Own(row + dr, col + dc, type == PieceType.Rook ? PieceType.Queen : PieceType.Rook) &&
                        Dist(row + dr / 2, col + dc / 2, kr, kc) <= 1 && CoversFree(row + dr, col + dc))
                        return "kill box mate";
            // Vuković: a rook mates beside the king, a knight right behind it on the same line covers the
            // squares at its sides, a third piece guards the rook.
            if (type == PieceType.Rook && orthogonal && Dist(row, col, kr, kc) == 1 &&
                Own(2 * row - kr, 2 * col - kc, PieceType.Knight) && OurAttackers(row, col).Count > 0)
                return "Vuković mate";
            // Balestra: a bishop mates a king on the edge, the queen a knight's move from it on the
            // bishop's side covering every way out.
            if (type == PieceType.Bishop && edge)
            {
                int dr = Math.Sign(row - kr), dc = Math.Sign(col - kc);
                if (Own(kr + 2 * dr, kc - dc, PieceType.Queen) || Own(kr - dr, kc + 2 * dc, PieceType.Queen))
                    return "Balestra mate";
            }

            // Opera: a rook mates, guarded by a bishop.
            if (type == PieceType.Rook && OurAttackers(row, col).Any(a => At(a.row, a.col) == PieceType.Bishop))
                return "Opera mate";
            // Pillsbury's: a rook mates while a bishop covers an empty flight square.
            if (type == PieceType.Rook && CoversEmpty(PieceType.Bishop))
                return "Pillsbury's mate";
            // Swallow's tail: a queen beside the king along a rank or file, the king's own pieces on
            // both squares diagonally behind it.
            if (type == PieceType.Queen && orthogonal && Dist(row, col, kr, kc) == 1)
            {
                int br = kr - (row - kr), bc = kc - (col - kc); // the square straight behind the king
                (int r, int c) a1 = row == kr ? (kr - 1, bc) : (br, kc - 1);
                (int r, int c) a2 = row == kr ? (kr + 1, bc) : (br, kc + 1);
                bool On(int r, int c) => r is >= 0 and < 8 && c is >= 0 and < 8;
                if (On(a1.r, a1.c) && On(a2.r, a2.c) && Theirs(board.GetPiece(a1.r, a1.c)) && Theirs(board.GetPiece(a2.r, a2.c)))
                    return "swallow's tail mate";
            }
            // Epaulette: checked along a rank or file, the two squares beside the king across that
            // line are both occupied.
            if (type is PieceType.Queen or PieceType.Rook && orthogonal)
            {
                (int r, int c) s1 = row == kr ? (kr - 1, kc) : (kr, kc - 1);
                (int r, int c) s2 = row == kr ? (kr + 1, kc) : (kr, kc + 1);
                bool On(int r, int c) => r is >= 0 and < 8 && c is >= 0 and < 8;
                if (On(s1.r, s1.c) && On(s2.r, s2.c) && board.GetPiece(s1.r, s1.c) != '.' && board.GetPiece(s2.r, s2.c) != '.')
                    return "epaulette mate";
            }
            // A rook or queen on the file or rank next to the king, on the mating piece's side, covering two
            // of its squares there: it confines the king. A rook beside the king counts its own square.
            bool Confined(bool queenToo, Func<int, bool> mater)
            {
                for (int r = 0; r < 8; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        if ((r, c) == (row, col) || !(Own(r, c, PieceType.Rook) || (queenToo && Own(r, c, PieceType.Queen)))) continue;
                        foreach (bool file in new[] { true, false })
                        {
                            int side = file ? c - kc : r - kr;
                            if (Math.Abs(side) != 1 || !mater((file ? col - kc : row - kr) * side)) continue;
                            if (around.Count(s => (file ? s.c == c : s.r == r) &&
                                                  (OurAttackers(s.r, s.c).Contains((r, c)) || (!queenToo && s == (r, c)))) >= 2) return true;
                        }
                    }
                return false;
            }
            // Corner: a knight mates from just beyond the line that confines the king.
            if (type == PieceType.Knight && edge && Confined(true, d => d == 2))
                return "corner mate";
            // Morphy's: a bishop mates across the line where a rook confines the king.
            if (type == PieceType.Bishop && Confined(false, d => d >= 1))
                return "Morphy's mate";
            return null;
        }

        // The mate comes from a piece on the king's home rank, and every square in front of the king
        // holds one of its own pieces, none of them attacked: the king is walled in by its own army,
        // not by our pieces (Lichess's definition). Qh7+ Kf8 Qh8#, with g7 covered, is no back-rank mate.
        private static bool IsBackRankMate(ChessBoard board, int row, int col, char mater, bool moverWhite)
        {
            PieceType type = PieceHelper.GetPieceType(mater);
            if (type != PieceType.Rook && type != PieceType.Queen) return false;
            var (kingR, kingC) = board.GetKingPosition(!moverWhite);
            int homeRow = moverWhite ? 0 : 7; // the mated side's first rank
            if (kingR != homeRow || row != homeRow) return false;
            if (!ChessUtilities.CanAttackSquare(board, row, col, mater, kingR, kingC)) return false;
            int frontRow = moverWhite ? 1 : 6;
            for (int c = kingC - 1; c <= kingC + 1; c++)
            {
                if (c < 0 || c > 7) continue;
                char p = board.GetPiece(frontRow, c);
                if (p == '.' || char.IsUpper(p) == moverWhite) return false;
                if (ChessUtilities.IsSquareAttackedBy(board, frontRow, c, moverWhite)) return false;
            }
            return true;
        }

        // SMOTHERED MATE - King surrounded by own pieces, knight delivers mate
        private static string? DetectSmotheredMate(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                if (pieceType != PieceType.Knight) return null;

                // Find enemy king - O(1) using cached position
                var (kingR, kingC) = board.GetKingPosition(!isWhite);
                if (kingR >= 0)
                {
                    // Check if knight attacks king
                    if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, kingR, kingC))
                    {
                        // Check if king is smothered (all squares blocked by own pieces)
                        var safeSquares = GetKingSafeSquares(board, kingR, kingC, !isWhite);

                        if (safeSquares.Count == 0)
                        {
                            // Check if every valid (on-board) neighbor square is occupied by
                            // the king's own pieces — the literal definition of "smothered".
                            // Was a flat ">= 6" threshold: a king on the back rank (where
                            // every real smothered mate happens — that's the whole point of
                            // the pattern) has at most 5 valid on-board neighbor squares, so
                            // that threshold could never be met there and the label never
                            // appeared for the canonical case. Compare against the actual
                            // number of valid neighbor squares instead of a fixed constant.
                            int ownPiecesSurrounding = 0;
                            int validNeighbors = 0;
                            for (int dr = -1; dr <= 1; dr++)
                            {
                                for (int dc = -1; dc <= 1; dc++)
                                {
                                    if (dr == 0 && dc == 0) continue;
                                    int nr = kingR + dr, nc = kingC + dc;
                                    if (nr < 0 || nr >= 8 || nc < 0 || nc >= 8) continue;
                                    validNeighbors++;

                                    char p = board.GetPiece(nr, nc);
                                    if (p != '.' && !char.IsWhiteSpace(p))
                                    {
                                        bool pIsWhite = char.IsUpper(p);
                                        if (pIsWhite == !isWhite) // King's own pieces
                                            ownPiecesSurrounding++;
                                    }
                                }
                            }

                            // Every escape square blocked by own material — and it must be mate:
                            // Nf7+ that the queen simply takes (…Qxf7) smothers nothing.
                            if (ownPiecesSurrounding == validNeighbors && ChessUtilities.IsKingMated(board, !isWhite))
                            {
                                return "smothered mate";
                            }
                        }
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
        /// Perpetual check, read from this move's own line: every one of our moves in it gives
        /// check, and a position comes round again. (The old version looked for "+" in the first
        /// line's moves — the lines are in UCI, which has no "+", so it never fired; and it read
        /// the top line whatever move was being explained.)
        /// </summary>
        private static string? DetectPerpetualCheck(string fen, string[]? plies)
        {
            try
            {
                if (plies == null || plies.Length < 5) return null;
                string[] parts = fen.Split(' ');
                bool moverWhite = parts.Length > 1 && parts[1] == "w";
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-";
                string ep = parts.Length > 3 ? parts[3] : "-";

                var seen = new HashSet<string>();
                int checks = 0;
                for (int i = 0; i < plies.Length && i < 16; i++)
                {
                    ChessRulesService.ApplyUciMove(board, plies[i], ref castling, ref ep);
                    if (i % 2 == 0)
                    {
                        if (!ChessUtilities.IsKingInCheck(board, !moverWhite)) return null;
                        checks++;
                    }
                    // Same side to move after each ply pair, so positions after our moves compare.
                    if (i % 2 == 0 && !seen.Add(board.ToFEN()))
                        return checks >= 3 ? "perpetual check" : null;
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        // EN PASSANT TACTICS - REMOVED
        // Requires full move history tracking to detect properly
        // Cannot reliably detect from UCI notation alone (false positives on normal diagonal captures)

        // WEAK BACK RANK - REMOVED
        // Too many false positives (triggers on move 1, opening positions)
        // Needs more sophisticated checking (actual back rank threats, rook placement, etc.)

        // LPDO (Loose Pieces Drop Off) - REMOVED
        // Redundant with existing "Hanging Piece" detection
        // Was causing false positives (e.g., "wins undefended pawn" when pawn is defended)

        // EXCHANGE SACRIFICE - Rook for Bishop/Knight
        /// <summary>
        /// A capture that only wins back what the mover was short: before it the mover is down by
        /// about the captured piece's value, and after it material is level (within a pawn). The
        /// position alone can't say the material went a move ago, so a gambit pawn regained later
        /// (…Bxc4 after …dxc4) counts too — it's still winning it back, not winning it.
        /// </summary>
        private static bool IsRecapture(ChessBoard board, char capturedPiece, bool moverIsWhite)
        {
            int balance = 0; // mover minus opponent, kings excluded
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                {
                    char p = board.GetPiece(r, c);
                    if (p == '.') continue;
                    PieceType t = PieceHelper.GetPieceType(p);
                    if (t == PieceType.King) continue;
                    int v = ChessUtilities.GetPieceValue(t);
                    balance += char.IsUpper(p) == moverIsWhite ? v : -v;
                }
            int captured = ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(capturedPiece));
            int after = balance + captured;
            return balance < 0 && after >= -1 && after <= 1;
        }

        /// <summary>
        /// A rook taking a bishop or knight that loses the exchange: the opponent wins more back
        /// on the square than the rook took. <paramref name="board"/> is the position BEFORE the
        /// move, with the minor piece still on the square — on the board after it, the "captured
        /// piece" would be the rook itself and every recapture read as a sacrifice.
        /// </summary>
        private static string? DetectExchangeSacrifice(ChessBoard board, int srcRow, int srcCol, int destRow, int destCol, char piece, char targetPiece, string evaluation)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                if (pieceType != PieceType.Rook) return null;

                if (targetPiece == '.' || char.IsWhiteSpace(targetPiece)) return null;

                PieceType targetType = PieceHelper.GetPieceType(targetPiece);

                // Exchange sacrifice: Rook (5) for Bishop/Knight (3)
                if (targetType != PieceType.Bishop && targetType != PieceType.Knight) return null;

                // CRITICAL FIX: Check if this is actually a sacrifice or just a recapture/trade
                // For it to be a sacrifice, we need to:
                // 1. Target must be defended (otherwise just winning free piece)
                // 2. We must be losing material overall (not a fair trade)
                bool isWhite = char.IsUpper(piece);
                bool targetIsDefended = ChessUtilities.IsSquareDefended(board, destRow, destCol, !isWhite);

                if (!targetIsDefended)
                {
                    // Not a sacrifice - just capturing a free piece
                    return null;
                }

                // SEE on the original board, with the rook lifted off its square (it would
                // otherwise also count as a second attacker of the square it just moved to).
                // If SEE is positive or neutral, it's NOT a sacrifice (we're trading or winning)
                int seeValue = MoveEvaluation.StaticExchangeEvaluation(board, destRow, destCol, piece, isWhite, srcRow, srcCol);

                // If SEE shows we win or trade evenly, this is NOT a sacrifice (a recapture the
                // opponent can't profitably answer). SEE -1 is the exchange for a pawn (...Rxe4
                // fxe4 Nxe4), the commonest exchange sacrifice: there used to be a "-1 tolerance"
                // here that only made sense while SEE was broken.
                if (seeValue >= 0)
                {
                    return null;
                }

                // This is materially losing (confirmed by SEE < 0)
                // Only report if engine evaluation is still good (positional compensation)
                double? eval = ParseEvaluation(evaluation);

                if (eval.HasValue)
                {
                    // If giving up the exchange but evaluation is still decent, it's an exchange sacrifice
                    if ((isWhite && eval.Value > -0.5) || (!isWhite && eval.Value < 0.5))
                    {
                        return "exchange sacrifice (rook for minor piece)";
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        // Helper: Get king's safe squares
        private static List<(int, int)> GetKingSafeSquares(ChessBoard board, int kingRow, int kingCol, bool isWhite)
        {
            var safeSquares = new List<(int, int)>();

            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;

                    int r = kingRow + dr;
                    int c = kingCol + dc;

                    if (r < 0 || r >= 8 || c < 0 || c >= 8) continue;

                    char piece = board.GetPiece(r, c);

                    // Skip occupied squares by own pieces
                    if (piece != '.' && !char.IsWhiteSpace(piece))
                    {
                        bool pieceIsWhite = char.IsUpper(piece);
                        if (pieceIsWhite == isWhite) continue;
                    }

                    // Check if square is attacked by enemy
                    bool isAttacked = false;
                    for (int er = 0; er < 8; er++)
                    {
                        for (int ec = 0; ec < 8; ec++)
                        {
                            char enemyPiece = board.GetPiece(er, ec);
                            if (enemyPiece == '.' || char.IsWhiteSpace(enemyPiece)) continue;

                            bool enemyIsWhite = char.IsUpper(enemyPiece);
                            if (enemyIsWhite == isWhite) continue; // Not an enemy

                            if (ChessUtilities.CanAttackSquare(board, er, ec, enemyPiece, r, c))
                            {
                                isAttacked = true;
                                break;
                            }
                        }
                        if (isAttacked) break;
                    }

                    if (!isAttacked)
                    {
                        safeSquares.Add((r, c));
                    }
                }
            }

            return safeSquares;
        }

        // Helper: Count safe squares where a piece can move to escape attack
        private static int CountSafeSquaresForPiece(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                int safeCount = 0;

                // Check all possible moves for this piece
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        if (r == pieceRow && c == pieceCol) continue;

                        // Check if piece can move to this square
                        if (ChessUtilities.CanAttackSquare(board, pieceRow, pieceCol, piece, r, c))
                        {
                            char destPiece = board.GetPiece(r, c);

                            // Can't move to square with friendly piece
                            if (destPiece != '.' && char.IsUpper(destPiece) == isWhite)
                                continue;

                            // Safe if nothing can take there without losing material (judged with
                            // the piece moved, so it doesn't cover its own escape square)
                            bool isSafe = ChessUtilities.IsSafeEscapeSquare(board, pieceRow, pieceCol, r, c, piece, isWhite);

                            if (isSafe)
                            {
                                safeCount++;
                            }
                        }
                    }
                }

                return safeCount;
            }
            catch
            {
                return 0;
            }
        }

        // Helper: Count how many pawns form a shield in front of the king
        private static int CountPawnShield(ChessBoard board, int kingRow, int kingCol, bool isWhite)
        {
            try
            {
                char friendlyPawn = isWhite ? 'P' : 'p';
                // Was inverted (kingRow + 1 for White) — row 0 is rank 8 in this board's
                // indexing (confirmed by this file's own promotionRank/pawn-direction
                // conventions, and by DetectLuft's correct kingFrontRank formula for the
                // same "rank in front of the king" concept just below in this file), so the
                // rank in front of a White king is kingRow - 1, not + 1. For a king still on
                // its home back rank (row 7) — the normal case right after castling, exactly
                // when "improves king safety" should be reportable — the old formula computed
                // row 8 (out of bounds) and this always returned 0.
                int pawnShieldRow = isWhite ? kingRow - 1 : kingRow + 1;

                if (pawnShieldRow < 0 || pawnShieldRow >= 8) return 0;

                int pawnShield = 0;

                // Check three files in front of king
                for (int fileOffset = -1; fileOffset <= 1; fileOffset++)
                {
                    int checkFile = kingCol + fileOffset;
                    if (checkFile < 0 || checkFile >= 8) continue;

                    if (board.GetPiece(pawnShieldRow, checkFile) == friendlyPawn)
                        pawnShield++;
                }

                return pawnShield;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Pawn weaknesses our capture leaves the opponent with. Judged against the position
        /// before the move: a pawn that was already isolated, or pawns already doubled, aren't
        /// "created" (most of these claims used to be). When the line's reply recaptures on the
        /// square, that recapture counts too — a pawn taking back can double the pawns
        /// (Bxc6 bxc6), and a pawn taking back can also undo an isolation.
        /// </summary>
        private static string? DetectOpponentPawnWeakness(ChessBoard before, ChessBoard afterMove, int captureRow, int captureCol,
            bool opponentIsWhite, string[]? plies)
        {
            try
            {
                char opponentPawn = opponentIsWhite ? 'P' : 'p';
                string captureSquare = ChessUtilities.GetSquareName(captureRow, captureCol);

                // The position after the line's reply, if that reply takes back on the square.
                ChessBoard after = afterMove;
                bool pawnRecaptured = false;
                if (plies is { Length: >= 2 } && plies[1].Length >= 4 && plies[1].Substring(2, 2) == captureSquare)
                {
                    int fr = '8' - plies[1][1], fc = plies[1][0] - 'a';
                    char recapturer = afterMove.GetPiece(fr, fc);
                    if (recapturer != '.' && char.IsUpper(recapturer) == opponentIsWhite)
                    {
                        after = new ChessBoard(afterMove.GetArray());
                        after.SetPiece(fr, fc, '.');
                        after.SetPiece(captureRow, captureCol, recapturer);
                        pawnRecaptured = recapturer == opponentPawn && fc != captureCol;
                    }
                }

                int Count(ChessBoard b, int file) =>
                    file < 0 || file > 7 ? 0 : Enumerable.Range(0, 8).Count(r => b.GetPiece(r, file) == opponentPawn);
                bool Isolated(ChessBoard b, int file) =>
                    Count(b, file) > 0 && Count(b, file - 1) == 0 && Count(b, file + 1) == 0;

                for (int file = captureCol - 1; file <= captureCol + 1; file++)
                {
                    if (file < 0 || file > 7) continue;
                    if (Isolated(after, file) && !Isolated(before, file))
                        return $"creates isolated {(char)('a' + file)}-pawn for opponent";
                }

                // Only the pawn that takes back can add a pawn to a file.
                if (pawnRecaptured && Count(after, captureCol) >= 2 && Count(before, captureCol) < 2)
                    return $"creates doubled {(char)('a' + captureCol)}-pawns for opponent";

                return null;
            }
            catch
            {
                return null;
            }
        }

        // Helper: Count how many pieces of a given color defend a square
        private static int CountDefenders(ChessBoard board, int row, int col, bool byWhite)
            => ChessUtilities.CountDefenders(board, row, col, byWhite);

        /// <summary>
        /// Detect the Greek Gift Sacrifice (classical bishop sacrifice on h7/h2).
        /// One of the most famous attacking patterns in chess, dating back centuries.
        /// Pattern: Bishop captures h-pawn with check, king forced to take, followed by Qh4/Qh5 + Ng5.
        /// </summary>
        private static string? DetectGreekGiftSacrifice(ChessBoard board, int pieceRow, int pieceCol, char piece, bool isWhite, char capturedPiece)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);

                // Must be a bishop
                if (pieceType != PieceType.Bishop) return null;

                // Must be capturing a pawn
                PieceType capturedType = PieceHelper.GetPieceType(capturedPiece);
                if (capturedType != PieceType.Pawn) return null;

                // Must be giving check (already verified by caller typically)
                if (!IsGivingCheck(board, pieceRow, pieceCol, piece, isWhite)) return null;

                // It's only a gift if the king can take it. With h7/h2 covered (…Bxh2+ with the
                // queen on d6 behind it) Kxh2 is illegal and the bishop just wins a pawn with check.
                if (ChessUtilities.IsSquareAttackedBy(board, pieceRow, pieceCol, isWhite)) return null;

                if (isWhite)
                {
                    // White's Greek Gift: Bxh7+ with Black king on g8
                    // Bishop lands on h7 (row 1 in 0-indexed, col 7)
                    if (pieceRow != 1 || pieceCol != 7) return null;

                    // Black king should be on g8 (castled kingside)
                    char blackKing = board.GetPiece(0, 6); // g8
                    if (blackKing != 'k') return null;

                    return "Greek Gift sacrifice (Bxh7+)";
                }
                else
                {
                    // Black's Greek Gift: Bxh2+ with White king on g1
                    // Bishop lands on h2 (row 6 in 0-indexed, col 7)
                    if (pieceRow != 6 || pieceCol != 7) return null;

                    // White king should be on g1 (castled kingside)
                    char whiteKing = board.GetPiece(7, 6); // g1
                    if (whiteKing != 'K') return null;

                    return "Greek Gift sacrifice (Bxh2+)";
                }
            }
            catch
            {
                return null;
            }
        }

        private static string? DetectRookOnOpenFile(ChessBoard board, int pieceRow, int pieceCol, bool isWhite)
        {
            try
            {
                char friendlyPawn = isWhite ? 'P' : 'p';
                char enemyPawn = isWhite ? 'p' : 'P';
                char enemyRook = isWhite ? 'r' : 'R';
                char enemyQueen = isWhite ? 'q' : 'Q';
                bool hasFriendlyPawn = false;
                bool hasEnemyPawn = false;
                bool fileContested = false;

                for (int r = 0; r < 8; r++)
                {
                    char p = board.GetPiece(r, pieceCol);
                    if (p == friendlyPawn) hasFriendlyPawn = true;
                    if (p == enemyPawn) hasEnemyPawn = true;
                    // Enemy rook or queen on the same file means we don't control it — we contest it
                    if (p == enemyRook || p == enemyQueen) fileContested = true;
                }

                string file = ((char)('a' + pieceCol)).ToString();
                if (!hasFriendlyPawn && !hasEnemyPawn)
                {
                    // Rook must have forward scope — if immediately blocked by own piece it's not seizing anything
                    int forwardDir = isWhite ? -1 : 1;
                    int nextRow = pieceRow + forwardDir;
                    if (nextRow >= 0 && nextRow < 8)
                    {
                        char nextPiece = board.GetPiece(nextRow, pieceCol);
                        if (nextPiece != '.' && char.IsUpper(nextPiece) == isWhite)
                            return null;
                    }

                    if (fileContested)
                        return $"contests open {file}-file";
                    return $"rook seizes open {file}-file";
                }
                if (!hasFriendlyPawn)
                    return $"rook on half-open {file}-file";
                return null;
            }
            catch
            {
                return null;
            }
        }

        private static string? DetectBattery(ChessBoard board, int srcRow, int srcCol, int pieceRow, int pieceCol, char piece, bool isWhite)
        {
            try
            {
                PieceType pieceType = PieceHelper.GetPieceType(piece);
                char friendlyRook = isWhite ? 'R' : 'r';
                char friendlyQueen = isWhite ? 'Q' : 'q';
                char friendlyBishop = isWhite ? 'B' : 'b';
                char enemyKing = isWhite ? 'k' : 'K';

                // Orthogonal battery (rook or queen aligned with another rook or queen)
                if (pieceType == PieceType.Rook || pieceType == PieceType.Queen)
                {
                    int[][] orthoDirs = { new[] { -1, 0 }, new[] { 1, 0 }, new[] { 0, -1 }, new[] { 0, 1 } };
                    foreach (var dir in orthoDirs)
                    {
                        int r = pieceRow + dir[0], c = pieceCol + dir[1];
                        while (r >= 0 && r < 8 && c >= 0 && c < 8)
                        {
                            char p = board.GetPiece(r, c);
                            if (p == friendlyRook || p == friendlyQueen)
                            {
                                // Skip if piece moved along the same line (battery pre-existed)
                                bool preExisting = dir[1] == 0 ? srcCol == pieceCol : srcRow == pieceRow;
                                if (preExisting) break;

                                // Require at least one enemy piece on this line for the battery to be meaningful
                                if (!LineHasEnemy(board, pieceRow, pieceCol, dir, isWhite)) break;

                                return dir[1] == 0
                                    ? $"forms battery on {(char)('a' + pieceCol)}-file"
                                    : $"forms battery on rank {8 - pieceRow}";
                            }
                            if (p != '.') break;
                            r += dir[0]; c += dir[1];
                        }
                    }
                }

                // Diagonal battery (bishop or queen aligned with another bishop or queen)
                if (pieceType == PieceType.Bishop || pieceType == PieceType.Queen)
                {
                    int[][] diagDirs = { new[] { 1, 1 }, new[] { 1, -1 }, new[] { -1, 1 }, new[] { -1, -1 } };
                    foreach (var dir in diagDirs)
                    {
                        int r = pieceRow + dir[0], c = pieceCol + dir[1];
                        while (r >= 0 && r < 8 && c >= 0 && c < 8)
                        {
                            char p = board.GetPiece(r, c);
                            if (p == friendlyBishop || p == friendlyQueen)
                            {
                                // Skip if piece moved along same diagonal (battery pre-existed)
                                bool srcOnSameDiag = Math.Abs(srcRow - r) == Math.Abs(srcCol - c) &&
                                                    (srcRow == r || (srcRow - r > 0) == (pieceRow - r > 0));
                                if (srcOnSameDiag) break;

                                // Require at least one enemy piece on this diagonal
                                if (!LineHasEnemy(board, pieceRow, pieceCol, dir, isWhite)) break;

                                return "forms diagonal battery";
                            }
                            if (p != '.') break;
                            r += dir[0]; c += dir[1];
                        }
                    }
                }

                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DetectBattery"); return null; }
        }

        private static bool LineHasEnemy(ChessBoard board, int startRow, int startCol, int[] dir, bool isWhite)
        {
            // Scan the full line (both directions from startRow/startCol) for any enemy piece
            foreach (int sign in new[] { 1, -1 })
            {
                int r = startRow + dir[0] * sign, c = startCol + dir[1] * sign;
                while (r >= 0 && r < 8 && c >= 0 && c < 8)
                {
                    char p = board.GetPiece(r, c);
                    if (p != '.')
                    {
                        if (char.IsUpper(p) != isWhite) return true; // Enemy piece found
                        break; // Friendly piece blocks further scan
                    }
                    r += dir[0] * sign; c += dir[1] * sign;
                }
            }
            return false;
        }

        private static string? DetectOverloading(ChessBoard board, ChessBoard tempBoard, int destRank, int destFile, char piece, bool isWhite)
        {
            try
            {
                // Correct overloading definition: our quiet move DIRECTLY THREATENS a valuable enemy piece V.
                // V's only defender D is also the sole defender of another valuable piece W.
                // The opponent cannot protect both V and W simultaneously.

                // Find enemy pieces our moved piece now directly attacks
                for (int vr = 0; vr < 8; vr++)
                {
                    for (int vc = 0; vc < 8; vc++)
                    {
                        char target = board.GetPiece(vr, vc);
                        if (target == '.') continue;
                        if (char.IsUpper(target) == isWhite) continue; // Must be enemy

                        PieceType targetType = PieceHelper.GetPieceType(target);
                        if (ChessUtilities.GetPieceValue(targetType) < 3) continue; // Minor piece or better

                        // Our moved piece must directly threaten this target
                        if (!ChessUtilities.CanAttackSquare(tempBoard, destRank, destFile, piece, vr, vc))
                            continue;

                        // Find all enemy pieces defending V (can recapture if we take there)
                        for (int dr = 0; dr < 8; dr++)
                        {
                            for (int dc = 0; dc < 8; dc++)
                            {
                                if (dr == vr && dc == vc) continue;
                                char defender = board.GetPiece(dr, dc);
                                if (defender == '.') continue;
                                if (char.IsUpper(defender) == isWhite) continue; // Must be enemy
                                PieceType defType = PieceHelper.GetPieceType(defender);
                                if (defType == PieceType.King) continue;

                                if (!ChessUtilities.CanAttackSquare(board, dr, dc, defender, vr, vc)) continue;

                                // D must be the SOLE defender of V — otherwise opponent can recapture with
                                // a different piece and D never has to abandon W
                                bool isSoleDefenderOfV = true;
                                for (int xr2 = 0; xr2 < 8 && isSoleDefenderOfV; xr2++)
                                {
                                    for (int xc2 = 0; xc2 < 8 && isSoleDefenderOfV; xc2++)
                                    {
                                        if (xr2 == dr && xc2 == dc) continue;
                                        char x2 = board.GetPiece(xr2, xc2);
                                        if (x2 == '.') continue;
                                        if (char.IsUpper(x2) == isWhite) continue;
                                        if (ChessUtilities.CanAttackSquare(board, xr2, xc2, x2, vr, vc))
                                            isSoleDefenderOfV = false;
                                    }
                                }
                                if (!isSoleDefenderOfV) continue;

                                // D defends V — now check if D is also the SOLE defender of another piece W
                                for (int wr = 0; wr < 8; wr++)
                                {
                                    for (int wc = 0; wc < 8; wc++)
                                    {
                                        if (wr == vr && wc == vc) continue;
                                        if (wr == dr && wc == dc) continue;
                                        char w = board.GetPiece(wr, wc);
                                        if (w == '.') continue;
                                        if (char.IsUpper(w) == isWhite) continue; // Must be enemy

                                        PieceType wType = PieceHelper.GetPieceType(w);
                                        // The king isn't won by luring its defender away ("overloads
                                        // queen defending king").
                                        if (wType == PieceType.King) continue;
                                        if (ChessUtilities.GetPieceValue(wType) < 3) continue;
                                        if (!ChessUtilities.CanAttackSquare(board, dr, dc, defender, wr, wc)) continue;

                                        // Is D the sole defender of W?
                                        bool isSole = true;
                                        for (int xr = 0; xr < 8 && isSole; xr++)
                                        {
                                            for (int xc = 0; xc < 8 && isSole; xc++)
                                            {
                                                if (xr == dr && xc == dc) continue;
                                                char x = board.GetPiece(xr, xc);
                                                if (x == '.') continue;
                                                if (char.IsUpper(x) == isWhite) continue;
                                                if (ChessUtilities.CanAttackSquare(board, xr, xc, x, wr, wc))
                                                    isSole = false;
                                            }
                                        }

                                        if (isSole)
                                        {
                                            // Verify the overload is exploitable: after D recaptures on V,
                                            // can any of our pieces actually reach W?
                                            using var pooledExploit = BoardPool.Rent(board);
                                            ChessBoard exploitBoard = pooledExploit.Board;
                                            exploitBoard.SetPiece(dr, dc, '.'); // D vacates its square
                                            exploitBoard.SetPiece(vr, vc, defender); // D recaptures on V
                                            bool exploitable = false;
                                            for (int xr = 0; xr < 8 && !exploitable; xr++)
                                            {
                                                for (int xc = 0; xc < 8 && !exploitable; xc++)
                                                {
                                                    if (xr == destRank && xc == destFile) continue;
                                                    char attacker = exploitBoard.GetPiece(xr, xc);
                                                    if (attacker == '.') continue;
                                                    if (char.IsUpper(attacker) != isWhite) continue;
                                                    if (ChessUtilities.CanAttackSquare(exploitBoard, xr, xc, attacker, wr, wc))
                                                        exploitable = true;
                                                }
                                            }
                                            // …and with D gone, nothing else covers W — D leaving can
                                            // open a line for another defender (Qc3xc4 lets Bb2 see e5).
                                            if (exploitable && ChessUtilities.IsSquareAttackedBy(exploitBoard, wr, wc, !isWhite))
                                                exploitable = false;
                                            if (exploitable)
                                                return $"overloads {ChessUtilities.GetPieceName(defType)} defending {ChessUtilities.GetPieceName(wType)}";
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DetectOverloading"); return null; }
        }

        private static string? DetectUncoveredHangingPiece(ChessBoard board, ChessBoard tempBoard,
            int destRank, int destFile, char targetPiece, bool isWhite)
        {
            int hungValue = ChessUtilities.GetNewlyHangingValue(board, tempBoard, destRank, destFile, isWhite, out PieceType hungType);
            if (hungValue < 3) return null; // pieces only — pawn "hangs" are too often gambits
            if (ChessUtilities.IsKingInCheck(tempBoard, !isWhite)) return null;
            if (targetPiece != '.' &&
                ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(targetPiece)) >= hungValue) return null;
            return $"hangs {ChessUtilities.GetPieceName(hungType)}";
        }

        private static string? DetectClearance(ChessBoard board, ChessBoard tempBoard, int srcRank, int srcFile, char piece, bool isWhite)
        {
            try
            {
                char friendlyQueen = isWhite ? 'Q' : 'q';
                char friendlyRook = isWhite ? 'R' : 'r';
                char friendlyBishop = isWhite ? 'B' : 'b';

                // Find friendly sliders that couldn't reach a valuable target before but can now
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        char p = board.GetPiece(r, c);
                        if (r == srcRank && c == srcFile) continue; // Skip moved piece
                        if (p != friendlyQueen && p != friendlyRook && p != friendlyBishop) continue;

                        PieceType pType = PieceHelper.GetPieceType(p);

                        // Find enemy pieces this slider newly attacks on tempBoard
                        for (int tr = 0; tr < 8; tr++)
                        {
                            for (int tc = 0; tc < 8; tc++)
                            {
                                char target = board.GetPiece(tr, tc);
                                if (target == '.') continue;
                                if (char.IsUpper(target) == isWhite) continue;

                                PieceType tType = PieceHelper.GetPieceType(target);
                                if (ChessUtilities.GetPieceValue(tType) < 5) continue; // Rook/queen targets only

                                // Couldn't reach before, can reach now
                                if (ChessUtilities.CanAttackSquare(board, r, c, p, tr, tc)) continue;
                                if (!ChessUtilities.CanAttackSquare(tempBoard, r, c, p, tr, tc)) continue;

                                // Confirm our moved piece was the one blocking (srcRank/srcFile lies between slider and target)
                                if (!IsSquareOnLineBetween(r, c, tr, tc, srcRank, srcFile)) continue;

                                // Opening a line works both ways: if the opponent (to move) can now win
                                // our slider — e.g. ...Be8 unblocking the d-file so Rd1xd8 takes the
                                // queen — that's a blunder, not a clearance.
                                if (ChessUtilities.IsPieceEnPrise(tempBoard, r, c, isWhite)) continue;

                                bool isDiag = Math.Abs(tr - r) == Math.Abs(tc - c) && tr != r;
                                string lineDesc = isDiag
                                    ? "diagonal"
                                    : r == tr
                                        ? $"rank {8 - r}"
                                        : $"{(char)('a' + c)}-file";

                                return $"clears {lineDesc} for {ChessUtilities.GetPieceName(pType)}";
                            }
                        }
                    }
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DetectClearance"); return null; }
        }

        private static bool IsSquareOnLineBetween(int r1, int c1, int r2, int c2, int r, int c)
        {
            // Verify (r,c) lies strictly between (r1,c1) and (r2,c2) on the same line
            int dr = r2 - r1, dc = c2 - c1;
            int dr2 = r - r1, dc2 = c - c1;
            if (dr == 0 && dc == 0) return false;

            if (dr == 0) // Horizontal line
            {
                if (r != r1) return false;
                return dc > 0 ? (c > c1 && c < c2) : (c < c1 && c > c2);
            }
            if (dc == 0) // Vertical line
            {
                if (c != c1) return false;
                return dr > 0 ? (r > r1 && r < r2) : (r < r1 && r > r2);
            }
            // Diagonal
            if (Math.Abs(dr) != Math.Abs(dc)) return false;
            if (Math.Abs(dr2) != Math.Abs(dc2)) return false;
            if (dr2 == 0) return false;
            if ((dr > 0) != (dr2 > 0) || (dc > 0) != (dc2 > 0)) return false;
            return Math.Abs(dr2) < Math.Abs(dr);
        }

        private static string? DetectPawnBreak(ChessBoard board, int srcRank, int srcFile, int destRank, int destFile, bool isWhite)
        {
            try
            {
                char enemyPawn = isWhite ? 'p' : 'P';
                int attackDir = isWhite ? -1 : 1;

                for (int fileOffset = -1; fileOffset <= 1; fileOffset += 2)
                {
                    int targetFile = destFile + fileOffset;
                    int targetRank = destRank + attackDir;
                    if (targetFile < 0 || targetFile >= 8 || targetRank < 0 || targetRank >= 8) continue;

                    if (board.GetPiece(targetRank, targetFile) != enemyPawn) continue;

                    // Was this tension already present? (pawn could already attack it from src)
                    int prevTargetRank = srcRank + attackDir;
                    bool wasAlreadyAttacking = prevTargetRank >= 0 && prevTargetRank < 8 &&
                                               board.GetPiece(prevTargetRank, targetFile) == enemyPawn;
                    if (!wasAlreadyAttacking)
                        return $"{(char)('a' + destFile)}-pawn break";
                }
                return null;
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DetectPawnBreak"); return null; }
        }

        private static string? DetectLuft(ChessBoard board, int srcRank, int srcFile, int destRank, int destFile, bool isWhite, bool canStillCastle)
        {
            try
            {
                // A side that can still castle hasn't: its king isn't settled yet. In Chess960 the
                // king starts on b1/c1/f1/g1 and read as castled from move 1 (1.b4 "luft").
                if (canStillCastle) return null;

                var (kingRow, kingCol) = board.GetKingPosition(isWhite);
                if (kingRow < 0) return null;

                // King must be castled (on back rank, not on the d/e files)
                bool onBackRank = isWhite ? kingRow == 7 : kingRow == 0;
                if (!onBackRank) return null;
                bool isCastled = kingCol <= 2 || kingCol >= 5; // Not on d(3) or e(4) file
                if (!isCastled) return null;

                // Pawn must be on the rank directly in front of the king
                int kingFrontRank = isWhite ? kingRow - 1 : kingRow + 1;
                if (srcRank != kingFrontRank) return null;

                // Pawn must be on the same or adjacent file as the king
                if (Math.Abs(srcFile - kingCol) > 1) return null;

                return "creates luft for king";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "MovesExplanation.DetectLuft"); return null; }
        }
    }
}
