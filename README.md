# chessdroid

[![.NET](https://img.shields.io/badge/.NET-8.0-blue.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Platform](https://img.shields.io/badge/platform-Windows-lightgrey.svg)](https://www.microsoft.com/windows)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-3.26.0-brightgreen.svg)](CHANGELOG.md)

**Offline chess analysis and training for Windows**

chessdroid is a free desktop app for focused chess study. Every engine line comes with a
plain-English reason, checked against the line itself, so it tells you what a move really does.
Analyze games, play the bot, run engine tournaments and train, all on your own computer with
no internet connection needed.

It ships ready to use: four engines (Stockfish 19 is the default), an opening book, 400,000
Lichess puzzles, drills and 21 piece sets.

<img src="chessdroid.png" alt="chessdroid" width="200">

Website: [chessdroid.net](https://chessdroid.net)

## Features

### Analysis Board
- **Auto-analysis** on every move, with up to 3 engine lines, each explained in plain English: the tactic, the named mate, or what a quiet move is for
- **Fixed depth or continuous**: stop at the depth you choose, or watch the lines deepen live
- **Endgame section**: names the ending and what matters in it, such as Lucena and Philidor, pawn races, the opposition and zugzwang
- **Engine arrows** for the top lines, **threat arrows** for the opponent's threats, and your own right-click arrows and highlights
- **Move tree with variations**: click or drag moves and branch freely
- **Engine lines you can play out**: click a line's evaluation to add it to the move tree and watch it on the board, or the **...** at its end to read the rest of a long line
- **Your move, graded**: a move that isn't among the engine's top lines is searched on its own and graded, and so is every variation you try
- **Evaluation bar, eval graph and WDL**: win/draw/loss odds, and a score graph you can click to jump to any move
- **Auto-play** steps through a game at the speed you set
- **Openings**: the opening's name, the book's moves as arrows, and an explorer to find an opening and load it onto the board
- **PGN import/export** with nested variations, comments and review symbols; multi-game PGN files open with a game picker
- **Game Library**: save games and reload them with their review
- **Position Editor**, FEN load and copy, and **Chess960** with a browser of all 960 start positions
- **Syzygy tablebases**: point Settings at your tablebase files for offline endgame lookup

### Game Review
- **Move classification**: Brilliant !!, Precise !, Best, Excellent, Good, Inaccuracy ?!, Mistake ?, Blunder ??
- **Accuracy** per side, a list of the key moments, and a quality badge on each move's square while you step through
- Explanations name the tactic (pins, forks, skewers, discovered attacks, deflections, decoys, zwischenzug, sacrifices and more), what a blunder allows, and the threats and defences a move creates

### Play and Compete
- **Play vs Bot** at a chosen Elo (1320–3190) or a preset, in Friendly mode (analysis on) or Challenge mode (no hints), from the start or any position, Chess960 included
- **Engine vs Engine** match series with time controls, adjudication, colour swaps and openings from the book
- **Tournament Mode**: round-robin or manual pairings, up to 4 games live at once, standings, and every game saved as PGN
- **Chessdroid Rating**: a rating ladder for your engines, seeded from CCRL and updated by the games they play in chessdroid

### Training
- **Puzzles**: Lichess puzzles in Training, **Rush** (against the clock), **Gauntlet** (until the first mistake) and a **Daily Puzzle**, filtered by theme, opening or rating
- **Drills**: 10 sets of endgame and tactics studies from Lichess, to practise against the bot or watch two engines play out
- **Opening Training**: watch an opening, then recreate it move by move
- **Board Vision** and **Square Training**: learn the board's squares and colours, with timed and survival modes
- Personal bests and streaks for every mode, in one stats window

### Make It Yours
- **8 themes**: Dark, Light, Cyberpunk, Dracula, Nord, Sepia, Solarized, Miami
- **21 piece sets**, any board colours, and board effects (gradient, vignette, piece glow, frame)
- **Panel layout**: put the Board, Moves and Analysis panels in any order
- Click, drag or both for moves; animations, sounds, coordinates and each part of the analysis can be switched on or off

## Requirements

- Windows 10 or 11, 64-bit
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## Installation

1. Download the latest ZIP from the [Releases](https://github.com/jio1337/chessdroid/releases/latest) page.
2. Extract it to any folder.
3. Run `chessdroid.exe`.

Nothing is installed: settings are kept in `config.json` next to the app. The download includes
two of the puzzle database's chunks (400,000 puzzles). For all 5.94 million, get the
[puzzle pack](https://github.com/jio1337/chessdroid/releases/tag/puzzles-pack) and copy its CSV
files into the `Puzzles/` folder.

## Quick Start

1. **Launch chessdroid.** It starts on Stockfish 19 and analyses the position straight away.
2. **Make moves** by clicking or dragging. The analysis follows every move.
3. **Read the lines**: each engine line shows its evaluation and why the move is good or bad.
4. **Review a game**: Import PGN (paste or open a file), then Analyze to classify every move.
5. **Change engine** or anything else under ⚙ Settings.

The [User Guide](USER_GUIDE.md) covers each mode in more detail.

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| `←` / `→` | Previous / next move |
| `↑` / `↓` | Switch between variations at the current move |
| `Home` / `End` | Start / end of the game |
| `Backspace` | Take back the last move |
| `Ctrl+N` | New game |
| `Ctrl+F` | Flip the board |

## Engines

chessdroid works with any UCI engine. It ships with Stockfish 19, Stockfish 8, Berserk 13 and
Ethereal 14.40 in the `Engines/` folder; to add another, put its `.exe` there and pick it in
Settings. On first launch chessdroid picks the newest Stockfish it finds.

## Building from Source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```bash
git clone https://github.com/jio1337/chessdroid.git
cd chessdroid
dotnet build -c Release
dotnet run --project src/ChessDroid.App/chessdroid.csproj -c Release
```

The engines, piece sets and puzzles are not in the repository (they are large, and they have
their own licences). Copy the `Engines/`, `Templates/` and `Puzzles/` folders from a release ZIP
into `src/ChessDroid.App/`, and every build copies them to its output.

```bash
dotnet test          # the full suite: Core and App tests
```

Some App tests need `Engines/stockfish18.exe` or the piece sets and are skipped without them (as
on CI). See [ARCHITECTURE.md](ARCHITECTURE.md) for a tour of the code.

## Important Notice

**chessdroid is for study.** Use it to analyse finished games, solve puzzles and explore
positions. **Do not use it during live games**: that is cheating, and it breaks the terms of
every chess site. Please read the terms on [chessdroid.net](https://chessdroid.net/terms.html)
before downloading.

## FAQ

**Which engine should I use?**
Stockfish 19, the default, is the strongest. The others are there for variety, engine matches
and tournaments.

**Can I use chessdroid on Mac or Linux?**
No. It is a Windows (WinForms) app.

**What is the Chessdroid rating?**
CCRL ratings come from thousands of games on fixed hardware, which may not match how an engine
does with your settings. The Chessdroid rating starts from an engine's CCRL rating and then
moves only with the games it plays in chessdroid (matches and tournaments), giving a pecking
order for the engines you actually have.

**How do I add a piece set?**
Make a folder in `Templates/` with the 12 pieces as PNG or SVG files named `wK`, `wQ`, `wR`,
`wB`, `wN`, `wP`, `bK`, `bQ`, `bR`, `bB`, `bN`, `bP` (SVGs may also be lower case). The folder's
name appears in the piece set list.

## Support

chessdroid is free and always will be. If it has helped your chess, you can support it:

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-ffdd00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/chessdroid)

## License and Credits

chessdroid is released under the MIT License, see [LICENSE](LICENSE).

It ships with work by many other people, each under its own licence: the engines (GPLv3), the
piece sets from Lichess, the Lichess puzzles and studies, the opening book and opening names,
and the sounds. [CREDITS.md](CREDITS.md) lists every author, licence and source, and the
`licenses/` folder has the full texts.

Inspiration: [Stockfish](https://stockfishchess.org/), [Ethereal](https://github.com/AndyGrant/Ethereal)
and [Leela Chess Zero](https://lczero.org/) for the evaluation ideas and WDL display,
[Lichess](https://lichess.org/) for the accuracy formula, [Chess.com](https://www.chess.com/) for
the move classification symbols, and [Claude](https://claude.ai/) by Anthropic, which helped
build chessdroid.

## Disclaimer

chessdroid is an independent project, not affiliated with or endorsed by Chess.com, Lichess or
any other chess platform. All trademarks belong to their owners.

---

**Made with ♟️ by jio1337**
