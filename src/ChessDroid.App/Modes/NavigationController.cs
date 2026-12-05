using System.Diagnostics;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What moving through the game needs from the window.</summary>
    internal interface INavigationHost
    {
        AppConfig Config { get; }
        ChessBoardControl Board { get; }
        MoveTree Tree { get; }
        /// <summary>The board is being moved by code, not by the player.</summary>
        bool Navigating { get; set; }
        void SetStatus(string text);
        /// <summary>The move list rebuilt from the tree (its current move selected).</summary>
        void ShowMoveList();
        /// <summary>The move list's (and eval graph's) current move.</summary>
        void ShowCurrentMove();
        void ShowFen();
        void ShowTurn();
        void UpdateMaterialStrips();
        void PlayMoveSound(bool isCapture, string san);
        /// <summary>Analyses the board's position (as the mode allows).</summary>
        void Analyze();
        void CancelAnalysis();
        void ClearArrows();
        void SetAutoPlayButton(string text);
        /// <summary>Review symbols of the analysed game, by move.</summary>
        IReadOnlyDictionary<MoveNode, MoveReviewResult>? ReviewLookup { get; }

        /// <summary>The bot game being played, if any.</summary>
        BotSession? Bot { get; }
        /// <summary>An engine match is being played.</summary>
        bool MatchRunning { get; }
        /// <summary>The match's engines are playing (also between the games of a series).</summary>
        bool MatchServiceRunning { get; }
        /// <summary>The live match game's latest move.</summary>
        MoveNode? LiveAnchor { get; }
        bool IsOnLiveLine(MoveNode node);
        /// <summary>The match log and live eval back in the console (the viewer is on the live move again).</summary>
        void ShowMatchTranscript();
    }

    /// <summary>
    /// Moving through the game in the move list: previous/next, start/end, variations, a move
    /// or eval-graph point picked, moves played on the board, Take Back, auto-play, and an
    /// engine line clicked in the console played into the move list.
    /// </summary>
    internal sealed class NavigationController : IDisposable
    {
        private readonly INavigationHost _host;
        private readonly System.Windows.Forms.Timer _autoPlayTimer = new() { Interval = 400 };
        private CancellationTokenSource? _lineCts;
        // The engine line playing out on the board right now, if any.
        private CancellationToken? _linePlaying;

        public NavigationController(INavigationHost host)
        {
            _host = host;
            _autoPlayTimer.Tick += AutoPlayTimer_Tick;
        }

        private MoveTree Tree => _host.Tree;
        private ChessBoardControl Board => _host.Board;

        /// <summary>Auto-play is stepping through the game.</summary>
        public bool AutoPlaying { get; private set; }

        /// <summary>Analysis runs on the browsed position: always outside a match, during a
        /// match only away from the live move (its eval comes from the match itself).</summary>
        private bool ShouldAnalyze() => !_host.MatchRunning || Tree.CurrentNode != _host.LiveAnchor;

        /// <summary>Back on a running match's live move: the match log, not an analysis.</summary>
        public void RestoreMatchTranscriptIfOnLiveTip()
        {
            if (!_host.MatchRunning || Tree.CurrentNode != _host.LiveAnchor) return;
            _host.ShowMatchTranscript();
        }

        private void AnalyzeOrShowMatch()
        {
            if (ShouldAnalyze()) _host.Analyze();
            else RestoreMatchTranscriptIfOnLiveTip();
        }

        /// <summary>The current move highlighted as the last one played (when the setting is on).</summary>
        public void ShowLastMove()
        {
            if (!_host.Config.ShowLastMoveHighlight) { Board.LastMove = null; return; }
            var node = Tree.CurrentNode;
            if (string.IsNullOrEmpty(node.UciMove) || node.UciMove.Length < 4) { Board.LastMove = null; return; }
            Board.LastMove = Squares(node.UciMove);
            _host.UpdateMaterialStrips();
        }

        private static (int fromRow, int fromCol, int toRow, int toCol) Squares(string uci)
        {
            int fromCol = uci[0] - 'a';
            int fromRow = 7 - (uci[1] - '1');
            int toCol   = uci[2] - 'a';
            int toRow   = 7 - (uci[3] - '1');
            return (fromRow, fromCol, toRow, toCol);
        }

        /// <summary>The review symbol of <paramref name="node"/> on its destination square, if it has one.</summary>
        public void ShowAnnotation(MoveNode? node)
        {
            if (node == null || node == Tree.Root ||
                _host.ReviewLookup == null ||
                !_host.ReviewLookup.TryGetValue(node, out var result) ||
                string.IsNullOrEmpty(result.Symbol))
            {
                Board.ClearMoveAnnotation();
                return;
            }

            // Decode destination square from UCI move (e.g. "e2e4" -> col=4, row=4)
            if (node.UciMove.Length >= 4)
            {
                int toCol = node.UciMove[2] - 'a';
                int toRow = 7 - (node.UciMove[3] - '1');
                Board.SetMoveAnnotation(result.Symbol, toRow, toCol);
            }
            else
            {
                Board.ClearMoveAnnotation();
            }
        }

        // ── Moving through the game ──────────────────────────────────────

        public void Previous()
        {
            StopAutoPlay();
            _lineCts?.Cancel();
            if (Tree.GoBack())
            {
                _host.Navigating = true;
                try
                {
                    Board.LoadFEN(Tree.CurrentNode.FEN);
                    ShowLastMove();
                    ShowAnnotation(Tree.CurrentNode);
                    _host.ShowFen();
                    _host.ShowTurn();
                    _host.ShowCurrentMove();

                    string statusText = Tree.CurrentNode == Tree.Root
                        ? "Start position"
                        : $"Move {Tree.CurrentNode.MoveNumber}";
                    if (Tree.CurrentNode.VariationDepth > 0)
                        statusText += $" (variation)";
                    _host.SetStatus(statusText);

                    AnalyzeOrShowMatch();
                }
                finally
                {
                    _host.Navigating = false;
                }
            }
        }

        public void Next()
        {
            _lineCts?.Cancel();
            if (Tree.GoForward())
            {
                _host.Navigating = true;
                try
                {
                    Board.LoadFEN(Tree.CurrentNode.FEN);
                    ShowLastMove();
                    if (_host.Config?.ShowAnimations == true && !string.IsNullOrEmpty(Tree.CurrentNode.UciMove))
                        Board.StartAnimation(Tree.CurrentNode.UciMove);
                    string navSan = Tree.CurrentNode.SanMove;
                    _host.PlayMoveSound(navSan.Contains('x'), navSan);
                    ShowAnnotation(Tree.CurrentNode);
                    _host.ShowFen();
                    _host.ShowTurn();
                    _host.ShowCurrentMove();

                    string statusText = $"Move {Tree.CurrentNode.MoveNumber}";
                    if (Tree.CurrentNode.VariationDepth > 0)
                        statusText += $" (variation)";
                    _host.SetStatus(statusText);

                    AnalyzeOrShowMatch();
                }
                finally
                {
                    _host.Navigating = false;
                }
            }
        }

        public void ToStart()
        {
            if (AutoPlaying) StopAutoPlay();
            _host.Navigating = true;
            try
            {
                Tree.GoToStart();
                Board.LoadFEN(Tree.CurrentNode.FEN);
                ShowLastMove();
                Board.ClearMoveAnnotation();
                _host.ShowFen();
                _host.ShowTurn();
                _host.ShowCurrentMove();
                _host.SetStatus("Start position");

                AnalyzeOrShowMatch();
            }
            finally
            {
                _host.Navigating = false;
            }
        }

        public void ToEnd()
        {
            if (AutoPlaying) StopAutoPlay();
            _host.Navigating = true;
            try
            {
                Tree.GoToEnd();
                Board.LoadFEN(Tree.CurrentNode.FEN);
                ShowLastMove();
                ShowAnnotation(Tree.CurrentNode);
                _host.ShowFen();
                _host.ShowTurn();
                _host.ShowCurrentMove();

                string statusText = Tree.CurrentNode == Tree.Root
                    ? "Start position"
                    : $"Move {Tree.CurrentNode.MoveNumber}";
                if (Tree.CurrentNode.VariationDepth > 0)
                    statusText += $" (variation)";
                _host.SetStatus(statusText);

                AnalyzeOrShowMatch();
            }
            finally
            {
                _host.Navigating = false;
            }
        }

        /// <summary>The previous (-1) or next (+1) variation of the current move.</summary>
        public void Variation(int direction)
        {
            var current = Tree.CurrentNode;
            MoveNode? target = direction > 0 ? current.NextVariation() : current.PreviousVariation();

            if (target != null)
            {
                _host.Navigating = true;
                try
                {
                    Tree.GoToNode(target);
                    Board.LoadFEN(target.FEN);
                    ShowLastMove();
                    ShowAnnotation(target);
                    _host.ShowFen();
                    _host.ShowTurn();
                    _host.ShowCurrentMove();

                    int varIdx = target.GetVariationIndex();
                    _host.SetStatus($"Move {target.MoveNumber} - Variation {varIdx + 1}");

                    AnalyzeOrShowMatch();
                }
                finally
                {
                    _host.Navigating = false;
                }
            }
        }

        /// <summary>A move picked in the move list (or a review step in the console).</summary>
        public void GoTo(MoveNode node)
        {
            if (_host.Navigating) return;
            _host.Navigating = true;
            try
            {
                Tree.GoToNode(node);
                Board.LoadFEN(node.FEN);
                ShowLastMove();
                ShowAnnotation(node);
                _host.ShowFen();
                _host.ShowTurn();
                _host.ShowCurrentMove();

                string statusText = $"Move {node.MoveNumber}";
                if (!node.IsMainLine) statusText += " (variation)";
                _host.SetStatus(statusText);

                AnalyzeOrShowMatch();
            }
            finally { _host.Navigating = false; }
        }

        /// <summary>A point picked on the eval graph.</summary>
        public void GoToGraphPoint(MoveNode node)
        {
            if (_host.Navigating) return;
            _host.Navigating = true;
            try
            {
                Tree.GoToNode(node);
                Board.LoadFEN(node.FEN);
                ShowLastMove();
                ShowAnnotation(node);
                _host.ShowFen();
                _host.ShowTurn();
                _host.ShowCurrentMove();
                _host.SetStatus($"Move {node.MoveNumber}");
                AnalyzeOrShowMatch();
            }
            finally
            {
                _host.Navigating = false;
            }
        }

        // ── Moves played on the board ────────────────────────────────────

        /// <summary>
        /// A move reached the board: a clicked engine line playing out stops there, and the
        /// move counts as the player's (the line only loads positions).
        /// </summary>
        public void StopLineForMove()
        {
            bool linePlaying = _linePlaying != null;
            _lineCts?.Cancel();
            if (linePlaying)
            {
                _linePlaying = null;
                _host.Navigating = false;
            }
        }

        /// <summary>Stops a clicked engine line playing out.</summary>
        public void StopLine() => _lineCts?.Cancel();

        /// <summary>A move the player made on the board (not by code): it goes into the move list.</summary>
        public void MoveMade(MoveEventArgs e)
        {
            // Skip if we're navigating (not making a new move)
            if (_host.Navigating) return;

            // Convert UCI to SAN for display
            string san = AnalysisBoardForm.ConvertUciToSan(e.UciMove, Tree.CurrentNode.FEN);

            // Sound: checkmate (#) → game over, check (+) → check, capture → take, else → move
            _host.PlayMoveSound(e.IsCapture, san);

            // Add move to tree; promote to main line only when displacing a PV-inserted node.
            // Never demote a real game move (e.g. from an imported PGN) to a variation.
            Tree.AddMove(e.UciMove, san, e.FEN);
            var promotionParent = Tree.CurrentNode.Parent;
            bool shouldPromote = promotionParent != null
                && promotionParent.Children.Count > 1
                && promotionParent.Children[0] != Tree.CurrentNode
                && promotionParent.Children[0].IsFromPv;
            if (shouldPromote)
                MoveTree.PromoteToMainLine(Tree.CurrentNode);
            else
                Tree.CurrentNode.IsFromPv = false;

            ShowAnnotation(Tree.CurrentNode);

            // Update move list display — guard with Navigating so the selection change
            // fired by the move list doesn't trigger a spurious analysis.
            _host.Navigating = true;
            try { _host.ShowMoveList(); }
            finally { _host.Navigating = false; }
            _host.ShowFen();
            _host.ShowTurn();
            _host.UpdateMaterialStrips();

            // Auto-analyze if enabled (skip in bot mode — analysis runs after bot responds).
            // During a match, a viewer's own move (a variation) is analysed like browsing.
            if (ShouldAnalyze() && _host.Bot == null)
            {
                _host.Analyze();
            }

            // Bot mode: trigger bot's response after user's move
            if (_host.Bot != null && !_host.MatchRunning)
                _host.Bot.UserMoved(Board.GetFEN());
        }

        /// <summary>Take Back: the last move (in a bot game, the player's last move and the
        /// bot's reply) is removed from the game.</summary>
        public void TakeBack()
        {
            StopAutoPlay();

            var bot = _host.Bot;
            // No takebacks in challenge mode
            if (bot?.Settings.ChallengeMode == true) return;

            // During a match only the viewer's own variation moves can be taken back: the
            // live game's moves (the anchor and everything before it) belong to the engines.
            if (_host.MatchRunning && _host.LiveAnchor != null && _host.IsOnLiveLine(Tree.CurrentNode))
            {
                _host.SetStatus("Can't take back the engines' moves during a match");
                return;
            }

            int movesToTakeBack = 1;
            if (bot != null)
            {
                // Back to before the user's last move: that move, plus the bot's reply if it
                // came. (Always taking back two removed the bot's previous move too when it
                // hadn't replied yet, leaving the user moving the bot's pieces.)
                movesToTakeBack = bot.MovesToTakeBack(PathFromRoot(Tree.CurrentNode));
                if (movesToTakeBack == 0) { _host.SetStatus("No move of yours to take back"); return; }
            }

            var takenBack = new List<string>();
            for (int i = 0; i < movesToTakeBack; i++)
            {
                if (Tree.CurrentNode != Tree.Root)
                {
                    var parent = Tree.CurrentNode.Parent;
                    if (parent != null)
                    {
                        takenBack.Add(Tree.CurrentNode.FEN);
                        parent.Children.Remove(Tree.CurrentNode);
                        Tree.CurrentNode = parent;
                    }
                }
            }
            // Abandon the bot's move in progress (its later moves still play), and uncount
            // the positions taken back for threefold repetition.
            bot?.TookBack(takenBack);

            // Load the position we landed on
            Board.LoadFEN(Tree.CurrentNode.FEN);
            ShowLastMove();
            _host.ShowMoveList();
            _host.ShowFen();
            _host.ShowTurn();
            Board.InteractionEnabled = true;
            _host.SetStatus(_host.Bot != null ? "Your turn — move taken back" : "Move taken back");
            RestoreMatchTranscriptIfOnLiveTip(); // no-op unless back on a live match's tip
        }

        /// <summary>The positions (FENs) from the game's start to <paramref name="node"/>.</summary>
        private static List<string> PathFromRoot(MoveNode node)
        {
            var fens = new List<string>();
            for (var n = node; n != null; n = n.Parent) fens.Add(n.FEN);
            fens.Reverse();
            return fens;
        }

        // ── Auto-play ────────────────────────────────────────────────────

        /// <summary>The Auto Play button: starts or stops stepping through the game.</summary>
        public void ToggleAutoPlay()
        {
            // Was a silent no-op — clicking Auto-Play while an engine match is live did
            // nothing with zero status feedback ("phantom clicks"), whether the match was
            // currently at the live position or the user had navigated back in history.
            if (_host.MatchServiceRunning)
            {
                _host.SetStatus("Stop the match first");
                return;
            }
            if (AutoPlaying)
                StopAutoPlay();
            else
                StartAutoPlay();
        }

        private void StartAutoPlay()
        {
            if (Tree.CurrentNode.Next() == null) return; // already at end
            AutoPlaying = true;
            _autoPlayTimer.Interval = _host.Config.AutoPlayInterval;
            _host.SetAutoPlayButton("||");
            _host.CancelAnalysis(); // cancel any in-flight analysis
            _host.ClearArrows();
            _autoPlayTimer.Start();
        }

        public void StopAutoPlay()
        {
            AutoPlaying = false;
            _autoPlayTimer.Stop();
            _host.SetAutoPlayButton(">>");
            if (!_host.MatchRunning)
                _host.Analyze(); // analyze the position we landed on
        }

        private void AutoPlayTimer_Tick(object? sender, EventArgs e)
        {
            if (Tree.CurrentNode.Next() == null)
            {
                StopAutoPlay();
                return;
            }
            Next();
        }

        // ── An engine line clicked in the console ────────────────────────

        /// <summary>
        /// Puts the engine line <paramref name="pvUci"/> (computed for <paramref name="startFen"/>)
        /// into the move list as a variation and plays it out on the board.
        /// </summary>
        public void InsertLine(string pvUci, string startFen)
        {
            if (string.IsNullOrEmpty(pvUci)) return;

            // Verify we're still at the position the PV was computed for
            if (Tree.CurrentNode.FEN != startFen)
                return;

            // Cancel any running PV animation
            _lineCts?.Cancel();
            _lineCts = new CancellationTokenSource();

            var savedNode = Tree.CurrentNode;
            string currentFen = startFen;
            string[] uciMoves = pvUci.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var insertedNodes = new List<MoveNode>();

            try
            {
                foreach (string uciMove in uciMoves)
                {
                    if (uciMove.Length < 4) break;

                    // Convert UCI to SAN for display
                    string san;
                    try
                    {
                        san = ChessNotationService.ConvertUCIToSAN(
                            uciMove, currentFen,
                            ChessRulesService.CanReachSquare,
                            ChessRulesService.FindAllPiecesOfSameType);
                    }
                    catch
                    {
                        san = uciMove;
                    }

                    // Compute new FEN by applying the move to a temp board
                    var fenParts = currentFen.Split(' ');
                    string castling = fenParts.Length > 2 ? fenParts[2] : "-";
                    string enPassant = fenParts.Length > 3 ? fenParts[3] : "-";
                    bool whiteToMove = fenParts.Length > 1 && fenParts[1] == "w";

                    var tempBoard = ChessBoard.FromFEN(currentFen);
                    ChessRulesService.ApplyUciMove(tempBoard, uciMove, ref castling, ref enPassant);

                    string nextSide = whiteToMove ? "b" : "w";
                    string newFen = $"{tempBoard.ToFEN()} {nextSide} {castling} {enPassant} 0 1";

                    // First move always starts a variation; rest chain naturally
                    MoveNode node;
                    if (insertedNodes.Count == 0)
                    {
                        // Check if this exact move already exists as a child
                        var existing = Tree.CurrentNode.FindChild(uciMove);
                        if (existing != null)
                        {
                            node = existing;
                            Tree.GoToNode(existing);
                        }
                        else
                        {
                            node = Tree.CurrentNode.AddChild(uciMove, san, newFen, forceVariation: true);
                            node.IsFromPv = true;
                            Tree.GoToNode(node);
                        }
                    }
                    else
                    {
                        bool wasNew = Tree.CurrentNode.FindChild(uciMove) == null;
                        node = Tree.AddMove(uciMove, san, newFen);
                        if (wasNew) node.IsFromPv = true;
                    }
                    insertedNodes.Add(node);
                    currentFen = newFen;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"InsertPvIntoMoveTree error: {ex.Message}");
            }

            // Navigate back to start, update move list to show the new variation
            Tree.GoToNode(savedNode);
            _host.ShowMoveList();

            // Animate through the variation on the board
            if (insertedNodes.Count > 0)
            {
                Board.ClearEngineArrows();
                _ = PlayLineAsync(insertedNodes, _lineCts.Token);
            }
        }

        private async Task PlayLineAsync(List<MoveNode> nodes, CancellationToken ct)
        {
            _host.Navigating = true;
            _linePlaying = ct;
            bool completed = false;
            try
            {
                foreach (var node in nodes)
                {
                    await Task.Delay(400, ct);
                    if (ct.IsCancellationRequested) return;

                    Tree.GoToNode(node);
                    Board.LoadFEN(node.FEN);

                    // Highlight the move that was just played so it's visually clear
                    if (node.UciMove.Length >= 4)
                        Board.LastMove = Squares(node.UciMove);

                    // Force immediate repaint so each move is visible before the next delay
                    Board.Refresh();

                    _host.ShowCurrentMove();
                    _host.ShowFen();
                    _host.ShowTurn();

                    string statusText = $"Move {node.MoveNumber}";
                    if (node.VariationDepth > 0)
                        statusText += " (variation)";
                    _host.SetStatus(statusText);
                }
                completed = true;
            }
            catch (TaskCanceledException) { }
            finally
            {
                _host.Navigating = false;
                if (_linePlaying == ct) _linePlaying = null;
            }

            // Analyze the final position once the animation finishes naturally
            if (completed && !_host.MatchRunning)
                _host.Analyze();
        }

        /// <summary>The window is gone: releases the auto-play timer and stops a playing line.</summary>
        public void Dispose()
        {
            _autoPlayTimer.Dispose();
            _lineCts?.Cancel();
            _lineCts?.Dispose();
            _lineCts = null;
        }
    }
}
