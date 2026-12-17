using System.Globalization;
using ChessDroid.Models;
using System.Linq;
using System.Runtime.InteropServices;

namespace ChessDroid.Services
{
    /// <summary>
    /// Handles formatting and display of chess analysis output to RichTextBox
    /// Extracted from MainForm to centralize console output formatting
    /// </summary>
    public class ConsoleOutputFormatter : IDisposable
    {
        private readonly RichTextBox richTextBox;
        private readonly AppConfig config;
        private readonly Func<string, string, List<string>, string, string> generateExplanation;

        /// <summary>
        /// The move that led to a position (FEN), from the move tree; null when unknown. Decides
        /// "recaptures" vs "wins" in place of a guess from the material — see <see cref="PreviousMove"/>.
        /// </summary>
        public Func<string, PreviousMove?>? PreviousMoveFor { get; set; }

        // Clickable marker infrastructure — supports eval click (PV), count navigation, game review, line expand
        private enum ClickAction { InsertPv, NavigateToNode, ShowGameReview, ExpandLine, ExpandLiveLine, CollapseLines }
        private sealed class ClickMarker
        {
            public int Start;
            public int Length;
            public ClickAction Action;
            public string? PvUci;     // InsertPv
            public string? Fen;       // InsertPv
            public MoveNode? Node;    // NavigateToNode
            public string? FullLine;  // ExpandLine — text to replace "..." with
            public int LineIndex;     // ExpandLiveLine — which PV line (0/1/2)
        }
        private readonly List<ClickMarker> _markers = new();

        private MoveClassificationResult? _activeClassification;

        /// <summary>Fired when user clicks a [See line] link.</summary>
        public event Action<string, string>? OnSeeLineClicked;
        /// <summary>Fired when user clicks a quality count in the game review — navigates to that move.</summary>
        public event Action<MoveNode>? OnNavigateToNode;
        /// <summary>Fired when user clicks the [← Game Review] link in analysis output.</summary>
        public event Action? OnShowGameReview;

        // Book context stored before engine starts — lets live updates prepend opening/book info
        private string? _activeBookFen;
        private List<BookMove>? _activeBookMoves;

        private bool[] _liveLineExpanded = new bool[3];
        private (string fen, string evaluation, List<string> pvs, List<string> evals, WDLInfo? wdl, int depth) _lastLiveData
            = ("", "", new List<string>(), new List<string>(), null, 0);

        /// <summary>
        /// A move from the move tree that isn't among the engine's top lines, searched on its own
        /// (UCI searchmoves): the game's next move, or the first move of a variation the user added.
        /// </summary>
        public sealed record ExtraMoveLine(string Pv, string Eval, bool IsGameMove);

        // Continuous mode: the tree's next moves, searched separately, shown under the live
        // lines while they aren't among them.
        private (string fen, IReadOnlyList<ExtraMoveLine> lines)? _liveExtraMoves;

        /// <summary>
        /// Sets (or clears, with null) the game/variation-move lines for continuous mode and
        /// re-renders the live lines if they're showing that position. UI thread only.
        /// </summary>
        public void SetLiveExtraMoves(string? fen, IReadOnlyList<ExtraMoveLine>? lines = null)
        {
            _liveExtraMoves = fen != null && lines is { Count: > 0 } ? (fen, lines) : null;
            if (fen != null && _liveExtraMoves != null && _lastLiveData.fen == fen && _lastLiveData.pvs.Count > 0)
                DisplayLiveLines(_lastLiveData.fen, _lastLiveData.evaluation, _lastLiveData.pvs, _lastLiveData.evals, _lastLiveData.wdl, _lastLiveData.depth);
        }

        private static string ExtraMoveHeader(ExtraMoveLine line) => line.IsGameMove ? "▶ Game move:" : "▷ Variation move:";

        // Continuous analysis re-renders every ~150ms while the search deepens, but the
        // position itself doesn't change between ticks — only the eval/PVs do. Caching
        // these two per FEN avoids redoing an ECO lookup and a full opponent-threat scan
        // (including a mate-in-1 search) ~7 times a second for an identical position.
        private (string fen, string openingDisplay)? _cachedOpeningLookup;
        private (string fen, List<ThreatDetection.Threat> threats)? _cachedOpponentThreats;

        public ConsoleOutputFormatter(
            RichTextBox richTextBox,
            AppConfig config,
            Func<string, string, List<string>, string, string> generateExplanation)
        {
            this.richTextBox = richTextBox;
            this.config = config;
            this.generateExplanation = generateExplanation;

            // Wire up mouse events for [See line] click detection
            richTextBox.MouseClick += RichTextBox_MouseClick;
            richTextBox.MouseMove += RichTextBox_MouseMove;
        }

        /// <summary>
        /// Unsubscribes the RichTextBox mouse handlers. Must be called if a formatter is
        /// ever discarded while the RichTextBox it was built on stays alive — otherwise the
        /// RichTextBox keeps firing into a formatter with stale _markers forever.
        /// </summary>
        public void Dispose()
        {
            richTextBox.MouseClick -= RichTextBox_MouseClick;
            richTextBox.MouseMove -= RichTextBox_MouseMove;
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Stores the book context for the current position so live depth updates can prepend it.
        /// </summary>
        public void SetBookContext(string? fen, List<BookMove>? bookMoves)
        {
            _activeBookFen = fen;
            _activeBookMoves = bookMoves;
        }

        /// <summary>
        /// Clears the console and immediately shows opening name + book moves for the given position.
        /// Call this before the engine starts so the user sees book info without waiting.
        /// </summary>
        public void ShowBookContextNow(string fen, List<BookMove>? bookMoves)
        {
            _activeBookFen = fen;
            _activeBookMoves = bookMoves;
            Clear();
            _markers.Clear();
            AppendOpeningAndBook(fen, bookMoves);
        }

        /// <summary>
        /// Appends opening name and book moves to the current console output (no Clear).
        /// </summary>
        private void AppendOpeningAndBook(string fen, List<BookMove>? bookMoves)
        {
            if (config?.ShowOpeningName == true)
            {
                string openingDisplay;
                if (_cachedOpeningLookup is { } cached && cached.fen == fen)
                {
                    openingDisplay = cached.openingDisplay;
                }
                else
                {
                    openingDisplay = OpeningCatalog.GetOpeningDisplay(fen);
                    _cachedOpeningLookup = (fen, openingDisplay);
                }
                if (!string.IsNullOrEmpty(openingDisplay) && openingDisplay != "Starting Position")
                {
                    richTextBox.SelectionColor = GetThemeColor(Color.FromArgb(152, 144, 128), Color.FromArgb(64, 54, 40));
                    richTextBox.AppendText($"Opening: {openingDisplay}{Environment.NewLine}");
                    ResetFormatting();
                }
                // No name: the starting position, a book position the catalog doesn't name (its
                // book moves follow), or really out of book.
                else if (openingDisplay != "Starting Position" && (bookMoves == null || bookMoves.Count == 0))
                {
                    richTextBox.SelectionColor = GetThemeColor(Color.Gray, Color.DarkSlateGray);
                    richTextBox.AppendText($"Opening: Out of book{Environment.NewLine}");
                    ResetFormatting();
                }
            }
            if (config?.ShowBookMoves == true && bookMoves != null && bookMoves.Count > 0)
                DisplayBookMoves(bookMoves, fen);
        }

        /// <summary>"Endgame: rook ending, White a pawn up" and up to three facts about the position.</summary>
        private void DisplayEndgame(string fen, string? evaluation, Zugzwang.Info? zugzwang = null)
        {
            if (config is not { ShowEndgameAnalysis: true, ShowExplanations: true }) return;
            if (EndgameAnalysis.Describe(fen, evaluation) is not { } report) return;
            AppendTextWithFormat($"Endgame: {report.Title}{Environment.NewLine}", richTextBox.BackColor,
                GetThemeColor(Color.FromArgb(152, 144, 128), Color.FromArgb(64, 54, 40)), FontStyle.Regular);
            var notes = report.Notes;
            if (Zugzwang.Note(zugzwang) is string squeezed) notes = notes.Prepend(squeezed).ToList();
            foreach (string note in notes)
                AppendTextWithFormat($"  • {note}{Environment.NewLine}", richTextBox.BackColor,
                    GetThemeColor(Color.FromArgb(158, 178, 200), Color.FromArgb(60, 82, 108)), FontStyle.Regular);
            ResetFormatting();
        }

        private void RichTextBox_MouseClick(object? sender, MouseEventArgs e)
        {
            int charIndex = richTextBox.GetCharIndexFromPosition(e.Location);
            foreach (var marker in _markers)
            {
                if (charIndex >= marker.Start && charIndex < marker.Start + marker.Length)
                {
                    switch (marker.Action)
                    {
                        case ClickAction.InsertPv:
                            OnSeeLineClicked?.Invoke(marker.PvUci!, marker.Fen!);
                            break;
                        case ClickAction.NavigateToNode:
                            OnNavigateToNode?.Invoke(marker.Node!);
                            break;
                        case ClickAction.ShowGameReview:
                            OnShowGameReview?.Invoke();
                            break;
                        case ClickAction.ExpandLine:
                            string replacement = marker.FullLine!;
                            int delta = replacement.Length - marker.Length;
                            richTextBox.Select(marker.Start, marker.Length);
                            richTextBox.SelectedText = replacement;
                            richTextBox.Select(marker.Start + replacement.Length, 0);
                            foreach (var m in _markers)
                                if (m.Start > marker.Start) m.Start += delta;
                            _markers.Remove(marker);
                            break;
                        case ClickAction.ExpandLiveLine:
                            _liveLineExpanded[marker.LineIndex] = true;
                            DisplayLiveLines(_lastLiveData.fen, _lastLiveData.evaluation, _lastLiveData.pvs, _lastLiveData.evals, _lastLiveData.wdl, _lastLiveData.depth);
                            break;
                        case ClickAction.CollapseLines:
                            _liveLineExpanded = new bool[3];
                            DisplayLiveLines(_lastLiveData.fen, _lastLiveData.evaluation, _lastLiveData.pvs, _lastLiveData.evals, _lastLiveData.wdl, _lastLiveData.depth);
                            break;
                    }
                    return;
                }
            }
        }

        private void RichTextBox_MouseMove(object? sender, MouseEventArgs e)
        {
            int charIndex = richTextBox.GetCharIndexFromPosition(e.Location);
            bool onMarker = _markers.Any(m => charIndex >= m.Start && charIndex < m.Start + m.Length);
            richTextBox.Cursor = onMarker ? Cursors.Hand : Cursors.Default;
        }

        /// <summary>
        /// Displays a move line with evaluation, explanation, and threats
        /// </summary>
        /// <summary>
        /// Computes the explanation/threats/defenses text for a move line without touching the
        /// RichTextBox — this is the expensive part of what used to be inline in DisplayMoveLine
        /// (MovesExplanation.GenerateMoveExplanation + ThreatDetection + DefenseDetection). Being
        /// pure lets callers run it via Task.Run off the UI thread.
        /// </summary>
        private (string explanation, string threatsText, string defensesText) ComputeMoveLineContent(
            string firstMove, string completeFen, List<string> pvs, string evaluation,
            bool showThreats, bool showExplanation, string? overrideExplanation, string? bestEvaluation = null)
            => ComposeMoveLine(firstMove, completeFen, pvs, evaluation, bestEvaluation,
                showThreats && config?.ShowThreats == true, showExplanation, overrideExplanation, generateExplanation,
                PreviousMoveFor?.Invoke(completeFen));

        private static readonly System.Text.RegularExpressions.Regex CaptureWording =
            new(@"^(?:wins|recaptures) (pawn|knight|bishop|rook|queen)$", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// "recaptures X" when <paramref name="move"/> takes back on the square the previous move
        /// just captured on, "wins X" otherwise. MovesExplanation can only guess from the material
        /// (a capture that levels it is "probably" a recapture), which is wrong whenever the
        /// material was already uneven: two pawns down, 1.Nxd5 Rxd5 read "wins knight".
        /// </summary>
        internal static string RecaptureWording(string explanation, string move, string fen, PreviousMove previous)
        {
            if (string.IsNullOrEmpty(explanation) || move.Length < 4) return explanation;
            var board = ChessBoard.FromFEN(fen);
            char mover = board.GetPiece('8' - move[1], move[0] - 'a');
            char target = board.GetPiece('8' - move[3], move[2] - 'a');
            bool capture = (target != '.' && char.IsUpper(target) != char.IsUpper(mover))
                           || (char.ToLowerInvariant(mover) == 'p' && move[0] != move[2]);
            if (!capture) return explanation;

            // Taking back about what was just taken. A rook that took a pawn (49...Rxg5) and is
            // then taken (50.Bxg5+) is won, not recaptured.
            bool takesBack = previous.CapturedOn == move.Substring(2, 2) &&
                             (previous.Captured == '.' || target == '.' ||
                              ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(previous.Captured)) >=
                              ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(target)) - 1);
            string[] parts = explanation.Split(", ");
            for (int i = 0; i < parts.Length; i++)
            {
                var m = CaptureWording.Match(parts[i]);
                if (m.Success) parts[i] = (takesBack ? "recaptures " : "wins ") + m.Groups[1].Value;
            }
            return string.Join(", ", parts);
        }

        /// <summary>
        /// A zwischenzug is a check played instead of a capture that was there to be made — and
        /// the line makes that capture on its next move (14.Re1+ Be6 Qxf6, Mackenzie–Hosmer).
        /// MovesExplanation only sees a check while some enemy piece hangs, and always said
        /// "before recapturing" and named the most valuable hanging piece: a check whose line
        /// never takes anything read as a zwischenzug, and 14.Re1+ read "check before recapturing
        /// rook" though the line takes the bishop and nothing had been captured. Now the line's
        /// capture decides: "recapturing" when the previous move captured on that square,
        /// "taking" otherwise; no such capture, no zwischenzug.
        /// </summary>
        /// <summary>
        /// Zwischenzug, as Lichess has it: the opponent has just captured on a square, and instead of
        /// taking back at once the line plays this move first, then recaptures there with a move that
        /// was already possible (…Qe5 Rxe5 is not it: the reply mustn't simply be a defender of that
        /// square). "zwischenzug (check before recapturing knight)", or without "check".
        /// </summary>
        internal static string? IntermezzoInLine(string move, string fen, List<string>? pvs, PreviousMove? previous)
        {
            try
            {
                string? square = previous?.CapturedOn;
                var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (square == null || plies is not { Length: >= 3 } || plies.Take(3).Any(m => m.Length < 4)) return null;
                if (plies[0].Substring(2, 2) == square || plies[2].Substring(2, 2) != square) return null;

                var board = ChessBoard.FromFEN(fen);
                int row = '8' - square[1], col = square[0] - 'a';
                char taken = board.GetPiece(row, col);
                bool moverWhite = fen.Split(' ') is { Length: > 1 } f && f[1] == "w";
                if (taken == '.' || char.IsUpper(taken) == moverWhite) return null;

                // The recapture was there all along…
                var session = new GameSession();
                session.LoadFen(fen);
                if (!session.GetAllLegalMovesUci().Contains(plies[2])) return null;
                // …and the reply isn't just a defender of that square stepping in.
                int fr = '8' - plies[1][1], fc = plies[1][0] - 'a';
                if (ChessUtilities.FindAttackers(board, row, col, !moverWhite).Any(a => a.row == fr && a.col == fc)) return null;

                string[] parts = fen.Split(' ');
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                bool capture = board.GetPiece('8' - plies[0][3], plies[0][2] - 'a') != '.';
                ChessRulesService.ApplyUciMove(board, plies[0], ref castling, ref ep);
                bool check = ChessUtilities.IsKingInCheck(board, !moverWhite);
                // An in-between move forces the reply: a check, a capture, or a threat the reply
                // answers by moving the threatened piece. Castling first and recapturing later
                // (O-O … cxd4) is just a recapture put off.
                int tr = '8' - plies[0][3], tc = plies[0][2] - 'a';
                int rr = '8' - plies[1][1], rc = plies[1][0] - 'a';
                char threatened = board.GetPiece(rr, rc);
                bool answersThreat = threatened != '.' && PieceHelper.GetPieceType(threatened) != PieceType.Pawn &&
                    ChessUtilities.CanAttackSquare(board, tr, tc, board.GetPiece(tr, tc), rr, rc);
                if (!check && !capture && !answersThreat) return null;
                ChessRulesService.ApplyUciMove(board, plies[1], ref castling, ref ep);
                if (board.GetPiece(row, col) != taken) return null; // it moved away: nothing recaptured
                string name = ChessUtilities.GetPieceName(PieceHelper.GetPieceType(taken));
                return check ? $"zwischenzug (check before recapturing {name})" : $"zwischenzug (before recapturing {name})";
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "ConsoleOutputFormatter.IntermezzoInLine"); return null; }
        }

        internal static string ZwischenzugWording(string explanation, string move, string fen, List<string>? pvs, PreviousMove? previous)
        {
            if (string.IsNullOrEmpty(explanation) || !explanation.Contains("zwischenzug", StringComparison.Ordinal))
                return explanation;

            string? keep = null;
            var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (move.Length >= 4 && plies is { Length: >= 3 } && plies[1].Length >= 4 && plies[2].Length >= 4)
            {
                string square = plies[2].Substring(2, 2);
                int row = '8' - square[1], col = square[0] - 'a';
                var board = ChessBoard.FromFEN(fen);
                char mover = board.GetPiece('8' - move[1], move[0] - 'a');
                char taken = board.GetPiece(row, col);
                bool moverWhite = char.IsUpper(mover);
                // An enemy piece we could already take with profit now — undefended, or worth more
                // than our cheapest attacker — still there after the reply. If the check is what
                // makes the capture work (Re1+ Kd7 Qxf7+, the king driven off f7; Re1+ Be6 Qxf6,
                // the block cutting the d6 queen off f6), it isn't an in-between move.
                bool alreadyGood = !ChessUtilities.IsSquareAttackedBy(board, row, col, !moverWhite) ||
                    ChessUtilities.GetPieceValue(PieceHelper.GetPieceType(taken)) >
                    ChessUtilities.GetLowestAttackerValue(board, row, col, moverWhite);
                if (mover != '.' && taken != '.' && char.IsUpper(taken) != moverWhite && move.Substring(2, 2) != square &&
                    ChessUtilities.IsSquareAttackedBy(board, row, col, moverWhite) && alreadyGood)
                {
                    string[] parts0 = fen.Split(' ');
                    string castling = parts0.Length > 2 ? parts0[2] : "-", ep = parts0.Length > 3 ? parts0[3] : "-";
                    var after = ChessBoard.FromFEN(fen);
                    ChessRulesService.ApplyUciMove(after, plies[0], ref castling, ref ep);
                    ChessRulesService.ApplyUciMove(after, plies[1], ref castling, ref ep);
                    if (after.GetPiece(row, col) == taken)
                    {
                        string verb = previous?.CapturedOn == square ? "recapturing" : "taking";
                        keep = $"zwischenzug (check before {verb} {ChessUtilities.GetPieceName(PieceHelper.GetPieceType(taken))})";
                    }
                }
            }

            var parts = explanation.Split(", ").ToList();
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                if (!parts[i].StartsWith("zwischenzug", StringComparison.Ordinal)) continue;
                if (keep != null) parts[i] = keep; else parts.RemoveAt(i);
            }
            return string.Join(", ", parts);
        }

        /// <summary>
        /// Pure composition of one analysis line's explanation / ⚔ threats / 🛡 defenses. Public
        /// and static so the explanation audit harness runs exactly what the app shows.
        /// <paramref name="bestEvaluation"/> (the top line's eval) lets a line whose own PV just
        /// loses material be called that, instead of listing tactical claims the engine's
        /// continuation refutes — see <see cref="LineMaterialOutcome"/>.
        /// </summary>
        public static (string explanation, string threatsText, string defensesText) ComposeMoveLine(
            string firstMove, string completeFen, List<string> pvs, string evaluation, string? bestEvaluation,
            bool includeThreats, bool showExplanation = true, string? overrideExplanation = null,
            Func<string, string, List<string>, string, string>? explain = null, PreviousMove? previous = null)
        {
            explain ??= MovesExplanation.GenerateMoveExplanation;

            if (showExplanation && string.IsNullOrEmpty(overrideExplanation))
            {
                string? loss = LineMaterialOutcome.Describe(firstMove, completeFen, pvs, evaluation, bestEvaluation);
                if (loss != null)
                    return (loss, "", ""); // the PV refutes any "saves"/"attacks"/"wins" claim
            }

            string explanation = showExplanation
                ? (!string.IsNullOrEmpty(overrideExplanation)
                    ? overrideExplanation
                    : explain(firstMove, completeFen, pvs, evaluation))
                : "";
            if (previous != null)
                explanation = RecaptureWording(explanation, firstMove, completeFen, previous);
            string unfiltered = explanation; // for the fallback when every claim is dropped
            explanation = ZwischenzugWording(explanation, firstMove, completeFen, pvs, previous);
            if (showExplanation && string.IsNullOrEmpty(overrideExplanation) &&
                !explanation.Contains("zwischenzug", StringComparison.Ordinal) &&
                IntermezzoInLine(firstMove, completeFen, pvs, previous) is string intermezzo)
            {
                // "removes defender of pawn on d4" is that same recapture.
                if (intermezzo.EndsWith(" pawn)", StringComparison.Ordinal))
                    explanation = DropParts(explanation, p => p.StartsWith("removes defender of pawn", StringComparison.Ordinal));
                explanation = string.IsNullOrEmpty(explanation) ? intermezzo : $"{intermezzo}, {explanation}";
            }

            // A brilliant sacrifice that forces mate: "sacrifices queen for decisive advantage"
            // undersells it and hides what the move does. Keep the piece, but say what it leads
            // to — "decoy sacrifice (queen), forced checkmate (mate in 5)" for 11...Qxd4+!!
            // (Thompson–Mackenzie 1868), "sacrifices queen, forced checkmate (…)" otherwise.
            if (showExplanation && !string.IsNullOrEmpty(overrideExplanation) && MoverMates(evaluation, completeFen))
            {
                var m = System.Text.RegularExpressions.Regex.Match(overrideExplanation, @"^(?:sacrifices|leaves) (\w+)");
                string normal = explain(firstMove, completeFen, pvs, evaluation);
                if (normal.StartsWith("decoy sacrifice (", StringComparison.Ordinal))
                    explanation = normal;
                else if (m.Success && normal.StartsWith("forced checkmate", StringComparison.Ordinal))
                    explanation = $"sacrifices {m.Groups[1].Value}, {normal}";
            }
            // Without a mate, name the tactic the sacrifice serves when the line shows one: …Qxg5 Qxg5
            // Nf3+ … Nxg5 is "sacrifices queen, decoys queen to g5", not "for decisive advantage".
            // Only claims judged from the line; attacks by a piece that gets taken aren't.
            else if (showExplanation && !string.IsNullOrEmpty(overrideExplanation))
            {
                var m = System.Text.RegularExpressions.Regex.Match(overrideExplanation, @"^(?:sacrifices|leaves) (\w+)");
                string? point = explain(firstMove, completeFen, pvs, evaluation).Split(", ").FirstOrDefault(LineTactic.IsMatch);
                if (m.Success && point != null)
                    explanation = point == "decoy sacrifice"
                        ? $"decoy sacrifice ({m.Groups[1].Value})"
                        : $"sacrifices {m.Groups[1].Value}, {point}";
            }

            string threatsText = "";
            string defensesText = "";
            // A forced mate either way: threats/defenses are noise next to it ("stops checkmate
            // threat" on a move that gets mated anyway).
            bool forcedMateLine = Score.TryParse(evaluation, out var lineScore) && lineScore.IsMate;

            if (includeThreats && !forcedMateLine)
            {
                threatsText = GetThreatsForMove(completeFen, firstMove);
                defensesText = GetDefensesForMove(completeFen, firstMove);
            }

            string cleanedExplanation = RemoveRedundantPassedPawnPhrases(explanation);


            if (string.IsNullOrEmpty(overrideExplanation))
            {
                // A piece that is simply taken threatens nothing: …b5 "creates threat on bishop"
                // (Bxb5), Nc7+ "traps rook" (Qxc7). Drop its attack/threat claims.
                // A pin or trap holds when the pinned or trapped piece takes our piece and loses:
                // Bb5 against a queen pinned to its king, …Qxb5 Qxb5+; Bg5 Qxg5 Qxg5 against a
                // trapped queen; Nc7+ Qxc7 Bxc7 against a forked queen. Other claims about a piece that's taken go.
                string? takerAtALoss = LineMaterialOutcome.NetOnceSettled(firstMove, completeFen, pvs) is > 0
                    ? LineMaterialOutcome.ReplyCapture(firstMove, completeFen, pvs)?.capturer : null;
                bool Dropped(string p) => IsAttackClaim(p) && !(takerAtALoss != null &&
                    (p.StartsWith($"pins {takerAtALoss} to ", StringComparison.Ordinal) || p == $"traps {takerAtALoss}" ||
                     System.Text.RegularExpressions.Regex.IsMatch(p, $@"^forks .*\b{takerAtALoss}\b")));
                if (LineMaterialOutcome.MovedPieceIsTaken(firstMove, completeFen, pvs))
                {
                    string beforeDrop = cleanedExplanation;
                    cleanedExplanation = DropParts(cleanedExplanation, Dropped);
                    threatsText = DropParts(threatsText, Dropped);
                    // A sound sacrifice of a piece leads the line; otherwise, if nothing is left,
                    // say what's given up (pawn pushes keep their "e-pawn break" etc.). A pawn push
                    // whose point was an attack that just got dropped is a pawn sacrifice too
                    // (15.c3 "attacks queen" …Nxc3).
                    string? sac = LineMaterialOutcome.DescribeSacrifice(firstMove, completeFen, evaluation, pvs);
                    bool attackDropped = cleanedExplanation != beforeDrop;
                    bool pieceNotPawn = sac != null && (attackDropped || !sac.EndsWith(" pawn", StringComparison.Ordinal));
                    bool alreadySaid = System.Text.RegularExpressions.Regex.IsMatch(cleanedExplanation, @"sacrific|gives up|loses ");
                    static bool BareAdvance(string p) => p.StartsWith("advances ", StringComparison.Ordinal) && p.EndsWith("-pawn", StringComparison.Ordinal);
                    // Claims about a pushed pawn that's just been taken for good no longer hold:
                    // …b2 Bxb2 "creates dangerous passed b-pawn | b-pawn threatens promotion".
                    string pushedFile = firstMove.Length >= 4 ? firstMove[2].ToString() : "";
                    bool AboutLostPawn(string p) => BareAdvance(p) || p == "advances passed pawn" ||
                        System.Text.RegularExpressions.Regex.IsMatch(p, $@"^((creates (dangerous )?|advances )passed {pushedFile}-pawn|{pushedFile}-pawn threatens promotion)$");
                    if (pieceNotPawn && !alreadySaid)
                    {
                        string rest = cleanedExplanation;
                        if (sac!.EndsWith(" pawn", StringComparison.Ordinal))
                        {
                            bool lost = LineMaterialOutcome.MovedPieceIsLost(firstMove, completeFen, pvs);
                            rest = DropParts(cleanedExplanation, lost ? AboutLostPawn : BareAdvance);
                            if (lost) threatsText = DropParts(threatsText, AboutLostPawn);
                        }
                        cleanedExplanation = string.IsNullOrWhiteSpace(rest) ? sac : $"{sac}, {rest}";
                    }
                    else if (string.IsNullOrWhiteSpace(cleanedExplanation))
                        cleanedExplanation = sac ?? LineMaterialOutcome.DescribeGivenUp(firstMove, completeFen, pvs) ?? "";
                    else if (!alreadySaid && !forcedMateLine && LineMaterialOutcome.MovedPieceIsLost(firstMove, completeFen, pvs))
                    {
                        // A pawn the opponent takes and keeps: a gambit if the engine rates it sound,
                        // otherwise just given up — 2.f4 exf4 (King's Gambit, −0.6) "gives up pawn
                        // (exf4)", not "advances f-pawn". Pieces are left to the "loses X" reading;
                        // in a forced mate the mate is the story.
                        string lead = sac ?? LineMaterialOutcome.DescribeGivenUp(firstMove, completeFen, pvs) ?? "";
                        if (lead == "sacrifices pawn" || lead.StartsWith("gives up pawn", StringComparison.Ordinal))
                        {
                            string rest = DropParts(cleanedExplanation, AboutLostPawn);
                            threatsText = DropParts(threatsText, AboutLostPawn);
                            cleanedExplanation = string.IsNullOrWhiteSpace(rest) ? lead : $"{lead}, {rest}";
                        }
                    }
                }
                else if (ReplyTakesMovedPiece(firstMove, pvs))
                {
                    // Taken and won back is a trade, not a loss, but the moved piece's own threats
                    // are still gone: 7.e5 "creates threat on knight" — …dxe5 (Mackenzie–Haughton
                    // 1871); …Nc3 "attacks knight on e4" — …Nxc3.
                    // Threats naming a square the moved piece doesn't hit come from another piece
                    // and still stand (…Neg5 Bxg5 Nxg5 keeps "wins pawn on f4").
                    cleanedExplanation = DropParts(cleanedExplanation, Dropped);
                    threatsText = DropParts(threatsText, p => Dropped(p) && MovedPieceMakesThreat(p, firstMove, completeFen));
                }

                // A discovered attack whose target just takes the uncovered piece, or a file cleared
                // for a piece that's then captured, is no tactic: 30.Qf3 "discovered attack on rook,
                // clears c-file for rook" — …Rxc1 (Petrosian–Smejkal 1973). Likewise a piece said to
                // be won, trapped or attacked that escapes by capturing: 23.Qb4 "wins undefended
                // knight … knight on c4 is trapped" — …Nxb6 (Karpov–Kamsky 1996).
                if (LineMaterialOutcome.ReplyCapture(firstMove, completeFen, pvs) is { } reply)
                {
                    bool Refuted(string part)
                    {
                        if (takerAtALoss != null && part == $"traps {takerAtALoss}") return false; // took our piece and lost
                        var d = System.Text.RegularExpressions.Regex.Match(part, @"^discovered attack on (\w+)");
                        // Judged by name: unless the line takes another one there (Nxc7 Bxc7 Rxd7, two bishops).
                        if (d.Success) return d.Groups[1].Value == reply.capturer &&
                            MovesExplanation.DiscoveryAt(completeFen, pvs.FirstOrDefault(p => p.Split(' ')[0] == firstMove)
                                ?.Split(' ', StringSplitOptions.RemoveEmptyEntries), 0)?.Target != reply.capturer;
                        var c = System.Text.RegularExpressions.Regex.Match(part, @"^clears .+ for (\w+)$");
                        if (c.Success) return c.Groups[1].Value == reply.captured;
                        // Claims that the piece is won or trapped — "wins knight on c4", "knight on c4 is
                        // trapped", "wins undefended knight". Not plain "attacks X" (still true when the
                        // piece trades itself off), nor the move's own capture ("wins pawn").
                        var t = System.Text.RegularExpressions.Regex.Match(part,
                            @"^(?:wins undefended |traps )(?<p>\w+)(?: on (?<s>[a-h][1-8]))?" +
                            @"|^wins (?<p>\w+) on (?<s>[a-h][1-8])|^(?<p>\w+) on (?<s>[a-h][1-8]) is trapped");
                        if (!t.Success) return false;
                        string square = t.Groups["s"].Success ? t.Groups["s"].Value : "";
                        return t.Groups["p"].Value == reply.capturer && (square == "" || square == reply.from);
                    }
                    cleanedExplanation = DropParts(cleanedExplanation, Refuted);
                    threatsText = DropParts(threatsText, Refuted);
                }

                // "wins pawn" for a capture the line gives straight back is just a capture:
                // 4...dxc4 in the Queen's Gambit (Bxc4), 34...Rxh4 Rxg6+ (Rubinstein–Réti 1928).
                // Also when it's an even trade right away: 28.Rxe4 Rxc7 (Club05), even if a pawn
                // drops later in the line (a real gain later on, like a fork, still wins).
                if (System.Text.RegularExpressions.Regex.IsMatch(cleanedExplanation, @"(^|, )wins (pawn|knight|bishop|rook|queen)(, |$)") &&
                    LineMaterialOutcome.LineNet(firstMove, completeFen, pvs) is int lineGain &&
                    (lineGain <= 0 || (lineGain < 2 && LineMaterialOutcome.NetAfterMoversNextMove(firstMove, completeFen, pvs) is <= 0)))
                {
                    string captured = CapturedPieceName(firstMove, completeFen);
                    if (captured != "")
                        cleanedExplanation = string.Join(", ", cleanedExplanation.Split(ThreatListSeparator, StringSplitOptions.None)
                            .Select(p => p.Trim() == $"wins {captured}" ? $"captures {captured}" : p));
                    else
                        // A quiet move's "wins rook" that the line takes back: 50.Be7+ (discovered
                        // check) Ke6 Bxg5 Kxf7 is a rook for a rook.
                        cleanedExplanation = DropParts(cleanedExplanation, p =>
                            System.Text.RegularExpressions.Regex.IsMatch(p, @"^wins (pawn|knight|bishop|rook|queen)$"));
                }

                // A rook won for a minor piece is the exchange, not a rook: 50.Bxg5+ Kxg5 and
                // 50.Bd8+ Ke4 Bxg5 Rxg5 (Club12) each net +2.
                if (System.Text.RegularExpressions.Regex.IsMatch(cleanedExplanation, @"(^|, )wins rook(, |$)") &&
                    LineMaterialOutcome.LineNet(firstMove, completeFen, pvs) is 1 or 2)
                {
                    cleanedExplanation = string.Join(", ", cleanedExplanation.Split(ThreatListSeparator, StringSplitOptions.None)
                        .Select(p => p.Trim() == "wins rook" ? "wins the exchange" : p));
                }

                // "hangs X" is a static guess; if the line's own continuation loses nothing, the
                // engine has refuted it (23.c5! opens a diagonal onto the queen but wins).
                if (cleanedExplanation.Contains("hangs ", StringComparison.Ordinal) &&
                    LineMaterialOutcome.PvLosesMaterial(firstMove, completeFen, pvs) == false)
                    cleanedExplanation = DropParts(cleanedExplanation, p => p.StartsWith("hangs ", StringComparison.Ordinal));

                // A zwischenzug is a check that does better than taking back at once. One that's a
                // Mistake or worse next to the best line just throws something away: 18...Nh6+ Qxh6
                // gxh6 gives a knight the plain 18...hxg6 keeps (Smith–Mackenzie 1871).
                // Claims of a gain ("winning knight", "traps knight", "overloads queen…") likewise
                // don't hold on such a line when its own continuation wins nothing: 17.Qe2
                // "skewers rook, winning knight" — Rxf2 (Mackenzie–Blackburne).
                if (LineMaterialOutcome.IsMistakeNextToBest(evaluation, bestEvaluation, completeFen))
                {
                    cleanedExplanation = DropParts(cleanedExplanation, p => p.StartsWith("zwischenzug", StringComparison.Ordinal));
                    if ((LineMaterialOutcome.LineNet(firstMove, completeFen, pvs) ?? 0) <= 0)
                    {
                        cleanedExplanation = DropParts(cleanedExplanation, IsClaimedGain);
                        threatsText = DropParts(threatsText, p => IsClaimedGain(p) && !LineTakesOnNamedSquare(p, firstMove, pvs));
                    }
                }
                // In a won position a thrown-away piece may only grade as an Inaccuracy, so also
                // compare material: 18...Be2+ Nxe2 hxg6 ends a bishop short of 18...hxg6.
                else if (cleanedExplanation.Contains("zwischenzug", StringComparison.Ordinal) && pvs.Count > 0 &&
                         pvs[0].Split(' ')[0] != firstMove &&
                         LineMaterialOutcome.LineNet(pvs[0].Split(' ')[0], completeFen, pvs) is int bestNet &&
                         LineMaterialOutcome.LineNet(firstMove, completeFen, pvs) is int lineNet && bestNet - lineNet >= 2)
                {
                    cleanedExplanation = DropParts(cleanedExplanation, p => p.StartsWith("zwischenzug", StringComparison.Ordinal));
                }

                // The threats column judged gains from the board alone: "wins knight on c2, knight
                // on c2 is trapped" where the line never takes it. Unless the line does take on that
                // square, the piece is attacked, not won, and not trapped.
                if (!string.IsNullOrEmpty(threatsText) && pvs.Any(p => p.Split(' ')[0] == firstMove))
                {
                    var kept = new List<string>();
                    foreach (string raw in threatsText.Split(ThreatListSeparator, StringSplitOptions.None))
                    {
                        string part = raw.Trim();
                        var won = System.Text.RegularExpressions.Regex.Match(part, @"^wins (\w+) on ([a-h][1-8])$");
                        var trapped = System.Text.RegularExpressions.Regex.Match(part, @"^(\w+) on ([a-h][1-8]) is trapped$");
                        // The explanation already found the line winning that piece, wherever it went
                        // (Rh2 … Qxh2+ Qxh2 "traps queen"): the threat stands as it is.
                        string piece = won.Success ? won.Groups[1].Value : trapped.Success ? trapped.Groups[1].Value : "";
                        if (piece != "" && System.Text.RegularExpressions.Regex.IsMatch(cleanedExplanation, $@"\b(traps|wins pinned|wins undefended) {piece}\b"))
                        {
                            if (!kept.Contains(part)) kept.Add(part);
                            continue;
                        }
                        if (won.Success && !LineTakesOnNamedSquare(part, firstMove, pvs))
                        {
                            part = $"attacks {won.Groups[1].Value} on {won.Groups[2].Value}";
                            if (cleanedExplanation.Contains(part, StringComparison.Ordinal)) continue; // already said
                        }
                        else if (trapped.Success && !LineTakesOnNamedSquare($"wins {trapped.Groups[1].Value} on {trapped.Groups[2].Value}", firstMove, pvs))
                            continue;
                        if (!kept.Contains(part)) kept.Add(part);
                    }
                    threatsText = string.Join(", ", kept);
                }

                // Every claim refuted: fall back to the usual evaluation wording rather than nothing.
                if (string.IsNullOrWhiteSpace(cleanedExplanation) && !string.IsNullOrWhiteSpace(unfiltered))
                    cleanedExplanation = LineMaterialOutcome.DescribeEvaluationAfter(firstMove, completeFen, evaluation) ?? "";
            }

            // Nothing but the standing, or a label that fits any move: say what the move is for. A mistake
            // keeps its standing, which is what's wrong with it.
            if (showExplanation && string.IsNullOrEmpty(overrideExplanation) && !forcedMateLine &&
                (string.IsNullOrWhiteSpace(cleanedExplanation) || cleanedExplanation.Split(", ").All(PlainLabel.IsMatch)) &&
                !LineMaterialOutcome.IsMistakeNextToBest(evaluation, bestEvaluation, completeFen))
            {
                bool standing = string.IsNullOrWhiteSpace(cleanedExplanation) || Standing.IsMatch(cleanedExplanation);
                string? purpose = LinePurpose.Describe(completeFen, pvs.FirstOrDefault(p => p.Split(' ')[0] == firstMove)
                    ?.Split(' ', StringSplitOptions.RemoveEmptyEntries), labelled: !standing);
                if (purpose != null)
                    cleanedExplanation = standing ? purpose : $"{cleanedExplanation}, {purpose}";
                // "winning position | threatens checkmate on g7": the threat is the explanation.
                else if (standing && !string.IsNullOrEmpty(threatsText + defensesText) && !cleanedExplanation.Contains("losing", StringComparison.Ordinal) &&
                         !cleanedExplanation.Contains("disadvantage", StringComparison.Ordinal))
                    cleanedExplanation = "";
            }

            // Filter threats whose meaning the explanation already gives (it's richer; don't show
            // both). Against the explanation as shown: a claim dropped above no longer covers one
            // (Rd8+ Qxd8 "forks king and queen" is refuted, so "gives check" stays).
            if (!string.IsNullOrEmpty(threatsText))
                threatsText = FilterRedundantThreats(threatsText, cleanedExplanation);

            // Whatever came before it was dropped: "sets up discovered check (Bd4+)", not "then …".
            cleanedExplanation = System.Text.RegularExpressions.Regex.Replace(cleanedExplanation, "^then (?=(discovered|double) check)", "sets up ");

            // Say what is given: "decoy sacrifice (bishop)", as in the mating lines.
            if (firstMove.Length >= 4 &&
                System.Text.RegularExpressions.Regex.IsMatch(cleanedExplanation, @"(^|, )decoy sacrifice(,|$)"))
            {
                PieceType given = PieceHelper.GetPieceType(ChessBoard.FromFEN(completeFen).GetPiece('8' - firstMove[1], firstMove[0] - 'a'));
                cleanedExplanation = System.Text.RegularExpressions.Regex.Replace(cleanedExplanation, @"(^|, )decoy sacrifice(?=,|$)",
                    $"$1decoy sacrifice ({ChessUtilities.GetPieceName(given)})");
            }

            return (cleanedExplanation, threatsText, defensesText);
        }

        private static readonly System.Text.RegularExpressions.Regex Standing = new(
            "^((winning|losing|equal) position|slight edge|clear advantage|(slight|clear) disadvantage|improves (endgame )?position)$",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>Only the evaluation in words ("winning position"): nothing about the move.</summary>
        internal static bool IsStanding(string explanation) => Standing.IsMatch(explanation);

        private static readonly System.Text.RegularExpressions.Regex PlainLabel = new(
            "^((winning|losing|equal) position|slight edge|clear advantage|(slight|clear) disadvantage|improves (endgame )?position|controls center|" +
            "activates (knight|bishop|rook|queen)|[a-h]-pawn break|advances [a-h]-pawn)$",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly System.Text.RegularExpressions.Regex LineTactic = new(
            @"^(decoys |decoy sacrifice$|deflects |forces interference|lets [a-h]-pawn promote|[a-h]-pawn promotes in|removes defender|wins pinned|skewers |forks |royal fork|discovered |sets up )",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly System.Text.RegularExpressions.Regex AttackClaim = new(
            // Not "decoy sacrifice": a decoy is meant to be taken.
            @"^(attacks |creates threat on |threatens |traps |forks |forking |skewers |pins |double attack|x-ray attack|overloads |wins \w+ on |\w+ on [a-h][1-8] is trapped)",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        private static bool IsAttackClaim(string part) => AttackClaim.IsMatch(part);

        private static readonly System.Text.RegularExpressions.Regex ClaimedGain = new(
            @"^(winning |wins \w+ on [a-h][1-8]|traps |overloads |removes defender|\w+ on [a-h][1-8] is trapped)",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        private static bool IsClaimedGain(string part) => ClaimedGain.IsMatch(part);

        /// <summary>
        /// "wins pawn on e4" and the mover's side of the line does capture on e4 within its first
        /// three moves (…Qd4 Bc3 Qxe4): the threat came true.
        /// </summary>
        private static bool LineTakesOnNamedSquare(string part, string move, List<string>? pvs)
        {
            var sq = System.Text.RegularExpressions.Regex.Match(part, @"^wins \w+ on ([a-h][1-8])");
            if (!sq.Success) return false;
            var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return plies != null && plies.Where((_, i) => i % 2 == 0).Take(3)
                .Any(m => m.Length >= 4 && m.Substring(2, 2) == sq.Groups[1].Value);
        }

        /// <summary>
        /// A threat part ("attacks bishop on g7") names a square the piece <paramref name="move"/>
        /// moved now hits; a part without a square is taken to be about the moved piece.
        /// </summary>
        private static bool MovedPieceMakesThreat(string part, string move, string fen)
        {
            var sq = System.Text.RegularExpressions.Regex.Match(part, @" on ([a-h][1-8])");
            if (!sq.Success) return true;
            try
            {
                string[] parts = fen.Split(' ');
                var board = ChessBoard.FromFEN(fen);
                string castling = parts.Length > 2 ? parts[2] : "-", ep = parts.Length > 3 ? parts[3] : "-";
                ChessRulesService.ApplyUciMove(board, move, ref castling, ref ep);
                int row = '8' - move[3], col = move[2] - 'a';
                string t = sq.Groups[1].Value;
                return ChessUtilities.CanAttackSquare(board, row, col, board.GetPiece(row, col), '8' - t[1], t[0] - 'a');
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "ConsoleOutputFormatter.MovedPieceMakesThreat"); return true; }
        }

        /// <summary>The line's reply captures on the square <paramref name="move"/> moved to.</summary>
        private static bool ReplyTakesMovedPiece(string move, List<string>? pvs)
        {
            if (move.Length < 4) return false;
            var plies = pvs?.FirstOrDefault(p => p.Split(' ')[0] == move)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return plies != null && plies.Length >= 2 && plies[1].Length >= 4 && plies[1].Substring(2, 2) == move.Substring(2, 2);
        }

        /// <summary>Name of the piece <paramref name="uciMove"/> captures ("pawn"…), or "" for a quiet move.</summary>
        private static string CapturedPieceName(string uciMove, string fen)
        {
            try
            {
                if (uciMove.Length < 4) return "";
                char victim = ChessBoard.FromFEN(fen).GetPiece('8' - uciMove[3], uciMove[2] - 'a');
                if (victim == '.')
                {
                    // en passant: a pawn moving diagonally to the empty e.p. square
                    string[] p = fen.Split(' ');
                    bool pawn = char.ToLowerInvariant(ChessBoard.FromFEN(fen).GetPiece('8' - uciMove[1], uciMove[0] - 'a')) == 'p';
                    return pawn && p.Length > 3 && p[3] == uciMove.Substring(2, 2) ? "pawn" : "";
                }
                return ChessUtilities.GetPieceName(PieceHelper.GetPieceType(victim));
            }
            catch (Exception ex) { CrashLogger.LogHandled(ex, "ConsoleOutputFormatter.CapturedPieceName"); return ""; }
        }

        /// <summary>"Mate in N" in the side to move's favour (the eval string is White's view).</summary>
        private static bool MoverMates(string evaluation, string fen)
        {
            if (!Score.TryParse(evaluation, out var score) || score.Mate is not int mate) return false;
            bool moverWhite = fen.Split(' ') is { Length: > 1 } f && f[1] == "w";
            return moverWhite != (mate < 0);
        }

        /// <summary>Removes ", "-separated parts matching <paramref name="drop"/>.</summary>
        private static string DropParts(string text, Func<string, bool> drop)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return string.Join(", ", text.Split(ThreatListSeparator, StringSplitOptions.None).Where(p => !drop(p.Trim())));
        }

        /// <summary>
        /// The label of a best move that is the only one keeping the position: "only saving move",
        /// "only winning move" when the side to move is already decisively better (+1.50 or more),
        /// otherwise "only good move".
        /// </summary>
        private static string OnlyMoveLabel(string evaluation, string fen, bool isSavingMove)
        {
            if (isSavingMove) return "⚡ only saving move";
            double? best = MovesExplanation.ParseEvaluation(evaluation);
            double sideEval = 0.0;
            if (best.HasValue)
            {
                var parts = fen.Split(' ');
                bool whiteToMove = parts.Length > 1 && parts[1] == "w";
                sideEval = whiteToMove ? best.Value : -best.Value;
            }
            return sideEval >= 1.50 ? "⚡ only winning move" : "⚡ only good move";
        }

        public void DisplayMoveLine(
            string label,
            string sanMove,
            string evaluation,
            string completeFen,
            string explanation,
            string threatsText,
            string defensesText,
            Color headerForeColor,
            Color defaultExplanationColor,
            bool isOnlyWinningMove = false,
            bool isSavingMove = false,
            (string label, string symbol, Color color)? classification = null,
            string? pvUciLine = null)
        {
            // Display header with foreground color only (no background highlight)
            // Include classification symbol if provided (e.g., "??" for Blunder)
            string classificationSuffix = "";
            if (classification.HasValue && !string.IsNullOrEmpty(classification.Value.symbol))
            {
                classificationSuffix = $" {classification.Value.symbol}";
            }
            // Eval in distinctive color — clickable to insert PV (replaces [See line])
            Color evalColor = GetThemeColor(Color.FromArgb(180, 230, 80), Color.FromArgb(34, 130, 46));
            if (!string.IsNullOrEmpty(pvUciLine))
            {
                int markerStart = richTextBox.TextLength;
                int markerLength = AppendTextWithFormat($"{evaluation}", richTextBox.BackColor, evalColor, FontStyle.Bold | FontStyle.Underline);
                _markers.Add(new ClickMarker { Start = markerStart, Length = markerLength, Action = ClickAction.InsertPv, PvUci = pvUciLine, Fen = completeFen });
            }
            else
            {
                AppendTextWithFormat($"{evaluation}", richTextBox.BackColor, evalColor, FontStyle.Bold);
            }
            const int MaxPlyDisplay = 10;
            var plyTokens = sanMove.Split(' ');
            if (plyTokens.Length > MaxPlyDisplay)
            {
                string truncated = string.Join(" ", plyTokens.Take(MaxPlyDisplay));
                string remaining = string.Join(" ", plyTokens.Skip(MaxPlyDisplay));
                AppendTextWithFormat($" {truncated}{classificationSuffix} ", richTextBox.BackColor, headerForeColor, FontStyle.Bold);
                int ellipsisStart = richTextBox.TextLength;
                AppendTextWithFormat("...", richTextBox.BackColor, headerForeColor, FontStyle.Bold);
                _markers.Add(new ClickMarker { Start = ellipsisStart, Length = 3, Action = ClickAction.ExpandLine, FullLine = remaining });
            }
            else
            {
                AppendTextWithFormat($" {sanMove}{classificationSuffix}", richTextBox.BackColor, headerForeColor, FontStyle.Bold);
            }

            AppendTextWithFormat(Environment.NewLine, richTextBox.BackColor, headerForeColor, FontStyle.Regular);

            // explanation/threatsText/defensesText arrive precomputed (ComputeMoveLineContent),
            // already cleaned/filtered — see that method for what used to run inline here.
            // An only move gets its line even with nothing else to say about it.
            if (!string.IsNullOrEmpty(explanation) || !string.IsNullOrEmpty(threatsText) || !string.IsNullOrEmpty(defensesText) || isOnlyWinningMove)
            {
                ResetBackground();

                // Use default explanation color (new v2.5 classification handles quality indicators)
                Color explanationColor = defaultExplanationColor;
                string cleanedExplanation = explanation;

                // Build the explanation line
                if (!string.IsNullOrEmpty(cleanedExplanation))
                {
                    // Add "only winning/saving/good move" indicator if applicable
                    string criticalPrefix = isOnlyWinningMove
                        ? OnlyMoveLabel(evaluation, completeFen, isSavingMove) + ", "
                        : "";

                    // Add classification label if provided (e.g., "BLUNDER" for second/third best when only winning move)
                    if (classification.HasValue && !string.IsNullOrEmpty(classification.Value.label))
                    {
                        AppendTextWithFormat($"  → ", richTextBox.BackColor, explanationColor, FontStyle.Italic);
                        AppendTextWithFormat($"{classification.Value.label.ToUpperInvariant()} ", richTextBox.BackColor, classification.Value.color, FontStyle.Bold);
                        AppendTextWithFormat($"{cleanedExplanation}", richTextBox.BackColor, explanationColor, FontStyle.Italic);
                    }
                    else
                    {
                        AppendTextWithFormat($"  → {criticalPrefix}{cleanedExplanation}",
                            richTextBox.BackColor, explanationColor, FontStyle.Italic);
                    }

                    // Add defenses on same line if present (before threats)
                    if (!string.IsNullOrEmpty(defensesText))
                    {
                        AppendTextWithFormat(" | ", richTextBox.BackColor, GetThemeColor(Color.Gray, Color.DarkSlateGray), FontStyle.Regular);
                        AppendTextWithFormat($"🛡 {defensesText}", richTextBox.BackColor, GetThemeColor(Color.FromArgb(88, 144, 184), Color.FromArgb(32, 88, 140)), FontStyle.Regular);
                    }

                    // Add threats on same line if present
                    if (!string.IsNullOrEmpty(threatsText))
                    {
                        AppendTextWithFormat(" | ", richTextBox.BackColor, GetThemeColor(Color.Gray, Color.DarkSlateGray), FontStyle.Regular);
                        AppendTextWithFormat($"⚔ {threatsText}", richTextBox.BackColor, GetThemeColor(Color.FromArgb(100, 126, 154), Color.FromArgb(60, 82, 108)), FontStyle.Regular);
                    }

                    AppendTextWithFormat(Environment.NewLine, richTextBox.BackColor, explanationColor, FontStyle.Regular);
                }
                else if (!string.IsNullOrEmpty(defensesText) || !string.IsNullOrEmpty(threatsText) || isOnlyWinningMove || classification.HasValue)
                {
                    // No explanation but we have defenses/threats, only winning move, or classification
                    AppendTextWithFormat($"  → ", richTextBox.BackColor, explanationColor, FontStyle.Italic);

                    // Show classification label if provided (e.g., "BLUNDER" for second/third best)
                    if (classification.HasValue && !string.IsNullOrEmpty(classification.Value.label))
                    {
                        AppendTextWithFormat($"{classification.Value.label.ToUpperInvariant()}", richTextBox.BackColor, classification.Value.color, FontStyle.Bold);
                        if (!string.IsNullOrEmpty(defensesText) || !string.IsNullOrEmpty(threatsText))
                        {
                            AppendTextWithFormat(" | ", richTextBox.BackColor, GetThemeColor(Color.Gray, Color.DarkSlateGray), FontStyle.Regular);
                        }
                    }
                    // Show "only winning/saving move" first if applicable
                    else if (isOnlyWinningMove)
                    {
                        AppendTextWithFormat(OnlyMoveLabel(evaluation, completeFen, isSavingMove), richTextBox.BackColor, explanationColor, FontStyle.Italic);
                        if (!string.IsNullOrEmpty(defensesText) || !string.IsNullOrEmpty(threatsText))
                        {
                            AppendTextWithFormat(" | ", richTextBox.BackColor, GetThemeColor(Color.Gray, Color.DarkSlateGray), FontStyle.Regular);
                        }
                    }

                    if (!string.IsNullOrEmpty(defensesText))
                    {
                        AppendTextWithFormat($"🛡 {defensesText}", richTextBox.BackColor, GetThemeColor(Color.FromArgb(88, 144, 184), Color.FromArgb(32, 88, 140)), FontStyle.Regular);
                        if (!string.IsNullOrEmpty(threatsText))
                        {
                            AppendTextWithFormat(" | ", richTextBox.BackColor, GetThemeColor(Color.Gray, Color.DarkSlateGray), FontStyle.Regular);
                        }
                    }

                    if (!string.IsNullOrEmpty(threatsText))
                    {
                        AppendTextWithFormat($"⚔ {threatsText}", richTextBox.BackColor, GetThemeColor(Color.FromArgb(100, 126, 154), Color.FromArgb(60, 82, 108)), FontStyle.Regular);
                    }

                    AppendTextWithFormat(Environment.NewLine, richTextBox.BackColor, explanationColor, FontStyle.Regular);
                }
            }

            ResetFormatting();
        }

        /// <summary>
        /// Gets threat descriptions for a specific move
        /// </summary>
        private static string GetThreatsForMove(string completeFen, string move)
        {
            try
            {
                string[] fenParts = completeFen.Split(' ');
                bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";

                ChessBoard board = ChessBoard.FromFEN(completeFen);
                var threats = ThreatDetection.AnalyzeThreatsAfterMove(board, move, whiteToMove);

                if (threats.Count > 0)
                {
                    return string.Join(", ", threats.Select(t => t.Description));
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Threats for move", $"{move} @ {completeFen}");
            }

            return "";
        }

        /// <summary>
        /// Gets defense descriptions for a specific move
        /// </summary>
        private static string GetDefensesForMove(string completeFen, string move)
        {
            try
            {
                string[] fenParts = completeFen.Split(' ');
                bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";

                ChessBoard board = ChessBoard.FromFEN(completeFen);
                var defenses = DefenseDetection.AnalyzeDefensesAfterMove(board, move, whiteToMove);

                if (defenses.Count > 0)
                {
                    return string.Join(", ", defenses.Select(d => d.Description));
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Defences for move", $"{move} @ {completeFen}");
            }

            return "";
        }

        /// <summary>
        /// Formats evaluation string (win percentage removed - WDL replaces it)
        /// </summary>
        public static string FormatEvaluation(string evaluation)
        {
            // Format mate scores to be more readable
            // "Mate in +3" -> "Mate in 3" (White mates); "Mate in -3" keeps its sign (Black mates).
            if (Score.TryParse(evaluation, out var score) && score.Mate is int mateIn && mateIn != 0)
                return $"Mate in {mateIn}";
            return evaluation;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private void SuspendDrawing() => SendMessage(richTextBox.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        private void ResumeDrawing()  { SendMessage(richTextBox.Handle, 0x000B, new IntPtr(1), IntPtr.Zero); richTextBox.Refresh(); }

        /// <summary>
        /// Appends text with specific formatting. Returns the number of characters appended.
        /// </summary>
        private int AppendTextWithFormat(string text, Color backColor, Color foreColor, FontStyle fontStyle)
        {
            richTextBox.SelectionBackColor = backColor;
            richTextBox.SelectionColor = foreColor;
            richTextBox.SelectionFont = new Font(richTextBox.Font, fontStyle);
            richTextBox.AppendText(text);
            richTextBox.SelectionFont = new Font(richTextBox.Font, FontStyle.Regular);
            return text.Length;
        }

        /// <summary>
        /// Gets theme-aware color (darker colors for light mode, lighter for dark mode)
        /// </summary>
        private Color GetThemeColor(Color darkModeColor, Color lightModeColor)
        {
            bool isDarkMode = ThemeService.IsDarkTheme(config?.Theme);
            return isDarkMode ? darkModeColor : lightModeColor;
        }

        /// <summary>
        /// Resets background to default
        /// </summary>
        private void ResetBackground()
        {
            richTextBox.SelectionBackColor = richTextBox.BackColor;
        }

        /// <summary>
        /// Removes redundant check-related phrases from explanation when they're already in threats
        /// </summary>
        private static string RemoveRedundantCheckPhrases(string explanation)
        {
            if (string.IsNullOrEmpty(explanation))
                return explanation;

            // Phrases to remove (they'll be covered by the threats section)
            string[] redundantPhrases = new[]
            {
                "check with attack",
                "gives check",
                ", check",
                "check, "
            };

            string result = explanation;
            foreach (var phrase in redundantPhrases)
            {
                result = result.Replace(phrase, "", StringComparison.OrdinalIgnoreCase);
            }

            // Clean up any resulting artifacts (double commas, trailing commas, etc.)
            result = CleanupExplanationArtifacts(result);

            return result;
        }

        /// <summary>
        /// Removes redundant passed pawn phrases (keeps the more specific one)
        /// </summary>
        private static string RemoveRedundantPassedPawnPhrases(string explanation)
        {
            if (string.IsNullOrEmpty(explanation))
                return explanation;

            // If we have both "advances passed pawn" and "creates (dangerous) passed pawn", keep only one
            bool hasAdvances = explanation.Contains("advances passed pawn", StringComparison.OrdinalIgnoreCase);
            bool hasCreates = explanation.Contains("creates dangerous passed pawn", StringComparison.OrdinalIgnoreCase) ||
                              explanation.Contains("creates passed pawn", StringComparison.OrdinalIgnoreCase);

            if (hasAdvances && hasCreates)
            {
                // Keep "creates dangerous passed pawn" as it's more specific, remove "advances passed pawn"
                string result = explanation.Replace("advances passed pawn", "", StringComparison.OrdinalIgnoreCase);
                return CleanupExplanationArtifacts(result);
            }

            return explanation;
        }

        /// <summary>
        /// Removes threats whose meaning is already expressed in the explanation.
        /// The explanation wins — it's richer. Don't show both.
        /// </summary>
        private static readonly string[] ThreatListSeparator = { ", " };

        private static string FilterRedundantThreats(string threatsText, string explanation)
        {
            if (string.IsNullOrEmpty(threatsText) || string.IsNullOrEmpty(explanation))
                return threatsText;

            var parts = threatsText.Split(ThreatListSeparator, StringSplitOptions.RemoveEmptyEntries);
            var kept = parts.Where(t => !IsThreatRedundantWithExplanation(t, explanation)).ToArray();
            return string.Join(", ", kept);
        }

        private static bool IsThreatRedundantWithExplanation(string threat, string explanation)
        {
            // "gives check" / "gives checkmate" — redundant if explanation already mentions check
            if (threat.Contains("check", StringComparison.OrdinalIgnoreCase))
                // (not "sets up discovered check" or "then double check (Nxf8+)": that one comes later).
                // A fork of the king is a check too ("forks king and rook").
                return System.Text.RegularExpressions.Regex.Replace(explanation, "(sets up|then|en passant with) (discovered|double) check", "").Contains("check", StringComparison.OrdinalIgnoreCase) ||
                       (threat == "gives check" && NamedInTactic(explanation, "king") &&
                        System.Text.RegularExpressions.Regex.IsMatch(explanation, @"(?:forks|fork \().*\bking\b"));

            // "attacks [piece] on [square]" — redundant if explanation says "threat on [piece]" or "attacks [piece]"
            if (threat.StartsWith("attacks ", StringComparison.OrdinalIgnoreCase))
            {
                // Extract piece name: "attacks bishop on e5" → "bishop"
                var words = threat.Split(' ');
                if (words.Length >= 2)
                {
                    string pieceName = words[1];
                    // "attacks pawn on b7" covers the pawn on b7, not the one on d5.
                    string square = words.Length >= 4 ? words[3] : "";
                    return explanation.Contains($"threat on {pieceName}", StringComparison.OrdinalIgnoreCase) ||
                           System.Text.RegularExpressions.Regex.IsMatch(explanation, $@"attacks {pieceName}(?! on )|attacks {pieceName} on {square}\b") ||
                           // …or names it in a tactic: "forks king and knight", "skewers bishop",
                           // "pins rook to king", "traps queen", "discovered attack on knight".
                           NamedInTactic(explanation, pieceName);
                }
            }

            // "forks rook and king" — redundant if the explanation names the same fork, in any order
            // ("forks king and rook", "royal fork (king and queen)").
            var fork = System.Text.RegularExpressions.Regex.Match(threat, @"^forks (\w+) and (\w+)$");
            if (fork.Success)
            {
                var pair = new HashSet<string> { fork.Groups[1].Value, fork.Groups[2].Value };
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(explanation,
                             @"(?:forks|forking|royal fork \(|family fork \() ?(\w+),? and (\w+)"))
                    if (pair.SetEquals(new[] { m.Groups[1].Value, m.Groups[2].Value })) return true;
            }

            // "pins [piece] on [square] to [piece]" — redundant if explanation already mentions pinning that piece
            if (threat.StartsWith("pins ", StringComparison.OrdinalIgnoreCase))
            {
                // Extract pinned piece name: "pins knight on f6 to queen" → "knight"
                var words = threat.Split(' ');
                if (words.Length >= 2)
                {
                    string pieceName = words[1];
                    return explanation.Contains($"pins {pieceName}", StringComparison.OrdinalIgnoreCase);
                }
            }

            return false;
        }

        /// <summary>The explanation names <paramref name="piece"/> as the target of a fork, skewer, pin,
        /// trap or discovered attack.</summary>
        private static bool NamedInTactic(string explanation, string piece) =>
            explanation.Split(ThreatListSeparator, StringSplitOptions.None).Any(part =>
                System.Text.RegularExpressions.Regex.IsMatch(part.Trim(),
                    $@"^(?:forks .*\b{piece}\b|(?:royal|family) fork \(.*\b{piece}\b|skewers {piece}\b|pins {piece}\b|traps {piece}\b|discovered attack on {piece}\b)"));

        /// <summary>
        /// Cleans up artifacts from phrase removal (double commas, etc.)
        /// </summary>
        private static string CleanupExplanationArtifacts(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            string result = text;
            result = System.Text.RegularExpressions.Regex.Replace(result, @",\s*,", ",");
            result = System.Text.RegularExpressions.Regex.Replace(result, @"^\s*,\s*", "");
            result = System.Text.RegularExpressions.Regex.Replace(result, @",\s*$", "");
            result = System.Text.RegularExpressions.Regex.Replace(result, @"\|\s*\|", "|");
            result = System.Text.RegularExpressions.Regex.Replace(result, @"^\s*\|\s*", "");
            result = System.Text.RegularExpressions.Regex.Replace(result, @"\s*\|\s*$", "");
            result = result.Trim();

            return result;
        }

        /// <summary>
        /// Resets all formatting to default
        /// </summary>
        public void ResetFormatting()
        {
            richTextBox.SelectionBackColor = richTextBox.BackColor;
            richTextBox.SelectionColor = richTextBox.ForeColor;
            richTextBox.SelectionFont = new Font(richTextBox.Font, FontStyle.Regular);
        }

        /// <summary>
        /// Calculate win probability from centipawn evaluation using logistic function
        /// Standard formula used by Chess.com, Lichess, and most analysis tools
        /// </summary>
        /// <param name="evalInPawns">Evaluation in pawns (e.g., +0.50 for half pawn advantage)</param>
        /// <returns>Win probability from 0.0 to 1.0</returns>
        private static double CalculateWinProbability(double evalInPawns)
            => MoveQualityAnalyzer.WinProbability(evalInPawns); // one curve for panel labels and Game Review

        /// <summary>
        /// Check if an enemy pawn can capture on the given square
        /// </summary>
        private static bool CanEnemyPawnCapture(ChessBoard board, int row, int col, bool weAreWhite)
        {
            // Enemy pawns capture diagonally
            // If we are White, enemy is Black - black pawns move DOWN (row increases) and capture diagonally
            // If we are Black, enemy is White - white pawns move UP (row decreases) and capture diagonally

            if (weAreWhite)
            {
                // Black pawns capture from row-1 (above) to row
                // Check squares at (row-1, col-1) and (row-1, col+1) for black pawns
                if (row > 0)
                {
                    if (col > 0 && board.GetPiece(row - 1, col - 1) == 'p') return true;
                    if (col < 7 && board.GetPiece(row - 1, col + 1) == 'p') return true;
                }
            }
            else
            {
                // White pawns capture from row+1 (below) to row
                // Check squares at (row+1, col-1) and (row+1, col+1) for white pawns
                if (row < 7)
                {
                    if (col > 0 && board.GetPiece(row + 1, col - 1) == 'P') return true;
                    if (col < 7 && board.GetPiece(row + 1, col + 1) == 'P') return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Check if a move is a Brilliant move (Chess.com criteria)
        /// Brilliant = piece sacrifice where you're not in a bad position after and weren't already winning
        /// Supports both CAPTURE sacrifices (Nxf7 where knight is lost) and IMPLICIT sacrifices
        /// (Qh5 leaving a bishop hanging, Ng6+ leaving knight en prise)
        /// </summary>
        /// <param name="fen">Position before the move</param>
        /// <param name="uciMove">The move in UCI notation (e.g., "e2e4")</param>
        /// <param name="evalAfter">Evaluation after the move (in pawns)</param>
        /// <param name="evalBefore">Evaluation before the move (in pawns), can be null</param>
        /// <param name="pvs">Lines starting with the move, when known: material won back by the
        /// mover's next move was never given (…Qxa1 Rxa1 Rxb5 takes the queen back and a rook).</param>
        /// <returns>Tuple of (isBrilliant, explanation) - explanation describes the sacrifice</returns>
        internal static (bool isBrilliant, string? explanation) IsBrilliantMove(string fen, string uciMove, double evalAfter, double? evalBefore,
            List<string>? pvs = null)
        {
            try
            {
                // Parse FEN to get board and whose turn
                string[] fenParts = fen.Split(' ');
                bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";

                if (LineMaterialOutcome.NetOnceSettled(uciMove, fen, pvs) is >= 0) return (false, null);

                // Condition: Wasn't already completely winning (decisive advantage = > 1.50)
                // If we were already +2.0 or better, it's not brilliant - we were winning anyway
                if (evalBefore.HasValue)
                {
                    if (whiteToMove && evalBefore.Value >= 2.0) return (false, null);
                    if (!whiteToMove && evalBefore.Value <= -2.0) return (false, null);
                }

                // Condition: Not in a bad position after the move
                // "Bad position" = clearly losing (< -0.70 for White, > +0.70 for Black)
                if (whiteToMove && evalAfter < -0.70) return (false, null);
                if (!whiteToMove && evalAfter > 0.70) return (false, null);

                // Parse the move
                if (uciMove.Length < 4) return (false, null);

                int srcCol = uciMove[0] - 'a';
                int srcRow = 8 - (uciMove[1] - '0');
                int destCol = uciMove[2] - 'a';
                int destRow = 8 - (uciMove[3] - '0');

                ChessBoard board = ChessBoard.FromFEN(fen);
                char movingPiece = board.GetPiece(srcRow, srcCol);
                char targetPiece = board.GetPiece(destRow, destCol);

                // Check for CAPTURE sacrifice (piece takes lesser piece and gets recaptured)
                if (targetPiece != '.')
                {
                    return CheckCaptureSacrifice(board, movingPiece, targetPiece,
                        srcRow, srcCol, destRow, destCol, whiteToMove, evalAfter);
                }

                // Check for IMPLICIT sacrifice (non-capture that leaves pieces hanging)
                // Examples: Qh5 leaving bishop hanging, Ng6+ leaving knight en prise
                return CheckImplicitSacrifice(board, movingPiece,
                    srcRow, srcCol, destRow, destCol, whiteToMove, evalAfter);
            }
            catch
            {
                return (false, null);
            }
        }

        /// <summary>
        /// Check for capture sacrifice: piece captures lesser piece and gets recaptured
        /// Example: Nxf7 (knight takes pawn, knight gets captured)
        /// </summary>
        private static (bool isBrilliant, string? explanation) CheckCaptureSacrifice(
            ChessBoard board, char movingPiece, char targetPiece,
            int srcRow, int srcCol, int destRow, int destCol,
            bool whiteToMove, double evalAfter)
        {
            // The SACRIFICED piece must be a minor piece or better (value >= 3)
            PieceType movingType = PieceHelper.GetPieceType(movingPiece);
            int movingValue = ChessUtilities.GetPieceValue(movingType);

            // Pawn sacrifices don't count as "Brilliant"
            if (movingValue < 3) return (false, null);

            // CRITICAL: If we're capturing a piece worth MORE OR EQUAL to our piece,
            // it's NOT a sacrifice - it's a winning or even trade!
            PieceType capturedType = PieceHelper.GetPieceType(targetPiece);
            int capturedValue = ChessUtilities.GetPieceValue(capturedType);
            if (capturedValue >= movingValue) return (false, null);

            // Simulate the capture
            using var pooled = BoardPool.Rent(board);
            ChessBoard afterCapture = pooled.Board;
            afterCapture.SetPiece(srcRow, srcCol, '.');
            afterCapture.SetPiece(destRow, destCol, movingPiece);

            // Check if enemy has a PAWN that can recapture
            // Pawns are always worth less than minor pieces, so pawn recapture = not a sacrifice
            bool enemyPawnCanRecapture = CanEnemyPawnCapture(afterCapture, destRow, destCol, whiteToMove);
            if (enemyPawnCanRecapture) return (false, null);

            // Check if our piece is defended - if so, any recapture loses material for enemy
            bool ourPieceDefended = ChessUtilities.IsSquareDefended(afterCapture, destRow, destCol, whiteToMove);
            if (ourPieceDefended) return (false, null);

            // CRITICAL: Check for x-ray defense (battery/discovered recapture)
            // Example: Rxf4 with queen behind - if Qxf4, then Qxf4 wins the queen
            // If any enemy recapture would allow us to recapture profitably, it's not a sacrifice
            if (HasProfitableRecapture(afterCapture, destRow, destCol, movingValue, whiteToMove))
                return (false, null);

            // Finally check SEE - must lose material for it to be a sacrifice
            int seeValue = MoveEvaluation.StaticExchangeEvaluation(
                board, destRow, destCol, movingPiece, whiteToMove, srcRow, srcCol);

            // Must be a sacrifice (SEE < 0 means we lose material in the exchange)
            if (seeValue >= 0) return (false, null);

            // All conditions met - it's a Brilliant capture sacrifice!
            // Try to generate a specific deflection explanation (e.g., "deflects queen allowing checkmate")
            string? deflectionExplanation = GenerateDeflectionExplanation(
                afterCapture, destRow, destCol, movingPiece, whiteToMove);
            if (deflectionExplanation != null)
            {
                return (true, deflectionExplanation);
            }

            return GenerateBrilliantExplanation(movingType, whiteToMove, evalAfter);
        }

        /// <summary>
        /// Check if any enemy recapture would allow us to win material
        /// Covers multiple scenarios:
        /// 1. X-ray/battery: We recapture on same square (Rxf4, Qxf4, Qxf4)
        /// 2. Pin: Enemy piece is pinned, taking exposes bigger piece (Nxe4?? Bxd8)
        /// 3. Discovered attack: Enemy moving reveals our attack on their piece
        /// </summary>
        private static bool HasProfitableRecapture(ChessBoard afterCapture, int pieceRow, int pieceCol, int ourPieceValue, bool weAreWhite)
        {
            char ourPiece = afterCapture.GetPiece(pieceRow, pieceCol);

            // Find all enemy pieces that can capture our piece
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char enemyPiece = afterCapture.GetPiece(r, c);
                    if (enemyPiece == '.') continue;

                    bool enemyIsWhite = char.IsUpper(enemyPiece);
                    if (enemyIsWhite == weAreWhite) continue; // Not an enemy

                    // Can this enemy piece capture our piece?
                    if (!ChessUtilities.CanAttackSquare(afterCapture, r, c, enemyPiece, pieceRow, pieceCol))
                        continue;

                    PieceType enemyType = PieceHelper.GetPieceType(enemyPiece);
                    int enemyValue = ChessUtilities.GetPieceValue(enemyType);

                    // Simulate enemy capturing our piece
                    using var pooled2 = BoardPool.Rent(afterCapture);
                    ChessBoard afterEnemyCapture = pooled2.Board;
                    afterEnemyCapture.SetPiece(r, c, '.'); // Enemy leaves their square
                    afterEnemyCapture.SetPiece(pieceRow, pieceCol, enemyPiece); // Enemy takes our piece

                    // Check 1: Can we recapture on the same square profitably?
                    if (CanRecaptureOnSquare(afterEnemyCapture, pieceRow, pieceCol, enemyValue, ourPieceValue, weAreWhite))
                        return true;

                    // Check 2: Did enemy moving expose any of their pieces to capture?
                    // (This handles pins - e.g., knight was pinned to queen, now queen is exposed)
                    int exposedValue = GetMaxExposedPieceValue(afterCapture, afterEnemyCapture, r, c, weAreWhite);
                    if (exposedValue > 0)
                    {
                        // If we can capture something worth more than what we lost, it's not a sacrifice
                        // We lost ourPieceValue, we can capture exposedValue
                        if (exposedValue >= ourPieceValue)
                            return true;
                    }
                }
            }

            return false; // No profitable response found
        }

        /// <summary>
        /// Check if we can recapture on a square profitably
        /// </summary>
        private static bool CanRecaptureOnSquare(ChessBoard board, int row, int col, int enemyValueOnSquare, int ourLostValue, bool weAreWhite)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char ourPiece = board.GetPiece(r, c);
                    if (ourPiece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(ourPiece);
                    if (pieceIsWhite != weAreWhite) continue;

                    if (ChessUtilities.CanAttackSquare(board, r, c, ourPiece, row, col))
                    {
                        // We can recapture! Is it profitable?
                        // We lost ourLostValue, we gain enemyValueOnSquare
                        if (enemyValueOnSquare >= ourLostValue)
                            return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Get the max value of enemy pieces that became exposed after enemy moved from (fromRow, fromCol)
        /// This detects pins: if enemy knight was pinned to queen, moving the knight exposes the queen
        /// </summary>
        private static int GetMaxExposedPieceValue(ChessBoard beforeMove, ChessBoard afterMove, int fromRow, int fromCol, bool weAreWhite)
        {
            int maxExposed = 0;

            // Check all enemy pieces - did any become attackable after the enemy piece moved?
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char enemyPiece = afterMove.GetPiece(r, c);
                    if (enemyPiece == '.') continue;

                    bool enemyIsWhite = char.IsUpper(enemyPiece);
                    if (enemyIsWhite == weAreWhite) continue; // Not an enemy piece

                    // Was this piece NOT attackable before, but IS attackable now?
                    bool wasAttackable = ChessUtilities.IsSquareAttackedBy(beforeMove, r, c, weAreWhite);
                    bool isAttackable = ChessUtilities.IsSquareAttackedBy(afterMove, r, c, weAreWhite);

                    if (!wasAttackable && isAttackable)
                    {
                        // This piece became exposed!
                        PieceType exposedType = PieceHelper.GetPieceType(enemyPiece);
                        int exposedValue = ChessUtilities.GetPieceValue(exposedType);
                        if (exposedValue > maxExposed)
                            maxExposed = exposedValue;
                    }
                }
            }

            return maxExposed;
        }

        /// <summary>
        /// Check for implicit sacrifice: non-capture that leaves pieces hanging
        /// Examples:
        /// - Qh5 threatening mate while leaving bishop on f4 undefended
        /// - Ng6+ giving check while the knight is en prise
        ///
        /// NOT implicit sacrifices (tactical threats):
        /// - Rd6 attacking queen while knight hangs (opponent can't take knight without losing queen)
        /// - Discovered attack where piece "hangs" but reveals attack on bigger piece
        /// </summary>
        private static (bool isBrilliant, string? explanation) CheckImplicitSacrifice(
            ChessBoard board, char movingPiece,
            int srcRow, int srcCol, int destRow, int destCol,
            bool whiteToMove, double evalAfter)
        {
            // Apply the move to see the resulting position
            using var pooled = BoardPool.Rent(board);
            ChessBoard afterMove = pooled.Board;
            afterMove.SetPiece(srcRow, srcCol, '.');
            afterMove.SetPiece(destRow, destCol, movingPiece);

            // Handle castling - need to also move the rook!
            // Castling is detected by king moving 2 squares horizontally
            if (char.ToUpperInvariant(movingPiece) == 'K' && Math.Abs(destCol - srcCol) == 2)
            {
                int rookRow = srcRow; // Same row as king
                if (destCol > srcCol) // Kingside (O-O): king goes right
                {
                    // Rook moves from h-file (col 7) to f-file (col 5)
                    char rook = afterMove.GetPiece(rookRow, 7);
                    afterMove.SetPiece(rookRow, 7, '.');
                    afterMove.SetPiece(rookRow, 5, rook);
                }
                else // Queenside (O-O-O): king goes left
                {
                    // Rook moves from a-file (col 0) to d-file (col 3)
                    char rook = afterMove.GetPiece(rookRow, 0);
                    afterMove.SetPiece(rookRow, 0, '.');
                    afterMove.SetPiece(rookRow, 3, rook);
                }
            }

            // Handle pawn promotion
            if (movingPiece == 'P' && destRow == 0)
                afterMove.SetPiece(destRow, destCol, 'Q');
            else if (movingPiece == 'p' && destRow == 7)
                afterMove.SetPiece(destRow, destCol, 'q');

            // Check if this move gives check - if so, hanging pieces (other than checking piece)
            // are not truly en prise because opponent must deal with check first
            int enemyKingRow = -1, enemyKingCol = -1;
            char enemyKing = whiteToMove ? 'k' : 'K';
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (afterMove.GetPiece(r, c) == enemyKing)
                    {
                        enemyKingRow = r;
                        enemyKingCol = c;
                        break;
                    }
                }
                if (enemyKingRow >= 0) break;
            }

            bool movesGivesCheck = enemyKingRow >= 0 &&
                ChessUtilities.IsSquareAttackedBy(afterMove, enemyKingRow, enemyKingCol, whiteToMove);

            // Find all our pieces that are now hanging (undefended and can be captured)
            // A piece is "hanging" if:
            // 1. It's our piece (value >= 3 for brilliant consideration)
            // 2. It's not defended by any of our pieces
            // 3. It CAN be captured by an enemy piece

            (int row, int col, char piece, int value)? hangingPiece = null;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = afterMove.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != whiteToMove) continue; // Not our piece

                    PieceType pieceType = PieceHelper.GetPieceType(piece);
                    int pieceValue = ChessUtilities.GetPieceValue(pieceType);

                    // Only consider minor pieces or better (value >= 3)
                    if (pieceValue < 3) continue;

                    // Check if this piece is defended by us
                    bool isDefended = IsSquareDefendedExcluding(afterMove, r, c, whiteToMove, r, c);
                    if (isDefended) continue; // Piece is defended, not hanging

                    // Check if enemy can LEGALLY capture this piece.
                    // Raw attack detection (IsSquareAttackedBy) is not enough — a pinned attacker
                    // shows up as "attacking" the square but cannot legally move.
                    // Example: Bg7 pins to Kg8 by Rg1 — Bg7 "attacks" d4 and h6 but cannot capture
                    // because doing so would expose Kg8 to the rook. Without this check, Qd4 and
                    // Rh6 are falsely detected as brilliant sacrifices.
                    bool canBeCaptured = CanBeLegallyCaptured(afterMove, r, c, !whiteToMove);
                    if (!canBeCaptured) continue; // Enemy has no legal capture

                    // If the move gives check, only pieces DELIVERING check are truly hanging
                    // (because taking them addresses the check). Other pieces aren't en prise
                    // since opponent must deal with check first, giving us time to defend.
                    // Example: O-O-O+ gives check via rook, queen elsewhere isn't truly hanging
                    if (movesGivesCheck && enemyKingRow >= 0)
                    {
                        bool deliversCheck = ChessUtilities.CanAttackSquare(afterMove, r, c, piece, enemyKingRow, enemyKingCol);
                        if (!deliversCheck) continue; // Piece not giving check, not truly hanging
                    }

                    // Check if this piece was ALREADY hanging before the move.
                    // If it was already undefended and legally capturable, the move didn't create a sacrifice.
                    bool wasDefendedBefore = IsSquareDefendedExcluding(board, r, c, whiteToMove, r, c);
                    bool couldBeCapturedBefore = CanBeLegallyCaptured(board, r, c, !whiteToMove);
                    if (!wasDefendedBefore && couldBeCapturedBefore)
                        continue; // Piece was already hanging — not a new sacrifice

                    // This piece is hanging! Track the highest value one
                    if (hangingPiece == null || pieceValue > hangingPiece.Value.value)
                    {
                        hangingPiece = (r, c, piece, pieceValue);
                    }
                }
            }

            // No hanging pieces = not an implicit sacrifice
            if (hangingPiece == null) return (false, null);

            // CRITICAL: Check if this is just a tactical threat, not a true sacrifice
            // If the move attacks enemy pieces worth >= the hanging piece, opponent can't profitably take it
            // Examples: Rd6 attacks queen (9) while knight (3) hangs - not a sacrifice, it's a threat
            int maxThreatValue = GetMaxThreatValue(afterMove, srcRow, srcCol, destRow, destCol, whiteToMove);

            if (maxThreatValue >= hangingPiece.Value.value)
            {
                // The hanging piece is "protected" by a bigger threat - not a real sacrifice
                return (false, null);
            }

            // We found a hanging piece with no compensating threat - this is an implicit sacrifice!
            // Try to generate a specific tactical explanation (e.g., "if Qxb5 → Nc7+ wins the queen")
            string? tacticalExplanation = GenerateTacticalExplanation(
                afterMove, hangingPiece.Value.row, hangingPiece.Value.col,
                hangingPiece.Value.piece, whiteToMove);

            if (tacticalExplanation != null)
            {
                return (true, tacticalExplanation);
            }

            // Fallback to generic explanation
            PieceType sacrificedType = PieceHelper.GetPieceType(hangingPiece.Value.piece);
            return GenerateBrilliantExplanation(sacrificedType, whiteToMove, evalAfter, isImplicit: true);
        }

        /// <summary>
        /// Returns true if at least one piece of color <paramref name="byWhite"/> can LEGALLY capture
        /// the piece on (targetRow, targetCol) — i.e., the capture does not leave the capturing
        /// side's own king in check. Pinned attackers are correctly excluded.
        /// </summary>
        private static bool CanBeLegallyCaptured(ChessBoard board, int targetRow, int targetCol, bool byWhite)
        {
            // Locate the capturing side's king up-front (needed for legality check)
            char ownKing = byWhite ? 'K' : 'k';
            int kingRow = -1, kingCol = -1;
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    if (board.GetPiece(r, c) == ownKing) { kingRow = r; kingCol = c; }

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;
                    if (char.IsUpper(piece) != byWhite) continue;
                    if (!ChessUtilities.CanAttackSquare(board, r, c, piece, targetRow, targetCol)) continue;

                    // Simulate the capture and verify the capturing side's king is not in check
                    using var pooled = BoardPool.Rent(board);
                    ChessBoard testBoard = pooled.Board;
                    testBoard.SetPiece(r, c, '.');
                    testBoard.SetPiece(targetRow, targetCol, piece);

                    // If the king itself is capturing, its position changes
                    int kRow = (char.ToUpperInvariant(piece) == 'K') ? targetRow : kingRow;
                    int kCol = (char.ToUpperInvariant(piece) == 'K') ? targetCol : kingCol;

                    if (kRow < 0) continue; // No king found — skip
                    if (!ChessUtilities.IsSquareAttackedBy(testBoard, kRow, kCol, !byWhite))
                        return true; // Legal capture found
                }
            }
            return false;
        }

        /// <summary>
        /// Generate a specific tactical explanation for an implicit sacrifice.
        /// Looks for patterns like "if Qxb5 → Nc7+ wins the queen" (fork after capture).
        /// </summary>
        private static string? GenerateTacticalExplanation(
            ChessBoard afterMove, int hangingRow, int hangingCol, char hangingPiece, bool weAreWhite)
        {
            // Find the most valuable enemy piece that can capture the hanging piece
            (int row, int col, char piece)? bestCapture = null;
            int bestCaptureValue = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = afterMove.GetPiece(r, c);
                    if (piece == '.') continue;

                    // Skip king - can't "win" a king in a fork, we just give check
                    if (char.ToUpperInvariant(piece) == 'K') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite == weAreWhite) continue; // Not enemy piece

                    // Check if this enemy piece can capture the hanging piece
                    if (ChessUtilities.CanAttackSquare(afterMove, r, c, piece, hangingRow, hangingCol))
                    {
                        PieceType pieceType = PieceHelper.GetPieceType(piece);
                        int pieceValue = ChessUtilities.GetPieceValue(pieceType);

                        // Prefer higher value captures (queen taking is more committal)
                        if (pieceValue > bestCaptureValue)
                        {
                            bestCapture = (r, c, piece);
                            bestCaptureValue = pieceValue;
                        }
                    }
                }
            }

            if (bestCapture == null) return null;

            // Simulate the capture
            using var pooled = BoardPool.Rent(afterMove);
            ChessBoard afterCapture = pooled.Board;
            afterCapture.SetPiece(bestCapture.Value.row, bestCapture.Value.col, '.');
            afterCapture.SetPiece(hangingRow, hangingCol, bestCapture.Value.piece);

            // Find our king's position (for check detection)
            int enemyKingRow = -1, enemyKingCol = -1;
            char enemyKing = weAreWhite ? 'k' : 'K';
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (afterCapture.GetPiece(r, c) == enemyKing)
                    {
                        enemyKingRow = r;
                        enemyKingCol = c;
                        break;
                    }
                }
                if (enemyKingRow >= 0) break;
            }

            // Look for a winning response: a move that gives check AND attacks the capturing piece
            // This would be a "fork" - we get our material back plus the captured piece
            for (int srcR = 0; srcR < 8; srcR++)
            {
                for (int srcC = 0; srcC < 8; srcC++)
                {
                    char ourPiece = afterCapture.GetPiece(srcR, srcC);
                    if (ourPiece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(ourPiece);
                    if (pieceIsWhite != weAreWhite) continue; // Not our piece

                    // Try all destination squares for this piece
                    for (int destR = 0; destR < 8; destR++)
                    {
                        for (int destC = 0; destC < 8; destC++)
                        {
                            if (srcR == destR && srcC == destC) continue;

                            // Check if this is a valid move for the piece
                            if (!ChessUtilities.CanAttackSquare(afterCapture, srcR, srcC, ourPiece, destR, destC))
                                continue;

                            // Simulate the response move
                            using var pooled2 = BoardPool.Rent(afterCapture);
                            ChessBoard afterResponse = pooled2.Board;
                            afterResponse.SetPiece(srcR, srcC, '.');
                            afterResponse.SetPiece(destR, destC, ourPiece);

                            // Check if this gives check
                            bool givesCheck = enemyKingRow >= 0 &&
                                ChessUtilities.CanAttackSquare(afterResponse, destR, destC, ourPiece, enemyKingRow, enemyKingCol);

                            // Check if this attacks the capturing piece
                            bool attacksCaptor = ChessUtilities.CanAttackSquare(afterResponse, destR, destC, ourPiece, hangingRow, hangingCol);

                            // Found a fork! (check + attacks the capturing piece)
                            if (givesCheck && attacksCaptor && bestCaptureValue >= 5)
                            {
                                // Verify the forking piece isn't immediately capturable
                                // If opponent can take the forking piece, the fork doesn't work
                                // (e.g., Qf2+ looks like a fork but Rxf2 captures the queen)
                                bool forkingPieceSafe = !ChessUtilities.IsSquareAttackedBy(
                                    afterResponse, destR, destC, !weAreWhite);
                                if (!forkingPieceSafe)
                                    continue; // Fork fails — piece gets captured

                                // Format: "if Qxb5 → Nc7+ wins the queen"
                                string captorName = GetPieceSymbol(bestCapture.Value.piece);
                                string targetSquare = GetSquareName(hangingRow, hangingCol);
                                string responseSquare = GetSquareName(destR, destC);
                                string responderSymbol = GetPieceSymbol(ourPiece);
                                string capturedName = bestCaptureValue >= 9 ? "queen" : "rook";

                                return $"if {captorName}x{targetSquare} → {responderSymbol}{responseSquare}+ wins the {capturedName}";
                            }
                        }
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Generate explanation for deflection sacrifices.
        /// A deflection sacrifice is when taking our piece allows checkmate (or major threat).
        /// Example: Nxf7!! - if Qxf7 then we have checkmate
        /// </summary>
        private static string? GenerateDeflectionExplanation(
            ChessBoard afterCapture, int pieceRow, int pieceCol, char ourPiece, bool weAreWhite)
        {
            // Find the most valuable enemy piece that can recapture
            (int row, int col, char piece)? bestRecapture = null;
            int bestRecaptureValue = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = afterCapture.GetPiece(r, c);
                    if (piece == '.') continue;

                    // Skip king - we want to find deflectable pieces (usually queen)
                    if (char.ToUpperInvariant(piece) == 'K') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite == weAreWhite) continue; // Not enemy piece

                    // Can this piece capture our piece?
                    if (!ChessUtilities.CanAttackSquare(afterCapture, r, c, piece, pieceRow, pieceCol))
                        continue;

                    PieceType pieceType = PieceHelper.GetPieceType(piece);
                    int pieceValue = ChessUtilities.GetPieceValue(pieceType);

                    // Track the most valuable recapturing piece (usually queen)
                    if (pieceValue > bestRecaptureValue)
                    {
                        bestRecapture = (r, c, piece);
                        bestRecaptureValue = pieceValue;
                    }
                }
            }

            // Only check deflection for valuable pieces (queen = 9, rook = 5)
            if (bestRecapture == null || bestRecaptureValue < 5) return null;

            // Simulate the recapture
            using var pooled = BoardPool.Rent(afterCapture);
            ChessBoard afterRecapture = pooled.Board;
            afterRecapture.SetPiece(bestRecapture.Value.row, bestRecapture.Value.col, '.');
            afterRecapture.SetPiece(pieceRow, pieceCol, bestRecapture.Value.piece);

            // Check if we have checkmate in 1 after the recapture
            if (HasMateInOne(afterRecapture, weAreWhite))
            {
                string deflectedPiece = bestRecaptureValue >= 9 ? "queen" : "rook";
                return $"deflects {deflectedPiece} allowing checkmate";
            }

            // Check if we have checkmate in 2 after the recapture
            if (HasMateInTwo(afterRecapture, weAreWhite))
            {
                string deflectedPiece = bestRecaptureValue >= 9 ? "queen" : "rook";
                return $"deflects {deflectedPiece} allowing forced checkmate";
            }

            // Check if we have a strong mating attack (multiple pieces attacking king area)
            // This catches cases like mate in 2-3 where we have overwhelming force
            if (HasOverwhelmingMatingAttack(afterRecapture, weAreWhite))
            {
                string deflectedPiece = bestRecaptureValue >= 9 ? "queen" : "rook";
                return $"deflects {deflectedPiece} from defending mate threat";
            }

            return null;
        }

        /// <summary>
        /// Check if we have checkmate in 1 from this position
        /// </summary>
        private static bool HasMateInOne(ChessBoard board, bool weAreWhite)
        {
            var (kingRow, kingCol) = board.GetKingPosition(!weAreWhite);
            if (kingRow < 0) return false;

            // Pre-build our piece list (~8-16 pieces vs 64 square scan per call)
            var ourPieces = new List<(int r, int c, char p)>(16);
            for (int r0 = 0; r0 < 8; r0++)
                for (int c0 = 0; c0 < 8; c0++)
                {
                    char p0 = board.GetPiece(r0, c0);
                    if (p0 != '.' && char.IsUpper(p0) == weAreWhite)
                        ourPieces.Add((r0, c0, p0));
                }

            foreach (var (srcR, srcC, piece) in ourPieces)
            {
                for (int destR = 0; destR < 8; destR++)
                {
                    for (int destC = 0; destC < 8; destC++)
                    {
                        if (srcR == destR && srcC == destC) continue;

                        if (!CanMakeMove(board, srcR, srcC, destR, destC, piece, weAreWhite))
                            continue;

                        using var pooled = BoardPool.Rent(board);
                        ChessBoard afterMove = pooled.Board;
                        afterMove.SetPiece(srcR, srcC, '.');
                        afterMove.SetPiece(destR, destC, piece);

                        if (char.ToUpperInvariant(piece) == 'P' && (destR == 0 || destR == 7))
                            afterMove.SetPiece(destR, destC, weAreWhite ? 'Q' : 'q');

                        if (IsCheckmate(afterMove, !weAreWhite))
                            return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Check if we have checkmate in 2 from this position
        /// This is more expensive than mate in 1, but catches deflection sacrifices
        /// </summary>
        private static bool HasMateInTwo(ChessBoard board, bool weAreWhite)
        {
            // Pre-build piece lists to replace O(64) scans per iteration with O(n) piece lists
            var ourPieces = new List<(int r, int c, char p)>(16);
            var oppPieces = new List<(int r, int c, char p)>(16);
            for (int r0 = 0; r0 < 8; r0++)
                for (int c0 = 0; c0 < 8; c0++)
                {
                    char p0 = board.GetPiece(r0, c0);
                    if (p0 == '.') continue;
                    if (char.IsUpper(p0) == weAreWhite) ourPieces.Add((r0, c0, p0));
                    else oppPieces.Add((r0, c0, p0));
                }

            foreach (var (srcR, srcC, piece) in ourPieces)
            {
                    for (int destR = 0; destR < 8; destR++)
                    {
                        for (int destC = 0; destC < 8; destC++)
                        {
                            if (srcR == destR && srcC == destC) continue;
                            if (!CanMakeMove(board, srcR, srcC, destR, destC, piece, weAreWhite))
                                continue;

                            // Simulate our move
                            using var pooled1 = BoardPool.Rent(board);
                            ChessBoard afterOurMove = pooled1.Board;
                            afterOurMove.SetPiece(srcR, srcC, '.');
                            afterOurMove.SetPiece(destR, destC, piece);

                            // Handle pawn promotion
                            if (char.ToUpperInvariant(piece) == 'P' && (destR == 0 || destR == 7))
                                afterOurMove.SetPiece(destR, destC, weAreWhite ? 'Q' : 'q');

                            // If this is already checkmate, we found mate in 1 (handled elsewhere)
                            if (IsCheckmate(afterOurMove, !weAreWhite))
                                continue; // Skip, we want mate in 2, not 1

                            // Use cached king position — SetPiece maintains the cache
                            var (kingRow, kingCol) = afterOurMove.GetKingPosition(!weAreWhite);

                            bool givesCheck = kingRow >= 0 &&
                                ChessUtilities.IsSquareAttackedBy(afterOurMove, kingRow, kingCol, weAreWhite);

                            // Only consider checking moves for forced mate in 2
                            if (!givesCheck) continue;

                            // Opponent pieces after our move: same as oppPieces minus any piece we captured
                            bool weCaptured = board.GetPiece(destR, destC) != '.' &&
                                              char.IsUpper(board.GetPiece(destR, destC)) != weAreWhite;

                            // Try all opponent responses
                            bool allResponsesLeadToMate = true;
                            bool hasLegalResponse = false;

                            foreach (var (oppSrcR, oppSrcC, oppPiece) in oppPieces)
                            {
                                    if (weCaptured && oppSrcR == destR && oppSrcC == destC) continue; // captured

                                    for (int oppDestR = 0; oppDestR < 8; oppDestR++)
                                    {
                                        for (int oppDestC = 0; oppDestC < 8; oppDestC++)
                                        {
                                            if (oppSrcR == oppDestR && oppSrcC == oppDestC) continue;
                                            if (!CanMakeMove(afterOurMove, oppSrcR, oppSrcC, oppDestR, oppDestC, oppPiece, !weAreWhite))
                                                continue;

                                            // Simulate opponent's response
                                            using var pooled2 = BoardPool.Rent(afterOurMove);
                                            ChessBoard afterOppMove = pooled2.Board;
                                            afterOppMove.SetPiece(oppSrcR, oppSrcC, '.');
                                            afterOppMove.SetPiece(oppDestR, oppDestC, oppPiece);

                                            // Check if this leaves their king in check (illegal move)
                                            int newKingRow = kingRow, newKingCol = kingCol;
                                            if (char.ToUpperInvariant(oppPiece) == 'K')
                                            {
                                                newKingRow = oppDestR;
                                                newKingCol = oppDestC;
                                            }

                                            if (ChessUtilities.IsSquareAttackedBy(afterOppMove, newKingRow, newKingCol, weAreWhite))
                                                continue; // Illegal - still in check

                                            hasLegalResponse = true;

                                            // Check if we have mate in 1 after their response
                                            if (!HasMateInOne(afterOppMove, weAreWhite))
                                            {
                                                allResponsesLeadToMate = false;
                                                break;
                                            }
                                        }
                                        if (!allResponsesLeadToMate) break;
                                    }
                                    if (!allResponsesLeadToMate) break;
                            }

                            // If all legal responses lead to mate in 1, we have mate in 2
                            if (hasLegalResponse && allResponsesLeadToMate)
                                return true;
                        }
                    }
            }

            return false;
        }

        /// <summary>
        /// Simplified move validation for mate search
        /// </summary>
        private static bool CanMakeMove(ChessBoard board, int srcR, int srcC, int destR, int destC, char piece, bool weAreWhite)
        {
            // Can't capture our own pieces
            char target = board.GetPiece(destR, destC);
            if (target != '.')
            {
                bool targetIsWhite = char.IsUpper(target);
                if (targetIsWhite == weAreWhite) return false;
            }

            // Check if piece can attack that square
            return ChessUtilities.CanAttackSquare(board, srcR, srcC, piece, destR, destC);
        }

        // CHESSDROID_AUDIT.md §6.3: was an independent, genuinely buggy copy — its
        // block/capture scan used ChessUtilities.CanAttackSquare, which only models capture
        // geometry, so a pawn PUSH that would block the check (not a diagonal capture) was
        // invisible to it, and this could misreport checkmate. ChessUtilities.IsKingMated
        // (already used by ThreatDetection and ChessNotationService for SAN "#" suffixes) is
        // a more complete existing implementation — its CanPseudoMove correctly includes
        // pawn pushes — so redirected onto that instead of re-deriving a fix locally.
        private static bool IsCheckmate(ChessBoard board, bool kingIsWhite) => ChessUtilities.IsKingMated(board, kingIsWhite);

        /// <summary>
        /// Check if we have an overwhelming mating attack (multiple major pieces attacking king zone)
        /// This heuristic catches cases where mate in 2-3 is likely
        /// </summary>
        private static bool HasOverwhelmingMatingAttack(ChessBoard board, bool weAreWhite)
        {
            // Find enemy king
            char enemyKing = weAreWhite ? 'k' : 'K';
            int kingRow = -1, kingCol = -1;
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    if (board.GetPiece(r, c) == enemyKing)
                    {
                        kingRow = r;
                        kingCol = c;
                        break;
                    }
                }
                if (kingRow >= 0) break;
            }
            if (kingRow < 0) return false;

            // Count king's safe escape squares
            int safeEscapes = 0;
            for (int dr = -1; dr <= 1; dr++)
            {
                for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;
                    int r = kingRow + dr;
                    int c = kingCol + dc;
                    if (r < 0 || r > 7 || c < 0 || c > 7) continue;

                    char target = board.GetPiece(r, c);
                    // Can't move to square with own piece
                    if (target != '.')
                    {
                        bool targetIsWhite = char.IsUpper(target);
                        bool kingIsWhite = !weAreWhite; // Enemy king
                        if (targetIsWhite == kingIsWhite) continue;
                    }

                    // Check if square is safe (not attacked by us)
                    if (!ChessUtilities.IsSquareAttackedBy(board, r, c, weAreWhite))
                    {
                        safeEscapes++;
                    }
                }
            }

            // Count our major pieces (Q, R) and check if we can give check
            int ourMajorPieces = 0;
            bool canGiveCheck = false;

            for (int srcR = 0; srcR < 8; srcR++)
            {
                for (int srcC = 0; srcC < 8; srcC++)
                {
                    char piece = board.GetPiece(srcR, srcC);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != weAreWhite) continue;

                    char upper = char.ToUpperInvariant(piece);

                    // Count major pieces
                    if (upper == 'Q' || upper == 'R')
                    {
                        ourMajorPieces++;
                    }

                    // Check if this piece can give check (attack king square)
                    if (ChessUtilities.CanAttackSquare(board, srcR, srcC, piece, kingRow, kingCol))
                    {
                        canGiveCheck = true;
                    }
                    else
                    {
                        // Check if piece can move to give check
                        for (int destR = 0; destR < 8; destR++)
                        {
                            for (int destC = 0; destC < 8; destC++)
                            {
                                if (srcR == destR && srcC == destC) continue;
                                if (!ChessUtilities.CanAttackSquare(board, srcR, srcC, piece, destR, destC))
                                    continue;

                                // Would this move give check?
                                if (ChessUtilities.CanAttackSquare(board, destR, destC, piece, kingRow, kingCol))
                                {
                                    canGiveCheck = true;
                                    break;
                                }
                            }
                            if (canGiveCheck) break;
                        }
                    }
                }
            }

            // Mating attack indicators:
            // 1. King is very constrained (0-1 safe escapes)
            // 2. We have queen + rook or multiple rooks (2+ major pieces)
            // 3. We can give check (forcing moves available)
            bool kingConstrained = safeEscapes <= 1;
            bool haveMajorPieces = ourMajorPieces >= 2;

            // Strong mating attack: constrained king + major pieces + can give check
            if (kingConstrained && haveMajorPieces && canGiveCheck)
                return true;

            // Also trigger if king has NO safe escapes and we have any major piece
            if (safeEscapes == 0 && ourMajorPieces >= 1 && canGiveCheck)
                return true;

            return false;
        }

        /// <summary>
        /// Get the algebraic notation for a square (e.g., "b5", "c7")
        /// </summary>
        private static string GetSquareName(int row, int col)
        {
            char file = (char)('a' + col);
            int rank = 8 - row;
            return $"{file}{rank}";
        }

        /// <summary>
        /// Get the piece symbol for notation (K, Q, R, B, N, or empty for pawn)
        /// </summary>
        private static string GetPieceSymbol(char piece)
        {
            char upper = char.ToUpperInvariant(piece);
            return upper switch
            {
                'K' => "K",
                'Q' => "Q",
                'R' => "R",
                'B' => "B",
                'N' => "N",
                _ => "" // Pawn has no symbol
            };
        }

        /// <summary>
        /// Get the maximum value of enemy pieces threatened by our move.
        /// Includes both direct attacks from the moved piece and discovered attacks.
        /// </summary>
        private static int GetMaxThreatValue(ChessBoard afterMove, int srcRow, int srcCol, int destRow, int destCol, bool whiteToMove)
        {
            int maxThreat = 0;
            char movedPiece = afterMove.GetPiece(destRow, destCol);

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char enemyPiece = afterMove.GetPiece(r, c);
                    if (enemyPiece == '.') continue;

                    bool enemyIsWhite = char.IsUpper(enemyPiece);
                    if (enemyIsWhite == whiteToMove) continue; // Not an enemy piece

                    PieceType enemyType = PieceHelper.GetPieceType(enemyPiece);
                    int enemyValue = ChessUtilities.GetPieceValue(enemyType);

                    // Check if moved piece attacks this enemy
                    if (ChessUtilities.CanAttackSquare(afterMove, destRow, destCol, movedPiece, r, c))
                    {
                        if (enemyValue > maxThreat)
                            maxThreat = enemyValue;
                    }

                    // Check for discovered attacks - pieces that were blocked by the moved piece
                    // and now have a clear line to enemy pieces
                    // Check along the line from dest through src (opposite direction of the move)
                    if (IsDiscoveredAttack(afterMove, srcRow, srcCol, r, c, whiteToMove))
                    {
                        if (enemyValue > maxThreat)
                            maxThreat = enemyValue;
                    }
                }
            }

            return maxThreat;
        }

        /// <summary>
        /// Check if there's a discovered attack through the source square to the target square
        /// </summary>
        private static bool IsDiscoveredAttack(ChessBoard board, int srcRow, int srcCol, int targetRow, int targetCol, bool byWhite)
        {
            // Look for our pieces that can attack through the now-empty source square
            // Check along lines and diagonals that pass through srcRow, srcCol

            // For each of our sliding pieces (bishop, rook, queen), check if they attack the target
            // through the source square (which is now empty after the move)
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != byWhite) continue;

                    PieceType pieceType = PieceHelper.GetPieceType(piece);

                    // Only sliding pieces can create discovered attacks
                    if (pieceType != PieceType.Bishop && pieceType != PieceType.Rook && pieceType != PieceType.Queen)
                        continue;

                    // Check if this piece attacks the target
                    if (ChessUtilities.CanAttackSquare(board, r, c, piece, targetRow, targetCol))
                    {
                        // Verify the attack goes through or near the source square
                        // (i.e., the source square was blocking this attack before)
                        if (IsOnLineBetween(r, c, srcRow, srcCol, targetRow, targetCol))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Check if point (midRow, midCol) is on the line between (r1, c1) and (r2, c2)
        /// </summary>
        private static bool IsOnLineBetween(int r1, int c1, int midRow, int midCol, int r2, int c2)
        {
            // Check if mid is between r1,c1 and r2,c2 on a straight line or diagonal

            // Same row (horizontal line)
            if (r1 == midRow && midRow == r2)
            {
                int minCol = Math.Min(c1, c2);
                int maxCol = Math.Max(c1, c2);
                return midCol > minCol && midCol < maxCol;
            }

            // Same column (vertical line)
            if (c1 == midCol && midCol == c2)
            {
                int minRow = Math.Min(r1, r2);
                int maxRow = Math.Max(r1, r2);
                return midRow > minRow && midRow < maxRow;
            }

            // Diagonal
            int dr1 = midRow - r1;
            int dc1 = midCol - c1;
            int dr2 = r2 - midRow;
            int dc2 = c2 - midCol;

            // Check if same diagonal direction and mid is between
            if (Math.Abs(dr1) == Math.Abs(dc1) && Math.Abs(dr2) == Math.Abs(dc2))
            {
                // Same diagonal direction
                if (dr1 != 0 && dc1 != 0 && dr2 != 0 && dc2 != 0)
                {
                    int signR1 = Math.Sign(dr1);
                    int signC1 = Math.Sign(dc1);
                    int signR2 = Math.Sign(dr2);
                    int signC2 = Math.Sign(dc2);

                    // Must be same direction from r1,c1 to mid and from mid to r2,c2
                    return signR1 == signR2 && signC1 == signC2;
                }
            }

            return false;
        }

        /// <summary>
        /// Check if a square is defended by a side, excluding a specific piece from consideration
        /// Used to check if a piece defends itself (it doesn't)
        /// </summary>
        private static bool IsSquareDefendedExcluding(ChessBoard board, int row, int col, bool byWhite, int excludeRow, int excludeCol)
        {
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    // Skip the excluded square (the piece itself)
                    if (r == excludeRow && c == excludeCol) continue;

                    char piece = board.GetPiece(r, c);
                    if (piece == '.') continue;

                    bool pieceIsWhite = char.IsUpper(piece);
                    if (pieceIsWhite != byWhite) continue;

                    if (ChessUtilities.CanAttackSquare(board, r, c, piece, row, col))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Generate the brilliant move explanation
        /// </summary>
        private static (bool isBrilliant, string? explanation) GenerateBrilliantExplanation(
            PieceType sacrificedType, bool whiteToMove, double evalAfter, bool isImplicit = false)
        {
            string pieceName = sacrificedType switch
            {
                PieceType.Queen => "queen",
                PieceType.Rook => "rook",
                PieceType.Bishop => "bishop",
                PieceType.Knight => "knight",
                _ => "piece"
            };

            // Describe the compensation based on position evaluation
            string compensation;
            double evalAdvantage = whiteToMove ? evalAfter : -evalAfter;

            // The top of the scale in the header's words ("completely winning", "clear advantage").
            string standing = WDLUtilities.Describe(evalAdvantage);
            if (standing == "winning position")
                compensation = "a winning position";
            else if (standing == "clear advantage")
                compensation = "a clear advantage";
            else if (evalAdvantage >= 0.5)
                compensation = "strong initiative";
            else if (evalAdvantage >= 0.0)
                compensation = "lasting compensation";
            else
                compensation = "dynamic counterplay";

            // Different phrasing for implicit vs explicit sacrifice
            string verb = isImplicit ? "leaves" : "sacrifices";
            string suffix = isImplicit ? " en prise" : "";
            string explanation = $"{verb} {pieceName}{suffix} for {compensation}";
            return (true, explanation);
        }

        /// <summary>
        /// Get move classification based on win probability drop (Chess.com criteria)
        /// </summary>
        /// <param name="bestEval">Evaluation of the best move (in pawns)</param>
        /// <param name="moveEval">Evaluation of the move being classified (in pawns)</param>
        /// <param name="whiteToMove">Whether it's White's turn</param>
        /// <returns>Tuple of (label, symbol, color) for the classification</returns>
        private (string label, string symbol, Color color) GetMoveClassification(
            double bestEval, double moveEval, bool whiteToMove)
        {
            // Calculate win probabilities
            // Evaluations are from White's perspective:
            // - When White to move: higher eval = better for White
            // - When Black to move: lower eval = better for Black
            double bestWinProb, moveWinProb;

            if (whiteToMove)
            {
                // White's perspective: higher is better
                bestWinProb = CalculateWinProbability(bestEval);
                moveWinProb = CalculateWinProbability(moveEval);
            }
            else
            {
                // Black's perspective: flip the sign (lower is better for Black)
                bestWinProb = CalculateWinProbability(-bestEval);
                moveWinProb = CalculateWinProbability(-moveEval);
            }

            // Win probability dropped (expected points lost)
            double winProbDrop = bestWinProb - moveWinProb;

            // Chess.com classification thresholds (expected points lost):
            // Best: 0.00, Excellent: 0.00-0.02, Good: 0.02-0.05
            // Inaccuracy: 0.05-0.10, Mistake: 0.10-0.20, Blunder: 0.20+
            //
            // NOTE: When showing alternatives to the "only winning move", we only
            // display NEGATIVE classifications (Blunder, Mistake, Inaccuracy).
            // If the drop is small, we return null to show no classification.
            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            if (winProbDrop >= MoveQualityAnalyzer.BlunderDrop)
                return ("Blunder", "??", isDark ? Color.FromArgb(196, 90, 90) : Color.FromArgb(160, 30, 30));
            else if (winProbDrop >= MoveQualityAnalyzer.MistakeDrop)
                return ("Mistake", "?", isDark ? Color.FromArgb(200, 130, 80) : Color.FromArgb(160, 80, 20));
            else if (winProbDrop >= MoveQualityAnalyzer.InaccuracyDrop)
                return ("Inaccuracy", "?!", isDark ? Color.FromArgb(196, 170, 80) : Color.FromArgb(150, 112, 16));
            else
                return ("", "", Color.Transparent); // No label for small drops
        }

        /// <summary>
        /// Displays the game review summary after move classification completes.
        /// Shows accuracy scores for both sides and a breakdown by move quality.
        /// </summary>
        public void DisplayClassificationSummary(MoveClassificationResult classification)
        {
            SuspendDrawing();
            try
            {
            richTextBox.Clear();
            _markers.Clear();
            ResetBackground();

            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            Color back    = richTextBox.BackColor;
            Color sepClr  = isDark ? Color.FromArgb(75, 75, 75) : Color.Gray;
            Color text     = isDark ? Color.White : Color.Black;
            Color subtext  = isDark ? Color.LightGray : Color.DimGray;
            Color linkClr  = GetThemeColor(Color.Cyan, Color.Blue);

            string sep = new string('─', 38);
            AppendTextWithFormat(sep + "\n", back, sepClr, FontStyle.Regular);
            AppendTextWithFormat("  Game Review\n", back, text, FontStyle.Bold);
            AppendTextWithFormat(sep + "\n", back, sepClr, FontStyle.Regular);

            // Accuracy scores
            Color wAcc = AccuracyColor(classification.WhiteAccuracy, isDark);
            Color bAcc = AccuracyColor(classification.BlackAccuracy, isDark);
            AppendTextWithFormat("\n  White  ", back, subtext, FontStyle.Regular);
            AppendTextWithFormat($"{classification.WhiteAccuracy:F1}%", back, wAcc, FontStyle.Bold);
            AppendTextWithFormat("        Black  ", back, subtext, FontStyle.Regular);
            AppendTextWithFormat($"{classification.BlackAccuracy:F1}%\n\n", back, bAcc, FontStyle.Bold);

            // Column headers — aligned to match the number columns below
            AppendTextWithFormat($"  {"",4}{"",12}{"W",5}  {"B",5}\n", back, subtext, FontStyle.Italic);

            // Per-quality breakdown — symbol, label, white count (clickable), black count (clickable)
            var rows = new[]
            {
                (MoveQualityAnalyzer.MoveQuality.Brilliant,  "!!", "Brilliant"),
                (MoveQualityAnalyzer.MoveQuality.Precise,    "!",  "Precise"),
                (MoveQualityAnalyzer.MoveQuality.Best,       "✓✓", "Best"),
                (MoveQualityAnalyzer.MoveQuality.Excellent,  "✓",  "Excellent"),
                (MoveQualityAnalyzer.MoveQuality.Good,       "·",  "Good"),
                (MoveQualityAnalyzer.MoveQuality.Inaccuracy, "?!", "Inaccuracy"),
                (MoveQualityAnalyzer.MoveQuality.Mistake,    "?",  "Mistake"),
                (MoveQualityAnalyzer.MoveQuality.Blunder,    "??", "Blunder"),
            };

            foreach (var (quality, symbol, label) in rows)
            {
                int w = classification.WhiteCounts.TryGetValue(quality, out int wc) ? wc : 0;
                int b = classification.BlackCounts.TryGetValue(quality, out int bc) ? bc : 0;
                if (w == 0 && b == 0) continue;

                var firstWhite = w > 0 ? classification.MoveResults.FirstOrDefault(r =>  r.IsWhiteMove && r.Quality == quality) : null;
                var firstBlack = b > 0 ? classification.MoveResults.FirstOrDefault(r => !r.IsWhiteMove && r.Quality == quality) : null;

                Color qColor = QualityColor(quality, isDark);
                AppendTextWithFormat($"  {symbol,-4}", back, qColor,  FontStyle.Bold);
                AppendTextWithFormat($"{label,-12}",   back, subtext, FontStyle.Regular);

                // White count — right-aligned in 5 chars, underlined if clickable, dash if zero
                string wDisplay = w > 0 ? w.ToString(CultureInfo.InvariantCulture) : "—";
                int wStart = richTextBox.TextLength;
                int wLen = AppendTextWithFormat($"{wDisplay,5}", back, w > 0 ? qColor : subtext, FontStyle.Regular);
                if (w > 0 && firstWhite?.Node != null)
                    _markers.Add(new ClickMarker { Start = wStart, Length = wLen, Action = ClickAction.NavigateToNode, Node = firstWhite.Node });

                AppendTextWithFormat("  ", back, back, FontStyle.Regular);

                // Black count — right-aligned in 5 chars, underlined if clickable, dash if zero
                string bDisplay = b > 0 ? b.ToString(CultureInfo.InvariantCulture) : "—";
                int bStart = richTextBox.TextLength;
                int bLen = AppendTextWithFormat($"{bDisplay,5}", back, b > 0 ? qColor : subtext, FontStyle.Regular);
                if (b > 0 && firstBlack?.Node != null)
                    _markers.Add(new ClickMarker { Start = bStart, Length = bLen, Action = ClickAction.NavigateToNode, Node = firstBlack.Node });

                richTextBox.AppendText("\n");
            }

            // Key moments — every brilliant move, mistake and blunder in game order, with the
            // eval swing and the engine's better move; click a line to go to that move.
            var moments = KeyMoments(classification.MoveResults);
            AppendTextWithFormat("\n  Key moments\n", back, text, FontStyle.Bold);
            if (moments.Count == 0)
                AppendTextWithFormat("  No mistakes or blunders\n", back, subtext, FontStyle.Italic);
            foreach (var m in moments)
            {
                var (move, swing, best) = KeyMomentParts(m);
                Color qColor = QualityColor(m.Quality, isDark);
                int start = richTextBox.TextLength;
                int len = AppendTextWithFormat($"  {move,-14}", back, qColor, FontStyle.Bold);
                if (swing.Length > 0) len += AppendTextWithFormat($"{swing,-16}", back, subtext, FontStyle.Regular);
                if (best.Length > 0) len += AppendTextWithFormat($"best {best}", back, text, FontStyle.Regular);
                if (m.Node != null)
                    _markers.Add(new ClickMarker { Start = start, Length = len, Action = ClickAction.NavigateToNode, Node = m.Node });
                richTextBox.AppendText("\n");
            }

            AppendTextWithFormat("\n" + sep + "\n", back, sepClr, FontStyle.Regular);

            richTextBox.SelectionStart = richTextBox.TextLength;
            richTextBox.ScrollToCaret();
            }
            finally { ResumeDrawing(); }
        }

        /// <summary>The move on the board, so the review header can offer step links for it.</summary>
        public Func<MoveNode?>? CurrentNodeProvider { get; set; }

        /// <summary>
        /// "[← Game Review]" while a review is active, plus — when the move on the board was
        /// reviewed — step links through the other moves of the same kind by the same side:
        /// "[◀ prev]  White blunder 2 of 3  [next ▶]". The ends show the link text dimmed.
        /// </summary>
        private void AppendGameReviewHeader()
        {
            if (_activeClassification == null) return;
            Color back = richTextBox.BackColor;
            Color linkClr = GetThemeColor(Color.Cyan, Color.Blue);
            Color dim = GetThemeColor(Color.FromArgb(90, 90, 90), Color.Silver);

            int rStart = richTextBox.TextLength;
            int rLen = AppendTextWithFormat("[← Game Review]", back, linkClr, FontStyle.Underline);
            _markers.Add(new ClickMarker { Start = rStart, Length = rLen, Action = ClickAction.ShowGameReview });

            var steps = ReviewSteps(_activeClassification.MoveResults, CurrentNodeProvider?.Invoke());
            if (steps.count > 0)
            {
                void Step(string text, MoveReviewResult? target)
                {
                    int start = richTextBox.TextLength;
                    if (target?.Node == null) { AppendTextWithFormat(text, back, dim, FontStyle.Regular); return; }
                    int len = AppendTextWithFormat(text, back, linkClr, FontStyle.Underline);
                    _markers.Add(new ClickMarker { Start = start, Length = len, Action = ClickAction.NavigateToNode, Node = target.Node });
                }

                bool isDark = ThemeService.IsDarkTheme(config?.Theme);
                AppendTextWithFormat("   ", back, back, FontStyle.Regular);
                Step("[◀ prev]", steps.prev);
                AppendTextWithFormat($"  {steps.label} {steps.index} of {steps.count}  ", back, QualityColor(steps.quality, isDark), FontStyle.Bold);
                Step("[next ▶]", steps.next);
            }
            richTextBox.AppendText("\n");
        }

        /// <summary>
        /// Where <paramref name="current"/> sits among the reviewed moves of its own kind by the
        /// same side, in game order: the moves before and after it (null at the ends), its
        /// 1-based position and the total, and a label like "White blunder". count is 0 when the
        /// move wasn't reviewed (the start, a variation, no review).
        /// </summary>
        internal static (MoveReviewResult? prev, MoveReviewResult? next, int index, int count,
            MoveQualityAnalyzer.MoveQuality quality, string label)
            ReviewSteps(IEnumerable<MoveReviewResult> results, MoveNode? current)
        {
            var all = results.ToList();
            var here = current == null ? null : all.FirstOrDefault(r => r.Node == current);
            if (here == null) return (null, null, 0, 0, default, "");

            var same = all.Where(r => r.Node != null && r.Quality == here.Quality && r.IsWhiteMove == here.IsWhiteMove)
                .OrderBy(r => r.Node.HalfMove).ToList();
            int i = same.IndexOf(here);
            string kind = here.Quality.ToString().ToLowerInvariant(); // the summary's own names
            return (i > 0 ? same[i - 1] : null, i < same.Count - 1 ? same[i + 1] : null, i + 1, same.Count,
                here.Quality, $"{(here.IsWhiteMove ? "White" : "Black")} {kind}");
        }

        /// <summary>The review's turning points: brilliant moves, mistakes and blunders, in game order.</summary>
        internal static List<MoveReviewResult> KeyMoments(IEnumerable<MoveReviewResult> results)
            => results.Where(r => r.Quality is MoveQualityAnalyzer.MoveQuality.Brilliant
                    or MoveQualityAnalyzer.MoveQuality.Mistake or MoveQualityAnalyzer.MoveQuality.Blunder)
                .OrderBy(r => r.Node?.HalfMove ?? 0)
                .ToList();

        /// <summary>
        /// One key-moment line's parts: "13. Nxh4??", "+1.13 → #-1", "Qa6+". The swing and the
        /// better move are empty when unknown (a review rebuilt from PGN annotations), and the
        /// better move is left out when it's the move played.
        /// </summary>
        internal static (string move, string swing, string best) KeyMomentParts(MoveReviewResult r)
        {
            string san = PgnImportService.StripAnnotationSymbols(r.Node?.SanMove is { Length: > 0 } s ? s : r.PlayedMove);
            int number = r.Node?.MoveNumber ?? 0;
            string prefix = number > 0 ? (r.IsWhiteMove ? $"{number}. " : $"{number}... ") : "";
            string move = $"{prefix}{san}{r.Symbol}";

            string swing = r.EvalBeforeText.Length > 0 && r.EvalAfterText.Length > 0
                ? $"{ShortEval(r.EvalBeforeText)} → {ShortEval(r.EvalAfterText)}"
                : "";

            string best = PgnImportService.StripAnnotationSymbols(r.BestMove ?? "");
            if (best == san || r.Quality == MoveQualityAnalyzer.MoveQuality.Brilliant) best = "";
            return (move, swing, best);
        }

        /// <summary>"Mate in -1" → "#-1", "Mate in +6" → "#6", "Mate in 0" → "#"; other evals unchanged.</summary>
        internal static string ShortEval(string eval)
        {
            var m = System.Text.RegularExpressions.Regex.Match(eval, @"^Mate in ([+-]?)(\d+)$");
            if (!m.Success) return eval;
            if (m.Groups[2].Value == "0") return "#";
            return m.Groups[1].Value == "-" ? $"#-{m.Groups[2].Value}" : $"#{m.Groups[2].Value}";
        }

        /// <summary>
        /// Sets the active game review classification. When non-null, a [← Game Review] link
        /// is prepended to every analysis output so the user can return to the summary.
        /// </summary>
        public void SetActiveClassification(MoveClassificationResult? classification)
        {
            _activeClassification = classification;
        }

        private static Color AccuracyColor(double accuracy, bool isDark)
        {
            if (accuracy >= 90) return isDark ? Color.LimeGreen    : Color.ForestGreen;
            if (accuracy >= 75) return isDark ? Color.YellowGreen  : Color.DarkOliveGreen;
            if (accuracy >= 60) return isDark ? Color.Orange       : Color.SaddleBrown;
            return isDark ? Color.OrangeRed : Color.Firebrick;
        }

        private static Color QualityColor(MoveQualityAnalyzer.MoveQuality quality, bool isDark) => quality switch
        {
            MoveQualityAnalyzer.MoveQuality.Brilliant  => isDark ? Color.FromArgb(30, 220, 170) : Color.Teal,
            MoveQualityAnalyzer.MoveQuality.Precise    => isDark ? Color.FromArgb(89, 153, 191) : Color.SteelBlue,
            MoveQualityAnalyzer.MoveQuality.Best       => isDark ? Color.LimeGreen : Color.ForestGreen,
            MoveQualityAnalyzer.MoveQuality.Excellent  => isDark ? Color.LimeGreen : Color.ForestGreen,
            MoveQualityAnalyzer.MoveQuality.Good       => isDark ? Color.LightGray : Color.DimGray,
            MoveQualityAnalyzer.MoveQuality.Inaccuracy => isDark ? Color.Orange    : Color.DarkGoldenrod,
            MoveQualityAnalyzer.MoveQuality.Mistake    => isDark ? Color.OrangeRed : Color.Chocolate,
            MoveQualityAnalyzer.MoveQuality.Blunder    => Color.Crimson,
            _                                          => isDark ? Color.LightGray : Color.DimGray,
        };

        /// <summary>
        /// Lines kept at the top of the console through every update, such as a bot game's
        /// opponent and strength; null for none.
        /// </summary>
        public string? PinnedHeader { get; set; }

        /// <summary>
        /// Clears the console (the pinned header stays).
        /// </summary>
        public void Clear()
        {
            richTextBox.Clear();
            if (string.IsNullOrEmpty(PinnedHeader)) return;
            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            Color color = isDark ? Color.FromArgb(220, 180, 100) : Color.FromArgb(140, 80, 20);
            AppendTextWithFormat(PinnedHeader + "\n", richTextBox.BackColor, color, FontStyle.Bold);
        }

        public void ShowGameOver(string message)
        {
            richTextBox.Clear();
            _markers.Clear();
            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            Color color = isDark ? Color.FromArgb(220, 180, 100) : Color.FromArgb(140, 80, 20);
            AppendTextWithFormat(message, richTextBox.BackColor, color, FontStyle.Bold);
            richTextBox.AppendText("\n");
        }

        /// <summary>
        /// Displays WDL (Win/Draw/Loss) information and the position in words. The words come from
        /// the best line's evaluation when there is one (<paramref name="evaluation"/>, White's view),
        /// on the same ladder as the move explanations.
        /// </summary>
        private void DisplayWDLInfo(WDLInfo wdl, bool whiteToMove, string? evaluation = null)
        {
            // WDL values are always from White's perspective
            // When Black is to move, swap W and L to show from Black's perspective
            double winPercent = whiteToMove ? wdl.WinPercent : wdl.LossPercent;
            double lossPercent = whiteToMove ? wdl.LossPercent : wdl.WinPercent;
            double drawPercent = wdl.DrawPercent;

            // WDL header
            richTextBox.SelectionColor = GetThemeColor(Color.Gray, Color.DarkSlateGray);
            richTextBox.AppendText("Position: ");

            // Win percentage - green shade based on value (darker for light mode)
            Color winColor = winPercent > 60
                ? GetThemeColor(Color.FromArgb(100, 126, 154), Color.FromArgb(60, 82, 108))
                : winPercent > 40
                    ? GetThemeColor(Color.MediumSeaGreen, Color.SeaGreen)
                    : GetThemeColor(Color.DarkSeaGreen, Color.ForestGreen);
            richTextBox.SelectionColor = winColor;
            richTextBox.AppendText($"W:{winPercent:F0}% ");

            // Draw percentage - neutral color (darker for light mode)
            richTextBox.SelectionColor = GetThemeColor(Color.Gold, Color.Sienna);
            richTextBox.AppendText($"D:{drawPercent:F0}% ");

            // Loss percentage - red shade based on value
            Color lossColor = lossPercent > 60 ? Color.Crimson :
                             lossPercent > 40 ? Color.IndianRed : GetThemeColor(Color.RosyBrown, Color.Maroon);
            richTextBox.SelectionColor = lossColor;
            richTextBox.AppendText($"L:{lossPercent:F0}% ");

            // The position in words, from the side to move: the same ladder as the move explanations
            double? pawns = MovesExplanation.ParseEvaluation(evaluation ?? "");
            string character = pawns is double p
                ? WDLUtilities.Describe(whiteToMove ? p : -p)
                : WDLInfo.GetPositionCharacter(winPercent, lossPercent);
            richTextBox.SelectionColor = WDLUtilities.GetCharacterColor(character, ThemeService.IsDarkTheme(config?.Theme));
            richTextBox.AppendText($"({character})");

            richTextBox.AppendText(Environment.NewLine);
            ResetFormatting();
        }

        /// <summary>
        /// Displays opening book moves (Polyglot format) in SAN notation
        /// </summary>
        public void DisplayBookMoves(List<BookMove> bookMoves, string fen)
        {
            if (bookMoves == null || bookMoves.Count == 0)
                return;

            // Calculate total weight for percentage display
            int totalWeight = bookMoves.Sum(m => m.Priority);

            richTextBox.SelectionColor = GetThemeColor(Color.Khaki, Color.DarkOliveGreen);
            richTextBox.AppendText($"Book: ");

            for (int i = 0; i < Math.Min(bookMoves.Count, 5); i++)
            {
                var move = bookMoves[i];
                if (i > 0)
                {
                    richTextBox.SelectionColor = GetThemeColor(Color.Gray, Color.DarkSlateGray);
                    richTextBox.AppendText(", ");
                }

                // Convert UCI to SAN notation
                string sanMove = ChessNotationService.ConvertFullPvToSan(move.UciMove, fen,
                    ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);

                richTextBox.SelectionColor = GetThemeColor(Color.PaleGreen, Color.DarkGreen);
                richTextBox.AppendText($"{sanMove}");

                richTextBox.SelectionColor = GetThemeColor(Color.Gray, Color.DarkSlateGray);
                int pct = totalWeight > 0 ? (int)Math.Round(100.0 * move.Priority / totalWeight) : 0;
                richTextBox.AppendText($" ({pct}%)");
            }
            richTextBox.AppendText(Environment.NewLine);

            ResetFormatting();
        }

        /// <summary>
        /// Displays complete analysis results including multiple lines
        /// </summary>
        // §3.2: the data needed to render one PV line, with its heavy parts
        // (explanation/threats/defenses) already computed by BuildAnalysisReport.
        private sealed record MoveLineReportData(
            string San, string Eval, string Explanation, string ThreatsText, string DefensesText,
            (string label, string symbol, Color color)? Classification, string? PvUciLine);

        private sealed record RecommendedSectionData(
            bool AllLinesHidden, string PlayStyle, int Aggressiveness,
            string San, string Eval, string Explanation, string ThreatsText, string DefensesText);

        private sealed record AnalysisReportData(
            bool IsOnlyWinningMove, bool IsPreciseSaving,
            MoveLineReportData? Best, MoveLineReportData? Second, MoveLineReportData? Third,
            RecommendedSectionData? Recommended, IReadOnlyList<(MoveLineReportData Line, ExtraMoveLine Source)>? ExtraMoves = null);

        /// <summary>
        /// Computes everything DisplayAnalysisResults needs to render — SAN conversion,
        /// move-quality classification, Brilliant-move detection, and per-line
        /// explanation/threat/defense text (via ComputeMoveLineContent) — without touching
        /// the RichTextBox. Pure, so DisplayAnalysisResultsAsync can run it with Task.Run
        /// and keep the UI thread free during the ~4 MovesExplanation/ThreatDetection/
        /// DefenseDetection calls this does per analysis update.
        /// </summary>
        /// <summary>
        /// The best move is the only good one ("⚡ only good move" / "only winning move"): the
        /// second-best line throws away what the best keeps. Evals are White's view, as the
        /// engine gives them. Also decides the "Only moves" engine arrow.
        /// </summary>
        public static bool IsOnlyMove(string bestEvaluation, string secondEvaluation, string fen)
        {
            double? bestEval = MovesExplanation.ParseEvaluation(bestEvaluation);
            double? secondEval = MovesExplanation.ParseEvaluation(secondEvaluation);
            if (!bestEval.HasValue || !secondEval.HasValue) return false;

            string[] fenParts = fen.Split(' ');
            bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";
            // From the mover's side: the same thresholds for both colours.
            double best = whiteToMove ? bestEval.Value : -bestEval.Value;
            double second = whiteToMove ? secondEval.Value : -secondEval.Value;
            double evalSwing = Math.Abs(best - second);

            // Standard evaluation thresholds (chessify.me/Stockfish):
            // Decisive: > 1.50, Clear: 0.70-1.50, Slight: 0.27-0.70, Equal: < 0.27
            bool basicTrigger = evalSwing >= 0.50 && best >= 0.40 && second <= 0.20;
            bool swingTrigger = evalSwing >= 2.0 && best >= 0.27 && second <= 0.70;
            bool disasterTrigger = best >= 0.0 && second <= -1.50;
            bool nearDrawTrigger = Math.Abs(best) <= 0.50 && second <= -2.0;
            return basicTrigger || swingTrigger || disasterTrigger || nearDrawTrigger;
        }

        private AnalysisReportData BuildAnalysisReport(
            string bestMove, string evaluation, List<string> pvs, List<string> evaluations, string fen,
            bool showBestLine, bool showSecondLine, bool showThirdLine,
            IReadOnlyList<ExtraMoveLine>? extraMoves = null)
        {
            // Detect "only winning move" scenario:
            // Best move is winning but second-best loses the advantage
            // Must account for whose turn it is (evals are from White's perspective)
            bool isOnlyWinningMove = config?.ShowMoveQuality == true && showSecondLine && evaluations.Count >= 2 &&
                                     IsOnlyMove(evaluation, evaluations[1], fen);

            // Determine if isOnlyWinningMove is actually a saving move (player was losing/equal)
            bool isPreciseSaving = false;
            if (isOnlyWinningMove)
            {
                string[] fenPartsForSide = fen.Split(' ');
                bool whiteToMoveForSide = fenPartsForSide.Length > 1 && fenPartsForSide[1] == "w";
                double? bestEvalParsed = MovesExplanation.ParseEvaluation(evaluation);
                if (bestEvalParsed.HasValue)
                {
                    double sideEval = whiteToMoveForSide ? bestEvalParsed.Value : -bestEvalParsed.Value;
                    isPreciseSaving = sideEval <= 0.27; // player was not clearly winning
                }
            }

            string bestSanFull = ConvertPvToSan(pvs, 0, bestMove, fen);
            string formattedEval = FormatEvaluation(evaluation);
            // Use pvs[0] not bestMove - after Multi-PV sorting, bestMove may not match pvs[0]
            // bestMove is the "recommended" move based on aggressiveness setting
            string firstMove = pvs.Count > 0 ? pvs[0].Split(' ')[0] : bestMove;
            bool recommendedDiffersFromBest = !string.IsNullOrEmpty(bestMove) &&
                                               !string.IsNullOrEmpty(firstMove) &&
                                               bestMove != firstMove;

            // Check for Brilliant move (piece sacrifice that works)
            (string label, string symbol, Color color)? bestMoveClassification = null;
            string? brilliantExplanation = null;
            if (config?.ShowMoveQuality == true)
            {
                double? evalForBrilliant = MovesExplanation.ParseEvaluation(evaluation);
                if (evalForBrilliant.HasValue)
                {
                    var (isBrilliant, explanation) = IsBrilliantMove(fen, firstMove, evalForBrilliant.Value, null, pvs);
                    if (isBrilliant)
                    {
                        bestMoveClassification = ("Brilliant", "!!", GetThemeColor(Color.FromArgb(70, 178, 178), Color.FromArgb(0, 120, 120)));
                        brilliantExplanation = explanation;
                    }
                }
            }

            string bestLineEval = evaluations.Count > 0 ? evaluations[0] : evaluation;
            MoveLineReportData? best = null;
            if (showBestLine)
            {
                var (exp, threats, defenses) = ComputeMoveLineContent(firstMove, fen, pvs, formattedEval,
                    showThreats: true, showExplanation: true, brilliantExplanation, bestLineEval);
                best = new MoveLineReportData(bestSanFull, formattedEval, exp, threats, defenses,
                    bestMoveClassification, pvs.Count > 0 ? pvs[0] : null);
            }

            MoveLineReportData? second = null;
            if (showSecondLine && pvs.Count >= 2)
            {
                var secondSan = ChessNotationService.ConvertFullPvToSan(pvs[1], fen,
                    ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                string secondMove = pvs[1].Split(' ')[0];
                string secondEval = evaluations.Count >= 2 ? evaluations[1] : "";
                string formattedSecondEval = FormatEvaluation(secondEval);

                (string label, string symbol, Color color)? secondClassification = null;
                // Graded whenever it drops enough, not only next to an only-winning move:
                // 12...Nd3+ (+5.00) next to 12...Qxa8 (+1.06) is a blunder even though Black
                // is worse either way.
                if (config?.ShowMoveQuality == true)
                {
                    double? bestEvalParsed = MovesExplanation.ParseEvaluation(evaluation);
                    double? secondEvalParsed = MovesExplanation.ParseEvaluation(secondEval);
                    if (bestEvalParsed.HasValue && secondEvalParsed.HasValue)
                    {
                        string[] fenParts = fen.Split(' ');
                        bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";
                        secondClassification = GetMoveClassification(bestEvalParsed.Value, secondEvalParsed.Value, whiteToMove);
                    }
                }

                var (exp, threats, defenses) = ComputeMoveLineContent(secondMove, fen, pvs, formattedSecondEval,
                    showThreats: true, showExplanation: true, null, bestLineEval);
                second = new MoveLineReportData(secondSan, formattedSecondEval, exp, threats, defenses,
                    secondClassification, pvs[1]);
            }

            MoveLineReportData? third = null;
            if (showThirdLine && pvs.Count >= 3)
            {
                var thirdSan = ChessNotationService.ConvertFullPvToSan(pvs[2], fen,
                    ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                string thirdMove = pvs[2].Split(' ')[0];
                string thirdEval = evaluations.Count >= 3 ? evaluations[2] : "";
                string formattedThirdEval = FormatEvaluation(thirdEval);

                (string label, string symbol, Color color)? thirdClassification = null;
                if (config?.ShowMoveQuality == true)
                {
                    double? bestEvalParsed = MovesExplanation.ParseEvaluation(evaluation);
                    double? thirdEvalParsed = MovesExplanation.ParseEvaluation(thirdEval);
                    if (bestEvalParsed.HasValue && thirdEvalParsed.HasValue)
                    {
                        string[] fenParts = fen.Split(' ');
                        bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";
                        thirdClassification = GetMoveClassification(bestEvalParsed.Value, thirdEvalParsed.Value, whiteToMove);
                    }
                }

                var (exp, threats, defenses) = ComputeMoveLineContent(thirdMove, fen, pvs, formattedThirdEval,
                    showThreats: true, showExplanation: true, null, bestLineEval);
                third = new MoveLineReportData(thirdSan, formattedThirdEval, exp, threats, defenses,
                    thirdClassification, pvs[2]);
            }

            // Display recommended move (based on aggressiveness) if:
            // 1. It differs from best line, OR
            // 2. All three lines are hidden (user only wants style recommendation), OR
            // 3. A non-balanced style is active (shows style confirmation even when recommendation = best)
            bool allLinesHidden = !showBestLine && !showSecondLine && !showThirdLine;
            bool playStyleEnabled = config?.PlayStyleEnabled == true;
            bool hasNonBalancedStyle = playStyleEnabled && config != null && (config.Aggressiveness <= 40 || config.Aggressiveness >= 61);
            bool showRecommendedSection = playStyleEnabled && (recommendedDiffersFromBest || allLinesHidden || hasNonBalancedStyle);

            RecommendedSectionData? recommended = null;
            if (showRecommendedSection)
            {
                // Find the recommended move's PV line and eval
                // If recommended doesn't differ, use pvs[0] (the best eval line)
                int recommendedIndex = -1;
                for (int i = 0; i < pvs.Count; i++)
                {
                    string moveFromPv = pvs[i].Split(' ')[0];
                    if (moveFromPv == bestMove)
                    {
                        recommendedIndex = i;
                        break;
                    }
                }

                if (recommendedIndex >= 0 && config != null)
                {
                    var recommendedSan = ChessNotationService.ConvertFullPvToSan(pvs[recommendedIndex], fen,
                        ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                    string recommendedEval = recommendedIndex < evaluations.Count ? evaluations[recommendedIndex] : "";
                    string formattedRecommendedEval = FormatEvaluation(recommendedEval);

                    string playStyle = config.Aggressiveness switch
                    {
                        <= 20 => "Very Solid",
                        <= 40 => "Solid",
                        <= 60 => "Balanced",
                        <= 80 => "Aggressive",
                        _ => "Very Aggressive"
                    };

                    if (allLinesHidden)
                    {
                        // No lines shown above — full DisplayMoveLine content, so compute
                        // explanation/threats/defenses the same way the other lines do.
                        var (exp, threats, defenses) = ComputeMoveLineContent(bestMove, fen, pvs, formattedRecommendedEval,
                            showThreats: true, showExplanation: true, null, bestLineEval);
                        recommended = new RecommendedSectionData(true, playStyle, config.Aggressiveness,
                            recommendedSan, formattedRecommendedEval, exp, threats, defenses);
                    }
                    else
                    {
                        // Lines are visible above — only a one-line reason is shown, no threats/defenses.
                        // NOTE: matches original behaviour of passing the *raw* recommendedEval (not the
                        // formatted one) into generateExplanation here.
                        string explanation = generateExplanation(bestMove, fen, pvs, recommendedEval);
                        explanation = RemoveRedundantPassedPawnPhrases(explanation);
                        recommended = new RecommendedSectionData(false, playStyle, config.Aggressiveness,
                            recommendedSan, formattedRecommendedEval, explanation, "", "");
                    }
                }
            }

            // The tree's next moves that aren't among the top lines — the game's own move and
            // the user's variations (searched on their own with UCI searchmoves): same
            // explanation pipeline, always graded against the best line.
            var extraLines = new List<(MoveLineReportData, ExtraMoveLine)>();
            foreach (var em in extraMoves ?? Array.Empty<ExtraMoveLine>())
            {
                if (string.IsNullOrWhiteSpace(em.Pv)) continue;
                var extraSan = ChessNotationService.ConvertFullPvToSan(em.Pv, fen,
                    ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                string extraFirst = em.Pv.Split(' ')[0];
                string formattedExtraEval = FormatEvaluation(em.Eval);

                var extraClassification = GameMoveClassification(fen, bestLineEval, em.Eval);

                var pvsWithExtra = new List<string>(pvs) { em.Pv };
                var (exp, threats, defenses) = ComputeMoveLineContent(extraFirst, fen, pvsWithExtra, formattedExtraEval,
                    showThreats: true, showExplanation: true, null, bestLineEval);
                extraLines.Add((new MoveLineReportData(extraSan, formattedExtraEval, exp, threats, defenses,
                    extraClassification, em.Pv), em));
            }

            return new AnalysisReportData(isOnlyWinningMove, isPreciseSaving, best, second, third, recommended, extraLines);
        }

        /// <summary>
        /// Pure RichTextBox rendering of an already-built AnalysisReportData — no
        /// MovesExplanation/ThreatDetection/DefenseDetection calls happen in here.
        /// </summary>
        private void RenderAnalysisReport(AnalysisReportData report, string fen, WDLInfo? wdl, List<BookMove>? bookMoves, Zugzwang.Info? zugzwang = null)
        {
            SuspendDrawing();
            try
            {
                Clear();
                _markers.Clear();

                AppendGameReviewHeader();

                string[] fenPartsForWdl = fen.Split(' ');
                bool whiteToMoveForWdl = fenPartsForWdl.Length > 1 && fenPartsForWdl[1] == "w";
                if (config?.ShowWDL == true && wdl != null)
                    DisplayWDLInfo(wdl, whiteToMoveForWdl, report.Best?.Eval);

                AppendOpeningAndBook(fen, bookMoves);
                DisplayEndgame(fen, report.Best?.Eval, zugzwang);

                bool isDarkMode = ThemeService.IsDarkTheme(config?.Theme);
                Color pvExplanationColor = isDarkMode ? Color.FromArgb(158, 178, 200) : Color.FromArgb(60, 82, 108);

                if (report.Best is { } best)
                {
                    DisplayMoveLine("Best line", best.San, best.Eval, fen, best.Explanation, best.ThreatsText, best.DefensesText,
                        isDarkMode ? Color.FromArgb(214, 202, 182) : Color.FromArgb(22, 14, 4), pvExplanationColor,
                        isOnlyWinningMove: report.IsOnlyWinningMove, isSavingMove: report.IsPreciseSaving,
                        classification: best.Classification, pvUciLine: best.PvUciLine);
                }

                if (report.Second is { } second)
                {
                    DisplayMoveLine("Second best", second.San, second.Eval, fen, second.Explanation, second.ThreatsText, second.DefensesText,
                        isDarkMode ? Color.FromArgb(196, 186, 168) : Color.FromArgb(44, 34, 20), pvExplanationColor,
                        isOnlyWinningMove: false, classification: second.Classification, pvUciLine: second.PvUciLine);
                }

                if (report.Third is { } third)
                {
                    DisplayMoveLine("Third best", third.San, third.Eval, fen, third.Explanation, third.ThreatsText, third.DefensesText,
                        isDarkMode ? Color.FromArgb(176, 172, 160) : Color.FromArgb(68, 64, 76), pvExplanationColor,
                        isOnlyWinningMove: false, classification: third.Classification, pvUciLine: third.PvUciLine);
                }

                foreach (var (game, source) in report.ExtraMoves ?? Array.Empty<(MoveLineReportData, ExtraMoveLine)>())
                {
                    Color gameHeader = isDarkMode ? Color.FromArgb(150, 170, 196) : Color.FromArgb(52, 74, 104);
                    AppendTextWithFormat($"{ExtraMoveHeader(source)}{Environment.NewLine}", richTextBox.BackColor, gameHeader, FontStyle.Bold);
                    DisplayMoveLine(source.IsGameMove ? "Game move" : "Variation move", game.San, game.Eval, fen,
                        game.Explanation, game.ThreatsText, game.DefensesText,
                        gameHeader, pvExplanationColor, isOnlyWinningMove: false,
                        classification: game.Classification, pvUciLine: game.PvUciLine);
                }

                if (report.Recommended is { } rec)
                {
                    if (!rec.AllLinesHidden)
                        richTextBox.AppendText(Environment.NewLine);

                    Color styleColor = isDarkMode ? Color.FromArgb(120, 140, 162) : Color.FromArgb(72, 90, 112);
                    richTextBox.SelectionColor = styleColor;
                    richTextBox.AppendText($"Style: {rec.PlayStyle} ({rec.Aggressiveness}){Environment.NewLine}");
                    ResetFormatting();

                    Color headerColor = isDarkMode ? Color.FromArgb(202, 162, 106) : Color.FromArgb(146, 72, 8);
                    Color explanationColor = pvExplanationColor;

                    if (rec.AllLinesHidden)
                    {
                        DisplayMoveLine("Recommended", rec.San, rec.Eval, fen, rec.Explanation, rec.ThreatsText, rec.DefensesText,
                            headerColor, explanationColor, isOnlyWinningMove: false, classification: null);
                    }
                    else
                    {
                        string firstSanMove = rec.San.Split(' ')[0];
                        AppendTextWithFormat($"Recommended: {firstSanMove}", richTextBox.BackColor, headerColor, FontStyle.Bold);
                        AppendTextWithFormat(Environment.NewLine, richTextBox.BackColor, headerColor, FontStyle.Regular);

                        if (!string.IsNullOrEmpty(rec.Explanation))
                            AppendTextWithFormat($"  → {rec.Explanation}", richTextBox.BackColor, explanationColor, FontStyle.Italic);

                        AppendTextWithFormat(Environment.NewLine, richTextBox.BackColor, explanationColor, FontStyle.Regular);
                        ResetFormatting();
                    }
                }

                // Display opponent threats at the bottom (independent of which move we choose)
                if (config?.ShowThreats == true)
                    DisplayOpponentThreats(fen);

                ResetFormatting();
            }
            finally { ResumeDrawing(); }
        }

        /// <summary>
        /// Builds the analysis report off the UI thread (Task.Run) — this is where the
        /// MovesExplanation/ThreatDetection/DefenseDetection/Brilliant-move calls that used
        /// to run inline on the UI thread now happen — then renders it on the calling thread.
        /// Caller is expected to be on the UI thread (the RichTextBox render half is not
        /// thread-safe), same as the old synchronous DisplayAnalysisResults.
        /// </summary>
        public async Task DisplayAnalysisResultsAsync(
            string bestMove,
            string evaluation,
            List<string> pvs,
            List<string> evaluations,
            string completeFen,
            bool showBestLine,
            bool showSecondLine,
            bool showThirdLine,
            WDLInfo? wdl = null,
            List<BookMove>? bookMoves = null,
            IReadOnlyList<ExtraMoveLine>? extraMoves = null,
            Zugzwang.Info? zugzwang = null,
            CancellationToken ct = default)
        {
            string fen = completeFen ?? throw new ArgumentNullException(nameof(completeFen));

            var report = await Task.Run(
                () => BuildAnalysisReport(bestMove, evaluation, pvs, evaluations, fen, showBestLine, showSecondLine, showThirdLine, extraMoves),
                ct);

            if (ct.IsCancellationRequested) return;

            // Found by a search of its own, after the lines (see Zugzwang).
            if (zugzwang != null && report.Best is { } best)
                report = report with { Best = best with { Explanation = Zugzwang.Explain(best.Explanation, zugzwang) } };

            RenderAnalysisReport(report, fen, wdl, bookMoves, zugzwang);
        }


        /// <summary>
        /// Displays opponent threats (shown at the bottom, independent of our move choice)
        /// </summary>
        private void DisplayOpponentThreats(string completeFen)
        {
            try
            {
                List<ThreatDetection.Threat> opponentThreats;
                if (_cachedOpponentThreats is { } cached && cached.fen == completeFen)
                {
                    opponentThreats = cached.threats;
                }
                else
                {
                    string[] fenParts = completeFen.Split(' ');
                    bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";
                    string enPassantSquare = fenParts.Length > 3 ? fenParts[3] : "-";

                    ChessBoard board = ChessBoard.FromFEN(completeFen);
                    opponentThreats = ThreatDetection.AnalyzeOpponentThreats(board, whiteToMove, enPassantSquare);
                    _cachedOpponentThreats = (completeFen, opponentThreats);
                }

                if (opponentThreats.Count > 0)
                {
                    richTextBox.AppendText(Environment.NewLine);
                    AppendTextWithFormat("⚠ Opponent threats: ", richTextBox.BackColor, GetThemeColor(Color.FromArgb(190, 100, 100), Color.FromArgb(146, 50, 50)), FontStyle.Bold);
                    string oppThreatText = string.Join(", ", opponentThreats.Select(t => t.Description));
                    AppendTextWithFormat($"{oppThreatText}{Environment.NewLine}", richTextBox.BackColor, GetThemeColor(Color.FromArgb(170, 110, 110), Color.FromArgb(120, 50, 50)), FontStyle.Regular);
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogHandled(ex, "Opponent threats");
            }
        }

        public void ResetLiveExpand() => _liveLineExpanded = new bool[3];

        /// <summary>
        /// Fixed-depth display with no explanation text — same visual style as live lines but
        /// with a clickable eval on each PV that inserts the variation into the move tree.
        /// Used when ShowExplanations is off in fixed-depth mode.
        /// </summary>
        public void DisplayAnalysisResultsRaw(
            string bestMove,
            string evaluation,
            List<string> pvs,
            List<string> evaluations,
            string completeFen,
            bool showBestLine,
            bool showSecondLine,
            bool showThirdLine,
            int depth,
            WDLInfo? wdl = null,
            List<BookMove>? bookMoves = null,
            IReadOnlyList<ExtraMoveLine>? extraMoves = null)
        {
            string fen = completeFen ?? throw new ArgumentNullException(nameof(completeFen));
            SuspendDrawing();
            try
            {
                Clear();
                _markers.Clear();

                AppendGameReviewHeader();

                string[] fenParts = fen.Split(' ');
                bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";
                string side = whiteToMove ? "White" : "Black";

                richTextBox.SelectionColor = GetThemeColor(Color.Silver, Color.DimGray);
                richTextBox.AppendText($" depth {depth}  │  {FormatEvaluation(evaluation)}  │  {side}{Environment.NewLine}");
                richTextBox.SelectionColor = GetThemeColor(Color.FromArgb(75, 75, 75), Color.Gray);
                richTextBox.AppendText(new string('─', 38) + Environment.NewLine);
                ResetFormatting();

                if (config?.ShowWDL == true && wdl != null)
                    DisplayWDLInfo(wdl, whiteToMove, evaluation);

                AppendOpeningAndBook(fen, bookMoves);
                DisplayEndgame(fen, evaluation);

                bool isDark = ThemeService.IsDarkTheme(config?.Theme);
                Color[] lineColors = isDark
                    ? new[] { Color.FromArgb(214, 202, 182), Color.FromArgb(196, 186, 168), Color.FromArgb(176, 172, 160) }
                    : new[] { Color.FromArgb(22, 14, 4), Color.FromArgb(44, 34, 20), Color.FromArgb(68, 64, 76) };
                Color expColor = isDark ? Color.FromArgb(158, 178, 200) : Color.FromArgb(60, 82, 108);

                string firstMove = pvs.Count > 0 ? pvs[0].Split(' ')[0] : bestMove;

                if (showBestLine && pvs.Count >= 1)
                {
                    string san = ConvertPvToSan(pvs, 0, firstMove, fen);
                    DisplayMoveLine("", san, FormatEvaluation(evaluation), fen, "", "", "",
                        lineColors[0], expColor, pvUciLine: pvs[0]);
                }
                if (showSecondLine && pvs.Count >= 2)
                {
                    string mv2 = pvs[1].Split(' ')[0];
                    string san = ConvertPvToSan(pvs, 1, mv2, fen);
                    string ev2 = evaluations.Count >= 2 ? evaluations[1] : "";
                    DisplayMoveLine("", san, FormatEvaluation(ev2), fen, "", "", "",
                        lineColors[1], expColor, pvUciLine: pvs[1]);
                }
                if (showThirdLine && pvs.Count >= 3)
                {
                    string mv3 = pvs[2].Split(' ')[0];
                    string san = ConvertPvToSan(pvs, 2, mv3, fen);
                    string ev3 = evaluations.Count >= 3 ? evaluations[2] : "";
                    DisplayMoveLine("", san, FormatEvaluation(ev3), fen, "", "", "",
                        lineColors[2], expColor, pvUciLine: pvs[2]);
                }

                // The game's / variations' moves outside the top lines: eval, line and quality tag.
                foreach (var em in extraMoves ?? Array.Empty<ExtraMoveLine>())
                {
                    if (string.IsNullOrWhiteSpace(em.Pv)) continue;
                    string gameSan = ChessNotationService.ConvertFullPvToSan(em.Pv, fen,
                        ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                    string bestEval = evaluations.Count > 0 ? evaluations[0] : evaluation;
                    Color gameHeader = isDark ? Color.FromArgb(150, 170, 196) : Color.FromArgb(52, 74, 104);
                    AppendTextWithFormat($"{ExtraMoveHeader(em)}{Environment.NewLine}", richTextBox.BackColor, gameHeader, FontStyle.Bold);
                    DisplayMoveLine("", gameSan, FormatEvaluation(em.Eval), fen, "", "", "",
                        gameHeader, expColor, classification: GameMoveClassification(fen, bestEval, em.Eval), pvUciLine: em.Pv);
                }

                if (config?.ShowThreats == true)
                    DisplayOpponentThreats(fen);
            }
            finally { ResumeDrawing(); }
        }

        /// <summary>The game move's quality against the best line (?!, ?, ??), or null when off/unparsable.</summary>
        private (string label, string symbol, Color color)? GameMoveClassification(string fen, string bestEval, string gameEval)
        {
            if (config?.ShowMoveQuality != true) return null;
            double? best = MovesExplanation.ParseEvaluation(bestEval);
            double? game = MovesExplanation.ParseEvaluation(gameEval);
            if (!best.HasValue || !game.HasValue) return null;
            string[] fp = fen.Split(' ');
            return GetMoveClassification(best.Value, game.Value, fp.Length > 1 && fp[1] == "w");
        }

        /// <summary>
        /// Compact live display for continuous analysis — PV lines only, no explanation text.
        /// Shows depth header, optional WDL bar, and up to 3 lines with eval + SAN + [See line].
        /// </summary>
        public void DisplayLiveLines(string fen, string evaluation, List<string> pvs, List<string> evals, WDLInfo? wdl, int depth)
        {
            _lastLiveData = (fen, evaluation, new List<string>(pvs), new List<string>(evals), wdl, depth);
            SuspendDrawing();
            try
            {
            Clear();
            _markers.Clear();

            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            int _si = fen.IndexOf(' ');
            bool whiteToMove = _si >= 0 && _si + 1 < fen.Length && fen[_si + 1] == 'w';
            string side = whiteToMove ? "White" : "Black";

            AppendGameReviewHeader();

            // Header
            richTextBox.SelectionColor = GetThemeColor(Color.Silver, Color.DimGray);
            richTextBox.AppendText($" depth {depth}  │  {FormatEvaluation(evaluation)}  │  {side}{Environment.NewLine}");
            richTextBox.SelectionColor = GetThemeColor(Color.FromArgb(75, 75, 75), Color.Gray);
            richTextBox.AppendText(new string('─', 38) + Environment.NewLine);
            ResetFormatting();

            // WDL bar (reuse existing method)
            if (config?.ShowWDL == true && wdl != null)
                DisplayWDLInfo(wdl, whiteToMove, evaluation);

            // Prepend opening/book info — context set before engine started
            if (_activeBookFen != null)
                AppendOpeningAndBook(_activeBookFen, _activeBookMoves);
            DisplayEndgame(fen, evaluation);

            Color[] lineColors = isDark
                ? new[] { Color.PaleGreen, Color.Khaki, Color.LightCoral }
                : new[] { Color.DarkGreen, Color.SaddleBrown, Color.Maroon };

            const int MaxLivePly = 10;
            int count = Math.Min(Math.Min(pvs.Count, evals.Count), 3);
            for (int i = 0; i < count; i++)
            {
                if (string.IsNullOrWhiteSpace(pvs[i])) continue;

                string san = ConvertPvToSan(pvs, i, pvs[i].Split(' ')[0], fen);
                string prefix = i == 0 ? "►" : " ";
                var tokens = san.Split(' ');

                richTextBox.SelectionColor = lineColors[i];
                richTextBox.AppendText($" {prefix} {FormatEvaluation(evals[i])}  ");
                richTextBox.SelectionColor = GetThemeColor(Color.LightGray, Color.Black);

                if (!_liveLineExpanded[i] && tokens.Length > MaxLivePly)
                {
                    richTextBox.AppendText(string.Join(" ", tokens.Take(MaxLivePly)));
                    int ellipsisStart = richTextBox.TextLength;
                    AppendTextWithFormat("...", richTextBox.BackColor, lineColors[i], FontStyle.Bold | FontStyle.Underline);
                    _markers.Add(new ClickMarker { Start = ellipsisStart, Length = 3, Action = ClickAction.ExpandLiveLine, LineIndex = i });
                }
                else
                {
                    richTextBox.AppendText(san);
                }
                richTextBox.AppendText(Environment.NewLine);
                ResetFormatting();
            }

            // The game's / variations' moves, when the live lines don't include them: eval, line
            // and quality tag against the current best line.
            foreach (var gm in _liveExtraMoves is { } live && live.fen == fen ? live.lines : Array.Empty<ExtraMoveLine>())
            {
                if (gm.Pv.Length < 4 || pvs.Take(count).Any(p => p.Split(' ')[0] == gm.Pv.Split(' ')[0]))
                    continue;
                string gameSan = ChessNotationService.ConvertFullPvToSan(gm.Pv, fen,
                    ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                var gameTokens = gameSan.Split(' ');
                string tag = "";
                double? bestParsed = MovesExplanation.ParseEvaluation(evaluation);
                double? gameParsed = MovesExplanation.ParseEvaluation(gm.Eval);
                if (config?.ShowMoveQuality == true && bestParsed.HasValue && gameParsed.HasValue)
                {
                    var cls = GetMoveClassification(bestParsed.Value, gameParsed.Value, whiteToMove);
                    if (!string.IsNullOrEmpty(cls.symbol)) tag = $" {cls.symbol}";
                }
                Color gameColor = GetThemeColor(Color.FromArgb(150, 170, 196), Color.FromArgb(52, 74, 104));
                richTextBox.SelectionColor = gameColor;
                richTextBox.AppendText($" {(gm.IsGameMove ? "▶" : "▷")} {FormatEvaluation(gm.Eval)}  ");
                richTextBox.SelectionColor = GetThemeColor(Color.LightGray, Color.Black);
                richTextBox.AppendText(string.Join(" ", gameTokens.Take(MaxLivePly)) + (gameTokens.Length > MaxLivePly ? " …" : ""));
                richTextBox.SelectionColor = gameColor;
                richTextBox.AppendText($"{tag}  ({(gm.IsGameMove ? "game move" : "variation move")}){Environment.NewLine}");
                ResetFormatting();
            }

            if (_liveLineExpanded[0] || _liveLineExpanded[1] || _liveLineExpanded[2])
            {
                Color collapseClr = GetThemeColor(Color.Silver, Color.DimGray);
                int cStart = richTextBox.TextLength;
                int cLen = AppendTextWithFormat("[▲ collapse]", richTextBox.BackColor, collapseClr, FontStyle.Underline);
                _markers.Add(new ClickMarker { Start = cStart, Length = cLen, Action = ClickAction.CollapseLines });
                richTextBox.AppendText(Environment.NewLine);
            }

            if (config?.ShowThreats == true)
                DisplayOpponentThreats(fen);
            }
            finally { ResumeDrawing(); }
        }

        /// <summary>
        /// Converts PV to SAN notation with fallback
        /// </summary>
        private static string ConvertPvToSan(List<string> pvs, int index, string fallbackMove, string completeFen)
        {
            if (pvs != null && pvs.Count > index && !string.IsNullOrWhiteSpace(pvs[index]))
            {
                return ChessNotationService.ConvertFullPvToSan(pvs[index], completeFen,
                    ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
            }
            return ChessNotationService.ConvertFullPvToSan(fallbackMove, completeFen,
                ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
        }
    }
}