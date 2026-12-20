namespace ChessDroid
{
    public class HelpForm : Form
    {
        private RichTextBox txtHelp = null!;
        private Button btnClose = null!;

        public HelpForm()
        {
            InitializeComponent();
            LoadHelpText();
        }

        private void InitializeComponent()
        {
            this.Text = "chessdroid://help";
            this.Size = new Size(700, 750);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            txtHelp = new RichTextBox
            {
                Location = new Point(10, 10),
                Size = new Size(665, 650),
                ReadOnly = true,
                BackColor = Color.White,
                Font = new Font("Courier New", 9F, FontStyle.Regular),
                BorderStyle = BorderStyle.FixedSingle,
                ScrollBars = RichTextBoxScrollBars.Vertical
            };
            this.Controls.Add(txtHelp);

            btnClose = new Button
            {
                Text = "Close",
                Location = new Point(300, 670),
                Size = new Size(85, 30),
                DialogResult = DialogResult.OK
            };
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);

            this.AcceptButton = btnClose;
            this.CancelButton = btnClose;
        }

        private void LoadHelpText()
        {
            string helpText = BuildHelpText();
            txtHelp.Text = helpText;
            txtHelp.SelectionStart = 0;
            txtHelp.ScrollToCaret();
        }

        /// <summary>The help text, with this build's version.</summary>
        internal static string BuildHelpText()
        {
            string version = Application.ProductVersion.Split('+')[0];
            return HelpTemplate.Replace("{VERSION}", version, StringComparison.Ordinal).ReplaceLineEndings("\r\n");
        }

        private const string HelpTemplate = """
CHESSDROID v{VERSION} - CHESS ANALYSIS BOARD

═══════════════════════════════════════════════════════════════
FEATURES AT A GLANCE
═══════════════════════════════════════════════════════════════

  • Move explanations: tactics (pins, forks, skewers, x-rays...)
    and positional ideas, next to each engine line
  • Endgame section: the ending and what matters in it, zugzwang
    included
  • Game review: Brilliant !! to Blunder ??, accuracy per side
  • Continuous analysis with live depth-by-depth streaming
  • Opening book (Polyglot .bin) + ECO opening names
  • Bot mode -- Elo targeting 1320-3190, Friendly or Challenge
  • Engine vs Engine matches + round-robin Tournament mode
  • Chess 960 (Fischer Random) -- position browser + bot games
  • Training -- Square, Vision, Opening, Puzzles, Drills
  • Opening Explorer -- browse the openings, load one onto the board
  • Game Library -- save games (with their review) and open them again
  • Annotated PGN import/export (NAGs, evals, review accuracy)
  • Eval bar + eval graph
  • Click a line's evaluation to play it out on the board, or the
    "..." at its end to read the rest of a long line
  • Threat arrows (red), engine arrows and book arrows
  • Sound effects, board effects (gradient, vignette, glow, frame)
  • 21 piece sets, 8 UI themes, custom board colors

═══════════════════════════════════════════════════════════════
KEYBOARD SHORTCUTS
═══════════════════════════════════════════════════════════════

  Left / Right     Navigate moves (previous / next)
  Up / Down        Navigate variations at same level
  Home / End       Jump to start / end of game
  Ctrl+N           New Game
  Ctrl+F           Flip Board
  Backspace        Take back last move

═══════════════════════════════════════════════════════════════
ENGINE
═══════════════════════════════════════════════════════════════

Chess Engine - Choose from the engines in the Engines folder
  Bundled: Stockfish 19 (default), Stockfish 8, Berserk 13,
  Ethereal 14.40

Engine Depth (1-40)
  • 12-18: Good balance of speed and quality
  • 19-30: Stronger, slower
  • 31-40: Deep analysis, may take time on complex positions

Continuous analysis - Live streaming up to max depth, then the
  full result with explanations at the final depth
Auto-play speed - Delay between moves, 200-2000 ms (default 600)
Syzygy tablebase path - Optional; the engine uses the tablebases
  in endgames
Response Timeout / Max Retries / Move Timeout - How long to wait
  for the engine, and how often to retry

═══════════════════════════════════════════════════════════════
ANALYSIS
═══════════════════════════════════════════════════════════════

Show Best / 2nd Best / 3rd Best Line - Engine lines to display
Engine Arrows - None / Best only / Best + 2nd / All 3 / Only moves (the best move, only when it is the only good one)
Show Eval Bar, Console Font

Feature toggles (independently controllable):
  Show Explanations   - The text next to each engine line
  Tactical Analysis   - Pins, forks, sacrifices, zwischenzug
  Positional Analysis - Pawn structure, outposts, king safety
  Endgame Analysis    - Which ending it is and what matters in it
  Opening Principles  - Central pawns and development, first moves
  Threats Analysis    - Opponent threats, mate-in-1 detection
  Win/Draw/Loss       - Win/Draw/Loss percentages and the position in words
  Show Opening Name   - The opening's ECO code and name
  Move Quality        - Brilliant / Best ... labels on each line
  Show Book Moves     - The opening book's moves for the position

Play style - Aggressiveness, Solid to Aggressive: which line is
  recommended when the engine's evals are within 0.30

═══════════════════════════════════════════════════════════════
BOT MODE
═══════════════════════════════════════════════════════════════

Elo targeting from 1320 (Beginner) to 3190 (Superhuman).
  Presets: Beginner 1350 / Club 1700 / Advanced 2100 / Expert 2500

Choose engine, color (White or Black), and mode:
  Friendly  - Analysis runs normally while you play
  Challenge - Engine eval hidden; no arrows, analysis or take backs

Take Back returns to before your last move (and the bot's reply).
Draw detection: insufficient material, 50-move rule, threefold.

═══════════════════════════════════════════════════════════════
CHESS 960
═══════════════════════════════════════════════════════════════

960 Fischer Random starting positions. Click the 960 toolbar
button to open the position browser -- filter by SP number or
piece layout (e.g. 518 or RNBQKBNR). Load a position or launch
a bot game directly from the browser.

SP-518 = RNBQKBNR = standard chess starting position.

═══════════════════════════════════════════════════════════════
TRAINING
═══════════════════════════════════════════════════════════════

Square   - Find the named square: Easy (hover shows the square's
           name) or Challenge (no hints), as White, Black or Random
Vision   - Is the square light or dark? Training, Timed, Survival
Opening  - Watch an opening play out, then recreate it move by
           move; a selected opening or a random one each round
Puzzles  - Training, Rush, Gauntlet (until the first mistake) and
           the Daily puzzle; filters for rating, opening and theme.
           400,000 Lichess puzzles are bundled; the puzzle pack
           adds the full 5.9M
Drills   - 10 PGN studies (tactics + endgames). Pick a study and a
           position, then Practice vs Bot or Watch engines play it

Personal bests are saved per mode.

═══════════════════════════════════════════════════════════════
BOARD AND STYLE
═══════════════════════════════════════════════════════════════

Light / Dark Squares - Board colors
Square Labels        - Square names (e4, d5...) on the board
Coordinates          - Board coordinates (a-h, 1-8)
Move Highlight       - The last move's squares
Legal Move Dots      - Where the picked-up piece can go
Piece Movement       - Drag, Click, or Both
Panel Layout         - Order of board, moves and analysis
Material Strips      - Captured pieces above and below the board
Eval Graph           - Move-by-move eval curve across the game
Animations           - Piece movement, with its speed in ms
Board Effects        - Gradient, Vignette, Piece Glow, Board Frame
Book Arrows          - Arrows for the opening book's moves
Threat Arrows        - Red arrows for opponent threats
Sound effects        - Move, capture, check and game-end sounds
Theme                - Dark / Light / Cyberpunk / Dracula / Nord /
                       Sepia / Solarized / Miami

═══════════════════════════════════════════════════════════════
TIPS
═══════════════════════════════════════════════════════════════

Engine slow      -> Reduce Depth in Settings
No book arrows   -> Ensure a .bin file is in the Books folder
Threat arrows    -> Enable in Settings > Threat Arrows
Bot draw         -> Detected automatically (repetition/50-move)
""";
    }
}
