## chessdroid — User Guide

### Welcome to chessdroid!

chessdroid is an offline chess analysis application built for focused study. Analyze positions, explore ideas, run engine tournaments, and train with your favorite UCI engines — with automatic analysis on every move, no buttons to press.

For the exact feature list of the version you're running, see [CHANGELOG.md](CHANGELOG.md).

---

## Quick Start

1. **Launch chessdroid** — Run `chessdroid.exe`
2. **Analysis starts on its own** — chessdroid opens on Stockfish 19; to use another engine, click ⚙ Settings and pick one from the Engines folder
3. **Make moves on the board** — Click or drag pieces to move them, analysis runs automatically
4. **Read the analysis** — See move classifications, explanations, WDL, and opening names
5. **Import a game** — Use Import PGN to analyze a complete game move by move

---

## Key Features

### **1. Analysis Board**

The Analysis Board is the heart of chessdroid — a complete interactive workspace for deep chess analysis.

**Capabilities:**
- **Interactive Board** — Click or drag to make moves with legal move validation
- **Engine Arrows** — Colored arrows on the board showing engine recommended moves (green=best, yellow=2nd, red=3rd); choose in Settings how many to show, or only the best move when it is the only good one
- **Play out an engine line** — Click a line's evaluation to add the line to the move tree as a variation and watch it on the board; click the **...** at the end of a long line to read the rest of it
- **Free-Draw Arrows** — Right-click and drag to draw arrows from any square to any square for your own analysis
- **Move Tree** — All moves tracked in a navigable list with variation branching
- **Auto-Analysis** — Engine analysis runs automatically on every move, new game, and form open, with caching for instant results. It stops at the depth set in Settings, or with **Continuous analysis** deepens live
- **Auto-play** — The **>>** button steps through the game by itself; its speed is in Settings
- **Opening Explorer** — The **📖 Openings** button lists the openings; pick one to load it onto the board
- **FEN Support** — Load any position via FEN string or start from the standard position
- **Position Editor** — Set up an arbitrary position piece by piece, including castling rights and side to move
- **Flip Board** — View from White or Black's perspective
- **PGN Import/Export** — Import games from any source, including multi-game PGN files (a picker lets you choose which game to load); export your analysis to standard PGN format with embedded move annotations
- **Move Classification** — Review games with colored quality symbols — Brilliant (!!), Blunder (??), Mistake (?), Inaccuracy (?!), Precise (!)
- **Move Quality Badge** — Colored badge overlaid on the destination square while navigating moves (teal=Brilliant !!, yellow=Inaccuracy ?!, orange=Mistake ?, red=Blunder ??)
- **Evaluation Bar** — Visual position assessment with smooth transitions
- **Eval Graph** — Score history chart in the right panel; click any point to jump to that move
- **Game Library** — Save any analyzed game locally with player names, date, result, and accuracy scores; reload it later with the full move tree and classification restored

**Navigation:**
- Use arrow keys (← →) to step through moves
- Use ↑ / ↓ to switch between variations at the current position
- Press Home / End to jump to the start / end of the game
- Click any move in the list to jump to that position
- Press Backspace to take back the last move
- Press Ctrl+N for a new game, Ctrl+F to flip the board

---

### **2. Play vs Bot**

Challenge any UCI engine directly on the Analysis Board.

**Starting a game:**
1. Click the **♞** button on the Analysis Board
2. Set your target Elo (1320–3190) or pick a preset: Beginner (1350) / Club (1700) / Advanced (2100) / Expert (2500)
3. Choose **Friendly** or **Challenge** mode — Challenge hides engine arrows, eval bar, and analysis output, and disables take-back
4. Pick your engine, color (White or Black), then click Start — the board auto-flips if you play Black

**During the game:**
- In Friendly mode, analysis keeps running so you can see engine recommendations for your own moves
- Click **Take Back** (or Backspace) to undo your last move and the bot's response — only available in Friendly mode
- Click the bot button again (**Stop Bot**) to exit bot mode at any time

**Draw detection:** chessdroid automatically detects threefold repetition, insufficient material, and the 50-move rule.

**Note:** Bot mode, Engine Match mode, and Tournament mode are mutually exclusive — only one runs at a time.

**Chess engines that don't support Elo limiting** (e.g. Ethereal, Berserk) always play at full strength regardless of the Elo slider — chessdroid detects this at startup and warns you, showing the engine's CCRL rating instead of a false Elo label.

---

### **2b. Chess 960 (Fischer Random)**

Play chess with randomized starting positions for the back rank.

**Starting a Chess 960 game:**
1. Click the **960** button in the toolbar to open the position browser
2. Browse all 960 starting positions (each has an SP number and FEN)
3. Click **Load Position** to set up the position on the board, or **vs Bot** to start immediately
4. Click **Random** to jump to a random position

**Rules:** Chess 960 uses standard chess rules except for castling — the king and rook move to the same destination squares as in standard chess (g1/c1 for White, g8/c8 for Black), regardless of where they start. The path between king and rook must be clear of other pieces.

**Note:** When playing Chess 960 vs Bot, the engine is automatically configured for Chess960 mode.

---

### **3. Engine vs Engine Matches**

Watch two chess engines battle head-to-head on the Analysis Board.

**Setting up a match:**
1. Click the **⚔** button to open the **Engine Match** panel
2. Select engines for White and Black from your Engines folder
3. Choose a time control, such as Fixed Depth, Time per Move, or Total Time + Increment
4. Set the number of games (1–20); the engines swap colours between games
5. Optionally start from the current position or an opening from the book, play Chess960, or auto-adjudicate decided and drawn games
6. Click **Start Match**

The match runs automatically until checkmate, stalemate, or you click Stop. All moves are recorded in the move list for post-game analysis, and with **Auto-save PGN** checked each finished game is saved in the `MatchGames` folder next to chessdroid.exe. The moves keep the analysis made during the match, so stepping back through them shows it at once. If both engines have a CCRL rating configured, the match also updates their Chessdroid rating (see below).

---

### **3b. Tournament Mode**

Run multiple engine-vs-engine match series at once, in a 2×2 live board grid.

**Setting up a tournament:**
1. Click the **🏆** button and choose a pairing mode:
   - **Round-robin** — pick a pool of engines, every pair plays a series against each other
   - **Manual** — set up to 4 specific pairings yourself
2. Set games per match, time control, and whether to auto-adjudicate clearly decided/drawn positions
3. Optionally enable an opening book so games don't all start from the standard position
4. Leave **"Update Chessdroid ratings after finishing"** checked (default on) if you want these games to count toward the engines' Chessdroid ratings
5. Click Start Tournament

**During the tournament:**
- Up to 4 pairings run concurrently; as a pairing finishes its series, the next queued pairing starts on that board
- Click any board to expand it full-size and attach the live annotator engine; click again to return to the overview
- Live standings (score, wins/draws/losses, games played) update after every series
- Click **Stop** to end the tournament early — this stops every game, not just the focused one, and still saves whatever results were completed

When the tournament finishes, results (standings + full PGN of every game played) are saved to a `tournament_<timestamp>.txt` file next to chessdroid.exe.

---

### **3c. Chessdroid Rating Ladder**

CCRL ratings come from thousands of games under fixed conditions on dedicated hardware — not necessarily representative of how an engine performs under the settings and time controls you actually use. The **Chessdroid rating** is a separate, locally-calibrated rating: it seeds from an engine's CCRL rating the first time it plays a game inside chessdroid, then drifts based only on games it actually plays here (1v1 Engine Matches and, optionally, Tournament games).

It uses a higher K-factor (32, vs. FIDE's 10) so it converges to a meaningful estimate after a few dozen games instead of needing thousands. Think of it as a rough pecking order among the engines you actually have installed, not a competitor to CCRL.

View and compare engine ratings with the **Profiles** button in the Engine Match panel.

---

### **4. Move Classification**

Click **Analyze** to review a game. chessdroid uses Chess.com's symbols and judges each move by how much it lowers your winning chances compared to the engine's best move, so a slip matters less once the game is already decided. The thresholds adapt slightly to your Aggressiveness setting:

- **Inaccuracy (?!)** — your winning chances drop by 5 points out of 100 (about 0.5 pawns in an equal position)
- **Mistake (?)** — by 10 points (about 1.1 pawns)
- **Blunder (??)** — by 20 points (about 2.3 pawns)

**For the Best Move:**
- **Brilliant (!!)** — Piece sacrifice that maintains good position
  - Must sacrifice a piece (not recapturable by pawn)
  - Position remains good after the sacrifice
  - Says what the sacrifice is for, like "sacrifices queen, decoys queen to g5"
- **Precise (!)** — The only move that keeps a winning or saving advantage in a critical position

**Blunder Explanations:**
chessdroid explains WHY moves are bad — not just that they are blunders, but what tactical or positional consequences they create.

**Move Quality Labels:**
When the best move is the only good continuation, chessdroid highlights it:
- **⚡ only good move** — Best move keeps a slight/clear advantage; alternatives drop to equal or worse
- **⚡ only winning move** — Best move keeps a decisive advantage (≥1.50); alternatives lose it
- **⚡ only saving move** — Best move barely holds a difficult position; alternatives lose

```
+0.74 exd5 Qxd5 Nc3 ...
  → ⚡ only good move, captures pawn
+0.06 d3 dxe4 ...
  → INACCURACY equal position
```

---

### **5. Win/Draw/Loss Display (WDL)**

See your winning chances with detailed WDL probabilities:

```
Position: W:72% D:20% L:8% (clear advantage)
```

The percentages are the engine's own numbers for the best line, for the side to move (an estimate if the engine doesn't report any). The words follow the evaluation in pawns:

- **Equal position** — less than 0.30 either way
- **Slight edge** / **slight disadvantage** — from 0.30
- **Clear advantage** / **clear disadvantage** — from 0.70
- **Winning position** / **losing position** — from 1.50

---

### **6. Play Style Recommendations**

Choose your preferred playing style from **Very Solid** to **Very Aggressive**.

**How it works:**
- **0-20 (Very Solid)** — Prefers very safe, quiet positional moves
- **21-40 (Solid)** — Prefers safe moves that maintain position
- **41-60 (Balanced)** — Trusts engine's recommendation
- **61-80 (Aggressive)** — Prefers sharp, tactical moves
- **81-100 (Very Aggressive)** — Prefers the sharpest, most tactical moves

When your play style differs from the engine's top choice, chessdroid shows a "Recommended" section with the move that best fits your style while staying within an acceptable evaluation range.

---

### **7. Tactical Pattern Detection**

Each engine line says what the move does, checked against the line itself:

- **Fork** — One piece attacks multiple targets
- **Pin** — Piece can't move without exposing more valuable piece
- **Skewer** — Valuable piece must move, exposing less valuable piece
- **Discovered Attack** — Moving one piece reveals attack from another
- **Zwischenzug** — Intermediate move inserted into a tactical sequence
- **Deflection** — Force piece away from defense
- **Desperado** — Piece about to be captured makes final move
- **Decoy** — A piece is given up to draw the king or queen onto a bad square
- **Double and discovered checks**, x-rays, interference, trapped pieces and removed defenders
- **Promotions** — "h-pawn promotes in 3"
- **Named mates** — From smothered and back-rank mates to Vuković and Balestra mates

A tactic that comes a move or two later is named too: "sets up fork (wins rook)", "then double check (Nh6+)".

When there is no tactic, the text says what the move is for: "knight heads for f4", "offers queen trade", "stops a-pawn", "king goes for pawn on a7". If nothing certain can be said, it shows the evaluation in words, such as "equal position".

---

### **8. Threat & Defense Display**

**Threats** — NEW threats created by the move:
- Attacks on undefended pieces
- Pins, forks, skewers
- Promotion threats
- Check and checkmate threats

**Defenses** — Defensive aspects of the move:
- Protecting attacked pieces
- Blocking attacks on valuable pieces
- Escaping threats
- Improving king safety

Threats show only what CHANGED — if your piece was already attacking something before the move, it won't be reported again.

---

### **9. Opening Book & ECO Database**

- **12,379+ ECO positions** — Shows opening name with ECO code (e.g., "B01: Scandinavian Defense")
- **Polyglot Opening Books** — 1M+ positions from grandmaster games with book move percentages
- **Book Moves** — See what masters play in your position with frequency weights

---

### **10. Endgame Analysis**

In an ending, an **Endgame** section above the engine lines names it and gives up to three facts about the position:

```
Endgame: rook ending, White a pawn up
  • Lucena position: White wins with the bridge, the rook goes to the 4th rank to block the side checks
```

- **King and pawn against king** — solved exactly: who wins, and whether it depends on whose move it is
- **Known positions** — Lucena, Philidor, the wrong bishop, queen against a pawn about to promote
- **Pawns** — races, the opposition, passed pawns and the rooks behind them, majorities
- **Zugzwang** — checked with the engine after the lines are shown, with fixed-depth analysis and at most four pieces besides kings and pawns

A claim about who wins is left out when the engine disagrees. Turn the section off with **Endgame Analysis** in Settings.

---

### **11. Training & Study**

chessdroid includes a full training suite, accessible from the Training panel:

- **Puzzle Training** — 400,000 Lichess puzzles (CC0) are included; the [puzzle pack](https://github.com/jio1337/chessdroid/releases/tag/puzzles-pack) adds the rest of the 5.94 million. Includes **Puzzle Rush** (as many as you can solve against the clock), **Puzzle Gauntlet** (survival streak — one wrong move ends the run), and a **Daily Puzzle**. Filter by theme, opening or rating range.
- **Opening Training** — Recreate an opening move by move from memory; lifetime stats are kept per opening (total runs, perfect runs, mistakes, best run)
- **Vision Training** — Is the named square light or dark? With Training, Timed and Survival modes and personal bests
- **Square Training** — Find the named square on an empty board: Easy and Challenge difficulty, with separate personal bests for White, Black, and Random square sets
- **Training Stats** — Click the 📊 button for a unified view of personal bests across every training mode

---

### **12. Endgame & Tactics Drills**

Ten curated drill sets covering common endgame and tactical motifs, loaded from PGN study files.

- **Practice vs Bot** — Play out a drill position against the engine. The rest of the UI (mode switcher, New Game, etc.) locks while a drill is active, so you can't accidentally abandon it mid-game.
- **Watch engines** — Let two engines play the position out against each other while you observe

---

### **13. Feature Toggles**

Customize which analysis features you want to see, in Settings:

- **Show Best / 2nd Best / 3rd Best Line** and **Engine Arrows** — How many engine lines and arrows to show
- **Tactical Analysis** — Pins, forks, skewers, discovered attacks
- **Positional Analysis** — Pawn structure, outposts, mobility
- **Endgame Analysis** — The Endgame section: which ending it is and what matters in it
- **Opening Principles** — Center control, development
- **Threats Analysis** — Threat and defense information
- **Win/Draw/Loss** — The percentages and the position in words
- **Show Opening Name** — Detected opening
- **Show Book Moves** — Opening book suggestions
- **Move Quality** — Brilliant/Precise/Blunder/Mistake/Inaccuracy labels
- **Show Explanations** — Toggle full explanations off for a bare depth header + clickable PVs only

---

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| `←` / `→` | Navigate moves (previous / next) |
| `↑` / `↓` | Switch between variations at the current position |
| `Home` / `End` | Jump to the start / end of the game |
| `Backspace` | Take back last move |
| `Ctrl+N` | New game |
| `Ctrl+F` | Flip board |

---

## Settings Guide

### **Accessing Settings**

Click the **⚙** button on the Analysis Board to open Settings, organized into Engine, Analysis, Board, Effects and Style tabs.

### **Board Colors**

In the **Board** tab, click the color buttons next to "Light Squares" and "Dark Squares" to open the full Windows RGB color picker. Your chosen colors are applied immediately when you click **Save & Apply** and persist across sessions.

### **Panel Layout**

Choose how the Board, Moves, and Analysis panels are arranged from 6 presets — applied live, no restart needed.

### **Getting Started**

If you're new to chessdroid, a reasonable starting point:
- Enable Tactical Analysis, Opening Principles, and Engine Arrows so you can see what the engine is suggesting and why
- Leave Aggressiveness at 50 (Balanced) until you have a feel for how the slider affects recommendations
- Turn on Win/Draw/Loss once you're comfortable reading evaluations, for a more intuitive sense of winning chances

As you get more comfortable, enable Threats Analysis and Positional/Endgame Analysis for deeper explanations.

---

## Tips & Tricks

### **Tip 1: Use Move Classification for Quick Scanning**
- **!!** (Brilliant) = exceptional sacrifice move
- **!** (Precise) = the only move keeping the advantage
- **No symbol** = best or good move
- **?!** (Inaccuracy) = slightly suboptimal
- **?** (Mistake) = loses advantage
- **??** (Blunder) = major error

### **Tip 2: Compare Multiple Lines**
Enable 2nd and 3rd best lines to understand why one move is better than another.

### **Tip 3: Study Endgames with Specialized Analysis**
In an ending, read the Endgame section first: it tells you which ending it is and what decides it.

### **Tip 4: Use Play Style to Match Your Games**
Playing a must-win game? Set to 80-100. Need a safe draw? Set to 0-20.

### **Tip 5: Import PGN to Review Your Games**
Paste a game from Chess.com, Lichess, or any PGN source to analyze move by move with the Analyze button. If you paste a multi-game PGN (e.g. a tournament export), chessdroid will ask which game to load.

### **Tip 6: Check WDL for Close Decisions**
When evaluation is similar, WDL helps understand the true nature of the position.

### **Tip 7: Use Tournament Mode to Compare Engines**
Set up a round-robin between the engines you have installed and let the Chessdroid rating ladder tell you which actually performs best under your own settings and time control.

### **Tip 8: Add Custom Piece Sets**
Create a folder in `Templates/` with 12 PNG or SVG files (wK, wQ, wR, wB, wN, wP, bK, bQ, bR, bB, bN, bP) for your own piece theme.

---

## Learning with chessdroid

### **Tactical Training**
1. Load a tactical puzzle position via FEN, or start a Puzzle Training session
2. Try to find the solution
3. Check the analysis — did you spot the tactic?
4. Read the explanation to learn the pattern

### **Game Review**
1. Import your game via PGN
2. Click **Analyze** to review the entire game
3. Step through each move to see classifications
4. Focus on blunders and mistakes — read the explanations for why they're bad
5. Save it to your Game Library if you want to come back to it later

### **Opening Preparation**
1. Start from the standard position
2. Play your planned opening moves
3. Watch the ECO opening name update
4. Check book moves to see what grandmasters play
5. Compare with engine recommendations
6. Use Opening Training to drill the line from memory

### **Style Training**
1. Set your Aggressiveness slider to your preferred style
2. Analyze various positions
3. See when the engine agrees or disagrees with your style
4. Learn which moves are "sharp" vs "solid"

---

## Troubleshooting

### **Problem: No analysis appearing**
**Solution:** Ensure a UCI engine is configured in Settings. Place engine executables in the `Engines` folder.

### **Problem: Too much information displayed**
**Solution:** Disable some feature toggles in Settings, or turn off Show Explanations for a compact depth-header-only view.

### **Problem: Play Style slider doesn't seem to work**
**Solution:** Ensure Aggressiveness is NOT set to exactly 50 (balanced). The filtering only activates at 0-49 or 51-100.

### **Problem: Bot plays at full strength regardless of the Elo slider**
**Solution:** Some engines (e.g. Ethereal, Berserk) don't support UCI Elo limiting and always play at full strength. chessdroid detects and warns about this when the engine starts; the difficulty label switches to showing the engine's CCRL rating instead.

### **Problem: Take Back is greyed out**
**Solution:** Take-back is intentionally disabled in Challenge mode and during an active Endgame/Tactics Drill. Switch to Friendly mode, or finish/stop the drill first.

---

## Glossary

**SEE (Static Exchange Evaluation)** — Internal calculation for sacrifice and brilliant move detection (not shown in UI)

**WDL (Win/Draw/Loss)** — Probabilities for each game outcome based on engine evaluation

**Chessdroid Rating** — A locally-calibrated Elo-style rating, seeded from CCRL and updated from games actually played inside chessdroid (see section 3c above)

**Zwischenzug** — An intermediate move inserted into a tactical sequence (German for "in-between move")

**Zugzwang** — Position where any move worsens your position

**Outpost** — Strong square for piece that enemy pawns cannot attack

**Fork** — One piece attacking two or more pieces simultaneously

**Pin** — Piece that cannot move without exposing more valuable piece

**Skewer** — Valuable piece must move, exposing less valuable piece behind it

**Discovered Attack** — Moving one piece reveals attack from piece behind it

**ECO Code** — Encyclopedia of Chess Openings classification system

**Polyglot** — Standard opening book format used by chess GUIs

**UCI** — Universal Chess Interface protocol for engine communication

---

## Version History

chessdroid is actively developed. For the full, up-to-date version history, see [CHANGELOG.md](CHANGELOG.md).

---

## Credits

**chessdroid** — Created by jio1337

**Shipped with chessdroid** (each under its own licence; see `CREDITS.txt` and the `licenses/` folder next to the app, or [CREDITS.md](CREDITS.md)):
- **Engines** (GPLv3) — Stockfish 19 and Stockfish 8 by the Stockfish developers, Berserk 13 by Jay Honnold, Ethereal 14.40 by Andrew Grant, Alayan & Laldon
- **Piece sets** — from the Lichess project, by Colin M.L. Burnett (the Lichess set), sadsnake1, caderek, Jerry S., Maurizio Monge, Alexis Luengas, Armando Hernandez Marroquin, Maxime Chupin, usolando, therealqtpi, Kosal Sen, Eric Bentzen, Style-7 and David L. Brown
- **Puzzles** — the Lichess puzzle database (CC0)
- **Drills** — Lichess studies by NoseKnowsAll, silurianblue, jomega, Capta1n_Amer1ca and pietro2009
- **Opening book** — `codekiddy.bin` from the CodeKiddy Polyglot book collection
- **Opening names** — eco.json by Ömür Yanıkoğlu (MIT), built on Lichess's chess-openings (CC0)
- **Sounds** — Kenney (kenney.nl, CC0)
- **Libraries** — Svg (Ms-PL) and ExCSS (MIT)

**Inspired by:**
- Stockfish — Threat detection, win rate model, WDL
- Ethereal by Andrew Grant — Positional evaluation, pawn structure, SEE
- Leela Chess Zero (Lc0) — WDL display, position sharpness
- Chess.com — Move classification symbols
- Lichess — Win-probability accuracy formula

---

## Getting Help

- GitHub Issues: https://github.com/jio1337/chessdroid/issues
- Documentation: https://github.com/jio1337/chessdroid

---

## License

chessdroid is released under the MIT License. Free and open-source forever! The engines, piece sets, data and sounds it ships with keep their own licences, listed in the credits above.

---

**Enjoy analyzing with chessdroid!**
