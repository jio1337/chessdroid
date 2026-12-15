using System.Diagnostics;
using System.Globalization;
using ChessDroid.Controls;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Modes
{
    /// <summary>What the game's record (PGN, library, openings) needs from the window.</summary>
    internal interface IGameRecordHost
    {
        AppConfig Config { get; }
        ChessBoardControl Board { get; }
        MoveTree Tree { get; }
        IWin32Window Window { get; }
        AnalysisController Analysis { get; }
        MatchController Match { get; }
        NavigationController Nav { get; }
        bool Chess960 { get; }
        /// <summary>The analysis engine's name ("" when none).</summary>
        string EngineName { get; }
        void SetStatus(string text);
        /// <summary>True in analysis; otherwise shows <paramref name="blockedMessage"/>.</summary>
        bool RequireAnalysisMode(string blockedMessage);
        void SetChess960Mode(bool on);
        void CancelClassification();
        void ClearMoveList();
        /// <summary>The move list rebuilt from the tree (its current move selected).</summary>
        void ShowMoveList();
        /// <summary>The review's symbols and colours in the move list.</summary>
        void ShowReviewInMoveList();
        /// <summary>The move list's current move.</summary>
        void ShowCurrentMove();
        void RefreshEvalGraph();
        void ShowFen();
        void ShowTurn();
        void SetPlayerLabels(string? white, string? black);
        /// <summary>The review linked in the console and its summary shown.</summary>
        void ShowReviewSummary(MoveClassificationResult review);
        /// <summary>The console's link back to a review removed (the review is gone).</summary>
        void ClearReviewLink();
    }

    /// <summary>
    /// The game as a record: its PGN headers, where an imported game ended (for its result),
    /// its library entry; Import / Export PGN, Save, Library and the Opening Explorer.
    /// </summary>
    internal sealed class GameRecordController
    {
        private const string StandardStartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

        private readonly IGameRecordHost host;

        /// <summary>The loaded game's PGN headers (empty for a game played on the board).</summary>
        public Dictionary<string, string> Headers { get; private set; } = new();
        // Where the imported game's main line ended: its [Result] holds while it still does.
        private string? _importedFinalFen;
        // The library record this game was opened from or saved as ("" for none).
        private string _libraryGameId = "";

        /// <summary>The game library (null when it could not be opened).</summary>
        public GameLibraryService? Library { get; set; }

        public GameRecordController(IGameRecordHost host) => this.host = host;

        /// <summary>A new position: not the loaded game, nor its library record, any more.</summary>
        public void Forget()
        {
            // Without this, editing the position after opening a saved game (Position Editor
            // Apply, or loading a fresh FEN) then clicking "Save to Library" would reuse the
            // old game's id and silently overwrite it with the unrelated new position.
            _libraryGameId = "";
            Headers = new();
            _importedFinalFen = null;
        }

        // ── Toolbar ──────────────────────────────────────────────────────

        public void ExportToFile()
        {
            try
            {
                string pgn = Pgn();

                using var dialog = new SaveFileDialog
                {
                    Filter = "PGN Files (*.pgn)|*.pgn|All Files (*.*)|*.*",
                    DefaultExt = "pgn",
                    FileName = $"game_{DateTime.Now:yyyyMMdd_HHmmss}.pgn"
                };

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(dialog.FileName, pgn);
                    host.SetStatus($"PGN saved to {Path.GetFileName(dialog.FileName)}");
                }
            }
            catch (Exception ex)
            {
                host.SetStatus($"Export error: {ex.Message}");
            }
        }

        public void ImportFromDialog()
        {
            // Import hard-resets moveTree/boardControl/the analysis cache — same class of
            // "stale async task mutates state after it was reset out from under it" bug as
            // BtnEditPosition_Click's guard exists to prevent (see its comment).
            if (!host.RequireAnalysisMode("Stop current mode before importing a PGN")) return;

            bool isDark = ThemeService.IsDarkTheme(host.Config?.Theme);
            string? pgnText = Views.PgnPasteDialog.Ask(host.Window, isDark);
            if (string.IsNullOrEmpty(pgnText)) return;

            var games = PgnGamePickerDialog.SplitPgnGames(pgnText);
            if (games.Count > 1)
            {
                using var picker = new PgnGamePickerDialog(games, isDark,
                    Library == null ? null : picked => Library.ImportPgns(picked));
                if (picker.ShowDialog(host.Window) == DialogResult.OK && picker.SelectedPgn != null)
                    Import(picker.SelectedPgn);
            }
            else
            {
                Import(pgnText);
            }
        }

        public void SaveToLibrary()
        {
            if (Library == null) return;
            var tree = host.Tree;
            if (tree.GetMainLine().Count == 0)
            {
                host.SetStatus("No game to save");
                return;
            }

            // Find the deepest position in the main line that has a known ECO opening
            string opening = OpeningCatalog.GetOpeningDisplay(tree.Root.FEN);
            foreach (var node in tree.GetMainLine())
            {
                string o = OpeningCatalog.GetOpeningDisplay(node.FEN);
                if (!string.IsNullOrEmpty(o)) opening = o;
            }

            var match = host.Match;
            string white = !string.IsNullOrEmpty(match.WhiteName) ? match.WhiteName : Headers.GetValueOrDefault("White", "?");
            string black = !string.IsNullOrEmpty(match.BlackName) ? match.BlackName : Headers.GetValueOrDefault("Black", "?");

            // If re-saving a library game and names are still unknown, use whatever was last saved
            if (!string.IsNullOrEmpty(_libraryGameId) && Library != null)
            {
                var existing = Library.Load(_libraryGameId);
                if (existing != null)
                {
                    if (white == "?") white = existing.White;
                    if (black == "?") black = existing.Black;
                }
            }

            var review = host.Analysis.Review;
            var game = new SavedGame
            {
                White = white,
                Black = black,
                Event = Headers.GetValueOrDefault("Event", "Chess Analysis"),
                Result = Result(),
                EngineName = host.EngineName,
                EngineDepth = host.Config?.EngineDepth ?? 0,
                WhiteAccuracy = review is { AccuracyKnown: true } ? review.WhiteAccuracy : null,
                BlackAccuracy = review is { AccuracyKnown: true } ? review.BlackAccuracy : null,
                HasClassification = review != null,
                Opening = opening,
                Pgn = Pgn(white, black)
            };

            // Overwrite existing library record instead of creating a duplicate
            if (!string.IsNullOrEmpty(_libraryGameId))
                game.Id = _libraryGameId;

            Library!.Save(game);
            _libraryGameId = game.Id;

            string label = game.White == "?" && game.Black == "?"
                ? "game"
                : $"{game.White} vs {game.Black}";
            host.SetStatus($"Saved \"{label}\" to library");
        }

        public void OpenFromLibrary()
        {
            if (Library == null) return;
            // Same reasoning as ImportFromDialog/BtnEditPosition_Click — Import below
            // hard-resets the board/tree, which must not race a Bot/Match/Training task.
            if (!host.RequireAnalysisMode("Stop current mode before opening a saved game")) return;

            using var dialog = new GameLibraryDialog(Library, ThemeService.IsDarkTheme(host.Config?.Theme));
            if (dialog.ShowDialog(host.Window) == DialogResult.OK && dialog.SelectedGame != null)
            {
                var saved = dialog.SelectedGame;
                Import(saved.Pgn);
                // Restore library identity so re-saving overwrites the same record
                _libraryGameId = saved.Id;
                if (saved.White != "?") Headers["White"] = saved.White;
                if (saved.Black != "?") Headers["Black"] = saved.Black;
                ShowPlayers();
                // Restore accuracy scores and activate the review link
                var review = host.Analysis.Review;
                if (review != null && saved.HasClassification)
                {
                    if (saved.WhiteAccuracy.HasValue) review.WhiteAccuracy = saved.WhiteAccuracy.Value;
                    if (saved.BlackAccuracy.HasValue) review.BlackAccuracy = saved.BlackAccuracy.Value;
                    review.AccuracyKnown |= saved.WhiteAccuracy.HasValue && saved.BlackAccuracy.HasValue;
                    if (review.AccuracyKnown) host.ShowReviewSummary(review);
                }
            }
        }

        public void OpenOpenings()
        {
            // Same reasoning as ImportFromDialog/OpenFromLibrary — the dialog's "load this
            // line" callback below calls Import, which hard-resets the board.
            if (!host.RequireAnalysisMode("Stop current mode before opening the Opening Explorer")) return;

            string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
            var entries = OpeningCatalog.Browse(booksFolder);
            using var dialog = new OpeningExplorerDialog(entries, pgn =>
            {
                Import(pgn);
                host.Nav.ToEnd();
            }, ThemeService.IsDarkTheme(host.Config?.Theme));
            dialog.ShowDialog(host.Window);
        }

        // ── The record ───────────────────────────────────────────────────

        /// <summary>
        /// Shows the players from the loaded PGN's headers (White/Black, WhiteElo/BlackElo) on
        /// the board, the way engine matches show their engines. Hidden when neither is known.
        /// </summary>
        public void ShowPlayers()
            => host.SetPlayerLabels(
                AnalysisBoardForm.PlayerLabel(Headers.GetValueOrDefault("White"), Headers.GetValueOrDefault("WhiteElo")),
                AnalysisBoardForm.PlayerLabel(Headers.GetValueOrDefault("Black"), Headers.GetValueOrDefault("BlackElo")));

        /// <summary>The main line's last position (the start position if there are no moves).</summary>
        private string MainLineFinalFen()
        {
            var line = host.Tree.GetMainLine();
            return line.Count > 0 ? line[^1].FEN : host.Tree.Root.FEN;
        }

        /// <summary>The game's PGN result now: see <see cref="GameResult.ForExport"/>.</summary>
        public string Result()
            => GameResult.ForExport(MainLineFinalFen(), host.Chess960,
                   Headers.GetValueOrDefault("Result"), _importedFinalFen);

        /// <summary>The game as PGN (headers, moves with variations, annotations and cached analysis).</summary>
        public string Pgn(string? white = null, string? black = null)
        {
            var match = host.Match;
            var analysis = host.Analysis;
            var tree = host.Tree;
            white ??= !string.IsNullOrEmpty(match.WhiteName) ? match.WhiteName : Headers.GetValueOrDefault("White", "?");
            black ??= !string.IsNullOrEmpty(match.BlackName) ? match.BlackName : Headers.GetValueOrDefault("Black", "?");

            var sb = new System.Text.StringBuilder();

            // Standard PGN headers. A game from an engine match uses its own names and Elo;
            // otherwise the loaded PGN's headers are kept (they used to be replaced by "Chess
            // Analysis" and today's date, so an 1874 game saved from the board lost its event,
            // date and ratings).
            bool fromMatch = !string.IsNullOrEmpty(match.WhiteName) || !string.IsNullOrEmpty(match.BlackName);
            string result = Result();
            foreach (string header in PgnWriter.HeaderLines(fromMatch ? new Dictionary<string, string>() : Headers,
                         white, black, fromMatch ? match.WhiteElo : 0, fromMatch ? match.BlackElo : 0, DateTime.Now, result))
                sb.AppendLine(header);
            if (analysis.ReviewLookup != null)
            {
                string annotator = analysis.Review?.EngineName is { Length: > 0 } n ? n : "chessdroid";
                sb.AppendLine(CultureInfo.InvariantCulture, $"[Annotator \"{annotator}\"]");
                // Not standard PGN tags (any tag is allowed): they bring the review's summary
                // back when the game is imported again.
                if (analysis.Review is { AccuracyKnown: true } r)
                {
                    sb.AppendLine(CultureInfo.InvariantCulture, $"[WhiteAccuracy \"{r.WhiteAccuracy:F1}\"]");
                    sb.AppendLine(CultureInfo.InvariantCulture, $"[BlackAccuracy \"{r.BlackAccuracy:F1}\"]");
                }
            }

            if (host.Chess960) sb.AppendLine("[Variant \"Chess960\"]");

            // Add FEN if not standard starting position
            string rootFen = tree.Root.FEN;
            if (rootFen != StandardStartFen)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"[FEN \"{rootFen}\"]");
                sb.AppendLine("[SetUp \"1\"]");
            }

            sb.AppendLine();

            // Generate move text with annotations and variations
            if (tree.Root.Children.Count > 0)
            {
                sb.Append(PgnWriter.MoveText(tree.Root, MoveToken));
                sb.Append(' ').Append(result);
            }
            else
            {
                sb.Append(result);
            }

            sb.AppendLine();
            return sb.ToString();
        }

        /// <summary>Loads a PGN game onto the board: moves, variations, annotations, cached analysis.</summary>
        public void Import(string pgn)
        {
            var board = host.Board;
            var tree = host.Tree;
            var analysis = host.Analysis;
            try
            {
                // Parsing (headers, moves, variations, NAGs, comments) is Core's PgnReader;
                // this applies the game to the window.
                var game = PgnReader.Read(pgn);
                var headers = game.Headers;

                Headers = headers;
                host.Match.ClearPlayers();
                ShowPlayers();
                _libraryGameId = "";

                // Chess960 game: castling is read from the real king/rook squares. Any other
                // game leaves Chess960 mode.
                host.SetChess960Mode(game.Chess960);

                host.CancelClassification();
                board.LoadFEN(game.StartFen);
                host.ClearMoveList();
                analysis.ClearCache();
                analysis.Review = null;
                analysis.ReviewLookup = null;
                // Its "[← Game Review]" link went nowhere after another game was loaded.
                host.ClearReviewLink();

                // Moves used to be replayed on the board, and each one cleared the engine/threat
                // arrows and cancelled a PV animation (BoardControl_MoveMade); keep that effect.
                if (game.Annotations.Count > 0)
                {
                    host.Nav.StopLine();
                    board.ClearEngineArrows();
                    board.ClearThreatArrows();
                }

                tree.Adopt(game.Tree);

                foreach (var (node, comment) in game.CachedAnalysisComments)
                {
                    var ca = PgnImportService.DeserializeCachedAnalysis(comment);
                    if (ca != null)
                        analysis.Cache[AnalysisController.PositionKey(node.FEN)] = ca;
                }

                bool hasAnnotations = game.HasAnnotations;

                if (hasAnnotations)
                {
                    var moveResults = new List<MoveReviewResult>();
                    int whiteMoveCount = 0, blackMoveCount = 0;

                    foreach (var (node, nag, comment) in game.Annotations)
                    {
                        string symbol = !string.IsNullOrEmpty(nag) ? PgnImportService.GetSymbolForNag(nag) : "";
                        double? evalAfter = !string.IsNullOrEmpty(comment) ? PgnImportService.ParseEvalFromComment(comment) : null;
                        if (evalAfter.HasValue) node.Evaluation = evalAfter.Value;
                        // Skip moves with no annotation — they have no classification and must not
                        // default to Best, which would color every unannotated move green.
                        if (string.IsNullOrEmpty(nag) && string.IsNullOrEmpty(comment))
                            continue;

                        var quality = !string.IsNullOrEmpty(symbol)
                            ? PgnImportService.GetQualityForSymbol(symbol)
                            : PgnImportService.ParseQualityFromComment(comment);

                        moveResults.Add(new MoveReviewResult
                        {
                            Node = node,
                            PlayedMove = node.SanMove,
                            Quality = quality,
                            Symbol = symbol,
                            EvalAfter = evalAfter ?? 0,
                            IsWhiteMove = node.IsWhiteMove
                        });

                        if (node.IsWhiteMove) whiteMoveCount++;
                        else blackMoveCount++;
                    }

                    string annotator = headers.TryGetValue("Annotator", out var ann) ? ann : "chessdroid";
                    analysis.Review = new MoveClassificationResult
                    {
                        EngineName = annotator,
                        MoveResults = moveResults,
                        WhiteMoveCount = whiteMoveCount,
                        BlackMoveCount = blackMoveCount,
                        AccuracyKnown = false
                    };
                    if (Accuracy(headers, "WhiteAccuracy") is double wa && Accuracy(headers, "BlackAccuracy") is double ba)
                    {
                        analysis.Review.WhiteAccuracy = wa;
                        analysis.Review.BlackAccuracy = ba;
                        analysis.Review.AccuracyKnown = true;
                    }

                    foreach (var r in moveResults)
                    {
                        var counts = r.IsWhiteMove
                            ? analysis.Review.WhiteCounts
                            : analysis.Review.BlackCounts;
                        counts.TryGetValue(r.Quality, out int cnt);
                        counts[r.Quality] = cnt + 1;
                    }
                }

                // Where the imported game ended: its [Result] stays valid while the main line
                // still ends here (GameResult.ForExport).
                _importedFinalFen = MainLineFinalFen();

                host.ShowMoveList();
                host.ShowFen();
                host.ShowTurn();

                if (hasAnnotations)
                    host.ShowReviewInMoveList();

                int skippedMoves = game.SkippedMoves;
                var skippedMovesList = game.SkippedSamples;
                int moveCount = tree.GetMainLine().Count;
                if (skippedMoves > 0)
                {
                    string skippedInfo = skippedMovesList.Count < skippedMoves
                        ? $"{string.Join(", ", skippedMovesList)}..."
                        : string.Join(", ", skippedMovesList);
                    host.SetStatus($"Imported {moveCount} moves ({skippedMoves} skipped: {skippedInfo})");
                }
                else
                {
                    string suffix = hasAnnotations ? " (with annotations)" : "";
                    host.SetStatus($"Imported {moveCount} moves from PGN{suffix}");
                }

                tree.GoToStart();
                board.LoadFEN(tree.CurrentNode.FEN);
                host.Nav.ShowLastMove();
                host.ShowCurrentMove();
                host.RefreshEvalGraph();

                // A reviewed game exported by chessdroid: its Game Review summary, as when it
                // is opened from the library.
                if (analysis.Review is { AccuracyKnown: true } imported)
                    host.ShowReviewSummary(imported);
            }
            catch (Exception ex)
            {
                host.SetStatus($"Import error: {ex.Message}");
                CrashLogger.LogHandled(ex, "PGN import");
            }
        }

        /// <summary>A [WhiteAccuracy]/[BlackAccuracy] tag's score (0-100), or null.</summary>
        private static double? Accuracy(Dictionary<string, string> headers, string tag)
            => headers.TryGetValue(tag, out var v)
               && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
               && a >= 0 && a <= 100 ? a : null;

        // Builds the full annotation token for a node (move text + NAG + comment + cache).
        private string MoveToken(MoveNode node, string moveStr)
        {
            var analysis = host.Analysis;
            string fullToken = moveStr;
            string nag = "";
            string comment = "";
            if (analysis.ReviewLookup != null && analysis.ReviewLookup.TryGetValue(node, out var result))
            {
                nag     = PgnImportService.GetNagForSymbol(result.Symbol);
                comment = PgnImportService.BuildPgnComment(result);
            }
            else
            {
                nag = PgnImportService.GetNagForSymbol(PgnImportService.GetInlineSymbol(node.SanMove));
            }
            if (!string.IsNullOrEmpty(nag))     fullToken += " " + nag;
            if (!string.IsNullOrEmpty(comment)) fullToken += " " + comment;

            string posKey = AnalysisController.PositionKey(node.FEN);
            if (analysis.Cache.TryGetValue(posKey, out var cachedEntry) && cachedEntry.Depth > 0 && !cachedEntry.Provisional)
                fullToken += " " + PgnImportService.SerializeCachedAnalysis(cachedEntry);

            return fullToken;
        }
    }
}
