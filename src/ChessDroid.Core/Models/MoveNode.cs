namespace ChessDroid.Models
{
    /// <summary>
    /// Represents a node in the move tree for analysis board variations.
    /// Supports branching variations where the user can explore alternative lines.
    /// </summary>
    public class MoveNode
    {
        /// <summary>UCI notation of the move (e.g., "e2e4")</summary>
        public string UciMove { get; set; } = "";

        /// <summary>SAN notation of the move (e.g., "e4")</summary>
        public string SanMove { get; set; } = "";

        /// <summary>FEN after this move is played</summary>
        public string FEN { get; set; } = "";

        /// <summary>FEN before this move (parent's FEN or initial position)</summary>
        public string ParentFEN { get; set; } = "";

        /// <summary>Engine evaluation after this move (pawns, White's perspective). Null until analyzed.</summary>
        public double? Evaluation { get; set; }

        /// <summary>Parent node (null for root)</summary>
        public MoveNode? Parent { get; set; }

        /// <summary>Child nodes (alternative moves from this position)</summary>
        public List<MoveNode> Children { get; set; } = new List<MoveNode>();

        /// <summary>Half-move number (0-based, ply count from start)</summary>
        public int HalfMove { get; set; }

        /// <summary>Whether this is the main line (first child of parent)</summary>
        public bool IsMainLine => Parent == null || Parent.Children.Count == 0 || Parent.Children[0] == this;

        /// <summary>True when this node was inserted by the PV engine line, not played by the user.</summary>
        public bool IsFromPv { get; set; }

        /// <summary>Variation depth (0 for main line, increments for each branch)</summary>
        public int VariationDepth { get; set; }

        /// <summary>
        /// Gets the move number for display (1-based, full move number)
        /// </summary>
        public int MoveNumber => (HalfMove / 2) + 1;

        /// <summary>
        /// Whether this is a white move
        /// </summary>
        public bool IsWhiteMove => HalfMove % 2 == 0;

        /// <summary>
        /// Add a child node (variation)
        /// </summary>
        public MoveNode AddChild(string uciMove, string sanMove, string fen, bool forceVariation = false)
        {
            var child = new MoveNode
            {
                UciMove = uciMove,
                SanMove = sanMove,
                FEN = fen,
                ParentFEN = this.FEN,
                Parent = this,
                HalfMove = this.HalfMove + 1,
                VariationDepth = this.VariationDepth
            };

            // If this is not the first child, it's a variation and goes deeper
            if (Children.Count > 0 || forceVariation)
            {
                child.VariationDepth = this.VariationDepth + 1;
            }

            Children.Add(child);
            return child;
        }

        /// <summary>
        /// Check if a move already exists as a child
        /// </summary>
        public MoveNode? FindChild(string uciMove)
        {
            return Children.FirstOrDefault(c => c.UciMove == uciMove);
        }

        /// <summary>
        /// Get the main line continuation (first child)
        /// </summary>
        public MoveNode? GetMainLine()
        {
            return Children.Count > 0 ? Children[0] : null;
        }

        /// <summary>True when every node from the root down to this one is a first child: the game's own line.</summary>
        public bool IsOnGameLine
        {
            get
            {
                for (var n = this; n != null; n = n.Parent)
                    if (!n.IsMainLine) return false;
                return true;
            }
        }

        /// <summary>
        /// The next moves stored here that aren't among <paramref name="listedMoves"/> (the engine's
        /// top lines' first moves), in tree order, at most <paramref name="max"/>. IsGameMove is set
        /// for the first child of a position on the game's line; every other one is a variation move.
        /// </summary>
        public List<(string Uci, bool IsGameMove)> GetUnlistedNextMoves(IEnumerable<string> listedMoves, int max)
        {
            var listed = new HashSet<string>(listedMoves);
            bool onGameLine = IsOnGameLine;
            var result = new List<(string, bool)>();
            for (int i = 0; i < Children.Count && result.Count < max; i++)
            {
                string uci = Children[i].UciMove;
                if (string.IsNullOrEmpty(uci) || uci.Length < 4 || listed.Contains(uci)) continue;
                result.Add((uci, i == 0 && onGameLine));
            }
            return result;
        }

        /// <summary>
        /// Navigate to next move in main line
        /// </summary>
        public MoveNode? Next()
        {
            return GetMainLine();
        }

        /// <summary>
        /// Get index of this node among siblings
        /// </summary>
        public int GetVariationIndex()
        {
            if (Parent == null) return 0;
            return Parent.Children.IndexOf(this);
        }

        /// <summary>
        /// Navigate to next variation at same level
        /// </summary>
        public MoveNode? NextVariation()
        {
            if (Parent == null) return null;
            int idx = GetVariationIndex();
            if (idx < Parent.Children.Count - 1)
                return Parent.Children[idx + 1];
            return null;
        }

        /// <summary>
        /// Navigate to previous variation at same level
        /// </summary>
        public MoveNode? PreviousVariation()
        {
            if (Parent == null) return null;
            int idx = GetVariationIndex();
            if (idx > 0)
                return Parent.Children[idx - 1];
            return null;
        }
    }

    /// <summary>
    /// Represents the entire game tree with a root node
    /// </summary>
    public class MoveTree
    {
        /// <summary>Root node (represents starting position, no move)</summary>
        public MoveNode Root { get; private set; }

        /// <summary>Current position in the tree</summary>
        public MoveNode CurrentNode { get; set; }

        public MoveTree(string initialFEN)
        {
            Root = new MoveNode
            {
                FEN = initialFEN,
                HalfMove = RootHalfMove(initialFEN), // Root is before first move
                VariationDepth = 0
            };
            CurrentNode = Root;
        }

        /// <summary>
        /// The root's half-move from the FEN's side to move and move number, so the first move
        /// gets its real colour and number ("3... Nf6" from a black-to-move FEN at move 3). It was
        /// always -1 ("before White's move 1"): every game from a FEN was numbered from 1, and a
        /// black-to-move start had all colours swapped (1. Nf6 | Nc3, review counts per side).
        /// </summary>
        internal static int RootHalfMove(string fen)
        {
            var parts = (fen ?? "").Trim().Split(' ');
            bool blackToMove = parts.Length > 1 && parts[1] == "b";
            int fullMove = parts.Length > 5 && int.TryParse(parts[5], out int n) && n > 0 ? n : 1;
            return 2 * (fullMove - 1) + (blackToMove ? 1 : 0) - 1;
        }

        /// <summary>
        /// Add a move from the current position.
        /// If the move already exists, navigate to it.
        /// If we're not at the end of a line, creates a variation.
        /// </summary>
        public MoveNode AddMove(string uciMove, string sanMove, string fen)
        {
            // Check if move already exists
            var existing = CurrentNode.FindChild(uciMove);
            if (existing != null)
            {
                CurrentNode = existing;
                return existing;
            }

            // Add new move
            var newNode = CurrentNode.AddChild(uciMove, sanMove, fen);
            CurrentNode = newNode;
            return newNode;
        }

        /// <summary>
        /// Add a move as a child of a specific node, without touching CurrentNode. Used by
        /// live engine matches so a move the engines just played always extends the actual
        /// game line, even if the viewer has navigated CurrentNode elsewhere to browse —
        /// AddMove's behavior of appending to CurrentNode would otherwise let a live move
        /// silently branch off whatever position the viewer happens to be looking at.
        /// The move always becomes the main line (Children[0]): the viewer may already have
        /// started their own variation from this position (or inserted an engine line), and
        /// that must drop to a variation rather than take the real game's place.
        /// </summary>
        public static MoveNode AddMoveAt(MoveNode parent, string uciMove, string sanMove, string fen)
        {
            var node = parent.FindChild(uciMove) ?? parent.AddChild(uciMove, sanMove, fen);
            PromoteToMainLine(node);
            return node;
        }

        /// <summary>
        /// Makes a node its parent's main-line child (Children[0]), dropping the others to
        /// variations, and re-derives VariationDepth below the parent so it stays consistent.
        /// </summary>
        public static void PromoteToMainLine(MoveNode node)
        {
            if (node.Parent == null) return;
            node.IsFromPv = false;
            var siblings = node.Parent.Children;
            int idx = siblings.IndexOf(node);
            if (idx > 0)
            {
                siblings.RemoveAt(idx);
                siblings.Insert(0, node);
            }
            PropagateVariationDepth(node.Parent);
        }

        private static void PropagateVariationDepth(MoveNode parent)
        {
            for (int i = 0; i < parent.Children.Count; i++)
            {
                var child = parent.Children[i];
                child.VariationDepth = i == 0 ? parent.VariationDepth : parent.VariationDepth + 1;
                PropagateVariationDepth(child);
            }
        }

        /// <summary>
        /// Navigate to beginning (root)
        /// </summary>
        public void GoToStart()
        {
            CurrentNode = Root;
        }

        /// <summary>
        /// Navigate to end of current line
        /// </summary>
        public void GoToEnd()
        {
            while (CurrentNode.Children.Count > 0)
            {
                CurrentNode = CurrentNode.Children[0];
            }
        }

        /// <summary>
        /// Navigate forward one move (main line)
        /// </summary>
        public bool GoForward()
        {
            var next = CurrentNode.Next();
            if (next != null)
            {
                CurrentNode = next;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Navigate backward one move
        /// </summary>
        public bool GoBack()
        {
            if (CurrentNode.Parent != null)
            {
                CurrentNode = CurrentNode.Parent;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Navigate to a specific node
        /// </summary>
        public void GoToNode(MoveNode node)
        {
            CurrentNode = node;
        }

        /// <summary>
        /// Get the main line from root
        /// </summary>
        public List<MoveNode> GetMainLine()
        {
            var line = new List<MoveNode>();
            var node = Root;
            while (node.Children.Count > 0)
            {
                node = node.Children[0];
                line.Add(node);
            }
            return line;
        }

        /// <summary>
        /// Clear everything and reset to initial position
        /// </summary>
        /// <summary>Takes over another tree's moves (e.g. one read from PGN), keeping this instance.</summary>
        public void Adopt(MoveTree other)
        {
            Root = other.Root;
            CurrentNode = other.CurrentNode;
        }

        public void Clear(string initialFEN)
        {
            Root = new MoveNode
            {
                FEN = initialFEN,
                HalfMove = RootHalfMove(initialFEN),
                VariationDepth = 0
            };
            CurrentNode = Root;
        }

        /// <summary>
        /// Get total number of moves in main line
        /// </summary>
        public int MainLineLength => GetMainLine().Count;

        /// <summary>
        /// Check if we have any variations anywhere in the tree
        /// </summary>
        public bool HasVariations()
        {
            return HasVariationsRecursive(Root);
        }

        private static bool HasVariationsRecursive(MoveNode node)
        {
            if (node.Children.Count > 1) return true;
            foreach (var child in node.Children)
            {
                if (HasVariationsRecursive(child)) return true;
            }
            return false;
        }
    }
}
