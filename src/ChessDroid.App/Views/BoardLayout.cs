using ChessDroid.Controls;

namespace ChessDroid.Views
{
    /// <summary>The main window's controls that <see cref="BoardLayout"/> arranges.</summary>
    internal sealed record LayoutParts(
        SplitContainer Outer, SplitContainer Inner,
        Panel BoardPanel, Panel MovesPanel, Panel AnalysisPanel,
        ChessBoardControl? Board, Control EvalBar,
        MaterialStripControl? StripTop, MaterialStripControl? StripBottom,
        Label? BlackInfo, Label? WhiteInfo,
        Panel? Toolbar, Label? Turn, ComboBox Pieces, Label PiecesLabel, ComboBox BoardColor,
        Button[] BoardButtons, Button[] Launchers, Button Stats, Label Chess960Badge,
        Label FenLabel, TextBox Fen, Button LoadFen, Button CopyFen, Button Settings, Label Status);

    /// <summary>
    /// The main window's layout: which panel goes in which of the three slots and how wide
    /// each is (remembered per layout), the board with its eval bar, material strips and
    /// player labels sized to its panel, the toolbar's rows, and the captured pieces on the
    /// strips. The controls themselves come from the designer.
    /// </summary>
    internal sealed class BoardLayout
    {
        private readonly AppConfig _config;
        private readonly Func<LayoutParts> _parts;
        private string _currentPanelLayout = "";

        /// <param name="parts">The controls, read when needed (they don't exist yet while the
        /// designer code runs, though the splitters already report moves then).</param>
        public BoardLayout(AppConfig config, Func<LayoutParts> parts)
        {
            _config = config;
            _parts = parts;
        }

        // ── The three panels ─────────────────────────────────────────────

        /// <summary>Puts the board (B), moves (M) and analysis (A) panels in the order of <paramref name="layout"/> ("BMA").</summary>
        public void ApplyPanelLayout(string layout)
        {
            var p = _parts();
            var config = _config;
            if (string.IsNullOrEmpty(layout) || layout.Length != 3) layout = "BMA";

            Panel PanelFor(char c) => c switch { 'B' => p.BoardPanel, 'M' => p.MovesPanel, _ => p.AnalysisPanel };

            void SetSlot(Control.ControlCollection slot, Panel panel)
            {
                if (slot.Count > 0 && slot[0] == panel) return;
                slot.Clear();
                panel.Dock = DockStyle.Fill;
                slot.Add(panel);
            }

            var outerSplit = p.Outer;
            var splitRightPanels = p.Inner;
            SetSlot(outerSplit.Panel1.Controls, PanelFor(layout[0]));
            SetSlot(splitRightPanels.Panel1.Controls, PanelFor(layout[1]));
            SetSlot(splitRightPanels.Panel2.Controls, PanelFor(layout[2]));

            bool layoutChanged = layout != _currentPanelLayout;
            _currentPanelLayout = layout;

            if (layoutChanged)
            {
                // Read before either splitter moves: moving the outer one shifts the inner one,
                // and that shift is saved over the move list's width.
                int savedBoardWidth = config!.BoardSplitterDistance;
                int savedMovesWidth = config.SplitterDistance;
                bool showStrips = config?.ShowMaterialStrips != false;
                int sh = showStrips ? 22 : 0;
                int sg = showStrips ? 2 : 0;
                int evalBarTotal = config?.ShowEvalBar != false ? 32 : 0;
                int boardIdealW = Math.Max(300, outerSplit.Height - 2 * sh - 2 * sg) + evalBarTotal + 10;

                // Outer split: left slot width
                int outerDist = layout[0] switch
                {
                    'B' when savedBoardWidth > 0 => savedBoardWidth,
                    'B' => boardIdealW,
                    'M' => 155,
                    _   => Math.Max(220, outerSplit.Width / 3)
                };
                outerSplit.SplitterDistance = Math.Clamp(outerDist,
                    outerSplit.Panel1MinSize,
                    Math.Max(outerSplit.Panel1MinSize + 1, outerSplit.Width - outerSplit.Panel2MinSize));

                // Inner split: middle slot width
                int innerAvail = Math.Max(1, outerSplit.Width - outerSplit.SplitterDistance - 6);
                int innerDist = layout[1] switch
                {
                    'B' => Math.Min(boardIdealW, Math.Max(300, innerAvail - 220)),
                    'M' when layout[0] == 'B' && savedMovesWidth > 0 => savedMovesWidth,
                    'M' => 155,
                    _   => Math.Max(220, innerAvail - 155)
                };
                int innerMax = Math.Max(splitRightPanels.Panel1MinSize + 1, innerAvail - splitRightPanels.Panel2MinSize);
                splitRightPanels.SplitterDistance = Math.Clamp(innerDist, splitRightPanels.Panel1MinSize, innerMax);
            }

            ArrangeBoard();
        }

        // The saved distances are the board's width (board first) and the move list's (right
        // after the board), read back only in that layout (ApplyPanelLayout). Saving them in
        // any other layout overwrote them with another panel's width. Before the first
        // ApplyPanelLayout the designer's own arrangement (board, moves, analysis) is shown.
        private string ShownPanelLayout => _currentPanelLayout.Length == 3 ? _currentPanelLayout : "BMA";

        /// <summary>The splitter left of the second slot moved to <paramref name="distance"/>.</summary>
        public void OuterSplitterMoved(int distance)
        {
            if (!ShownPanelLayout.StartsWith('B')) return;
            _config.BoardSplitterDistance = distance;
            _config.Save();
        }

        /// <summary>The splitter between the right two slots moved to <paramref name="distance"/>.</summary>
        public void InnerSplitterMoved(int distance)
        {
            if (!ShownPanelLayout.StartsWith("BM", StringComparison.Ordinal)) return;
            _config.SplitterDistance = distance;
            _config.Save();
        }

        // ── The board and around it ──────────────────────────────────────

        /// <summary>The board, eval bar, material strips and player labels sized to the board's panel.</summary>
        public void ArrangeBoard()
        {
            var p = _parts();
            var boardControl = p.Board;
            var _materialTop = p.StripTop;
            var _materialBottom = p.StripBottom;
            var _lblBlackEngineInfo = p.BlackInfo;
            var _lblWhiteEngineInfo = p.WhiteInfo;
            if (boardControl == null || _materialTop == null || _materialBottom == null
                || _lblBlackEngineInfo == null || _lblWhiteEngineInfo == null)
                return;

            var panel = p.BoardPanel;
            var evalBar = p.EvalBar;
            var config = _config;
            {
                const int evalBarWidth = 24;
                const int evalBarGap   = 8;
                bool showEvalBar = config?.ShowEvalBar != false;
                evalBar.Visible  = showEvalBar;
                int evalBarTotal = showEvalBar ? evalBarWidth + evalBarGap : 0;

                bool showStrips = config?.ShowMaterialStrips != false;
                int STRIP_H  = showStrips ? 22 : 0;
                int STRIP_GAP = showStrips ? 2 : 0;
                _materialTop.Visible    = showStrips;
                _materialBottom.Visible = showStrips;

                const int V_PAD = 8;
                int availableWidth  = panel.Width  - 20 - evalBarTotal;
                int availableHeight = panel.Height - 2 * STRIP_H - 2 * STRIP_GAP - 2 * V_PAD;

                int boardSize = Math.Min(availableWidth, availableHeight);
                boardSize = Math.Max(boardSize, 300);

                int groupWidth = boardSize + evalBarTotal;
                int groupX = Math.Max(panel.Width - groupWidth - 5, 5);
                int topSpace = Math.Max(V_PAD, (panel.Height - boardSize - 2 * STRIP_H - 2 * STRIP_GAP) / 2);

                int boardX = groupX + evalBarTotal;
                boardControl.Size     = new Size(boardSize, boardSize);
                boardControl.Location = new Point(boardX, topSpace + STRIP_H + STRIP_GAP);

                evalBar.Location = new Point(groupX, boardControl.Top);
                evalBar.Size     = new Size(evalBarWidth, boardControl.Height);

                _materialTop.Location = new Point(boardX, topSpace);
                _materialTop.Size     = new Size(boardSize, STRIP_H);
                _materialBottom.Location = new Point(boardX, boardControl.Bottom + STRIP_GAP);
                _materialBottom.Size     = new Size(boardSize, STRIP_H);

                // Player labels — swap positions when board is flipped. Up to half the strip:
                // captured pieces fill from the left, and "Mackenzie, George Henry [2400]" needs
                // more than the 170px engine names did (longer still is ellipsised + tooltip).
                int infoW = Math.Min(260, boardSize / 2);
                int infoH = Math.Max(STRIP_H, 14);
                bool flipped = boardControl.IsFlipped;
                var topInfoLabel    = flipped ? _lblWhiteEngineInfo : _lblBlackEngineInfo;
                var bottomInfoLabel = flipped ? _lblBlackEngineInfo : _lblWhiteEngineInfo;
                topInfoLabel.Location    = new Point(boardX + boardSize - infoW, topSpace);
                topInfoLabel.Size        = new Size(infoW, infoH);
                bottomInfoLabel.Location = new Point(boardX + boardSize - infoW, boardControl.Bottom + STRIP_GAP);
                bottomInfoLabel.Size     = new Size(infoW, infoH);
            }
        }

        /// <summary>The pieces each side has captured, and the material lead, on the strips (the
        /// strip nearer each side's half of the board).</summary>
        public void ShowMaterial()
        {
            var p = _parts();
            var _materialTop = p.StripTop;
            var _materialBottom = p.StripBottom;
            var boardControl = p.Board;
            if (_materialTop == null || _materialBottom == null || boardControl == null) return;

            string fen = boardControl.GetFEN();
            string placement = fen.Contains(' ') ? fen[..fen.IndexOf(' ')] : fen;

            // Count pieces currently on the board
            var counts = new Dictionary<char, int>();
            foreach (char c in placement)
                if (char.IsLetter(c)) counts[c] = counts.GetValueOrDefault(c) + 1;

            static int PieceVal(char p) => char.ToLowerInvariant(p) switch { 'q' => 9, 'r' => 5, 'b' => 3, 'n' => 3, 'p' => 1, _ => 0 };

            // Black pieces captured by white (lowercase chars)
            var whiteCaptured = new List<char>();
            foreach (var (pc, start) in new (char, int)[] { ('p', 8), ('n', 2), ('b', 2), ('r', 2), ('q', 1) })
            {
                int gone = Math.Max(0, start - counts.GetValueOrDefault(pc, 0));
                for (int i = 0; i < gone; i++) whiteCaptured.Add(pc);
            }

            // White pieces captured by black (uppercase chars)
            var blackCaptured = new List<char>();
            foreach (var (pc, start) in new (char, int)[] { ('P', 8), ('N', 2), ('B', 2), ('R', 2), ('Q', 1) })
            {
                int gone = Math.Max(0, start - counts.GetValueOrDefault(pc, 0));
                for (int i = 0; i < gone; i++) blackCaptured.Add(pc);
            }

            // Sort ascending (pawns first, queen last — chess.com convention)
            whiteCaptured.Sort((a, b) => PieceVal(a).CompareTo(PieceVal(b)));
            blackCaptured.Sort((a, b) => PieceVal(a).CompareTo(PieceVal(b)));

            int whiteGained = whiteCaptured.Sum(PieceVal);
            int blackGained = blackCaptured.Sum(PieceVal);
            int diff = whiteGained - blackGained; // >0 = white is winning materially

            // Top strip is near the side at the top of the board; bottom strip near the bottom side.
            // When unflipped: white at bottom → bottom strip = white's captures, top = black's captures.
            // When flipped: black at bottom → swap.
            if (!boardControl.IsFlipped)
            {
                _materialTop.UpdateMaterial(blackCaptured.ToArray(), diff < 0 ? -diff : 0);
                _materialBottom.UpdateMaterial(whiteCaptured.ToArray(), diff > 0 ? diff : 0);
            }
            else
            {
                _materialTop.UpdateMaterial(whiteCaptured.ToArray(), diff > 0 ? diff : 0);
                _materialBottom.UpdateMaterial(blackCaptured.ToArray(), diff < 0 ? -diff : 0);
            }
        }

        // ── The toolbar ──────────────────────────────────────────────────

        /// <summary>The toolbar's rows fitted to its width (the Chess960 badge shown in <paramref name="chess960"/>).</summary>
        public void ArrangeToolbar(bool chess960)
        {
            var p = _parts();
            var lblTurn = p.Turn;
            var pnlBoardControls = p.Toolbar;
            if (lblTurn == null || pnlBoardControls == null) return;
            var cmbPieces = p.Pieces;
            var lblPieces = p.PiecesLabel;
            var cmbBoardColor = p.BoardColor;

            int w = pnlBoardControls.Width;
            const int pad = 4;
            const int gap = 4;

            // Row 1 (Y=3): "White to move" label left, BoardColor + Pieces selectors right
            lblTurn.Location = new Point(pad, 3);
            cmbPieces.Width = 95;
            cmbPieces.Location = new Point(w - cmbPieces.Width - pad, 0);
            lblPieces.Location = new Point(cmbPieces.Left - lblPieces.Width - gap, 3);
            cmbBoardColor.Width = 110;
            cmbBoardColor.Location = new Point(lblPieces.Left - cmbBoardColor.Width - gap, 0);
            lblTurn.Visible = (pad + lblTurn.Width + gap) < cmbBoardColor.Left;

            // Row 2a (Y=28): board controls — New / Flip / TakeBack / Prev / Next / AutoPlay / Bot
            const int btnW = 40;
            const int btnH = 28;
            const int row2a = 28;

            foreach (var b in p.BoardButtons)
                b.Size = new Size(btnW, btnH);

            // Mostly a gap of 4, but 2 between Previous, Next and Auto Play.
            int[] gaps = { 0, gap, gap, gap, 2, 2, gap };
            for (int i = 0; i < p.BoardButtons.Length; i++)
                p.BoardButtons[i].Location = new Point(i == 0 ? pad : p.BoardButtons[i - 1].Right + gaps[i], row2a);

            // Row 2b (Y=58): feature launchers — Edit / Training / Match / Tournament / 960
            const int row2b = 60;

            foreach (var b in p.Launchers)
                b.Size = new Size(btnW, btnH);

            for (int i = 0; i < p.Launchers.Length; i++)
                p.Launchers[i].Location = new Point(i == 0 ? pad : p.Launchers[i - 1].Right + gap, row2b);
            var btnStats = p.Stats;
            btnStats.Size            = new Size(btnW, btnH);
            btnStats.Location        = new Point(p.Launchers[^1].Right + gap, row2b);
            // Chess960 badge at the end of this row (row 1 has no room beside "White to move").
            var lblChess960Badge = p.Chess960Badge;
            lblChess960Badge.Location = new Point(btnStats.Right + 3 * gap, row2b + (btnH - lblChess960Badge.Height) / 2);
            lblChess960Badge.Visible  = chess960 && lblChess960Badge.Right + pad <= w;

            // Row 3 (Y=90): FEN row — label | input | Load | Copy | ⚙
            const int fenY     = 91;
            const int fenLblW  = 35;
            const int fenBtnW  = 50;
            const int settingsW = 28;
            int inputW = Math.Max(60, w - pad - fenLblW - 2 * fenBtnW - settingsW - 4 * gap);

            p.FenLabel.Location   = new Point(pad, fenY + 3);
            p.Fen.Location   = new Point(pad + fenLblW, fenY);
            p.Fen.Width      = inputW;
            p.LoadFen.Location  = new Point(p.Fen.Right + gap, fenY);
            p.LoadFen.Width     = fenBtnW;
            p.CopyFen.Location  = new Point(p.LoadFen.Right + gap, fenY);
            p.CopyFen.Width     = fenBtnW;
            p.Settings.Location = new Point(p.CopyFen.Right + gap, fenY);

            // Row 4 (Y=118): Status text
            p.Status.Location = new Point(pad, 121);
            p.Status.Width    = w - 2 * pad;
        }
    }
}
