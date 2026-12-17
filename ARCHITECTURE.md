# chessdroid Architecture

A guide to the code for anyone working on chessdroid: how it is split, where things live,
the patterns the code follows, and how it is tested. It describes v3.23.0. For what changed
between versions, see [CHANGELOG.md](CHANGELOG.md).

## Overview

chessdroid is a WinForms desktop app (.NET 8, Windows only) built around one window, the
Analysis Board. Engines run as separate processes and are driven over UCI. Everything else
(move generation, explanations, reviews, PGN, training) is chessdroid's own code.

```
chessdroid/
├── src/
│   ├── ChessDroid.Core/      Chess logic with no UI: rules, notation, PGN, books, models
│   └── ChessDroid.App/       The WinForms app: the window, its controllers and views,
│                             engine processes, analysis and explanations, dialogs
├── tests/
│   ├── ChessDroid.Tests/     Core tests (no WinForms)
│   ├── ChessDroid.Tests.App/ App tests, including the form tests that drive the real window
│   └── FakeUciEngine/        A scripted UCI engine for tests
├── licenses/, CREDITS.md     Licences and credits of everything the release ships
└── Directory.Build.props     The version (the one place it is set) and analyzer settings
```

**The rule for Core vs. App:** a type that needs nothing but a board or a FEN string, with no
`System.Windows.Forms`, files, engine processes or settings, belongs in `ChessDroid.Core`.
Everything else belongs in `ChessDroid.App`. App references Core; Core never references App.

## ChessDroid.Core

```
Core/
├── Models/
│   ├── ChessBoard.cs           The 8×8 board
│   ├── GameSession.cs          A position's full state: board, side to move, castling
│   │                           (with Chess960 rook files), en passant, move counters
│   ├── MoveNode.cs             The move tree (MoveTree and its nodes, with variations)
│   ├── Score.cs                An evaluation: centipawns or mate
│   ├── CastlingState.cs, PieceType.cs, BookMove.cs, SavedGame.cs
│   └── BotSettings.cs, EngineMatchConfig.cs, TournamentConfig.cs
└── Services/
    ├── MoveGenerator.cs        Legal moves and check detection, standard and Chess960.
    │                           The only implementation: everything that asks "is this
    │                           legal?" or "is the king in check?" comes here.
    ├── ChessRulesService.cs    Applying a move (ApplyUciMove), game-end detection
    ├── ChessNotationService.cs UCI ↔ SAN
    ├── ChessUtilities.cs       Piece values, attacks, paths, pins
    ├── FenValidator.cs         What is wrong with a FEN the user typed
    ├── RepetitionTracker.cs    Threefold repetition, shared by bot games, matches and drills
    ├── GameResult.cs           Game results and their PGN form
    ├── PgnReader.cs, PgnWriter.cs, PgnText.cs    PGN reading and writing
    ├── PolyglotBookReader.cs, PolyglotBookService.cs, PolyglotZobrist.cs
    │                           Polyglot (.bin) opening books
    ├── Chess960Service.cs      Chess960 start positions
    ├── BoardCache.cs, BoardPool.cs   Cached piece and attack maps, pooled boards
    ├── EvaluationParser.cs     UCI scores → Score
    └── EloCalculator.cs        The rating ladder's maths
```

`MoveGenerator` is checked by perft against published node counts for standard chess and
Chess960, so the rest of the code can rely on it.

## ChessDroid.App

```
App/
├── Program.cs                  Start-up: crash handlers, config, the default engine, the window
├── AnalysisBoardForm.cs        The main window, and partial files by area (see below)
├── AppConfig.cs                Settings, saved as config.json next to the app
├── AppMode.cs                  Analysis, bot, match or training: which mode the window is in
├── Modes/                      Controllers: what the window does
│   ├── AnalysisController.cs   Auto-analysis, its cache, arrows, and the game review
│   ├── NavigationController.cs Moving through the game, auto-play, playing out engine lines
│   ├── PositionController.cs   New game, Load FEN, Position Editor, Chess960
│   ├── GameRecordController.cs PGN import/export, game library, openings, players, result
│   ├── BotController.cs        Play vs Bot: the dialog, starting and ending, Challenge mode
│   ├── BotSession.cs           One bot game: the bot engine, its moves, draws
│   ├── MatchController.cs      Engine matches and drill Watch Engines
│   ├── ModeGate.cs             Which toolbar actions each active mode blocks
│   └── Training/
│       ├── TrainingShell.cs    Opening and closing Training, its sub-modes, rounds
│       ├── PuzzleController.cs Puzzles: Training, Rush, Gauntlet, Daily
│       ├── DrillController.cs  Drills: practice vs bot, watch engines
│       ├── OpeningController.cs, SquareController.cs, VisionController.cs
│       └── ITrainingHost.cs    What all training modes need from the window
├── Views/                      Views: how the window looks
│   ├── BoardLayout.cs          The three panels' order and sizes, the board and its strips
│   ├── MoveListView.cs         The move list (pairs, variations, review symbols)
│   ├── MatchPanel.cs           The Engine Match panel
│   ├── TrainingPanel.cs        Training's controls
│   ├── Appearance.cs           Applying the settings: theme, fonts, board options
│   ├── Theming.cs              Colouring a control tree for a theme
│   ├── BoardStylePickers.cs    The piece-set and board-colour pickers
│   └── PgnPasteDialog.cs, AnalyzeDepthDialog.cs
├── Controls/                   Custom controls
│   ├── ChessBoardControl.cs    The board: drawing, arrows, animation, click and drag input
│   ├── EvalBarControl.cs, EvalGraphControl.cs, MaterialStripControl.cs
│   └── MatchBoardPanel.cs      One board in Tournament mode's grid
├── Services/
│   ├── ChessEngineService.cs   One UCI engine process: options, searches, continuous analysis
│   ├── SideEngineHost.cs       The second engine that searches game and variation moves
│   ├── EngineMatchService.cs   Running an engine-vs-engine game
│   ├── EnginePathResolver.cs   The engines in Engines/, and the default (newest Stockfish)
│   ├── MovesExplanation.cs     Why a move is good or bad (see Explanations below)
│   ├── PositionalEvaluation.cs, MoveEvaluation.cs, EndgameAnalysis.cs,
│   │   ThreatDetection.cs, DefenseDetection.cs, StockfishFeatures.cs,
│   │   AdvancedAnalysis.cs, WDLAnalysis.cs, MoveSharpnessAnalyzer.cs
│   │                           The analysis modules the explanations draw on
│   ├── LineMaterialOutcome.cs  Reads an engine line to see whether a move just loses material
│   ├── ConsoleOutputFormatter.cs, ExplanationFormatter.cs   The analysis console's text
│   ├── MoveQualityAnalyzer.cs, MoveClassificationService.cs Game review classification
│   ├── OpeningBook.cs, OpeningDatabase.cs, EcoBookService.cs, EcoFileCache.cs,
│   │   OpeningCatalog.cs       Opening names and book moves
│   ├── PgnImportService.cs, GameLibraryService.cs, LichessPuzzleService.cs,
│   │   EndgameDrillService.cs  Games, puzzles and drills from files
│   └── ThemeService.cs, AudioService.cs, PieceImageLoader.cs, UciInfoLineParser.cs,
│       CrashLogger.cs
└── Dialogs: SettingsForm, BotSettingsDialog, TournamentForm, StatsDialog, HelpForm,
    GameLibraryDialog, OpeningExplorerDialog, PgnGamePickerDialog, PositionEditorForm,
    Chess960BrowserDialog, EngineProfilesDialog, DrillWatchDialog
```

The analysis modules live in App, not Core, because they are tied to the engine's output and
the console's wording. Nothing outside the app needs them on their own.

## The main window: controllers, views and hosts

`AnalysisBoardForm` used to hold nearly everything, over 9,000 lines. In v3.23.0 it is about
1,670 lines (plus its designer file), and its work is done by the controllers in `Modes/` and
the views in `Views/`. The form creates them, wires its buttons to them, and answers their
questions.

### The host pattern

Each controller states what it needs from the window as an interface, its **host**, declared
at the top of its own file. The form implements every host **explicitly**, in the partial
file for that area. For example:

```csharp
// Modes/PositionController.cs
internal interface IPositionHost
{
    AppConfig Config { get; }
    ChessBoardControl Board { get; }
    void SetStatus(string text);
    bool RequireAnalysisMode(string blockedMessage);
    void ResetPosition(string fen);
    // ...
}

internal sealed class PositionController
{
    public PositionController(IPositionHost host) { ... }
    public void NewGame() { ... }
    public void LoadFen(string text) { ... }
}

// AnalysisBoardForm.Position.cs
public partial class AnalysisBoardForm : Form, Modes.IPositionHost
{
    private void BtnLoadFen_Click(object? sender, EventArgs e) => _position.LoadFen(txtFen.Text);

    AppConfig Modes.IPositionHost.Config => config;
    void Modes.IPositionHost.SetStatus(string text) => lblStatus.Text = text;
    // ...
}
```

This keeps each controller's dependencies in one readable list, and keeps the form's
implementation of them out of its public surface. A controller never reaches into the form
beyond its host.

| Partial file | Host(s) it implements | Controller(s) |
|---|---|---|
| `AnalysisBoardForm.cs` | | Construction, wiring, keyboard, the shared reset of a position |
| `.Analysis.cs` | `IAnalysisHost` | `AnalysisController` |
| `.Helpers.cs` | `INavigationHost` | `NavigationController` |
| `.Position.cs` | `IPositionHost` | `PositionController` |
| `.PgnImportExport.cs` | `IGameRecordHost` | `GameRecordController` |
| `.Classification.cs` | | The game review's Analyze/Stop button |
| `.Bot.cs` | `IBotHost`, `IBotControllerHost` | `BotSession`, `BotController` |
| `.Match.cs` | `IMatchHost` | `MatchController`, `MatchPanel` |
| `.Training.cs` | `ITrainingShellHost`, `IDrillHost` | `TrainingShell` and the training controllers |
| `.Appearance.cs` | `IAppearanceHost` | `Appearance` |
| `.Designer.cs` | | The designer's layout |

### Modes and the toolbar

Several things can be active at once: a drill's bot game runs while the Training panel stays
open, for instance. `ModeGate` holds the one table of which active modes block which toolbar
actions, and every button's state comes from it. Before it, each mode switched buttons itself,
and whichever ran last won. `AppMode` answers the simpler question of which single top-level
mode the window is in.

### Lifetimes

Controllers that own engines, timers or cancellation sources are `IDisposable`. Engines are
released when the window closes (`FormClosing`). Timers are released when the window is
disposed: `FormClosing` can be cancelled, and events can still arrive after it.

## How analysis works

1. A move is made, or the user steps to another move. `AnalysisController.TriggerAsync` runs,
   unless the mode says otherwise (a bot's turn, Challenge mode, an open Training panel). During auto-play only the eval bar
   and the graph follow.
2. Book moves and their arrows are shown straight away, before the engine starts.
3. A cached result for the position (keyed by FEN without the move counters) is shown at once.
   The cache is also filled by a game review, an engine match's judge, auto-play and a PGN's
   saved analysis. Lines a match or auto-play cut short (`CachedAnalysis.Provisional`) are shown
   at their own depth, and the side engine then searches them to the full depth.
4. Otherwise `ChessEngineService` searches, either to a fixed depth or continuously, streaming
   depth by depth.
5. `ConsoleOutputFormatter` writes each line: its evaluation, the line, and the explanation
   from `MovesExplanation`, checked against the line itself by `LineMaterialOutcome`. A
   "sacrifice" the opponent simply takes is called a loss, and a win the line gives straight
   back isn't claimed.
6. When the game's own move (or a variation's) isn't among the top lines, `SideEngineHost`'s
   second engine searches it, and it is shown and graded as **▶ Game move** or **▷ Variation move**.

### Explanations

`MovesExplanation.GenerateMoveExplanation` looks at a move and the position after it, and
returns the strongest reasons, in order of priority:

1. Only move, forced move
2. Threats created (mate threats included)
3. Tactics: pins, forks, skewers, discovered attacks, zwischenzug, x-rays and more
4. Sacrifices
5. Captures, judged by static exchange evaluation (`MoveEvaluation`)
6. Pawn structure, piece activity, king safety (`PositionalEvaluation`)
7. Opening principles
8. What the move is for, read from the engine line (`LinePurpose`): where a piece is heading, a
   pawn it stops, what the line wins later
9. Winning chances

`ThreatDetection` and `DefenseDetection` add the threats a move creates and the defences it
makes, comparing the position before and after so only new ones are reported.

`EndgameAnalysis` writes the "Endgame:" section about the position itself: which ending it is and
up to three facts worked out from the board (king and pawn against king is solved exactly by
`KpkTable`). It leaves out a claim about who wins when the engine disagrees.

`Zugzwang` can't be seen on the board: in endings with at most four pieces, once the lines are on
screen, the engine searches the position again with the turn passed. A side that loses and wouldn't
by passing is in zugzwang.

### Game review

`AnalysisController.ReviewAsync` searches every move of the main line, and
`MoveClassificationService` and `MoveQualityAnalyzer` classify them, from the change in winning
chances (Lichess's formula): Brilliant, Precise, Best, Excellent, Good, Inaccuracy, Mistake,
Blunder. The review gives each side's accuracy and the key moments, and is saved in exported
PGN (symbols and engine data per move), so a re-imported game shows it again without searching.

## Data folders

These sit next to `chessdroid.exe`. The project copies them from `src/ChessDroid.App/` into
every build.

| Folder | Contents | In git |
|---|---|---|
| `Engines/` | UCI engines (`*.exe`) | No |
| `Templates/` | Piece sets: a folder of 12 PNG or SVG pieces each | No |
| `Puzzles/` | Lichess puzzle CSV chunks | No |
| `Books/` | `codekiddy.bin` (Polyglot) and `ecoA`–`ecoE.json` (opening names) | Yes |
| `Drills/` | The drill PGN files | Yes |
| `Audio/` | Move, capture, check and game-over sounds | Yes |

The engines, piece sets and puzzles are large and carry their own licences, so they come from
a release ZIP rather than the repository. `config.json` (settings) and the game library (`Games/`) are
written next to the app.

## Testing

```bash
dotnet test
```

- **`ChessDroid.Tests`** (Core): move generation by perft (standard and Chess960), check and
  mate detection, notation, FEN validation, PGN reading and writing, Polyglot hashing,
  repetition, the rating maths.
- **`ChessDroid.Tests.App`**: the services (PGN import, the game library, puzzles, drills,
  engine I/O and matches against `FakeUciEngine`), a golden corpus for `MovesExplanation`, the
  explanation audit's regression cases, and the **form tests**.

### Form tests

The form tests open the real `AnalysisBoardForm` and use it as a user would.

- **`FormTestHost.Run`** opens the window on its own UI thread with a fresh config (and no
  engine, so it runs the same on CI), runs the test, and closes it. Form tests run one at a time.
- **`FormDriver`** is the only place that knows the form's internals. Tests say what a user does
  and sees ("load this FEN", "the move list shows …"), and the driver maps that onto today's
  controls. When code moves, only the driver changes, and the unchanged tests show the behaviour
  did not.
- Dialogs, including Windows' own file dialogs, are driven by `FormDriver.WithDialogs`.
- `FakeUciEngine` stands in for a real engine where a test needs one to answer in a set way.

Tests that need files kept out of git skip themselves when those are missing:
`[EngineFact]` needs `Engines/stockfish18.exe`, and `[TemplatesFact]` needs the piece sets.
CI (GitHub Actions, `.github/workflows/build.yml`) builds Release on Windows and runs both test
projects. There, those tests are skipped.

The solution builds with no warnings under the analyzer settings in `Directory.Build.props`
(`AnalysisLevel` latest-recommended). New warnings should be fixed, not suppressed.

### How changes are made

- Every bug fix comes with a test that fails before the fix.
- Refactors don't change behaviour. They are checked by the form tests, and for larger moves by
  comparing the old and new code's output on the same inputs.

## Where to add things

- **A new rule-level check** (legality, check, a property of a position): `ChessDroid.Core`,
  tested in `ChessDroid.Tests`. Use `MoveGenerator` rather than writing new move logic.
- **A new explanation or tactic**: `MovesExplanation` and the analysis modules, with a case in
  the golden corpus.
- **A new window feature**: a controller in `Modes/` (or a view in `Views/`) with its own host
  interface, implemented explicitly in a form partial, with form tests through `FormDriver`.
- **A new setting**: a property in `AppConfig` (and in its copy method), and a control in
  `SettingsForm`.
- **A new piece set**: a folder in `Templates/` with `wK` … `bP` as PNG or SVG. Shipped sets must
  be credited in `CREDITS.md` with their licence.

## Versioning and releases

The version is set only in `Directory.Build.props`. The window title reads it at runtime. The
release ZIP contains the published app, the data folders, `LICENSE.txt`, `CREDITS.txt` and
`licenses/`.

## References

- [Stockfish](https://github.com/official-stockfish/Stockfish): threat detection, singular moves, the win-rate model, WDL
- [Ethereal](https://github.com/AndyGrant/Ethereal) by Andrew Grant: pawn structure, piece activity, king safety, static exchange evaluation
- [Leela Chess Zero](https://github.com/LeelaChessZero/lc0): WDL display, position sharpness
- [Lichess](https://lichess.org/): the accuracy formula
- [Chess.com](https://www.chess.com/): the move classification symbols
