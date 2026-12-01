using System.Globalization;
using System.Diagnostics;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid
{
    public partial class AnalysisBoardForm : Form
    {
        #region PGN Import/Export

        private void BtnExportPgn_Click(object? sender, EventArgs e)
        {
            try
            {
                string pgn = GeneratePgn();

                using var dialog = new SaveFileDialog
                {
                    Filter = "PGN Files (*.pgn)|*.pgn|All Files (*.*)|*.*",
                    DefaultExt = "pgn",
                    FileName = $"game_{DateTime.Now:yyyyMMdd_HHmmss}.pgn"
                };

                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(dialog.FileName, pgn);
                    lblStatus.Text = $"PGN saved to {Path.GetFileName(dialog.FileName)}";
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Export error: {ex.Message}";
            }
        }

        private void BtnImportPgn_Click(object? sender, EventArgs e)
        {
            // ImportPgn hard-resets moveTree/boardControl/_analysisCache — same class of
            // "stale async task mutates state after it was reset out from under it" bug as
            // BtnEditPosition_Click's guard exists to prevent (see its comment).
            if (!RequireAnalysisMode("Stop current mode before importing a PGN")) return;

            // Show a dialog to paste PGN or open from file
            using var inputForm = new Form
            {
                Text = "Import PGN",
                Size = new Size(500, 400),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            };

            bool isDark = ThemeService.IsDarkTheme(config?.Theme);
            inputForm.BackColor = isDark ? Color.FromArgb(40, 40, 48) : Color.White;

            var lblInstructions = new Label
            {
                Text = "Paste PGN content below or open a file:",
                Location = new Point(10, 10),
                Size = new Size(360, 20),
                ForeColor = isDark ? Color.White : Color.Black
            };

            var btnOpenFile = new Button
            {
                Text = "Open File...",
                Location = new Point(380, 6),
                Size = new Size(90, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = isDark ? Color.FromArgb(50, 50, 58) : Color.FromArgb(230, 230, 230),
                ForeColor = isDark ? Color.White : Color.Black
            };

            var txtPgn = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(10, 35),
                Size = new Size(460, 270),
                Font = new Font("Consolas", 9F),
                BackColor = isDark ? Color.FromArgb(30, 30, 35) : Color.White,
                ForeColor = isDark ? Color.White : Color.Black
            };

            btnOpenFile.Click += (s, args) =>
            {
                using var openDialog = new OpenFileDialog
                {
                    Filter = "PGN Files (*.pgn)|*.pgn|All Files (*.*)|*.*",
                    Title = "Open PGN File"
                };
                if (openDialog.ShowDialog(inputForm) == DialogResult.OK)
                {
                    try
                    {
                        txtPgn.Text = File.ReadAllText(openDialog.FileName);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Error reading file: {ex.Message}", "Error",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            };

            var btnOk = new Button
            {
                Text = "Import",
                Location = new Point(310, 315),
                Size = new Size(80, 30),
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = isDark ? Color.FromArgb(60, 90, 140) : Color.FromArgb(70, 130, 180),
                ForeColor = Color.White
            };

            var btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(395, 315),
                Size = new Size(80, 30),
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = isDark ? Color.FromArgb(50, 50, 58) : Color.FromArgb(230, 230, 230),
                ForeColor = isDark ? Color.White : Color.Black
            };

            inputForm.Controls.AddRange(new Control[] { lblInstructions, btnOpenFile, txtPgn, btnOk, btnCancel });
            inputForm.AcceptButton = btnOk;
            inputForm.CancelButton = btnCancel;

            if (inputForm.ShowDialog(this) == DialogResult.OK)
            {
                string pgnText = txtPgn.Text.Trim();
                if (string.IsNullOrEmpty(pgnText)) return;

                var games = PgnGamePickerDialog.SplitPgnGames(pgnText);
                if (games.Count > 1)
                {
                    using var picker = new PgnGamePickerDialog(games, isDark,
                        _libraryService == null ? null : picked => _libraryService.ImportPgns(picked));
                    if (picker.ShowDialog(this) == DialogResult.OK && picker.SelectedPgn != null)
                        ImportPgn(picker.SelectedPgn);
                }
                else
                {
                    ImportPgn(pgnText);
                }
            }
        }

        private void BtnSaveToLibrary_Click(object? sender, EventArgs e)
        {
            if (_libraryService == null) return;
            if (moveTree.GetMainLine().Count == 0)
            {
                lblStatus.Text = "No game to save";
                return;
            }

            // Find the deepest position in the main line that has a known ECO opening
            string opening = OpeningCatalog.GetOpeningDisplay(moveTree.Root.FEN);
            foreach (var node in moveTree.GetMainLine())
            {
                string o = OpeningCatalog.GetOpeningDisplay(node.FEN);
                if (!string.IsNullOrEmpty(o)) opening = o;
            }

            string white = !string.IsNullOrEmpty(_matchWhiteName) ? _matchWhiteName : _pgnHeaders.GetValueOrDefault("White", "?");
            string black = !string.IsNullOrEmpty(_matchBlackName) ? _matchBlackName : _pgnHeaders.GetValueOrDefault("Black", "?");

            // If re-saving a library game and names are still unknown, use whatever was last saved
            if (!string.IsNullOrEmpty(_libraryGameId) && _libraryService != null)
            {
                var existing = _libraryService.Load(_libraryGameId);
                if (existing != null)
                {
                    if (white == "?") white = existing.White;
                    if (black == "?") black = existing.Black;
                }
            }

            var game = new Models.SavedGame
            {
                White = white,
                Black = black,
                Event = _pgnHeaders.GetValueOrDefault("Event", "Chess Analysis"),
                Result = CurrentGameResult(),
                EngineName = engineService?.EngineName ?? "",
                EngineDepth = config?.EngineDepth ?? 0,
                WhiteAccuracy = _currentClassification?.WhiteAccuracy,
                BlackAccuracy = _currentClassification?.BlackAccuracy,
                HasClassification = _currentClassification != null,
                Opening = opening,
                Pgn = GeneratePgn(white, black)
            };

            // Overwrite existing library record instead of creating a duplicate
            if (!string.IsNullOrEmpty(_libraryGameId))
                game.Id = _libraryGameId;

            _libraryService!.Save(game);
            _libraryGameId = game.Id;

            string label = game.White == "?" && game.Black == "?"
                ? "game"
                : $"{game.White} vs {game.Black}";
            lblStatus.Text = $"Saved \"{label}\" to library";
        }

        private void BtnOpenLibrary_Click(object? sender, EventArgs e)
        {
            if (_libraryService == null) return;
            // Same reasoning as BtnImportPgn_Click/BtnEditPosition_Click — ImportPgn below
            // hard-resets the board/tree, which must not race a Bot/Match/Training task.
            if (!RequireAnalysisMode("Stop current mode before opening a saved game")) return;

            using var dialog = new GameLibraryDialog(_libraryService, ThemeService.IsDarkTheme(config?.Theme));
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SelectedGame != null)
            {
                var saved = dialog.SelectedGame;
                ImportPgn(saved.Pgn);
                // Restore library identity so re-saving overwrites the same record
                _libraryGameId = saved.Id;
                if (saved.White != "?") _pgnHeaders["White"] = saved.White;
                if (saved.Black != "?") _pgnHeaders["Black"] = saved.Black;
                ShowPgnPlayerLabels();
                // Restore accuracy scores and activate the review link
                if (_currentClassification != null && saved.HasClassification)
                {
                    if (saved.WhiteAccuracy.HasValue) _currentClassification.WhiteAccuracy = saved.WhiteAccuracy.Value;
                    if (saved.BlackAccuracy.HasValue) _currentClassification.BlackAccuracy = saved.BlackAccuracy.Value;
                    consoleFormatter?.SetActiveClassification(_currentClassification);
                    consoleFormatter?.DisplayClassificationSummary(_currentClassification);
                }
            }
        }

        private void BtnOpenings_Click(object? sender, EventArgs e)
        {
            // Same reasoning as BtnImportPgn_Click/BtnOpenLibrary_Click — the dialog's
            // "load this line" callback below calls ImportPgn, which hard-resets the board.
            if (!RequireAnalysisMode("Stop current mode before opening the Opening Explorer")) return;

            string booksFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books");
            var entries = ChessDroid.Services.OpeningCatalog.Browse(booksFolder);
            using var dialog = new OpeningExplorerDialog(entries, pgn =>
            {
                ImportPgn(pgn);
                NavigateToEnd();
            }, ThemeService.IsDarkTheme(config?.Theme));
            dialog.ShowDialog(this);
        }

        /// <summary>The main line's last position (the start position if there are no moves).</summary>
        private string MainLineFinalFen()
        {
            var line = moveTree.GetMainLine();
            return line.Count > 0 ? line[^1].FEN : moveTree.Root.FEN;
        }

        /// <summary>The game's PGN result now: see <see cref="Services.GameResult.ForExport"/>.</summary>
        private string CurrentGameResult()
            => Services.GameResult.ForExport(MainLineFinalFen(), _chess960Active,
                   _pgnHeaders.GetValueOrDefault("Result"), _importedFinalFen);

        private string GeneratePgn(string? white = null, string? black = null)
        {
            white ??= !string.IsNullOrEmpty(_matchWhiteName) ? _matchWhiteName : _pgnHeaders.GetValueOrDefault("White", "?");
            black ??= !string.IsNullOrEmpty(_matchBlackName) ? _matchBlackName : _pgnHeaders.GetValueOrDefault("Black", "?");

            var sb = new System.Text.StringBuilder();

            // Standard PGN headers. A game from an engine match uses its own names and Elo;
            // otherwise the loaded PGN's headers are kept (they used to be replaced by "Chess
            // Analysis" and today's date, so an 1874 game saved from the board lost its event,
            // date and ratings).
            bool fromMatch = !string.IsNullOrEmpty(_matchWhiteName) || !string.IsNullOrEmpty(_matchBlackName);
            string result = CurrentGameResult();
            foreach (string header in PgnWriter.HeaderLines(fromMatch ? new Dictionary<string, string>() : _pgnHeaders,
                         white, black, fromMatch ? _matchWhiteElo : 0, fromMatch ? _matchBlackElo : 0, DateTime.Now, result))
                sb.AppendLine(header);
            if (_classificationLookup != null)
            {
                string annotator = _currentClassification?.EngineName is { Length: > 0 } n ? n : "chessdroid";
                sb.AppendLine(CultureInfo.InvariantCulture, $"[Annotator \"{annotator}\"]");
            }

            if (_chess960Active) sb.AppendLine("[Variant \"Chess960\"]");

            // Add FEN if not standard starting position
            string rootFen = moveTree.Root.FEN;
            if (rootFen != "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1")
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"[FEN \"{rootFen}\"]");
                sb.AppendLine("[SetUp \"1\"]");
            }

            sb.AppendLine();

            // Generate move text with annotations and variations
            if (moveTree.Root.Children.Count > 0)
            {
                sb.Append(PgnWriter.MoveText(moveTree.Root, BuildPgnMoveToken));
                sb.Append(' ').Append(result);
            }
            else
            {
                sb.Append(result);
            }

            sb.AppendLine();
            return sb.ToString();
        }

        private void ImportPgn(string pgn)
        {
            try
            {
                // Parsing (headers, moves, variations, NAGs, comments) is Core's PgnReader;
                // this applies the game to the window.
                var game = PgnReader.Read(pgn);
                var headers = game.Headers;

                _pgnHeaders = headers;
                _matchWhiteName = "";
                _matchBlackName = "";
                _matchWhiteFileName = "";
                _matchBlackFileName = "";
                ShowPgnPlayerLabels();
                _libraryGameId = "";

                // Chess960 game: castling is read from the real king/rook squares. Any other
                // game leaves Chess960 mode.
                SetChess960Mode(game.Chess960);

                CancelClassification();
                boardControl.LoadFEN(game.StartFen);
                moveListBox.ClearMoves();
                _analysisCache.Clear();
                _currentClassification = null;
                _classificationLookup = null;

                // Moves used to be replayed on the board, and each one cleared the engine/threat
                // arrows and cancelled a PV animation (BoardControl_MoveMade); keep that effect.
                if (game.Annotations.Count > 0)
                {
                    _pvAnimationCts?.Cancel();
                    boardControl.ClearEngineArrows();
                    boardControl.ClearThreatArrows();
                }

                moveTree.Adopt(game.Tree);

                foreach (var (node, comment) in game.CachedAnalysisComments)
                {
                    var ca = PgnImportService.DeserializeCachedAnalysis(comment);
                    if (ca != null)
                        _analysisCache[GetPositionKey(node.FEN)] = ca;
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
                    _currentClassification = new MoveClassificationResult
                    {
                        EngineName = annotator,
                        MoveResults = moveResults,
                        WhiteMoveCount = whiteMoveCount,
                        BlackMoveCount = blackMoveCount
                    };

                    foreach (var r in moveResults)
                    {
                        var counts = r.IsWhiteMove
                            ? _currentClassification.WhiteCounts
                            : _currentClassification.BlackCounts;
                        counts.TryGetValue(r.Quality, out int cnt);
                        counts[r.Quality] = cnt + 1;
                    }
                }

                // Where the imported game ended: its [Result] stays valid while the main line
                // still ends here (GameResult.ForExport).
                _importedFinalFen = MainLineFinalFen();

                UpdateMoveList();
                UpdateFenDisplay();
                UpdateTurnLabel();

                if (hasAnnotations)
                    UpdateMoveListWithClassification();

                int skippedMoves = game.SkippedMoves;
                var skippedMovesList = game.SkippedSamples;
                int moveCount = moveTree.GetMainLine().Count;
                if (skippedMoves > 0)
                {
                    string skippedInfo = skippedMovesList.Count < skippedMoves
                        ? $"{string.Join(", ", skippedMovesList)}..."
                        : string.Join(", ", skippedMovesList);
                    lblStatus.Text = $"Imported {moveCount} moves ({skippedMoves} skipped: {skippedInfo})";
                }
                else
                {
                    string suffix = hasAnnotations ? " (with annotations)" : "";
                    lblStatus.Text = $"Imported {moveCount} moves from PGN{suffix}";
                }

                moveTree.GoToStart();
                boardControl.LoadFEN(moveTree.CurrentNode.FEN);
                SetLastMoveHighlight();
                UpdateMoveListSelection();
                RefreshEvalGraph();
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"Import error: {ex.Message}";
                Debug.WriteLine($"PGN import error: {ex}");
            }
        }

        // Builds the full annotation token for a node (move text + NAG + comment + cache).
        private string BuildPgnMoveToken(MoveNode node, string moveStr)
        {
            string fullToken = moveStr;
            string nag = "";
            string comment = "";
            if (_classificationLookup != null && _classificationLookup.TryGetValue(node, out var result))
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

            string posKey = GetPositionKey(node.FEN);
            if (_analysisCache.TryGetValue(posKey, out var cachedEntry) && cachedEntry.Depth > 0)
                fullToken += " " + PgnImportService.SerializeCachedAnalysis(cachedEntry);

            return fullToken;
        }


        #endregion
    }
}
