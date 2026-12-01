using System.Runtime.InteropServices;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Views
{
    /// <summary>One row of the move list: a white+black pair, or a single move.</summary>
    internal sealed record MoveListRow(
        string Text, MoveNode White, MoveNode? Black,
        bool IsVariation = false, int IndentLevel = 0, bool IsVariationStart = false);

    /// <summary>
    /// The move list: main line as white|black pairs, variations as indented rows. Owns its
    /// rows, the highlighted half of the selected row, drawing (review symbols and colours)
    /// and clicks. The form only says "show this tree" and "select this move", and navigates
    /// when <see cref="NodeSelected"/> fires. Extracted from AnalysisBoardForm.
    /// </summary>
    internal sealed class MoveListView : ListBox
    {
        private List<MoveListRow> _rows = new();
        private MoveNode? _activeNode;   // which half of the selected row is highlighted

        /// <summary>The user picked a move in the list (click or keyboard).</summary>
        public event Action<MoveNode>? NodeSelected;

        /// <summary>The current game review, for "!!"/"?" symbols and quality colours.</summary>
        public Func<IReadOnlyDictionary<MoveNode, MoveReviewResult>?> ReviewProvider { get; set; } = () => null;
        /// <summary>True while the form navigates itself: selection changes then don't navigate.</summary>
        public Func<bool> IsNavigating { get; set; } = () => false;
        public Func<bool> IsDarkTheme { get; set; } = () => true;
        /// <summary>Font recreated if GDI fails while drawing (console font settings).</summary>
        public Func<(string Family, float Size)> FallbackFont { get; set; } = () => ("Consolas", 10f);

        /// <summary>Rows re-added by the last <see cref="ShowTree"/> (rows before the first change are kept).</summary>
        internal int LastUpdateChangedRows { get; private set; }
        internal IReadOnlyList<MoveListRow> Rows => _rows;

        public MoveListView()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
        }

        /// <summary>
        /// Shows the tree's moves. Only rows from the first difference onward are replaced, so a
        /// move added at the end of a long game no longer rebuilds the whole list (it did on
        /// every move, which grew quadratically over long engine matches).
        /// </summary>
        public void ShowTree(MoveTree tree)
        {
            var rows = BuildRows(tree.Root);
            int keep = 0;
            while (keep < rows.Count && keep < _rows.Count && rows[keep] == _rows[keep]) keep++;

            BeginUpdate();
            try
            {
                for (int i = Items.Count - 1; i >= keep; i--) Items.RemoveAt(i);
                for (int i = keep; i < rows.Count; i++) Items.Add(rows[i].Text);
            }
            finally { EndUpdate(); }
            _rows = rows;
            LastUpdateChangedRows = rows.Count - keep;
        }

        /// <summary>Empties the list (a new game is about to be shown).</summary>
        public void ClearMoves()
        {
            Items.Clear();
            _rows.Clear();
        }

        public void ApplyFont(Font font)
        {
            Font = font;
            ItemHeight = Math.Max(14, (int)Math.Ceiling(font.GetHeight()));
        }

        /// <summary>Highlights the row (and half) of <paramref name="current"/>; null clears it.</summary>
        public void ShowCurrent(MoveNode? current)
        {
            if (current == null)
            {
                _activeNode = null;
                ClearSelected();
                return;
            }
            int idx = RowOf(current);
            if (idx >= 0 && idx < Items.Count)
            {
                _activeNode = current;
                SelectedIndex = idx;
                Invalidate(GetItemRectangle(idx));
            }
        }

        /// <summary>Selects <paramref name="node"/> as if the user picked it, which navigates there.</summary>
        public void ActivateNode(MoveNode node)
        {
            int idx = RowOf(node);
            if (idx >= 0) { _activeNode = node; SelectedIndex = idx; }
        }

        private int RowOf(MoveNode node) => _rows.FindIndex(p => p.White == node || p.Black == node);

        // ── Row building (pure) ──────────────────────────────────────────────

        /// <summary>The rows for a tree: Children[0] is the main line, Children[1..] variations.</summary>
        internal static List<MoveListRow> BuildRows(MoveNode root)
        {
            var rows = new List<MoveListRow>();
            BuildPairedMainLine(rows, root, 0);
            return rows;
        }

        // Builds the main-line move grid (paired white+black rows) plus variation rows.
        // parentNode.Children[0] is the main line; Children[1..] are variations at this node.
        private static void BuildPairedMainLine(List<MoveListRow> rows, MoveNode parentNode, int indentLevel)
        {
            if (parentNode.Children.Count == 0) return;

            var mainChild = parentNode.Children[0];

            // If the first child is a PV-only line (no real move played from here yet),
            // display all children as variations so they render with variation styling.
            if (mainChild.IsFromPv)
            {
                for (int i = 0; i < parentNode.Children.Count; i++)
                    AddVariationRows(rows, parentNode.Children[i], indentLevel + 1);
                return;
            }

            if (mainChild.IsWhiteMove)
            {
                // Try to pair white with its black response.
                MoveNode? blackNode = (mainChild.Children.Count > 0 && !mainChild.Children[0].IsWhiteMove)
                    ? mainChild.Children[0] : null;

                if (blackNode != null)
                {
                    rows.Add(new MoveListRow($"{mainChild.MoveNumber}. {mainChild.SanMove} | {blackNode.SanMove}", mainChild, blackNode));
                    // Continue main line from the black node.
                    // BuildPairedMainLine(blackNode) handles blackNode.Children[1..] at its own tail —
                    // do NOT iterate them here or they are emitted twice.
                    BuildPairedMainLine(rows, blackNode, indentLevel);

                    // Alternative black responses to mainChild (e.g. 3...Qd8 instead of 3...Qa5).
                    for (int i = 1; i < mainChild.Children.Count; i++)
                        AddVariationRows(rows, mainChild.Children[i], indentLevel + 1);
                }
                else
                {
                    // White move with no black response (game ends on white's turn).
                    AddSingleRow(rows, mainChild, indentLevel);
                    BuildPairedMainLine(rows, mainChild, indentLevel);
                }
            }
            else
            {
                // Game started with black to move — single row for black.
                AddSingleRow(rows, mainChild, indentLevel);
                BuildPairedMainLine(rows, mainChild, indentLevel);
            }

            // Alternative continuations at this node (siblings of the main child).
            for (int i = 1; i < parentNode.Children.Count; i++)
                AddVariationRows(rows, parentNode.Children[i], indentLevel + 1);
        }

        private static void AddSingleRow(List<MoveListRow> rows, MoveNode node, int indentLevel)
        {
            string indent = new string(' ', indentLevel * 2);
            string text = node.IsWhiteMove
                ? $"{indent}{node.MoveNumber}. {node.SanMove}"
                : $"{indent}{node.MoveNumber}...{node.SanMove}";
            rows.Add(new MoveListRow(text, node, null));
        }

        // Emits a variation branch with white+black pairing, matching the main-line grid style.
        private static void AddVariationRows(List<MoveListRow> rows, MoveNode startNode, int indentLevel)
        {
            bool isStart = true;
            MoveNode? node = startNode;

            while (node != null)
            {
                MoveNode? next;

                if (!node.IsWhiteMove)
                {
                    // Variation begins with a black move (alternative to main black response).
                    rows.Add(new MoveListRow($"({node.MoveNumber}...{node.SanMove}", node, null, true, indentLevel, isStart));
                    isStart = false;

                    for (int i = 1; i < node.Children.Count; i++)
                        AddVariationRows(rows, node.Children[i], indentLevel + 1);

                    next = node.Children.Count > 0 ? node.Children[0] : null;
                }
                else
                {
                    // White move — pair with black response if one follows.
                    MoveNode? blackNode = (node.Children.Count > 0 && !node.Children[0].IsWhiteMove)
                        ? node.Children[0] : null;

                    rows.Add(new MoveListRow(blackNode != null
                        ? $"{node.MoveNumber}. {node.SanMove} | {blackNode.SanMove}"
                        : $"{node.MoveNumber}. {node.SanMove}", node, blackNode, true, indentLevel, isStart));
                    isStart = false;

                    // Alternative black responses to this white move.
                    for (int i = 1; i < node.Children.Count; i++)
                        AddVariationRows(rows, node.Children[i], indentLevel + 1);

                    if (blackNode != null)
                    {
                        // Alternative white continuations after the black response.
                        for (int i = 1; i < blackNode.Children.Count; i++)
                            AddVariationRows(rows, blackNode.Children[i], indentLevel + 1);

                        next = blackNode.Children.Count > 0 ? blackNode.Children[0] : null;
                    }
                    else
                    {
                        next = null;
                    }
                }

                node = next;
            }
        }

        // ── Input ────────────────────────────────────────────────────────────

        /// <summary>
        /// Arrow/Home/End/Page keys always go through the form's move-by-move navigation (or do
        /// nothing where navigation is blocked). Left to the list, they moved row by row, and each
        /// row selects its white move, so Right skipped every black move.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                    base.ProcessCmdKey(ref msg, keyData);   // parents first: the form navigates if allowed
                    return true;                             // never the list's own row-by-row movement
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int idx = IndexFromPoint(e.Location);
            if (idx >= 0 && idx < _rows.Count)
            {
                var pair = _rows[idx];
                if (pair.Black == null)
                {
                    // Full-width row — just let SelectedIndexChanged handle it.
                    _activeNode = pair.White;
                }
                else
                {
                    // Determine which half was clicked, accounting for variation indent.
                    int indentPx = pair.IndentLevel * 14;
                    int mid = indentPx + (Width - indentPx) / 2;
                    _activeNode = e.X < mid ? pair.White : pair.Black;

                    // If the row was already selected, SelectedIndexChanged won't re-fire — navigate directly.
                    if (SelectedIndex == idx)
                    {
                        NodeSelected?.Invoke(_activeNode!);
                        Invalidate(GetItemRectangle(idx));
                    }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            if (IsNavigating()) return;

            int selected = SelectedIndex;
            if (selected < 0 || selected >= _rows.Count) return;

            var pair = _rows[selected];

            // Use _activeNode if it belongs to this row; otherwise default to white (left).
            if (_activeNode != pair.White && _activeNode != pair.Black)
                _activeNode = pair.White;

            if (_activeNode == null) return;
            NodeSelected?.Invoke(_activeNode);
        }

        // ── Drawing ──────────────────────────────────────────────────────────

        private string? SymbolFor(MoveNode? node) => AnalysisBoardForm.ReviewSymbolFor(ReviewProvider(), node);

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _rows.Count) return;
            if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;

            Font drawFont = Font;
            bool isDark = IsDarkTheme();
            bool rowSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            var pair = _rows[e.Index];
            int indentPx = pair.IndentLevel * 14;

            if (pair.Black == null)
            {
                // Full-width row (unpaired or variation starting with a black move).
                DrawMoveCell(e.Graphics, e.Bounds, pair.White, SymbolFor(pair.White), rowSelected, drawFont, isDark,
                             isFullWidth: true, pair.IsVariation, indentPx, pair.IsVariationStart);
                e.DrawFocusRectangle();
                return;
            }

            // --- Paired row (main line or paired variation): split into halves ---
            int indentedLeft = e.Bounds.Left + indentPx;
            int usableWidth  = e.Bounds.Width - indentPx;
            int mid          = indentedLeft + usableWidth / 2;
            var leftBounds   = new Rectangle(indentedLeft, e.Bounds.Top, usableWidth / 2, e.Bounds.Height);
            var rightBounds  = new Rectangle(mid,          e.Bounds.Top, usableWidth / 2, e.Bounds.Height);

            bool leftActive  = _activeNode == pair.White;
            bool rightActive = _activeNode == pair.Black;

            // Clear the indent gutter.
            if (indentPx > 0)
            {
                using var gutter = new SolidBrush(BackColor);
                e.Graphics.FillRectangle(gutter, new Rectangle(e.Bounds.Left, e.Bounds.Top, indentPx, e.Bounds.Height));
            }

            // Alternating row tint on unselected main-line rows for readability.
            Color rowTint = !pair.IsVariation && e.Index % 2 == 1
                ? (isDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0))
                : Color.Transparent;

            // Left half background.
            Color leftBg = (rowSelected && leftActive) || (rowSelected && !rightActive)
                ? SystemColors.Highlight
                : BackColor;
            using (var lb = new SolidBrush(leftBg))
                e.Graphics.FillRectangle(lb, leftBounds);
            if (leftBg != SystemColors.Highlight && rowTint != Color.Transparent)
                using (var tb = new SolidBrush(rowTint))
                    e.Graphics.FillRectangle(tb, leftBounds);

            // Right half background.
            Color rightBg = rowSelected && rightActive ? SystemColors.Highlight : BackColor;
            using (var rb = new SolidBrush(rightBg))
                e.Graphics.FillRectangle(rb, rightBounds);
            if (rightBg != SystemColors.Highlight && rowTint != Color.Transparent)
                using (var tb = new SolidBrush(rowTint))
                    e.Graphics.FillRectangle(tb, rightBounds);

            // White/left half.
            bool leftSel = (rowSelected && leftActive) || (rowSelected && !rightActive);
            DrawMoveCell(e.Graphics, leftBounds, pair.White, SymbolFor(pair.White), leftSel, drawFont, isDark,
                         isFullWidth: false, pair.IsVariation, 0, pair.IsVariationStart);

            // Black/right half.
            bool rightSel = rowSelected && rightActive;
            DrawMoveCellBlack(e.Graphics, rightBounds, pair.Black, SymbolFor(pair.Black), rightSel, drawFont, isDark, pair.IsVariation);

            // Subtle column divider.
            using var sepPen = new Pen(isDark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0));
            e.Graphics.DrawLine(sepPen, mid, e.Bounds.Top + 2, mid, e.Bounds.Bottom - 2);

            e.DrawFocusRectangle();
        }

        private void DrawMoveCell(Graphics g, Rectangle bounds, MoveNode node, string? symbol,
                                  bool isSelected, Font drawFont, bool isDark, bool isFullWidth,
                                  bool isVariation = false, int indentPx = 0, bool isVariationStart = false)
        {
            if (isFullWidth)
            {
                using var bg = new SolidBrush(isSelected ? SystemColors.Highlight : BackColor);
                g.FillRectangle(bg, bounds);
            }

            string san = node.SanMove;
            // Variation rows get "(" on the first line and " " (alignment spacer) on continuations.
            string prefix = isVariation ? (isVariationStart ? "(" : " ") : "";
            string moveText = node.IsWhiteMove
                ? $"{prefix}{node.MoveNumber}. {san}"
                : $"{prefix}{node.MoveNumber}...{san}";

            string sym = symbol ?? "";
            (string display, Color symColor) = ExtractSymbol(moveText, sym, isDark);
            Color textColor = isVariation && !isSelected
                ? (isDark ? Color.Silver : Color.DimGray)
                : ResolveTextColor(node, isSelected, sym, symColor, isDark);

            float textX = bounds.Left + 3 + indentPx;

            try
            {
                using var brush = new SolidBrush(textColor);
                g.DrawString(display, drawFont, brush, textX, bounds.Top + 1);

                if (!string.IsNullOrEmpty(sym))
                {
                    var sz = g.MeasureString(display + " ", drawFont);
                    using var symBrush = new SolidBrush(symColor);
                    using var boldFont = new Font(drawFont.FontFamily, drawFont.Size, FontStyle.Bold);
                    g.DrawString(sym, boldFont, symBrush, textX + sz.Width - 4, bounds.Top + 1);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or ExternalException or ObjectDisposedException)
            {
                // GDI resource in a bad state — recreate font from config to guarantee text is visible.
                try
                {
                    var (family, size) = FallbackFont();
                    using var safeFont = new Font(family, size);
                    using var safeBrush = new SolidBrush(isSelected ? (isDark ? Color.White : SystemColors.HighlightText) : (isDark ? Color.White : Color.Black));
                    g.DrawString(display, safeFont, safeBrush, textX, bounds.Top + 1);
                }
                catch { }
            }
        }

        private void DrawMoveCellBlack(Graphics g, Rectangle bounds, MoveNode? node, string? symbol,
                                       bool isSelected, Font drawFont, bool isDark, bool isVariation = false)
        {
            if (node == null) return;

            string sym = symbol ?? "";
            string san = node.SanMove;
            (string display, Color symColor) = ExtractSymbol(san, sym, isDark);
            Color textColor = isVariation && !isSelected
                ? (isDark ? Color.Silver : Color.DimGray)
                : ResolveTextColor(node, isSelected, sym, symColor, isDark);

            try
            {
                using var brush = new SolidBrush(textColor);
                g.DrawString(display, drawFont, brush, bounds.Left + 6, bounds.Top + 1);

                if (!string.IsNullOrEmpty(sym))
                {
                    var sz = g.MeasureString(display + " ", drawFont);
                    using var symBrush = new SolidBrush(symColor);
                    using var boldFont = new Font(drawFont.FontFamily, drawFont.Size, FontStyle.Bold);
                    g.DrawString(sym, boldFont, symBrush, bounds.Left + 6 + sz.Width - 4, bounds.Top + 1);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or ExternalException or ObjectDisposedException)
            {
                try
                {
                    var (family, size) = FallbackFont();
                    using var safeFont = new Font(family, size);
                    using var safeBrush = new SolidBrush(isSelected ? (isDark ? Color.White : SystemColors.HighlightText) : (isDark ? Color.White : Color.Black));
                    g.DrawString(display, safeFont, safeBrush, bounds.Left + 6, bounds.Top + 1);
                }
                catch { }
            }
        }

        private static (string text, Color symColor) ExtractSymbol(string moveText, string sym, bool isDark)
        {
            if (string.IsNullOrEmpty(sym)) return (moveText, Color.Empty);
            Color c = sym switch
            {
                "!!"  => ColorScheme.BrilliantColor,
                "??"  => ColorScheme.BlunderColor,
                "?!"  => isDark ? ColorScheme.InaccuracyColor : Color.DarkGoldenrod,
                "?"   => isDark ? ColorScheme.MistakeColor : Color.Chocolate,
                "!"   => ColorScheme.OnlyMoveColor,
                _     => Color.Empty
            };
            return (moveText, c);
        }

        private Color ResolveTextColor(MoveNode node, bool isSelected, string sym, Color symColor, bool isDark)
        {
            if (isSelected) return isDark ? Color.White : SystemColors.HighlightText;
            if (!string.IsNullOrEmpty(sym) && symColor != Color.Empty) return symColor;

            var review = ReviewProvider();
            if (review != null && review.TryGetValue(node, out var cr))
            {
                return cr.Quality switch
                {
                    MoveQualityAnalyzer.MoveQuality.Precise   => isDark ? Color.FromArgb(89, 153, 191) : Color.SteelBlue,
                    MoveQualityAnalyzer.MoveQuality.Best      => isDark ? ColorScheme.BestMoveColor : Color.ForestGreen,
                    MoveQualityAnalyzer.MoveQuality.Excellent => isDark ? ColorScheme.ExcellentMoveColor : Color.SeaGreen,
                    MoveQualityAnalyzer.MoveQuality.Good      => isDark ? ColorScheme.GoodMoveColor : Color.OliveDrab,
                    _ => isDark ? Color.White : Color.Black
                };
            }
            return isDark ? Color.White : Color.Black;
        }
    }
}
