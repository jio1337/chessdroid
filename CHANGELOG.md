# Changelog

All notable changes to chessdroid will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [3.26.1] - 2026-12-20

A fix for games against the bot, and a calmer look across every window.

### Fixed
- **After a game against the bot ended, the board didn't take moves.** Going back through the game to try other moves did nothing until Take Back or New Game. The board is free again as soon as the game ends.
- Boxes that ran past the window's edge in Tournament (manual pairings), Watch Engines and Edit Position.

### Changed
- **One font for the interface**: Segoe UI instead of Courier New. The analysis, the FEN box, the clocks and Help stay monospaced, and the console font setting still applies.
- **Softer buttons**: thin borders in the theme's own colours, a lighter shade under the mouse, and readable text on disabled buttons and options in dark themes.
- **Drop-down lists follow the theme**: they were light grey in every theme.

---

## [3.26.0] - 2026-12-17

The move explanations name far more of what a line contains, quiet moves say what they're for, and
endgames get a section of their own. The board is smoother too: the animation is quicker and shows
three times as many frames, and continuous analysis no longer holds up the window. The suite grew
from 1,183 to 1,329 tests.

### Added
- **What a quiet move is for** — "knight heads for f4", "king goes for pawn on a7", "offers knight trade", "makes way for Rd1", "stops a-pawn", "then wins rook (Qxb2)", where the text used to be only "winning position" or "equal position". Best moves that said nothing specific went from 2,455 to 851 of 20,000 Lichess puzzles.
- **Endgame section** — names the ending ("rook ending, White a pawn up") and gives up to three facts about the position: who wins king and pawn against king (solved exactly), Lucena and Philidor, the wrong bishop, pawn races, the opposition, passed pawns and the rooks behind them, pawn majorities. A claim about who wins is left out when the engine disagrees.
- **Zugzwang** — "puts White in zugzwang", "then Black is in zugzwang (Kf5)", and in the Endgame section when it's that side's turn. In endings with at most four pieces, the engine also checks what would happen if the side to move could pass. Fixed-depth analysis only.
- **Five more named mates** — kill box, Vuković, blind swine, triangle and Balestra mates.
- **X-ray support and cleared lines** — a capture backed up through the piece that takes back, "clears d-file for rook", and a move that cuts a defender's line.
- **Double and discovered checks later in the line** — "then double check (Nh6+)", "mates with discovered check (Rg7#)".

### Changed
- **More tactics named**, measured on the 20,000 puzzles: promotions from 50% to 90%, double checks from 68% to 98%, discovered checks from 67% to 93%, trapped pieces from 60% to 82%, decoys from 60% to 69%, captured defenders from 53% to 61%, deflections from 28% to 50%, pins from 22% to 42%.
- **Smoother moves** — the animation follows the clock: about 160 ms instead of 263 ms, with 36 frames instead of 11.
- **Faster piece sets** — sets you've used stay in memory. Going back to one takes about 7 ms instead of 53 ms, and running through the list in the menu no longer stutters.
- **Continuous analysis leaves room for the window** — it uses three quarters of the processor's threads, at a lower priority. Each move used to block the window for about 0.65 s and now takes 0.05 s, with no loss in analysis speed.
- A decoy sacrifice says which piece is given: "decoy sacrifice (bishop)".
- When a threat or a defence already explains a move, "winning position" no longer stands next to it.

### Fixed
- The **Endgame Analysis** setting did nothing since the old section was removed. It controls the new one.
- "prepares b4" for 2.c3 in the Sicilian: it now names the push the line plays, or the one nearer the centre (d4).
- Many knight mates were called corner mates with no rook or queen confining the king, and some queen mates lost their name.
- Some double checks were called discovered checks, and a discovered check on the move itself could read "discovered attack".

---

## [3.25.0] - 2026-12-15

What chessdroid already knows about a position is now shown instead of searched again. After an
engine match, a game review or auto-play, stepping back through the game shows each move's lines and
explanation at once, and the eval bar follows auto-play. The explanations name more pins and the
tactics a quiet move sets up. The suite grew from 1,144 to 1,183 tests.

### Added
- **The eval bar follows auto-play** — each step shows the eval already known for the move, or a quick search's until the next step. The bar used to stand still until auto-play stopped. It doesn't move in Challenge mode, where it would give hints.
- **Pins that stop a capture** — "wins bishop, pinned pawn on f7 can't take back" when the moved piece could be taken if the attacker weren't pinned to its king.
- **Pins later in the line** — "sets up pin (wins knight)" when a later move pins a piece and the line then wins it. On the Lichess puzzles, pins named went from 16% to 22%.
- **Tactics a quiet move sets up** — "sets up fork" and "sets up skewer" no longer need a check, a capture or bait first. The quiet move gets the credit only when the tactic wouldn't work without it.

### Changed
- **Engine matches keep their analysis** — the judge's lines are kept for every move, not only its eval, so the moves show "(cached)" when you step back. Moves played too fast to reach your analysis depth show the depth they did reach, then are searched to the full depth in the background once the match is over.
- **Auto-play keeps its analysis too**, in the same way.
- **Win/draw/loss comes from the engine** — the "Position:" header shows the engine's own numbers for the best line. It used to show an estimate from the eval, which is now only for engines that don't report any.

### Fixed
- After a game review at a lower depth than the one in Settings, the first move you clicked emptied the cache, and every move was analysed again.
- 20 openings in the catalog couldn't be trained ("Could not parse the opening line.") and were cut short in engine matches, because their moves are written without a space after the number ("1.h4").
- With a single engine line, a mate score could show win and loss the wrong way round in the header.
- In Chess960 games, the second engine that grades the game's own move wasn't told the game was Chess960.

---

## [3.24.0] - 2026-12-13

The move explanations, checked against 20,000 Lichess puzzles and their theme tags, now name most of
the tactics a puzzle is built on. Skewers, forks and discovered attacks are judged from the engine's
line instead of the board alone, so they're named when the line plays them out and left unsaid when
it wins nothing. The evaluation reads the same in the "Position:" header and the move text. Each
change has its own test; the suite grew from 1,029 to 1,144 tests.

### Added
- **"Only moves" engine arrows** — a fifth choice in Settings > Engine Arrows: the best move's arrow, shown only when it's the only good move.
- **Named mates** — smothered, back-rank, Anastasia's, hook, Arabian, Boden's, double-bishop, dovetail, Opera, Pillsbury's, swallow's tail, epaulette, corner and Morphy's mates: "forced checkmate (back-rank mate in 2)". Mating lines also say "double check" or "discovered check".
- **More tactics named** — deflections ("deflects king from defending rook"), decoys that win material ("decoys queen to g5"), interference ("forces interference (king blocks rook's defence)"), zwischenzugs that aren't checks ("zwischenzug (before recapturing knight)"), pieces won because they're pinned ("wins pinned knight"), promotions a few moves on ("h-pawn promotes in 3"), and en passant later in the line when it's forced ("then takes en passant (exf6+)").
- **Tactics one or two moves on** — "sets up skewer (wins rook)", "sets up fork (wins queen)", "sets up discovered attack (wins queen)" and "sets up discovered check (wins rook)" when checks, captures or bait lead to them.
- **A "!!" sacrifice says what it's for** — "sacrifices queen, decoys queen to g5" instead of "sacrifices queen for decisive advantage".

### Changed
- **Skewers, forks and discovered attacks are judged from the line.** On the puzzles, skewers named went from 47% to 86%, forks from 56% to 82% and discovered attacks from 53% to 72%. A rook trade no longer reads "skewers king, winning rook", and a forked queen that takes the forker at a loss (Bc4+ Qxc4 Nxc4) still makes a fork.
- **One ladder for the evaluation in words** — the "Position:" header and the move text both use the usual steps at 0.30, 0.70 and 1.50 pawns: "equal position", "slight edge", "clear advantage", "winning position" and the losing counterparts. At -1.72 the header said "clear advantage" while the move said "decisive advantage".
- **No more "sharp"** — "(sharp tactical position)", "sharp" and "drawish" came from the evaluation alone and said nothing about tactics. The setting "WDL + Sharpness" is now "Win/Draw/Loss".
- **The threats column doesn't repeat the explanation** — "forks king and queen | ⚔ forks king and queen, gives check" now shows the fork once.

### Fixed
- Pins were dropped when the pinned piece took the pinner at a loss; trapped pieces were claimed without the line winning them.
- "removes defender" missed the defender that takes back; x-rays and deflections were claimed without paying off in the line.
- The threats column said "wins knight on c2" or "knight on c2 is trapped" when the line never takes it; such pieces now read "attacks knight on c2".
- A traded knight could read "gives up knight (Nxd5)", and a capture could go unmentioned when weaker claims had filled the explanation.
- A refuted claim could hide a real check from the threats column, and "attacks pawn on b7" hid "attacks pawn on d5".
- Closing the window during an engine match could still end the game as an engine error.

---

## [3.23.4] - 2026-12-09

A bug-fix release. Live testing of tournaments turned up a run of problems in how engine games are
judged and shown, and a cleanup of the engine and logging code turned up three more. A new audit
checks the move explanations against 20,000 Lichess puzzles, using their forced solutions and
Lichess's own theme tags, and found sacrifices that weren't. Each fix has its own test; the suite
grew from 969 to 1,029 tests.

### Changed
- **The bot game's header stays in the console** — "Bot Mode: You play White vs stockfish19" and the difficulty now stay above the analysis for the whole game; the first analysis update used to wipe them.
- **Tournament games nobody watches get evals and adjudication** — the moving engine's own eval goes into the PGN and decides adjudication when no annotator runs. Every game you watch is still judged by the annotator alone, so the eval bar doesn't swing between the two engines' views.

### Fixed

**Tournaments and engine matches**
- The eval bar of an expanded tournament board hardly moved: it got pawns where it takes centipawns.
- From the second game of a series, the expanded board's eval bar stopped following the game and kept the last game's final eval.
- Two tournament boards could be expanded at once after the watched board's series ended.
- "after 130 moves" at the end of a game counted each side's moves separately; it now says 65.
- Move times followed the Windows number format ("0,1s") next to evals written "+0.32", in the saved PGN too.
- Adjudication read about one eval in ten a centipawn low (+0.29 as 28).
- Closing the window during an engine match could end the game as an engine error.
- Commands sent to an engine at the same moment could be lost.

**Explanations and Brilliant moves**
- "sacrifices queen", "sacrifices bishop" or "gives up knight" when the material comes straight back: ...Qxa1 Rxa1 Rxb5 wins a rook, Bxh7+ Kxh7 Qxd5 wins the queen.
- "exchange sacrifice" when the engine's line never takes the rook, or wins a rook back at once.
- "!! Brilliant" for the same moves. Game Review now judges with the engine's line after the move: on the master-game collection, 15 Brilliants became 5, the 10 dropped all pieces never taken, even trades or desperados.

### Development
- **Handled errors reach the log file** — once per kind per session, instead of disappearing.
- **One reader for eval strings** (Score.TryParse) instead of about fifteen copies.
- **Puzzle audit** — an opt-in test that runs the explanations over 20,000 Lichess puzzles in about ten seconds.
- The clipboard tests no longer fail now and then when Windows clipboard history is reading the clipboard; an explanation detector that never fired was removed.

---

## [3.23.3] - 2026-12-08

A small bug-fix release. The audit of the move explanations moved on to the two lists under each
engine line (the threats it makes and what it defends) and to Chess960: 30 games from the Chess960
section of the 2026 European Rapid & Blitz Championships joined the audit collection, which the test harness can now
replay from any start position. Each fix has its own test; the suite grew from 961 to 969 tests.

### Fixed

**Threats and defences**
- "improves king safety" in the defence list for a king in a queenless ending, as the explanation already required.
- "threatens checkmate" for a move when the mate in one was already on the board before it (Haughton-Mackenzie 1871, 29...Kf8).
- A pawn stepping diagonally onto an empty square counted as a mating move, so ...axb1=Q with nothing on b1 read as mate.

**Explanations**
- "fianchettoes bishop" for a bishop on b2/g2 (b7/g7) without its own pawn in front: Bg2 with a knight on g3, ...Bb7 after ...b5.
- "creates luft for king" in Chess960 from the first move: a king starting on b1, c1, f1 or g1 read as already castled. No luft is claimed while the side can still castle.

### Development
- **Chess960 games in the explanation audit** — 30 games from the Chess960 section of the 2026 European Rapid & Blitz Championships, from the Lichess broadcast.

---

## [3.23.2] - 2026-12-08

A bug-fix release. The move explanations got a second audit, against 28 new games from 2026
(the World Championship match and the Italian Championship) on top of the earlier collection:
about 40,900 recorded engine lines. Most of what it found was one mistake repeated: a claim made
about the position after the move without asking whether it was already true before it. The crash
log of real sessions turned up two more problems, and a list of smaller bugs is done. Each fix has
its own test; the suite grew from 920 to 961 tests.

### Changed
- **"develops" says just that** — "develops Nf3" repeated the move next to it.
- **"activates rook"** instead of "maximizes piece activity", and only when the piece really gains squares.
- **No more "centralizes (piece) to (square)"** — its "centre" was the whole c-f / 3-6 block, so Nf3 read "centralizes knight to f3".
- **Settings Help is up to date** — it said v3.17.0, 22 piece sets and Stockfish 18. The version now comes from the build, and it covers the Training modes.
- **A reviewed game keeps its review in PGN** — the export adds `[WhiteAccuracy]` and `[BlackAccuracy]`, and importing that PGN shows the Game Review summary again, as opening it from the library does.

### Fixed

**Claims that were already true before the move**
- "creates connected pawns" for a pawn that already had a neighbour: …h6 next to g7, a3 next to b2.
- "controls center" for a piece that already eyed the centre: 34.Qa8+ from b7 in the World Championship's game 4.
- "pins" for a pin that was already there: …Qb6-c5 along the same diagonal, Rh7-g7 behind f7.
- "bishop controls long diagonal" for a bishop sliding along a diagonal it already held.
- "improves king safety" for a king walking up in a queenless ending.
- "develops" for a piece leaving the opponent's back rank (Chigorin-Rubinstein 1907, 64.Bd7 from e8).

**Opening principles**
- "strong opening principle (controls center)" checked only the move's squares, so a queen going d2-d4 at move 46 qualified, and it could appear at any point in a game. It now needs a pawn move in the first moves.

**Crashes and lost data**
- Closing the window during an engine match showed an error dialog.
- Copy FEN crashed when another program was using the clipboard; it now retries, then says so.
- Settings could be lost when another program had config.json open for a moment; the save now waits it out.

**Play and training**
- The bot played whatever the engine sent: an illegal move, or a promotion without its piece (which opened the promotion dialog), now ends the game as a bot error.
- The drill Rook Endgames-4 had Black to move while its moves are White's; it is back to the Lichess study's position.
- Square training showed every piece as captured in the material strips on its empty board.
- A long opening name in Opening training was cut off.
- The starting position said "Opening: Out of book" above its book moves.

### Development
- **28 new games in the explanation audit** — the 2026 World Championship and Italian Championship, from the Lichess broadcasts.
- **A test replays every shipped drill** from its FEN, so a wrong side to move fails.

---

## [3.23.1] - 2026-12-07

A release about the move explanations: the text next to each engine line. A full audit of the
code that writes it found claims that the position didn't support: tactics that weren't there,
weaknesses that already existed, Chess960 castling read as winning a rook. Each was checked
against more than 33,000 recorded engine lines before and after the fix, and each fix has its
own test. The test suite grew from 854 to 920 tests.

### Changed
- **En passant is named** — An en passant capture reads "takes en passant". The move itself (exf6) doesn't show it.
- **Mate counts have no sign** — "forced checkmate (mate in 3)" instead of "(mate in -3)". The engine's sign is from White's point of view, which only confused the text.
- **Pawns pinned to the king are pins** — Qh5 against f7 and e8 reads "pins pawn to king". It used to read "x-ray attack on king", or nothing. Pawns "pinned" to other pieces are still left out.
- **Zwischenzug names what it takes** — "check before taking bishop", or "check before recapturing bishop" when the opponent has just captured on that square. It used to always say "recapturing", naming whichever enemy piece was hanging.

### Fixed

**Captures and trades**
- A defended capture read as losing material, so a rook taking back a bishop could read "exchange sacrifice".
- "recaptures" or "wins" was guessed from the material. It now comes from the move that led to the position: a knight trade with Black two pawns down read "wins knight". Taking back a piece that had only taken a pawn (…Rxg5 for a pawn, then Bxg5+) reads "wins".
- A rook given for two minor pieces in the line read "sacrifices rook".
- En passant read as a plain pawn move ("advances passed pawn"), and the line's material missed the pawn taken that way.
- Chess960 castling read as "wins rook", and the line's material counted the castling rook as won ("loses bishop for rook").
- "desperado" for a capture that simply wins material, such as a pawn taking a rook.

**Tactics that weren't there**
- "back rank mate threat" for a check the opponent just takes (…Rd1+ Rxd1). A quiet move on the back rank now counts only if mate really follows.
- "Greek Gift sacrifice" for Bxh7+ / …Bxh2+ when the king can't take the bishop.
- "pins" when the pinned piece can simply take the pinner (Bg5 against Bf6 and Kd8). The same applies to the threat list's pins and to x-rays.
- "zwischenzug" for any check while some enemy piece hangs. Now the line must make a capture that was already good before the check.
- "removes defender" when the piece it guarded just moves away. The line must now win that piece.
- "overloads … defending king", and overloads where another piece covers the second target once the defender moves.
- "smothered mate" for a knight check the opponent can take.
- "threatens promotion", in the text and the threat list, for a pawn with a piece in front of it and nothing to take.
- "controls center" and other positional praise for a capture with check that is simply taken back (…Rxd1+ Rxd1).
- The threat list showed "en passant capture available" after a move that let the chance expire.

**Things that were missed**
- A promotion was analysed with the pawn still on the last rank, so the new queen's check or fork went unmentioned.
- Perpetual check was never detected. It now reads "perpetual check" when the engine's line keeps checking and repeats.

**Pawn structure**
- "creates isolated / doubled pawn for opponent" for pawns that were already isolated or doubled. In the recorded games that was 393 of 696 isolated-pawn claims, and every doubled-pawn claim. A recapture in the line now counts: Bxc6 dxc6 doubles the c-pawns.

**Without an engine**
- With no engine configured, every move overwrote the status bar with "Analyzing…" and nothing followed. The Position Editor left "Restarting engine…" in it for good. Saved analysis from a PGN and the opening book still show.

### Development
- **CI can be started by hand** (`workflow_dispatch`), for when GitHub drops a push event.
- **The explanation audit uses the move before** each position, as the app does.

---

## [3.23.0] - 2026-12-05 — "God Object & Mutations"

The biggest refactor in chessdroid's history. `AnalysisBoardForm`, the 9,228-line "God object"
that ran almost the whole app, is down to about 1,670 lines: its work now lives in controllers
(`Modes/`) and views (`Views/`), each with a small host interface. Every step was checked by form
tests that drive the real window, by comparing the old and new code's output on the same inputs,
and by mutation runs: breaking the code on purpose to make sure the tests notice. Along the way
those checks found more than 30 bugs, most of them already in 3.22.0, each fixed in its own
commit with a test. The test suite grew from 278 to 854 tests.

### Added
- **Stockfish 19 by default** — A fresh install opens on the newest Stockfish in `Engines/` and starts analysing, instead of "No engine configured". An engine you chose is kept. This also covers 3.22.0 users who never set one up.
- **Credits and licences in the release** — `CREDITS.txt` names the author, licence and source of everything chessdroid ships (engines with links to their exact source code, piece sets, puzzles, drills, opening book and names, sounds, libraries), and `licenses/` holds the full licence texts.
- **New sounds** — Move, capture, check and game-over sounds built from Kenney's CC0 packs. The capture is a heavier single hit, and the game-over sound is a short chime.
- **Analyze becomes Stop while a review runs** — A game review can now be stopped. Before, every button that could have cancelled it was locked.
- **Game Library: Moves column** — Each saved game's length, numbered like the move list.
- **Engine match: random book openings are whole named openings** — "Random" used to play the book's top move twice, so every game opened 1.e4 c5. It now picks a named opening from the catalog, plays its full line, and names it in the log.
- **Load FEN checks the FEN** — Text that isn't a valid FEN is refused with what is wrong ("Invalid FEN: the board needs 8 ranks separated by '/'") and the board is kept.
- **Only-move label on every line** — "only good move" / "only winning move" also shows on a line with nothing else to say, and follows the same +1.50 rule everywhere.

### Changed
- **The Chess.com piece set is no longer shipped** — Chess.com's artwork has no licence that allows redistributing it. 21 piece sets ship, all from the Lichess project. A saved set that is gone falls back to Lichess everywhere.
- **Puzzles: Reset personal bests** resets only the selected sub-mode's bests ("Reset Rush bests"), not all of them and Board Vision's.
- **Square training and Board Vision** never ask about the same square twice in a row, and Stop goes back to Training's menu.
- **Theming** — The whole window is coloured in one pass by control type. The Match panel's Games box and the drill description, which were never themed, now follow the theme.

### Fixed

**Analysis and review**
- The previous position's engine, book and threat arrows stayed on the board while a review ran, and on a checkmate or stalemate.
- Every position said "Stalemate — Draw" when the engine wasn't running. It now says the engine isn't working.
- Saving Settings with only display options changed emptied the analysis cache, so every position was analysed again.
- The move list lost its review symbols and colours after Settings was saved with a custom console font.
- After a review, loading another game left a "[← Game Review]" link that led nowhere.

**Moving through a game**
- A move made while an engine line was playing out stayed on the board but never reached the move list.
- Jumping through the eval graph left the board without a last-move highlight.
- With the Training panel open, the arrow keys moved row by row and skipped every black move.

**Games, PGN and positions**
- Games from a FEN were always numbered from move 1, and a Black-to-move start swapped every colour ("3... Nf6 4. Nc3" showed as "1. Nf6 | Nc3" and exported as invalid PGN).
- PGN export wrote a variation inside a variation twice, once in the wrong place, so re-imports skipped moves.
- PGN import: a ";" comment swallowed every move after it. An unclosed "{" comment lost its last character, or failed the whole import.
- A new position (Load FEN, Position Editor, a new bot game, a drill) kept the previous game's players, headers and review, and Export / Save wrote them into it.
- A piece set saved in `config.json` whose folder was gone left the position editor and tournament boards without pieces.

**Play vs Bot**
- Taking back while the bot was thinking ended the game as "Bot error — engine timed out or crashed".
- Take Back pressed before the bot replied left the bot to move with nothing asking it to, and let the user move the bot's pieces.
- An engine "no move" right after a take back was scored as stalemate.
- Positions taken back still counted towards threefold repetition, so take-backs could end the game as a draw.

**Engine matches**
- Games 2+ of a series were not treated as a running match: the clocks lost their highlight and the "stop the match first" guards let actions through.

**Training**
- Rush and Gauntlet applied a theme or opening filter chosen under Training, without showing it.
- The Daily puzzle's Analyze button did nothing after solving it.
- Training's timers were drawn in colours the theme could hide (black on dark themes, white on light).
- "Try Again" showed the personal best from before the round.
- The board came back from a Training round without coordinates or material strips, and closing Training ignored the "show coordinates" setting.
- Opening training: leaving a run and starting another within a moment let the old run reach into the new one, "Selected" trained the last random opening, and the label under Opening didn't follow Random/Selected.
- Reopening Training on Drills replaced the Chess960 game with the first drill.

**Layout**
- Switching panel layouts lost the board's panel width, squeezing the board.

### Refactoring
- **`AnalysisBoardForm` extracted** into controllers and views, each depending on the window only through its own host interface, implemented explicitly by the form:
  - `Modes/`: `AnalysisController` (analysis, cache, arrows, review), `NavigationController`, `PositionController`, `GameRecordController` (PGN, library, openings), `BotController` and `BotSession`, `MatchController`.
  - `Modes/Training/`: `TrainingShell`, `PuzzleController`, `DrillController`, `OpeningController`, `SquareController`, `VisionController`.
  - `Views/`: `MoveListView`, `MatchPanel`, `BoardLayout`, `BoardStylePickers`, `Appearance`, `Theming`, `PgnPasteDialog`.
- **PGN reading and writing moved into Core** (`PgnReader`, `PgnWriter`, `PgnText`), along with `FenValidator`.
- **`IModeController` and the stored mode flags removed** — Training's state is the shell's, Chess960 is read from the board, and the Match panel's from the match.
- **Form tests** — `FormTestHost` and `FormDriver` drive the real window as a user would, including Windows' own file dialogs. Tests that need the engines or piece sets skip themselves where those are missing (CI).
- **Zero warnings** — The solution builds with no analyzer warnings in Debug and Release. The controllers that own timers now dispose them.
- **Docs** — README and ARCHITECTURE rewritten for the new structure, and the user guide's credits updated.

---

## [3.22.0] - 2026-11-24

### Added
- **Tournament mode: Chessdroid rating updates** — New "Update Chessdroid ratings after finishing" checkbox on the Tournament setup panel (defaulted on). Each completed game in a tournament (not just each series) now optionally updates both engines' persistent Chessdroid rating via the same K=32 formula and CCRL-seed gating the 1v1 Engine Match feature already used — previously tournament results never fed the rating ladder at all.
- **Instant rejection of wrong puzzle/opening-training moves** — `ChessBoardControl` gained a vetoable `MoveAttempted` event, fired after a move resolves (legality + promotion) but before it commits. Puzzle Training and Opening Training now reject a legal-but-wrong move outright — the piece never moves — instead of committing it and undoing it afterward by reloading the position and replaying every prior correct move.
- **Stockfish 19** replaces Stockfish 18 as the bundled default engine.

### Fixed
- **Game Library: corrupt saved games silently vanished** — `GameLibraryService.LoadAll()` swallowed any file that failed to deserialize in a bare `catch {}`, so a corrupted saved game disappeared from the library with no log entry and no way to recover it. Now logs via `CrashLogger` and quarantines the bad file (`*.corrupt-*.json`) instead of discarding it, mirroring the existing `AppConfig` quarantine-on-corruption behavior.
- **Multi-game PGN import: false split on move annotations** — `SplitPgnGames` (used by the Import PGN picker) decided a new game's headers were starting from a bare `StartsWith('[')`. Lichess/chess.com-style move annotations like `[%eval 0.31]` or `[%clk 0:05:00]` also start and end with brackets, so a long move-text line wrapping such that one landed alone at the start of a physical line could split one real game into two bogus fragments mid-game. Fixed by also requiring a quote — real PGN tags are always `[Name "value"]`, `%`-annotations never are.
- **Drill vs Bot: Challenge Mode silently never actually turned on** — `BotSettingsDialog` hid the Friendly/Challenge radio group in drill mode, but hiding the group didn't change which radio was checked, so `Settings.ChallengeMode` read `false` for every drill game — silently defeating the "no takebacks in challenge mode" guard throughout every drill.
- **Drill vs Bot: Engine Match / Training buttons could end an active drill** — `StopTraining()` only guarded against Drill Watch Engines being active, not Drill vs Bot. Opening the Engine Match panel, or the main Training toggle button, during an active bot drill silently hid the drill UI and re-enabled every locked button while the bot kept playing underneath, unseen.
- **Puzzle Training could be missing entirely** — `Puzzles/` (the Lichess puzzle CSV database) was never wired into the build output, unlike every other data folder (`Books/`, `Templates/`, `Drills/`, `Audio/`, `Engines/`), so even with the CSVs in place, a build never copied them and the Puzzle Training button stayed hidden.

### Refactoring / Performance
- **`GameSession` extracted from `ChessBoardControl`** (`ChessDroid.Core.Models.GameSession`) — board/game state (board, side to move, castling rights, en passant, move counters) now owned by one class; `ChessBoardControl` delegates to it with an identical external API, so no call site changed.
- **`BotModeController` given a real `Enter`/`ExitMode` pair** — Match and Training mode controllers intentionally keep their narrower `ExitMode()`-only shape; see `ARCHITECTURE.md` for why a clean Enter/Exit isn't safely achievable for those two yet.
- **`TrainingModeController.Enter(subMode)`** — bookkeeping for which training sub-mode is active, now wired at all 6 of Training's entry points (Square/Opening/Vision/Puzzle via the shared `TrainingStartRound` dispatch, plus Drill vs Bot and Drill Watch Engines, which previously bypassed mode-controller bookkeeping entirely).
- **`TrainingPanel` extracted into its own `UserControl`** (`src/ChessDroid.App/Views/TrainingPanel.cs`) — pulled the training sub-modes' UI construction (~1,000 lines, 102 control fields) out of the 3,264-line `AnalysisBoardForm.Training.cs`; mode logic (puzzle/vision/opening/drill scoring, timers) stayed in place.
- **Analyzer settings persisted into `Directory.Build.props`** — `AnalysisLevel=latest-recommended`/`EnableNETAnalyzers=true` were previously only ever applied via a command-line override during the original 864-to-0 warning cleanup, so a plain `dotnet build` silently ran with analyzers off and nothing stopped new code from reintroducing the same warnings.
- **`MatchBoardPanel.ComputeRatingUpdate` extracted as a pure static method** — isolates the Chessdroid rating math from WinForms/config I-O so it's directly testable.
- Test suite grew from 175 to 278 tests this cycle, including new coverage for `PgnImportService`, `EloCalculator`, `GameLibraryService`, the Tournament rating math, `PgnGamePickerDialog`'s multi-game splitting, and `ChessBoardControl`'s new `MoveAttempted` event — all had little to no coverage before.

---

## [3.21.1] - 2026-06-11

### Fixed
- **Non-deterministic analysis** — Fixed-depth analysis (`go depth N`) now always produces the same best move and evaluation for the same position. Two root causes eliminated: (1) `MinAnalysisTimeMs > 0` was silently replacing `go depth N` with `go movetime X`, making the engine stop by time instead of depth; (2) Lazy SMP multi-threading caused evaluation variance across runs. Fixed by always sending `go depth N` with `Threads 1` for fixed-depth searches.
- **Hash table contamination on New Game** — Clicking New Game, loading a FEN, or starting a Chess 960 position now sends `ucinewgame` to clear the transposition table before analysis. Previously, leftover hash entries from the prior game influenced the new search, producing different PV lines (e.g. Sicilian vs French as best response to e4) on repeated analyses of the same position.
- **Continuous analysis restored to full strength** — `go infinite` now correctly restores all CPU threads (`Environment.ProcessorCount`) after any fixed-depth analysis, so live analysis is as deep as the machine allows.

### Removed
- **Min Analysis Time setting** — Removed from Settings > Engine. The setting was the root cause of the non-determinism bug above (it replaced depth search with time search). After the fix it served only as a display delay, which is unnecessary at practical depths.

---

## [3.21.0] - 2026-06-11

### Added
- **Prophylactic move detection** — Analysis explains pawn advances that prevent opponent piece intrusions (e.g. `h3 — prophylactic, prevents Bg4`). Filters out d/e-file structural pawns and double-pushes to avoid false positives.
- **Fianchetto preparation detection** — `g3`/`b3` (and `g6`/`b6` for Black) are annotated `prepares fianchetto Bg2` when the bishop is still on its home square.
- **Bot engine Elo targeting detection** — At startup, chessdroid probes whether the selected engine advertised `UCI_LimitStrength` during the UCI handshake. If not (Ethereal, Berserk), a warning popup explains the engine plays at full strength regardless of the Elo setting.
- **CCRL rating display for non-Elo engines** — When the bot engine doesn't support Elo targeting, the difficulty label shows the engine's stored CCRL rating (`~3632 CCRL`) instead of the false selected-Elo label.
- **Miami board theme** — New board color preset using Inter Miami rose (`#F7B5CD`) / hot cerise pink (`#D9508C`), pairing with the Miami UI theme.
- **Training Stats: mastered openings popup** — "Mastered: N" line is now clickable (hand cursor, accent color). Clicking opens a small popup listing each mastered opening by ECO + name.

### Fixed
- **Bot race condition on game end** — `HandleBotGameEnd` now cancels `_botMoveCts` before disposing the engine, preventing `MakeBotMoveAsync` from playing a move on an already-finished game.
- **`bestmove (none)` treated as valid move** — `GetBestMoveAsync` now guards against `(none)` and `0000` (engine conventions for no legal moves), returning empty string instead of trying to apply them.
- **Stderr pipe deadlock risk** — `RedirectStandardError` set to `false`; the unread stderr pipe buffer could block engine startup on some builds.
- **`FireUpdate` double-fire in continuous analysis** — Each completed depth was firing `onUpdate` twice (once when all multiPV lines arrived, again when the next depth's first line arrived). Added `lastFiredDepth` guard.
- **`PrepareOpeningLine` `isNavigating` stuck on exception** — Bare save/restore replaced with `try/finally` ensuring board and flag are always restored.
- **Drain timeout inconsistency** — `GetBestMoveAsync` cancel-path drain was 1500ms vs 300ms everywhere else. Unified to 300ms.

### Refactoring / Performance
- **Engine service resource cleanup** — `ChessEngineService` now implements `IDisposable` properly; `SemaphoreSlim` disposed in `Dispose()`.
- **`StopAndDrainAsync` helper** — Replaces 3 identical stop+drain patterns (inconsistent timeouts eliminated).
- **`FenIsWhiteToMove` helper** — Replaces 6 inline FEN side-detection blocks.
- **`ParseEvalFromInfoLine` helper** — Replaces 4 identical `score cp`/`score mate` parsing blocks.
- **`pvMoves` list reuse** — Was allocated `new List<string>()` on every info line in continuous analysis; now declared once and `.Clear()`ed per iteration.
- **`Array.Clear` on depth advance** — Replaced `new string[multiPV]` allocations with `Array.Clear` on existing arrays.

### UI Polish
- **Training Stats dialog** — Form widened to 560px (date no longer clips), fonts switched to Courier New, form auto-sizes to content height (no empty gap above Close button).

---

## [3.20.0] - 2026-06-10

### Added
- **Panel layout selector** — ComboBox in Settings > Board with 6 presets for rearranging the three main panels (Board / Moves / Analysis) in any order. Layout applied live without restart and persisted in config.

### Fixed
- **Variation tree: PGN import drops all variations** — `TokenizeMoveText` was skipping `(...)` blocks entirely. Now emits `(` / `)` tokens; `ImportPgn` uses a variation stack to correctly restore tree position on each open/close. Nested variations handled.
- **Variation tree: PGN export only writes main line** — `GeneratePgn` walked `Children[0]` only. Replaced with recursive `AppendPgnSubtree` / `AppendPgnVariation` helpers that emit the full tree with nested `(...)` blocks and correct move-number re-annotation after each block.
- **Variation from imported game hijacks main line** — Playing a different move while navigating an imported game promoted the new move to `Children[0]`, demoting the entire imported game continuation to a variation. `PromoteToMainLine` now only fires when the displaced `Children[0]` is a PV-inserted node, never a real game move.
- **Move list desyncs on click** — `NavigateToNode` (called when clicking a move in the list) was missing a `UpdateMoveListSelection()` call, causing the highlight to desync from the actual position.
- **`IsFromPv` clobbering existing user-played nodes** — PV continuation insertion was marking pre-existing real moves as `IsFromPv = true`, which could cause the main line to render as a variation block. Now only newly created nodes are marked.
- **`VariationDepth` stale after promote** — `PromoteToMainLine` updated only the promoted node's depth, leaving all descendants with stale values. `PropagateVariationDepth` now walks all descendants after promotion.

---

## [3.19.0] - 2026-06-10

### Added
- **Syzygy tablebase support** — Offline 7-piece endgame tablebase lookup with zero API calls. WDL and DTZ queries via Stockfish's native Syzygy integration. Configure tablebase path in Settings.
- **Piece movement modes** — Three modes in Settings: Click (click-to-select + click-to-move only), Drag (grab + drop only), Both (either). Correctly separates pseudo-drag in Click mode. Legal move dots shown on mousedown in all modes. Applied live without restart.
- **Tabbed Settings form** — Settings dialog reorganized into tabs (General, Board, Engine, Training) for easier navigation.
- **Unified Training Stats dialog** — 📊 button in the board controls bar opens a single dialog showing all personal bests: Daily Puzzle streak, Puzzle Training accuracy and streaks, Opening Training lifetime stats, Vision Training PBs, and Square Training PBs by mode.
- **Opening training lifetime stats** — Per-opening statistics tracked across sessions: total runs, perfect runs, total mistakes, best run mistakes (0 = clean run achieved), last attempted. Persisted in config keyed by ECO + opening name.
- **Richer training data (Phase 1+2)** — `BestTimePerQuestion` and `LastSet` timestamp per Vision/Square PB; `PuzzleRushBestByMinutes` (separate PB per rush duration); `GauntletRecentScores` (last 5 scores); `DailyPuzzleCleanSolves` counter.

### Fixed
- **Training mode audit (5 bugs)** — Challenge mode was showing coordinates (should be hidden); Gauntlet did not restore board position before ending; Vision streak reset missed `_visionStartTime` initialisation; Vision Timed and Survival end paths were not saving `BestTime` or `BestTimePerQuestion` to config.
- **Ghost ring artifact in puzzles** — Selection state (legal move dot ring, highlighted square) carried over into the next puzzle after a solve. `ClearSelection()` now called at all puzzle session-end points (load-next, show-results, rush-end, gauntlet-end).
- **Legal move dots disappearing during drag** — Partial rect invalidation (`Invalidate(union)`) was erasing dots as the drag cursor passed over them. Reverted to full `Invalidate()` during drag; the 150ms analysis throttle handles the real performance work.
- **Drag origin square highlight** — Origin square now stays highlighted throughout the drag, matching Lichess/Chessground behavior. The earlier `!isDragging` guard was an overcorrection.
- **Mode-switcher tabs locked on training panel open** — The Square/Opening/Puzzle/Vision/Drills tabs were disabled whenever the training panel opened, not only during an active round. Separated into `SetModeSwitchersEnabled()` called only at round start/end.
- **Draw adjudication triggering at move 4** — Threshold was 15 cp for 8 plies (minimum 4 full moves). Aligned with Lichess: 10 cp for 10 plies (minimum 5 full moves).
- **Insufficient material inconsistency** — Bot mode (`ChessRulesService.IsInsufficientMaterial`) was missing K+B vs K+B same-color bishop detection; engine match mode already handled it correctly. Now consistent.
- **KNN vs K incorrectly labelled as automatic draw** — `EndgameAnalysis.DetectInsufficientMaterial` was returning "insufficient material" for KNN vs K and KN vs KN. Neither is an automatic draw per FIDE or Lichess. Removed.
- **Tournament button missing tooltip** — Tooltip now reads "Tournament".

### Performance
- **LinearGradientBrush per highlighted square** — Gradient board mode was allocating and disposing a `LinearGradientBrush` for every highlighted square (selected, last-move, legal dot target) on every paint frame (~200 GDI objects/sec during animation). Non-base squares now use the cached flat brush.
- **`_puzzleRushTimer` Win32 handle leak** — Timer was stopped but never `Dispose()`d before reassignment on each Puzzle Rush restart.
- **`StreamPositionEvalAsync` semaphore gap** — Method bypassed `_analysisSemaphore`, leaving a race window for concurrent engine `StreamReader` access. Now acquires and releases the semaphore matching all other analysis methods.

---

## [3.18.1] - 2026-06-08

### Fixed
- **Bot game-end buttons frozen** — After checkmate, stalemate, or draw, 12 of 14 bot-mode buttons (New Game, Settings, Training, Openings, etc.) remained permanently disabled. `HandleBotGameEnd` now calls `SetBotControlsEnabled(false)`, matching the cleanup that `StopBotMode` already performed correctly.
- **Eval graph static during engine matches** — Arbiter evaluations were updating the eval bar but not writing to `moveTree.CurrentNode.Evaluation`, so the graph never moved. Now updated after every annotated move.
- **Continuous analysis rapid-move freeze** — UI `BeginInvoke` flood at low depths (150ms throttle) combined with 2s semaphore hold (drain timeout reduced to 300ms) caused the board to freeze during fast navigation.
- **Per-line `...` expand in continuous mode** — Clicking `...` on any PV line was expanding all three lines simultaneously. Each line now tracks its own expand state independently.
- **Arbiter live eval streaming** — Engine match arbiter now streams depth-by-depth evaluations up to `EngineDepth` (was previously not streaming at all), giving smooth eval bar animation between moves.

### Changed
- **Continuous analysis** — Replaced bounded `go depth N` loop with true `go infinite`; removed the now-dead `ContinuousAnalysisMaxDepth` setting. Output is raw (no explanation text, no clickable eval).
- **Show Explanations toggle** — Fixed-depth analysis can now run in raw mode (depth header + clickable PVs only, no explanation text). Tactical/Positional/Endgame/Opening/MoveQuality sub-checkboxes auto-disable when off.

### Performance
- **Vignette rendering** — Was allocating 4 `LinearGradientBrush` GDI objects every frame (every 16ms). Now pre-rendered to a cached bitmap; rebuilt only when board size or alpha changes.
- **Monochrome mode** — `Color.FromArgb(108,108,108)` allocated 64× per frame in monochrome mode; replaced with a static readonly field.
- **Arrow rendering** — Pen width (`squareSize × 0.22`) was recomputed and set per arrow; now computed once per draw call.
- **Animation tick** — Progress delta (`16f / durationMs`) was divided every 16ms timer tick; precomputed in `StartAnimation`.

---

## [3.18.0] - 2026-06-07

### Added
- **Chess 960 (Fischer Random)** — Full implementation: legal position generator (512 valid starting positions), Shredder FEN encoding, legal Chess960 castling rules. Toggle via dedicated ♞960 toolbar button. Position browser shows all 960 positions with SP number, FEN, and Load / Play vs Bot / Random / Cancel controls.
- **Chess 960 vs Bot** — Load any Chess960 position and play directly against the bot; board and engine both configured for Chess960 rules automatically.
- **Show Coordinates toggle** — Hides/shows board rank/file labels globally via Settings.
- **Solarized and Miami themes** — Two new UI themes (8 total: Dark, Light, Cyberpunk, Dracula, Nord, Sepia, Solarized, Miami).
- **Move list paired grid** — White and Black moves shown side-by-side (`1. e4 | e5`) in the same row. Variations rendered with indentation, silver text, and `(` prefix for clear visual distinction from main line.
- **PV variation insertion** — Clicking the colored eval number in the analysis output inserts the engine PV as a variation branch (not main-line moves). Animated playback through the inserted line. Subsequent real moves correctly promoted back to main line via `PromoteToMainLine`.
- **Opening Explorer eval column** — Pre-baked Stockfish 18 depth-20 evaluations (12,377 positions) shown as a colored column in the Opening Explorer dialog (green = White edge, red = Black edge).
- **Continuous analysis live truncation** — Live PV lines truncated to 10 ply during search; `...` suffix is clickable to expand all lines inline. `[▲ collapse]` to revert. Final result at max depth always shown in full.

### Changed
- **Move quality label** — "only winning move" now reserved for truly decisive positions (≥1.50 eval from side's perspective). Slight/clear advantages (< 1.50) use the more accurate "⚡ only good move" label. "only saving move" unchanged.
- **Move quality threshold** — `basicTrigger` for Precise (!) detection changed from absolutist (`bestEval ≥ 0.70`) to gap-based (`evalSwing ≥ 0.50 AND best ≥ 0.40 AND second ≤ 0.20`) in both live analysis and game review. Eliminates intermittent detection when eval hovers near the old hard threshold.
- **Inaccuracy threshold** raised from 30cp to 50cp in game review (aligns with Lichess/community standard). Mistake (100cp) and Blunder (300cp) unchanged.
- **Takebacks in bot mode** — Take Back button and Backspace disabled in Challenge mode. CTS lifecycle fix prevents bot freeze after takeback in Friendly mode.

### Fixed
- **Bot takeback freeze** — `CancellationTokenSource` was cancelled but never replaced; `MakeBotMoveAsync` grabbed the dead token and silently exited. Fresh CTS now created after each cancel in bot mode.
- **PV click adding main-line moves** — Clicking eval in analysis was appending PV moves as regular game moves instead of a variation. Fixed via `forceVariation: true` + `IsFromPv` flag + `PromoteToMainLine` helper ensuring real played moves always win `Children[0]`.
- **2-second stall between continuous analysis cycles** — `completedNaturally` flag eliminates the unnecessary delay when analysis finishes before the next trigger.
- **Eval bar decimal separator** — `GetEvalText` now uses `InvariantCulture`; fixes comma-instead-of-period display on Spanish/European system locales.
- **Engine match "Start from current position"** — Unchecked automatically when "Use opening book" is enabled (the two options are mutually exclusive).
- Code quality: `_animTimer` dispose in `ChessBoardControl`, font caching in `MatchBoardPanel`, `ResetPositionState(fen)` helper replacing 5 duplicated sequences, null guard on `GameState.Board`.

---

## [3.17.0] - 2026-06-01

### Added
- **Tournament Mode** — simultaneous engine-vs-engine matches on a live 2×2 board grid. Round-robin (auto-generates all N×(N-1)/2 pairings) and Manual (up to 4 custom pairs) modes. Click any board to expand it for eval bar + move log. Live standings table (Score/W/D/L/Games). Overflow pairings queue and start as slots free. Full PGN auto-saved on completion. Launched via 🏆 button.
- **Engine Match series** — play N games per match with color swap each game. Auto-adjudication when advantage is decisive. Compact score label. Opening book: Random (weighted Polyglot, 6 plies) or Choose (ECO `OpeningExplorerDialog`). PGN auto-saved with engine names, eval, and time annotations per move.
- **Endgame & Tactics Drills** — PGN-based position library in `Drills/` folder (renamed from `Endgames/`). Ships 10 PGN files: 01 Pins, 02 Back-rank (14ch), 03 Forks (18ch), 04 Discovered (5ch), 05 Checkmates (38ch), 06 Beginner Endgames (21ch), 07 Intermediate Endgames (25ch), 08 Advanced Endgames (27ch), 09 More Endgames (22ch), 10 Rook Database (28 GM positions). All prefixed for alphabetical load order. Hover preview, scrollable description, auto-flip.
- **Drill educational descriptions** — all chapters have 2–4 sentence descriptions covering technique, key idea, and game attribution. Researched by two independent agents per chapter and verified by a blind final fact-check pass.
- **Practice vs Bot from drills** — load drill FEN and play the active side against the engine (always Challenge mode). `BotSettingsDialog` hides irrelevant groups in drill context. Drill controls locked during play.
- **Watch Engines from drills** — two engines play the drill position at 60+0 TC with threefold detection.
- **Bot mode Elo targeting** — replaced Level 1–20 slider with direct Elo input (1320–3190) + Beginner/Club/Advanced/Expert presets. Uses `UCI_LimitStrength + UCI_Elo` for SF9+; older engines silently fall back to mapped Skill Level.
- **Bot draw detection** — threefold repetition, insufficient material (KvK / K+minor vs K), 50-move rule. `_botPositionCounts` dict, `CheckBotDrawConditions` called after every move. Works in regular bot mode and drill Practice vs Bot.
- **Precise (!) move quality** — new tier between Brilliant and Best. Assigned when the player played the single only-good move. Steel blue color. Context-aware text: "⚡ only saving move" or "⚡ only winning move". Round-trips through PGN via `{ [+X.XX] Precise }` comment + `$1` NAG.
- **Daily Puzzle sub-mode** — date-seeded, same puzzle all day, consecutive-day streak tracking (persisted to `config.DailyPuzzleLastSolvedDate/Streak/BestStreak`).
- **Puzzle by Opening filter** — 22 curated openings, `StartsWith` matching on `OpeningTags` column (Training sub-mode only).
- **Puzzle rating range filter** — Any / Beginner (<1200) / Intermediate (1400–1800) / Advanced (1800–2200) / Master (2200+). Range label shown next to the 5 filter buttons.
- **Multi-game PGN picker** — `PgnGamePickerDialog` splits multi-game PGN files and presents a ListView with #/White/Black/Result/Moves/Date/Event columns. Single-game files bypass it entirely.
- **`ChessNotationService` static helpers** — `ConvertSanToUci(san, fen)` and `GetFenAfterSanMoves(sanMoves)` for the SAN→UCI→FEN pipeline used by tournament Choose opening mode.

### Changed
- **Analysis output overhaul** — eval displayed first in color (lime dark / forest green light), bold, underlined, clickable (loads PV into move tree). "Best line:" / "Second best:" labels removed. Lines truncated to 10 half-moves with expandable "..." inline. Blank lines between entries removed.
- **"Only winning move" threshold** — `swingTrigger` widened to ±0.70 (from 0.0) in both `AnalysisBoardForm` and `ConsoleOutputFormatter`. Catches large eval drops where second-best is still slightly in winner's favor.
- **nearDrawTrigger** — "only saving move" fires when |bestEval| ≤ 0.50 AND second ≥ 2.0, catching barely-drawing moves like Ke5 (+0.07 vs Kf6 +4.23).
- **Drill chapter combobox** — shows `Ch.N:` prefix for all chapters; lookup by index not name.
- **Engine Match panel** — hidden by default behind ⚔ toggle button; mutually exclusive with Training panel.
- **Explanation settings** — `ExplanationFormatter.LoadFromConfig` now called at startup and after every settings dialog close. All four toggles (Tactical, Positional, Endgame, Opening Principles) correctly apply.
- **Backspace take-back guard** — uses Win32 `GetFocus()` instead of `ActiveControl` to correctly detect focus inside nested NumericUpDown controls (e.g. engine match time control fields).
- **Tournament setup** — form compacted from 480×540 to 360×510; Start Tournament button moved up 35px.

### Fixed
- **Bot move sound** — bot moves were silent; only player moves played sound. Both now play correctly.
- **Green moves on PGN/library load** — unannotated moves were defaulting to `MoveQuality.Best` (lime green) during annotation rebuild. Fixed by skipping moves where both NAG and comment are empty.
- **Lucena Position** — replaced broken FEN (defending king g7 too close, Rg4 bridge refuted by Rb8+!) with canonical Wikipedia example. Correct bridge: `Rd1+ Ke7 Rd4!`.
- **Philidor typo** — "Philodor" corrected in both `[ChapterName]` and `[Event]` PGN headers.
- **Drill tab on Stop Practice** — Stop Practice no longer resets to Square tab; `ApplyTrainingTheme` checks `_drillModeSelected` first in mode detection chain.
- **Bot drill side** — `DrillPracticeAsync` now uses `botMovesFirst = BotPlaysWhite == chapter.WhiteToMove`; fixes positions where it's Black to move (e.g. Philidor).
- **ParseEvalCp** — `EngineMatchService.ParseEvalCp` handles both `#N`/`#-N` and `"Mate in N"` formats from `StreamPositionEvalAsync`. Previously silently dropped mate evals, delaying adjudication.
- **`ShowMoveQuality` gate** — Brilliant detection and `isOnlyWinningMove` computation now correctly gated on `config?.ShowMoveQuality == true`.
- **Multiple drill description corrections** — Ch3 (lateral checking defense, not Philidor), Ch6 Karstedt (defining move clarified), Ch7 Rook Endgames-3 (long-side defense rewrite), Ch8 Lobron-Knaak (attribution — Lobron not Labron, 1992 not 1922), Ch9 Dreev-Beliavsky (Black is winning, not defending), Ch10 Larsen-Tal (drawing lines corrected), Ch11 Umbrella Velicka-Polak (full rewrite with Dvoretsky attribution), and more. Three errors caught by independent blind fact-check: Ch5 Philidor rank, Ch6 'preventing advance', Ch11 Dvoretsky IM not GM.

---

## [3.16.0] - 2026-05-26

### Added
- **Puzzle Training** — Full training suite powered by the Lichess puzzle database (5.94M puzzles, CC0). Includes hint button (amber FROM-square highlight), skip button, theme filter ComboBox, per-puzzle timer, Auto-next toggle, and an Analyze button that loads the full solution into the move tree, flips the board to your perspective, and triggers engine analysis.
- **Puzzle Rush** — Solve as many puzzles as possible in a time limit (1/3/5 min). Wrong move ends the run. Persistent high score shown live during the run and in the settings panel before starting.
- **Puzzle Gauntlet** — No-mistake run mode. One wrong move ends the streak. Persistent best streak survives restarts.
- **Board Vision** — Three modes: Training (infinite), Timed (1/3/5 min global clock + per-question countdown), Survival (3 lives + per-question countdown). Tests square color recognition across all 64 squares. Persistent PBs for Timed and Survival modes.
- **Monochromatic board theme** — Grey squares with white grid lines and coordinates. Available in the board color picker alongside all existing presets.
- **Training streaks** — Puzzle Training tracks current consecutive clean solves and all-time best streak (persisted to config.json). Streak resets on wrong move or hint use.
- **Live accuracy %** — Puzzle Training stats label shows clean-solve percentage in real time alongside the streak counter.
- **Personal bests in settings panels** — Every training mode (Puzzle Training/Rush/Gauntlet, Vision Timed/Survival, Square Training) shows the relevant PB in the settings panel before you start a run.
- **Per-section "Reset personal bests"** — Each mode panel has its own scoped reset link. Puzzle resets Rush/Training/Gauntlet records; Vision resets Timed and Survival records; Square Training resets all six Easy/Challenge × White/Black/Random combinations independently.
- **Puzzle Training result screen** — Stopping mid-session now shows a summary (puzzles solved, accuracy %, best streak) instead of silently exiting.
- **Opening Training session tracking** — Result screen shows run count and perfect-run count for the current session.
- **Lichess attribution** — README Acknowledgments and USER_GUIDE Credits now credit Lichess for the puzzle database, piece set assets, and win-probability formula.

### Changed
- **chessdroid branding** — All documentation (README, CHANGELOG, ARCHITECTURE, USER_GUIDE) standardized to lowercase `chessdroid`.
- **Training mode icons** — Mode switcher buttons now show ♟ Square, ♜ Openings, ★ Puzzles, ◉ Vision (widened to 96px).
- **Board locked on training settings screen** — Board no longer accepts moves while the training settings panel is visible.
- **Rush PB shown live** — Personal best appears in the stats label while the Rush timer is running, so you always know what you're chasing.

---

## [3.15.0] - 2026-05-25

### Added
- **Board Visual Effects** — New Settings → Board Effects group: gradient square fill (soft 3D look), vignette overlay (adjustable alpha), piece glow, and a board frame with configurable width and color picker.
- **9 New Piece Sets** — anarcandy, chess7, chessnut, companion, fresca, gioco, icpieces, leipzig, letter. Total now 22 sets.
- **Custom Board Color Presets** — New presets: Pink Soldier, Space Traveler, Atlantis, Sungrass, Walnut, Arctic alongside the existing defaults.
- **Square Training (Beta)** — Built-in square recognition trainer. Practice naming squares under time pressure, track personal bests per mode.
- **Sound Effects** — Move, capture, check, checkmate/game-over, and castle sounds. Castle plays a satisfying double-tap with 70ms gap. Toggleable via Settings → Sound Effects.
- **Live Hover Preview** — Hovering over the piece set or board color dropdowns instantly previews the change on the board. Selecting commits; pressing Escape or clicking away reverts.

### Fixed
- **Checkmate detection** — `IsKingMated` now correctly checks all pseudo-legal moves (not just king escapes), eliminating false `#` annotations on positions that are merely check.
- **Board color & piece set selection** — Selecting from either dropdown no longer reverts to the previous value. Fixed event-ordering issue where `DropDownClosed` (CBN_CLOSEUP) fired before `SelectedIndexChanged` (CBN_SELCHANGE) for `DropDownList` style combos.

---

## [3.14.0] - 2026-05-23

### Added
- **6 UI Themes** — Dark, Light, Cyberpunk, Dracula, Nord, Sepia. Replaces the Dark/Light checkbox with a theme selector in Settings. All UI surfaces (board, console, panels, buttons, material strips) react to the selected theme.
- **chessdroid Rating** — Persistent internal engine ladder. Each engine earns a chessdroid Rating that seeds from its CCRL reference on first game and updates via K=32 ELO after every match. Shown in match output as `chessdroid: Berserk 13 3618 → 3624 (+6) | Ethereal 13 3417 → 3411 (-6)`. Survives restarts.
- **Engine Profiles Dialog** — Set display name and CCRL reference rating per engine. Shows chessdroid Rating + game count (read-only). Reset button to wipe an engine's ladder history.
- **Resizable Panels** — Nested SplitContainer layout replaces TableLayoutPanel. Board | Moves | Analysis are three independently draggable panels. Splitter positions persist to config.json across sessions.
- **Bot Engine Picker** — Bot Settings dialog now includes an engine selector. Choose any engine from the Engines folder to play as the bot, separate from the analysis engine.
- **Position Editor Piece Images** — Custom Position Editor renders pieces using the currently selected piece template (SVG or PNG), matching the main board appearance.
- **Engine Info Labels** — Engine name and ELO displayed on material strips during engine matches. Labels correctly swap positions when the board is flipped.
- **Board Presets** — Five built-in color presets selectable via dropdown in Settings alongside the custom color pickers.

### Fixed
- **Engine info labels on board flip** — Labels now correctly reassign to top/bottom strip when the board is flipped mid-match.
- **Nav lock during engine match** — Previous/Next/AutoPlay navigation is disabled while a match is running, preventing board state desync.
- **Engine match clock** — Clock ticks down live between moves instead of jumping only on move receipt.
- **Arbiter depth** — Engine match arbiter uses the configured engine depth from Settings instead of a hardcoded value.
- **Null dereference warning** — Suppressed CS8602 on config access in the Shown handler.

---

## [3.13.0] - 2026-05-20

### Added
- **Engine Match Neutral Arbiter** — Stockfish 18 re-evaluates every position after each engine move at your configured engine depth. Match header shows `Arbiter: stockfish18.exe (depth X)`. Eliminates eval bar oscillation between different playing engines.
- **Smooth Eval Bar Animation** — Eval bar lerps to new values over ~300ms instead of snapping. Lerp runs in visual-percent space so transitions to/from mate feel the same speed as normal eval changes.
- **Full Fill on Mate** — Eval bar fills completely black or white on checkmate (no residual sliver).

### Fixed
- **Checkmate notation** — Moves that deliver checkmate now correctly display `#` (e.g. `Qh4#`). Check moves display `+`. Both fixed in the SAN converter for move list and PV lines.
- **Game-over analysis output** — Analyzing a checkmate/stalemate position no longer shows "Best line: (none)". Shows "Checkmate — Black/White wins!" or "Stalemate — Draw" in amber text with eval bar updated accordingly.
- **Threat label on checkmate** — Threat detection now shows "Checkmate — Black/White wins!" instead of "king is in check!" when the position is terminal.

---

## [3.12.0] - 2026-05-17

### Added
- **SVG Piece Sets** — Drop any SVG piece set folder into the Templates directory and chessdroid picks it up automatically; supports Lichess (`wK.svg`) and PyChess (`wk.svg`) naming conventions
- **Analysis Color Redesign** — Reworked console output color scheme and spacing for improved readability in both light and dark mode
- **Material Strip Theming** — Pill backgrounds are now theme-aware: white tint in dark mode, dark tint in light mode; 2px breathing gap between strips and board edges

### Fixed
- **Recommended Section** — Collapsed to first move + reason only; no longer shows every candidate when multiple moves share the top classification
- **Material Strip Piece Visibility** — Pieces now render correctly on both light and dark backgrounds using the appropriate fallback chain (PNG → SVG uppercase → SVG lowercase → Unicode glyph)
- **Layout on Any Monitor** — Board column width is now driven by panel height via `mainLayout.Resize → AdjustColumnWidths()`; no horizontal dead space when maximized on any resolution

### Improved
- **SVG Drag Performance** — All piece bitmaps are pre-scaled once to the board's square size; `DrawImage` is a 1:1 pixel copy every frame instead of a bicubic rescale, making SVG sets as smooth as Chess.com PNG pieces during dragging

---

## [3.11.0] - 2026-05-16

### Added
- **Game Library** — Save any position/game to a persistent local library; games are stored as JSON files with player names, date, result, PGN moves, and accuracy scores
- **Load from Library** — Browse saved games in a dialog, load them back onto the board with full move tree and accuracy data restored
- **Inline Rename** — Double-click any game name in the library to rename it in place without reopening a dialog
- **Engine Match Auto-Save** — Engine vs engine matches are automatically saved to the library when they finish, with both engine names captured as player names
- **Re-save Dedup** — Re-saving a game that already exists in the library overwrites the existing entry rather than creating a duplicate

---

## [3.10.0] - 2026-05-15

### Added
- **Game Accuracy Score** — Lichess win-probability formula (logistic base-10/scale-4.0) applied per side after game review; displayed as "White X.X% Black Y.Y%" in the status bar and as a color-coded header in the console (green ≥90%, yellow-green ≥75%, orange ≥60%, red below)
- **Interactive Game Review** — After Classify Moves, the console shows a quality table with W/B count columns and color-coded symbols; clicking any non-zero count navigates to the first move of that quality for that side
- **[← Game Review] Link** — Persists in the analysis output while a classification is active, so you can step through individual moves and return to the accuracy summary at any time without re-running classification
- **Material Difference Strips** — Captured material shown as advantage strips above and below the board; toggle via Settings → Board Colors
- **Board Controls Reorganized** — Turn label, icon buttons, FEN row, and status label now live in a dedicated top panel in the right column; board fills the full left panel height with vertical centering
- **Icon Buttons** — New Game (↺), Flip (⇅), Take Back (↩), navigation (◀ ▶ ▶▶), Bot (♞/⏹) use Segoe UI glyph characters for a cleaner toolbar
- **Last-Move Highlight in Navigation** — Stepping through moves with ← → highlights source and destination squares for each move
- **Eval Graph on PGN Import** — Importing an annotated PGN with stored evaluations now populates the eval graph immediately without requiring a fresh analysis pass

### Fixed
- **Brilliant Moves Missing from Game Review** — Classification counts used the pre-override quality instead of the post-override `finalQuality`, so Brilliant moves manually detected in the classify loop were not reflected in the review statistics
- **Game Review Disappearing** — After classification, `UpdateMoveListWithClassification()` triggered `MoveListBox_SelectedIndexChanged` → `TriggerAutoAnalysis` which overwrote the accuracy summary in under a second; fixed by wrapping with `isNavigating` flag

### Improved
- **EvalBarControl Paint** — `SolidBrush` (×2) and `Pen` now cached as readonly fields; eliminated ~240 GDI allocations per second at 60fps
- **EvalGraphControl Paint** — `List<PointF>` cached and reused via `Clear()` each paint; 5 theme-aware GDI resources (brushes + pens) cached and rebuilt only on theme change; `new Region(RectangleF)` replaced with `g.SetClip(RectangleF)` to avoid Region heap allocation; proper `Dispose` added
- **ThreatDetection** — All LINQ chains in analysis hot paths replaced with explicit loops: `.Any()` → `HasThreatType` helper, `.Where().ToList()` → `RemoveAll` in-place, `GroupBy().OrderByDescending().Take().ToList()` → `List.Sort()` + manual dedup loop; runs ~40× per game review so savings compound
- **ClassifyMoves Loop** — `RefreshEvalGraph()` removed from inside the per-move loop (was called 40+ times; single call after the loop is correct); FEN `.Split(' ')` replaced with `IndexOf`-based side check (no string array allocation per move)

---

## [3.9.0] - 2026-05-14

### Added
- **Eval Graph** — Score history panel (65px) on the right side of the board; shows white/black advantage as a filled area chart across all moves in the game tree; click any point to navigate to that move; toggleable via Settings → Board Colors → Eval Graph
- **Piece Animations** — Smooth 150ms GDI+ lerp animation for every move; castling animates the rook sliding to its destination square; speed configurable 50–500ms in Settings; fully toggleable; animation speed control automatically disables when animations are unchecked
- **Bot Difficulty Level Selector** — Play vs Bot dialog now shows a full TrackBar (1–20) instead of Easy/Medium/Hard tiers; every individual Stockfish skill level is directly selectable; move time scales smoothly by tier (400ms→3000ms)
- **Independent Book Arrows Toggle** — Show/hide opening book arrows independently from the book moves text in the console; both `ShowBookArrows` and `ShowBookMoves` can now be toggled separately in Settings

### Changed
- **Engine Depth Range** — Settings spinner now goes from 1 to 40 (was artificially capped at 20 via ComboBox); Stockfish accepts any depth and the old cap was unnecessary
- **Explanation Complexity Removed** — The Beginner/Intermediate/Advanced/Master explanation tier system has been removed entirely; all explanations use plain language; `ComplexityLevel` enum and `AdjustForComplexity` logic are gone

### Fixed
- **Bot Game End — Settings Lost** — After checkmate or stalemate, challenge/friendly mode settings were permanently lost because `HandleBotGameEnd` never called `RestoreChallengeSnapshot`; now correctly restores all settings at natural game end
- **Classification Continues After New Game** — Clicking New Game / Load FEN / Load PGN / vs Bot while a game was being classified kept the engine loop running in the background until completion; classification is now cancelled immediately via `CancellationTokenSource`

### Improved
- **OnPaint Performance** — `_labelFont`, `_badgeFont`, and `_badgeSf` (StringFormat) are now cached fields in `ChessBoardControl`; previously recreated as GDI objects on every paint frame (60fps during animations)

---

## [3.8.1] - 2026-05-14

### Fixed
- **[See line] Board Corruption** — FEN strings containing non-standard piece characters (e.g. `D` from custom positions) were sent as-is to Stockfish, which skipped unknown chars and shifted column offsets; the engine's PV moves then referenced wrong squares, causing pieces to vanish from the board when clicking [See line]. `ChessBoard.SanitizeFenForEngine()` now normalizes unknown chars to empty squares before every `position fen` command. `ApplyUciMove` also gained a guard that returns early if the source square is empty.

### Improved
- **Light Theme Readability** — Several colors were near-invisible on white backgrounds: position character labels ("completely losing", "sharp") used `Color.Orange`, `Color.Gold`, and `Color.LightBlue` regardless of theme. `GetSharpnessColor` is now theme-aware, using `Firebrick`, `SaddleBrown`, `DimGray`, and `SteelBlue` in light mode. The continuous-analysis separator line (`───`) was also changed from `LightGray` to `Gray`, and the Recommended move header/explanation were darkened from `DarkOrange`/`Chocolate` to `SaddleBrown`/`Sienna`.

---

## [3.8.0] - 2026-05-14

### Added
- **Threat Arrows** — Red arrows on the board pointing from the attacking piece to the threatened square after each analysis; arrows are always derived from the same detection logic as the "⚠ Opponent threats:" text, guaranteeing text and visuals stay in sync; toggleable in Settings → Board Colors → Threat Arrows
- **Book Moves Immediate Display** — Opening name and available book moves are shown in the console before the engine starts, so you see the opening context instantly even during long searches
- **Color Preset Pre-Selection** — SettingsForm now detects the current board colors on open and pre-selects the matching preset in the combobox (or shows blank for custom colors)
- **Board Right-Aligned in Panel** — Board sits flush against the move list with no gap; empty space moves to the left side
- **Minimum Window Size Enforced** — Window minimum size is set from the actual rendered size in the `Shown` event, DPI-safe and consistent across configurations
- **Opponent Threats in Continuous Analysis** — "⚠ Opponent threats:" section now also appears during continuous analysis live depth updates, not only at final depth

### Fixed
- **Desperado False Positive** — A piece attacked by a cheaper piece is no longer mislabeled as a desperado if it has a safe retreat square; added `HasSafeRetreat` check — desperado now requires both `trulyInDanger` AND no safe retreat
- **Overload False Positive** — Structural overload detection (defender solely covers two pieces) now also simulates the position after the exchange to verify an enemy piece can actually reach the second defended target; no label if it can't
- **Pinned Attacker False Positive** — `HasLegalAttacker` simulates each capture and checks if the attacker's king would be exposed; pinned pieces (e.g. a pawn pinned to the king) no longer generate false threat arrows or text

---

## [3.7.0] - 2026-05-11

### Added
- **Checkmate Threat Detection** — Full mate-in-1 scan across all pieces after every move; catches battery setups and quiet moves that create forced mate next turn (e.g. Qc6 threatening Qxg2#). Threats display as "threatens checkmate on g2" so the exact square needing protection is always visible
- **Opponent Mate Threat Display** — `AnalyzeOpponentThreats` now runs the same mate-in-1 scan, so the opponent's forced checkmate threat appears in the analysis output before you move
- **"Stops Checkmate Threat" Defense Label** — When a move neutralizes the opponent's forced mate (e.g. Bf3 blocking Qxg2#), the defense panel shows "stops checkmate threat"
- **Auto-Play Button (`▶▶`)** — Steps through the move list automatically at a configurable interval; toggles to `⏸` while running; stops at end of line or on any manual navigation
- **Auto-Play Speed Setting** — New spinner in Settings → Chess Engine: 200–2000ms, 100ms steps, default 600ms; persisted in config.json

### Fixed
- **`IsCheckmate` King-Capture Bug** — `DefenseDetection.IsCheckmate` was counting the king as a valid capturer via `IsSquareAttackedBy`, causing "stops checkmate threat" to silently fail when the king was adjacent to the checking piece but would walk into a discovered attack (e.g. Qxg2# covered by Bb7)
- **`GetPieceMoves` Missing Pawn Case** — `DefenseDetection.GetPieceMoves` had no pawn case; pawn-delivered mates (including promotions) were never detected by `IsCheckmateThreatened`. Added pushes, diagonal captures, and queen-promotion simulation for the back rank
- **Book Arrows Persist Into Auto-Play** — Book arrows are now cleared when auto-play starts, matching the existing engine-arrow clear behavior
- **Analysis Flicker During Auto-Play** — `TriggerAutoAnalysis` now bails immediately when `_autoPlaying` is true; arrows and in-flight analysis are cancelled on start; analysis fires once on the landing position when playback stops
- **Book Arrows Persist Into Engine Match** — Book arrows cleared on engine match start (same fix as bot mode)
- **Endgame Analysis Noise** — Removed redundant and obvious outputs: king centralization comparison, obvious passed pawn existence, king distance counts, vague king activity thresholds, distant opposition in non-K+P endgames, zugzwang potential

---

## [3.6.0] - 2026-05-10

### Added
- **Opening Book Arrows** — Engine arrows on the board now display suggested moves from the opening book during book positions, replacing engine arrows until the book runs out

### Fixed
- **Move Explanation False Positives (Major Pass)** — 25+ false positive fixes across the explanation and threat pipeline:
  - `DetectCheckThreats`: "threatens checkmate" now requires king has zero escape squares AND the check cannot be blocked AND the checking piece cannot be captured by any non-king defender — eliminates false positives on blockable checks (e.g. Bb5+)
  - `DetectPin` / `DetectPins`: wrapped with `!pieceWillBeRecaptured` guard — no pin labels when the moving piece is immediately recaptured
  - `DetectDoubleAttack`: king value no longer contaminates `hasMaterialThreat`; at-risk filter added (mirrors `DetectForks`) — eliminates "double attack" when both attacked pieces are adequately defended
  - `DetectBlocking`: skips squares that are empty in the after-board — eliminates "blocks attack on queen" when the queen already moved away
  - Desperado: `trulyInDanger` check requires lowest attacker value < piece value; defended pieces no longer mislabeled as desperado
  - `DetectEscape`: pawn escape now handled when pawn is attacked by a higher-value piece and undefended — "saves pawn" correctly fires for moves like g3
  - `DetectRookOnOpenFile`: "rook seizes open file" suppressed when the rook is immediately blocked by a friendly piece in the forward direction
  - `DetectRookOnOpenFile`: "rook seizes open file" suppressed when already on that file before the move; "contests" label added when enemy rook/queen occupies the same file
  - X-ray attack false positive when piece was already on the same diagonal
  - Pawn tempo attack suppressed when pawn push lands on a defended square
  - "advances passed pawn" no longer fires for non-passed pawns near promotion
  - Phantom threats suppressed when explanation already covers the same idea
  - Pin false positive on f4-position and other cases with pinned piece/phantom threat combos
  - Discovered attack now detects minor piece discoveries; escape now accounts for defended retreat squares
  - "rook seizes open file" when enemy rook contests the file
  - Positional activity labels no longer fire on captures that will be recaptured
  - "wins pawn" false positive when enemy king can step in to defend
  - Material imbalance text removed from output; positional fallbacks skip on recaptured pieces
- **Move Explanation: 13 New Patterns** — Major specificity pass adds patterns including centralization, outpost placement, rook battery, bishop pair activation, king safety improvements, and more
- **New Undefended Pawn Attack Detection** — Moving piece that newly attacks an undefended enemy pawn now labeled (e.g. "attacks pawn on b7")
- **FEN Load Analysis** — Analysis now starts automatically after loading a FEN string

---

## [3.5.0] - 2026-05-09

### Added
- **Annotated PGN Export/Import** — Exported PGN now embeds NAGs (`$1`–`$6`), eval comments (`{ [+0.50] Best }`), and engine cache data per move; importing a classified game instantly restores move colors, symbols, and analysis output for every position without re-analyzing
- **Right-Click Square Highlighting** — Right-click tap on any square toggles an orange highlight; right-click drag still draws arrows as before; left-click, making a move, or loading a FEN clears all highlights and arrows
- **Challenge / Friendly Bot Mode** — Bot settings dialog now includes a mode selector (Friendly vs Challenge) in addition to difficulty and color

### Fixed
- **WDL Labels Now Reflect Current Side** — Position character labels ("completely winning", "completely losing", "clear disadvantage", etc.) now describe the side to move rather than always White's perspective; "decisive" replaced with "completely winning" / "completely losing" for clarity
- **WDL Perspective Inversion in Continuous Analysis** — Black-to-move positions were displaying inverted W/L values; Stockfish's side-to-move WDL is now correctly converted to White's perspective before display
- **Move Quality Colors Lost After Font Change** — Best/Excellent/Good green shading was dropped in the `MoveListBox_DrawItem` catch path when a GDI exception occurred during a font swap; the fallback now mirrors the full classification lookup, restoring green shades correctly
- **[See line] First Move Invisible** — First PV move now shows with a move highlight (`boardControl.LastMove`) and a forced `Refresh()`; previously the first move was invisible until the second appeared
- **[See line] No Analysis After Variation Ends** — Engine now auto-analyzes the final position once the animation completes naturally; previously the user had to re-click the last move to trigger analysis

---

## [3.4.0] - 2026-05-08

### Performance
- **Eliminated Redundant Board Scans** — `EndgameAnalysis` int-based overloads added for `IsEndgame`, `IsLateEndgame`, `IsMiddlegame`, and `GetGamePhase`; callers in `MovesExplanation`, `AdvancedAnalysis`, and `ConsoleOutputFormatter` now compute `CountTotalPieces` once and reuse the result, removing up to 4 redundant 64-square scans per analysis
- **SEE King Scan Optimization** — `FilterPinnedAttackers` now locates both king positions in a single combined board pass before iterating attackers; `IsPiecePinnedToKing` accepts precomputed positions, eliminating N×64 redundant square reads per SEE filter call (was one full board scan per attacker)
- **Engine Line Parsing** — Split separator `new[] { ' ' }` in `ChessEngineService` replaced with a `static readonly` field, removing a heap allocation on every engine info line parsed during continuous analysis

---

## [3.3.0] - 2026-05-07

### Added
- **Continuous Analysis Mode** — Live depth-by-depth analysis that streams raw PV lines as the engine thinks
  - Compact header shows depth, eval, and side to move; optional WDL bar; up to 3 PV lines updated in real time
  - Full annotated analysis (explanations + `[See line]` links) shown once the engine reaches max depth
  - `[See line]` links suppressed during live depth updates — only appear in the final result
- **Continuous Analysis Max Depth** — Configurable max depth for continuous analysis in Settings (default 50, range 10–100); sits on the same row as the continuous analysis toggle
- **Custom Position Editor** — Set up arbitrary board positions for custom analysis scenarios
- **Font Settings** — Configure the analysis panel and move list font family and size; font changes applied live

### Fixed
- **Engine Freeze After Move 2** — `ReadLineAsync().WaitAsync(token)` replaced with `ReadLineAsync(token)` throughout `ChessEngineService` to prevent orphaned background reads from stealing stream data; added stop+drain+`State=Ready` in `GetBestMoveAsync` cancellation path so the engine is left clean after each move analysis
- **MoveListBox Crash (ArgumentException)** — Fixed font disposal race between `ApplyConsoleFont` and in-flight `WM_DRAWITEM` messages; old font now deferred-disposed via `BeginInvoke` with `IsHandleCreated` guard; catch block falls back to `moveListBox.Font` (already updated) so items always render in the correct font
- **Empty Move List** — Move list items rendered as invisible blank rows when primary font was temporarily invalid; fallback rendering with the control's current valid font ensures moves are always visible
- **Brilliant Move Detection — Pinned Attackers** — Pinned pieces correctly excluded from the attacker list, eliminating false positives in positions with pinned defenders

---

## [3.2.1] - 2026-05-05

### Fixed
- **Bot Mode — Spoiler Arrows** — Engine no longer shows arrows for the bot's position after the human's move. `TriggerAutoAnalysis` is now skipped in bot mode after `BoardControl_MoveMade`; analysis only fires after the bot responds, showing arrows for the human's next turn
- **Spurious Analysis via Move List** — `UpdateMoveList()` inside `BoardControl_MoveMade` was changing the listbox selection, which fired `MoveListBox_SelectedIndexChanged` and triggered a second `TriggerAutoAnalysis` call before the bot-mode skip check ran. Fixed by wrapping `UpdateMoveList()` with `isNavigating = true`
- **Move Classification — Best Move Marked as Inaccuracy** — `isBestMove` guard was checked *after* the centipawn-loss thresholds in `MoveQualityAnalyzer`. Two independent engine searches can disagree by 30–100 cp due to different hash paths — that delta is noise, not a mistake. Moved `isBestMove` return before all threshold checks
- **Stale Analysis on Fast Navigation / Bot Mode** — `Task.Delay(150)` debounce was not receiving the cancellation token, so rapid navigation couldn't wake it up early. Added stale position check after `GetBestMoveAsync` returns: result is cached but discarded if the user navigated away during the engine search

---

## [3.2.0] - 2026-05-04

### Added
- **Move Quality Badge on Board** — Colored symbol badge (!! ?! ? ??) overlaid at the destination square during move navigation
  - Colors match the classification scheme: teal (Brilliant), yellow (Inaccuracy), orange (Mistake), red (Blunder)
  - Updates on every navigation action (prev/next, listbox click, variation jump)
  - Clears at start position and when no classification exists
- **Bot Mode — Play vs Engine** — Play a game against Stockfish directly on the analysis board
  - Difficulty presets: Easy (Skill 3), Medium (Skill 8), Hard (Skill 14), Expert (Skill 18), Master (Skill 20)
  - Choose your color (White or Black); board auto-flips when playing as Black
  - Separate engine instance for the bot — analysis engine keeps running in background
  - Take Back goes back 2 moves (your move + bot's response)
  - Bot mode and engine match are mutually exclusive
  - Game end detection: checkmate vs stalemate with correct message
- **Custom Board Colors** — Full RGB color picker for light and dark squares in Settings
  - Uses Windows `ColorDialog` with `FullOpen = true` for the full RGB picker
  - Colors persist across sessions via `LightSquareColor` / `DarkSquareColor` in `config.json` (hex strings)
  - Applied immediately on Settings save

### Changed
- **`MoveQualityAnalyzer`** — `isBestMove` check now placed before centipawn thresholds (classification correctness improvement, see v3.2.1 fix notes)

---

## [3.1.0] - 2026-02-09

### Added
- **Engine Arrows on Board** — Colored arrows showing engine recommended moves directly on the board
  - Green (best line), Yellow (2nd line), Red (3rd line) — matches PV line visibility settings
  - Toggle on/off via `ShowEngineArrows` checkbox in Settings > Display Options
  - Arrows clear on New Game, on move made, and during PV animation
- **[See line] — Load PV into Move Tree** — Clickable cyan `[See line]` link after each PV line
  - Loads the full PV as a variation branch in the move tree
  - Animated playback stepping through each move (400ms per move)
  - Cancels previous animation on new click, navigation, or board move
- **Free-Draw Right-Click Arrows** — Right-click arrows can now be drawn from any square to any square (no longer restricted to legal moves)
- **Auto-Analysis on Form Open** — Engine starts analyzing the starting position immediately when the form opens
- **Auto-Analysis on New Game** — Clicking New Game triggers auto-analysis instead of showing blank panel

### Changed
- **[See line] always creates variation** — PV lines inserted via [See line] now always create a variation branch, even when at the end of the move tree (previously appended to main line)
- **Engine arrows suppressed during animation** — Arrows hide during [See line] playback to avoid visual clutter

### Removed
- **Puzzle Mode** — Removed entirely to keep chessdroid focused as a pure analysis board
  - Deleted PuzzleForm, Puzzle model, PuzzleService, PuzzleExtractor (~2,100 lines)
  - Removed puzzle button, HintSquares rendering, puzzle config settings
  - Removed Puzzles folder copy rule from project file
- **SEE Display** — Removed `(SEE +X)` text from move explanations
  - No more misleading "wins knight (SEE +3)" on equal trades
  - SEE calculation still runs internally for sacrifice and brilliant move detection
  - Removed SEE checkbox from Settings form
  - `AppConfig.ShowSEEValues` kept for JSON backwards compatibility, defaults to `false`

### Fixed
- **Brilliant move false positives** — Fork safety check (forking piece must survive) and already-hanging piece check
- **Engine arrows persist after New Game** — Fixed by clearing arrows in `BtnNewGame_Click`

---

## [3.0.0] - 2026-02-05

### Major Change — Pure Analysis Board
chessdroid v3.0.0 is a complete pivot from a screen-reading tool to a pure analysis board application. All screen detection, computer vision, and auto-monitoring features have been removed. The Analysis Board (previously a secondary feature) is now the main and only entry point.

### Removed
- **Screen Capture & Board Detection** — Removed `ScreenCaptureService.cs`, `BoardDetectionService.cs`, `PieceRecognitionService.cs`, `BoardMonitorService.cs` (~1,400 lines)
- **MainForm** — Removed `MainForm.cs` and `MainForm.Designer.cs` (~900 lines). AnalysisBoardForm is now the main form
- **BoardVisualizer** — Removed debug visualization for detection (~100 lines)
- **Computer Vision Dependencies** — Removed Emgu.CV and OpenCvSharp4 NuGet packages (~50MB binary savings)
- **Global Hotkeys** — Removed Alt+X (analyze) and Alt+K (auto-monitor) since analysis is now automatic
- **Detection Settings** — Removed match threshold, Canny thresholds, min board area, debug cells, site selection from Settings
- **Website/Site Selection** — Removed site combobox and `PopulateSitesComboBox()` from SettingsForm

### Added
- **Zwischenzug Detection** — Detects intermediate moves (in-between moves) in tactical sequences
- **Blunder Explanations** — Shows WHY moves are bad with detailed reasoning, not just that they are blunders
- **Tactical Explanations for Implicit Sacrifices** — Explains sacrifices that aren't immediately obvious
- **Pin Checkbox** — Toggle pin detection display in settings

### Improved
- **Brilliant Move Detection** — Improved accuracy with better false positive filtering
  - Enhanced detection with more sophisticated sacrifice validation
  - Preserved real-time brilliant detection through ClassifyMoves
- **Mate Sorting** — Fixed sorting of mate-in-N evaluations in analysis output
- **Piece Set Persistence** — Piece set selection now persists across sessions
- **Binary Size** — ~50MB smaller without OpenCV dependencies
- **Startup** — Faster launch, no screen detection initialization needed

### Changed
- **Entry Point** — `Program.cs` now launches `AnalysisBoardForm(config)` directly instead of `MainForm`
- **Window Title** — Changed to `chessdroid v3.0.0`
- **Auto-Analysis** — Always on by default, no toggle needed
- **AppConfig** — Removed detection-related properties (MatchThreshold, CannyThresholds, MinBoardArea, ShowDebugCells, AutoMonitorBoard)
- **ThemeService** — Removed MainForm-specific `ApplyTheme()` overload
- **Settings Button** — Now accessible via ⚙ button directly on the Analysis Board

---

## [2.9.0] - 2026-02-01

### Added
- **Start from Current Position** - Engine matches can now begin from any board position
  - New "Start from current position" checkbox in Engine Match panel
  - Set up openings manually (e.g., London System) and have engines continue from there
  - Match log indicates when starting from custom position
- **Brilliant Move Detection in Matches** - Real-time brilliant move (!!) detection during engine vs engine games
  - Detects piece sacrifices that maintain or improve position
  - Shows "!!" symbol in move list and analysis log
  - Displays explanation (e.g., "sacrifices knight for decisive advantage")
- **Dynamic Template Selection** - Piece templates now auto-populate from Templates folder
  - Combobox in Analysis Board for switching piece sets on the fly
  - Settings form dynamically lists available template folders
  - Supports any folder name (Chess.com, Lichess, custom themes)

### Fixed
- **Analysis Board Pieces Combobox** - Fixed positioning and responsiveness on form resize

---

## [2.8.1] - 2026-01-31

### Fixed
- **Sliding Pieces Ignoring Blockers** - Queen, bishop, and rook could illegally move through other pieces in the Analysis Board click-to-move feature. Move validation now properly checks that the path is clear.

---

## [2.8.0] - 2026-01-30

### Added
- **Analysis Board** - Full-featured offline analysis board with interactive chess board
  - Drag-and-drop piece movement with legal move validation
  - Move tree with variations support for exploring alternative lines
  - Click on moves to navigate through game history
  - Flip board, new game, take back, and FEN load/copy functionality
- **PGN Import/Export** - Standard chess notation support
  - Import games from PGN files with header parsing
  - Export games with move history and metadata
  - Handles move numbers, comments, and variations
- **Move Classification** - Chess.com-inspired
  - Colored move quality symbols (Brilliant !!, Inaccuracy ?!, Mistake ?, Blunder ??) 
- **Evaluation Bar** - Visual representation of position evaluation
  - Smooth transitions between evaluations
  - Shows both centipawn and mate scores
- **Engine Matches** - Watch engines play against each other
  - Configurable time controls (depth, move time, total time + increment)
  - Real-time clock display with active side highlighting
  - Start/stop controls for match management
- **Analysis Caching** - Instant navigation through analyzed positions
  - Thread-safe ConcurrentDictionary for async operations
  - Cached evaluations, best moves, PVs, and WDL data

### Improved
- **Theme Centralization** - All Analysis Board colors now use ThemeService
  - Added 14+ new color properties to ColorScheme class
  - Centralized move classification symbol colors (Brilliant, Blunder, Inaccuracy, Mistake)
  - Reduced ~50 hardcoded RGB values to theme-based lookups
- **Regex Performance** - PGN parsing uses compiled regex patterns
  - 6 static compiled patterns for comments, variations, NAGs, continuations, move numbers
  - Faster parsing for large PGN files
- **Code Quality** - Various improvements for maintainability
  - Modern C# string slicing syntax (text[..^2] instead of Substring)
  - Better exception handling in UCI-to-SAN conversion
  - Removed dead code and unused variables

### Technical
- Added `MoveTree.cs` and `MoveNode.cs` for variation support
- Added `MoveQualityAnalyzer.cs` for centipawn loss classification
- Added `GameReviewResult.cs` and `MoveReviewResult.cs` models
- Extended `ThemeService.cs` with Analysis Board color properties
- Extended `AnalysisBoardForm.cs` with caching, variations, and PGN support

---

## [2.7.0] - 2026-01-26

### Added
- **Play Style Recommendations** - Style-based move suggestions now always visible when non-balanced
  - Shows "Recommended" section for Very Solid, Solid, Aggressive, and Very Aggressive styles
  - Displays even when recommended move matches engine's best (confirms style alignment)
  - Green coloring when shown alone (all lines hidden), orange when shown with best lines

### Fixed
- **Very Solid Play Style Not Working** - Critical fix for aggressiveness 0-40
  - Recommended move's PV was being trimmed before display, causing lookup failure
  - Now ensures recommended move's PV line is always included for display
  - Fixed format mismatch between bestMove and PV list entries
- **Evaluation Line Ordering** - PV lines now stay sorted by evaluation (best first)
  - Aggressiveness filter only changes the recommended move, not display order
  - Prevents confusing display where "Best line" showed worse eval than "Second best"
- **Sharpness Calculation** - More accurate style-based move selection
  - Central piece development (c-f files) now scores as slightly sharp (+3)
  - Flank pawn moves now score as solid (-5) in the opening
  - Removed incorrect penalty for knight/bishop development

### Changed
- **Book Moves Display** - Now shows SAN notation (Nf3) instead of UCI (g1f3)
- **Settings UI Reorganized**
  - Renamed "Lc0-Inspired Features" → "Play Style" (now just contains aggressiveness slider)
  - Moved "Show Opening Name", "Move Quality", "Show Book Moves" to Explanations section
  - Removed "Auto-Monitor Board" checkbox from settings (functionality still available via hotkey)

---

## [2.6.0] - 2026-01-25

### Added
- **Polyglot Opening Book Support** - Full support for industry-standard Polyglot `.bin` format
  - Ships with `codekiddy.bin` (~1M positions, 16MB)
  - Displays book moves with weights and percentages
  - Multi-book support (loads all `.bin` files from Books folder)
  - "Show Book Moves" toggle in Settings
- **Comprehensive ECO Opening Database** - 12,379 opening positions with names
  - Data sourced from [hayatbiralem/eco.json](https://github.com/hayatbiralem/eco.json)
  - Shows opening name with ECO code (e.g., "B01: Scandinavian Defense")
  - Loads from `ecoA.json` through `ecoE.json` in Books folder
  - Falls back to built-in 500+ position database if files missing
- **New OpeningDatabase Service** - Lazy-loaded singleton for fast opening lookups
  - Supports JSON (eco.json format) and TSV file formats
  - Uses FEN piece-placement as key for O(1) lookups
  - Automatically loads on first access

### Changed
- **Books folder structure** - Now contains:
  - `codekiddy.bin` - Polyglot opening book (replaces ABK format)
  - `ecoA-E.json` - ECO opening names database
- **Opening name display** - Enhanced from ~500 to 12,379+ recognized positions

### Removed
- **ABK book format support** - Removed `AbkBookReader.cs` and `AbkBookService.cs`
  - ABK format replaced by superior Polyglot `.bin` format
  - Polyglot is the industry standard used by Arena, Fritz, etc.

### Technical
- Added `PolyglotBookService.cs` - Multi-book loading and position lookup
- Added `PolyglotBookReader.cs` - Binary file parser for Polyglot format
- Added `PolyglotZobrist.cs` - Polyglot-compatible Zobrist hash computation
- Added `OpeningDatabase.cs` - ECO database loader and lookup service
- Added `BookMove.cs` model class
- Updated `chessdroid.csproj` to copy Books folder to output

---

## [2.5.1] - 2026-01-24

### Fixed
- **SEE explanation bug** - Fixed incorrect "wins X (SEE +Y)" when our pieces become vulnerable after the move
  - Added `GetHangingPieceValueAfterMove` to detect exposed pieces
  - Now checks if any attacker is worth less than our piece (vulnerable even if defended)
- **False "rook sacrifice" detection** - No longer shows "rook sacrifice" when piece is defended after capture
- **Redundant check phrases** - Removed "gives check", "check with attack" from explanations (shown in threats section)
- **"Creates threat on king"** - Removed ambiguous phrase, now properly handled by threat detection as "gives check"

### Improved
- **Brilliant move explanations** - Now shows meaningful context like "sacrifices rook for decisive advantage" instead of generic threat descriptions

### Removed
- **Color-Coded Moves setting** - Obsolete feature replaced by v2.5 Chess.com-style classification

---

## [2.5.0] - 2026-01-24

### Added
- **Chess.com-style move classification** - Second/third best moves now show classification labels when best move is the "only winning move":
  - **BLUNDER (??)** - Win probability drop ≥ 20%
  - **MISTAKE (?)** - Win probability drop 10-20%
  - **INACCURACY (?!)** - Win probability drop 5-10%
- **Brilliant move detection (!!)** - Identifies piece sacrifices that work, following Chess.com criteria:
  - Must be a true sacrifice (give up more material than captured)
  - Piece not defended and no pawn can recapture
  - Position still good after the move
  - Wasn't already completely winning before
- **Greek Gift sacrifice detection** - Recognizes the classic Bxh7+/Bxh2+ bishop sacrifice pattern
- **Win probability calculation** - Uses standard logistic function (same as Chess.com/Lichess) to convert centipawn evaluation to win percentage

### Improved
- **Static Exchange Evaluation (SEE)** - Major enhancements:
  - Now check-aware: filters out attackers that can't recapture while dealing with check
  - Now pin-aware: filters out pinned pieces that can't legally capture
  - Fixed bug where SEE was called on post-capture board instead of original position
  - Added source square parameter for accurate attacker removal
- **"Only winning move" detection** - More accurate triggering based on evaluation swing thresholds
- **Move explanations** - Removed misleading "(loses exchange)" suffix from best moves

### Fixed
- **False "wins pawn" for king captures** - SEE no longer shows incorrect values when king captures a piece
- **Brilliant false positives** - Multiple safeguards prevent mislabeling normal captures as brilliant:
  - Capturing equal or higher value piece is not a sacrifice
  - Piece defended after capture is not a sacrifice
  - Pawn can recapture = not a sacrifice

---

## [2.4.1] - 2026-01-24

### Fixed
- **Misleading "equalizes" description** - Moves leaving you at a disadvantage (0.5-1.5 pawns behind) now correctly show "under slight pressure" instead of "equalizes"
- **Incorrect keyboard shortcuts in documentation** - Help popup and website now show correct hotkeys: Alt+X (analyze) and Alt+K (auto-monitor); removed non-existent Alt+A, Alt+S, and Escape shortcuts

### Improved
- **Responsive MainForm** - Window can now be freely resized; console area expands/shrinks with window, buttons stay anchored to their corners; added minimum size (350x300) to prevent layout issues
- **Cleaner console output** - Removed colored background highlights from move line headers; headers now use bold foreground text only for a cleaner look
- **Dark mode readability** - Best lines now use lighter, more readable colors in dark mode (PaleGreen, Khaki, LightCoral) instead of darker variants that were hard to see

---

## [2.4.0] - 2026-01-23

### Fixed
- **Feature toggles now actually work** - Tactical Analysis, Positional Analysis, and Opening Principles toggles were being saved but never read to filter output
- **Zugzwang explanation on winning moves** - Fixed bug where winning moves were incorrectly marked with "?" and "zugzwang position (any move worsens position)" explanation
- Zugzwang is now properly treated as a position characteristic shown in endgame insights, not as a per-move explanation

### Changed
- **Tactical Analysis toggle** now properly controls pins, forks, skewers, sacrifices, and tempo attacks in move explanations
- **Positional Analysis toggle** now properly controls pawn structure, outposts, mobility, king safety, and development advice
- **Opening Principles toggle** now properly controls opening move descriptions
- **Endgame Analysis toggle** now consolidates all endgame insights (opposition, rule of square, king activity, drawing patterns, zugzwang)

### Removed
- **Fake Tablebase feature** - Removed misleading "Tablebase Info" toggle that was not using real tablebases (just duplicated existing endgame analysis)
- Cleaned up ~160 lines of redundant tablebase simulation code from AdvancedAnalysis.cs

### Added
- **Advanced endgame heuristics** inspired by Stockfish/Ethereal:
  - Rule of the Square (unstoppable pawn detection)
  - King centralization scoring with lookup tables
  - Opposition detection (direct and distant)
  - Wrong color bishop + rook pawn draw detection
  - Insufficient material detection (FIDE rules)
  - Mop-up evaluation (push enemy king to corner)
  - Passed pawn advancement bonuses
  - King tropism to passed pawns
  - Fortress detection

---

## [2.3.0] - 2026-01-22

### Performance
- **3-5x faster analysis** through comprehensive performance optimizations
- **60-80% fewer memory allocations** via object pooling
- **64x faster hash updates** with incremental Zobrist hashing (O(1) vs O(64))
- **Eliminated 17+ board allocations per analysis** using BoardPool pattern
- **O(1) king position lookups** - Cached king positions eliminate O(n²) board scans
- **8x faster pin detection** - BoardCache provides O(n) sliding piece lookup vs O(64) board scan

### Technical Improvements
- **Incremental Zobrist Hashing** - Hash updates now O(1) instead of O(64) via XOR operations
- **Board Object Pooling** - ConcurrentBag-based pool eliminates temporary board allocations
- **Consolidated Direction Constants** - Shared static arrays for piece movement directions
- **King Position Caching** - `GetKingPosition()` method with lazy initialization
- **Pin Detection with BoardCache** - `GetSlidingPieces()` method for fast Bishop/Rook/Queen lookups
- **Fixed Zobrist Hash Bug** - ChessBoard indexer now properly invalidates cached hash

### Implementation Details
- Added BoardPool.cs with thread-safe pooling (max 50 boards)
- Migrated 17+ locations across ThreatDetection, DefenseDetection, MovesExplanation, MoveEvaluation, ChessUtilities
- ChessBoard.SetPiece() and indexer now use XOR-based incremental hashing
- All temporary board creation now uses `using var pooled = BoardPool.Rent(board)` pattern
- Added `BishopDirections`, `RookDirections`, `QueenDirections`, `KnightOffsets` to ChessUtilities
- Replaced 10+ O(n²) king-finding loops with O(1) `GetKingPosition()` calls
- Added `GetSlidingPieces()` to BoardCache for pin detection optimization
- `DetectPins` and `DetectPinsAgainstUs` now use BoardCache when available

### Impact
- Analysis time: ~200ms → ~50ms (4x faster)
- Board copies: 17-19 → 0-2 (pooled)
- Hash computation: O(64) → O(1) per update
- King lookups: O(64) → O(1)
- Pin detection: O(64) → O(~8) per call
- Memory pressure significantly reduced during deep analysis

---

## [2.2.4] - 2026-01-22

### Fixed
- **CRITICAL: UCI evaluation perspective bug** - Evaluations are from side-to-move perspective, not White's perspective
- **Wrong move recommendations for Black** - Best moves were incorrectly sorted (worst shown as best)
- **Inverted evaluation signs** - Black winning positions showed positive evals instead of negative
- **bestMove not updated after Multi-PV sorting** - Displayed move didn't match the sorted best evaluation
- **WDL mismatch** - Win/Draw/Loss was calculated for wrong move after sorting
- **Aggressiveness filter ignoring sorting** - Filter compared against unsorted engine output
- **Eval tolerance calculation** - Used signed difference instead of absolute difference

### Technical Details
- UCI protocol returns evaluations from the **side-to-move's perspective** (+ = good for current player)
- Chess standard displays evaluations from **White's perspective** (+ = good for White, - = good for Black)
- Fix: Negate centipawn and mate scores when Black is to move, converting to White's perspective
- Fix: Update bestMove from sorted pvs[0] after Multi-PV sorting
- Fix: Recalculate WDL from sorted best evaluation
- Fix: Use Math.Abs() for eval tolerance comparison

### Example (Before vs After)
**Position: Black to move, Qe3+ is the winning move**

Before fix:
- Engine returns: g5e3 (+282), e4d5 (-114), c8a8 (-275)
- Displayed: "Best line: Rca8" with -2.75 ❌ (WRONG!)

After fix:
- Engine returns: g5e3 (+282), e4d5 (-114), c8a8 (-275)
- After negation: g5e3 (-2.82), e4d5 (+1.14), c8a8 (+2.75)
- Displayed: "Best line: Qe3" with -2.82 ✓ (CORRECT!)

---

## [2.2.3] - 2026-01-21

### Fixed
- **CRITICAL: Blunder detection false positives** - Fixed culture parsing mismatch causing massive false positive eval swings (e.g., "124 pawns" blunder on normal moves)
- Evaluation parsing in MovesExplanation, ChessEngineService, and MoveSharpnessAnalyzer now all use InvariantCulture
- Root cause: v2.2.2 changed formatting to InvariantCulture but parsing still used system culture

### Technical Details
- Before: Evaluations formatted as "+1.87" (period) but parsed expecting "+1,87" (comma) → parse failure → null/0 → false blunder
- After: All parsing uses InvariantCulture to match formatting
- This completed the InvariantCulture migration started in v2.2.2

---

## [2.2.2] - 2026-01-21

### Fixed
- **CRITICAL: Multi-PV evaluation display from Black's perspective** - UCI evaluations are always from White's perspective; now properly negated when Black to move
- **CRITICAL: Multi-PV line sorting** - Lines now correctly sorted by evaluation (best to worst) regardless of engine update order
- **Locale-dependent number formatting bug** - Fixed evaluation parsing on systems with comma decimal separator (European locales)

### Technical Details
- Before: Playing Black showed -0.60 as "best" and -0.38 as "second best" (backwards!)
- After: Correctly shows +0.60 > +0.43 > +0.41 from current player's perspective
- InvariantCulture now used for all evaluation formatting/parsing to ensure consistent behavior across locales
- Previous releases deleted as they contained this critical bug affecting move recommendation accuracy

---

## [2.2.1] - 2026-01-21

### Added
- **Minimum Analysis Time setting** - Configure how long the engine thinks (0-5000ms, default 500ms)
  - When set > 0: Uses time-based search for deeper analysis on complex positions
  - When set to 0: Uses depth-based search for fast, consistent analysis
  - Added numeric control to Settings form

### Fixed
- UCI protocol usage - Now correctly uses either `go movetime X` OR `go depth X`, not both (they have OR logic)
- Engine timeout handling improved to accommodate longer analysis times

---

## [2.2.0] - 2026-01-19

### Added
- **Lc0-Inspired Features**
  - **WDL Display (Win/Draw/Loss)** - Shows win/draw/loss probabilities from engine analysis
  - **Opening Book** - 565+ opening positions with ECO codes and opening names (BETA)
  - **Move Quality Indicators** - Brilliant, Best, Good, Inaccuracy, Mistake, Blunder labels
  - **Functional Aggressiveness Slider** - Actually affects move selection (0=solid, 100=aggressive)

- **MoveSharpnessAnalyzer Service**
  - Calculates "sharpness" score (0-100) for candidate moves
  - Factors: captures, sacrifices, pawn breaks, checks, promotions, piece activity
  - Used by EngineAnalysisStrategy to filter moves based on user's style preference

- **Config Hot-Reload**
  - Settings changes now update all services immediately
  - No more stale config references after settings dialog

### Changed
- EngineAnalysisStrategy now requests 3+ PVs when aggressiveness != 50
- Aggressiveness 0-30: prefers solid/safe moves
- Aggressiveness 70-100: prefers sharp/aggressive moves
- Allows 0.2-0.4 pawn eval loss for style preference

### Fixed
- Config changes (like Aggressiveness slider) now take effect immediately without restart
- AppConfig.Reload() updates instance in-place so all services see new values

---

## [2.1.0] - 2026-01-17

### Added
- **Defense Detection** - Detect defensive moves with shield icon
  - Protecting attacked pieces (newly defended)
  - Blocking attacks on valuable pieces
  - Escaping threats (moving attacked pieces to safety)
  - King safety improvements
  - Displayed alongside threats on move explanations

- **Threat Detection Improvements**
  - Before/after comparison: Only shows NEW threats created by a move
  - Fixes false positives like "attacks queen" when piece was already attacking
  - Pin detection: Only reports when material would actually be won
  - X-ray attack detection: Only reports when we'd capture the piece behind

- **Auto-Monitoring with Turn Detection (BETA)** - Automatic opponent move detection
  - Continuously monitors chess board for position changes
  - Automatically triggers analysis when opponent moves
  - FEN-based move detection with 200ms debounce
  - Turn tracking using piece color analysis (white vs black)
  - Capture move detection (both colors changed)
  - Alt+K hotkey to toggle auto-monitoring on/off
  - Settings checkbox to enable/disable
  - Auto-monitor disabled by default on startup
  - Board detection cache optimization (60s TTL)
  - Size filtering to reject oversized boards (>1000px)
  - Re-enabled BlunderTracker integration

### Known Limitations
- **BETA Status**: Functional but has edge cases
  - Occasional engine crashes on rapid position changes (unrelated to turn detection)
  - May miss opponent moves if they respond extremely quickly (within debounce window)
  - Piece recognition accuracy affects reliability in complex positions

### Fixed
- SEE values now respect ShowSEEValues setting (no longer shown when disabled)
- Pin detection no longer reports pins when the piece behind is defended
- X-ray attacks no longer trigger for defended pieces behind

### Changed
- BoardDetectionService: Extended cache validity from 3s to 60s
- BoardDetectionService: Added cache confirmation mechanism (ConfirmCache)
- BoardDetectionService: Added size validation to reject oversized boards
- PieceRecognitionService: Removed verbose debug logging (PERF messages, piece confidence)
- ConsoleOutputFormatter: Integrated defense display with shield icon in blue

---

## [2.0.0] - 2026-01-11

### Major Refactoring
- **Phase 4: Service Extraction**
  - Created `ThemeService` (104 lines) - Centralized theme management
  - Enhanced `PieceRecognitionService` - Added `ExtractBoardFromMat()` method
  - Enhanced `ConsoleOutputFormatter` - Added `DisplayAnalysisResults()` method
  - MainForm: 709 → 550 lines (22.4% reduction)

- **Phase 5: Engine Path Resolution**
  - Created `EnginePathResolver` (100 lines) - Engine discovery and path resolution
  - Simplified `InitializeEngineAsync()` from 61 to 28 lines (53% reduction)
  - MainForm: 450 → 420 lines (6.7% reduction)
  - **Overall: 1,577 → 420 lines (73.4% total reduction)**

### Added
- **Color-Coded Move Quality** - 6 levels with thematic colors
  - Dark Green (!!) - Brilliant/Excellent move
  - Green (!) - Good, solid move
  - Blue - Neutral, acceptable move
  - Orange (?!) - Questionable/Dubious move
  - Orange Red (?) - Mistake
  - Firebrick Red (??) - Blunder

- **Win Percentage Display**
  - Side-aware win probability (shows "White: 82%" or "Black: 18%")
  - Stockfish-based logistic evaluation model
  - Material-dependent scaling for accuracy
  - Color-coded display (green for winning, red for losing)

- **Complexity Levels** - 4 levels of explanation detail
  - Beginner - Simple, clear language
  - Intermediate - Moderate detail (default)
  - Advanced - Full technical details
  - Master - Maximum detail with annotations

- **Feature Toggles** - 11 customization options
  - Show Best/Second/Third Line (multi-PV control)
  - Tactical Analysis
  - Positional Analysis
  - Endgame Analysis
  - Opening Principles
  - Win Percentage
  - Tablebase Info (endgame-specific analysis)
  - Color-Coded Moves
  - SEE Values

- **Dark Mode Theme**
  - Fully integrated dark mode
  - Applies to all windows and controls
  - Persists preference to config
  - Clean color schemes for both themes

- **Global Keyboard Shortcuts**
  - Alt+X - Analyze position (works when minimized)
  - Alt+K - Toggle auto-monitoring on/off

- **Tablebase-Aware Analysis**
  - Endgame-specific analysis for positions with 7 or fewer pieces
  - Pattern-based endgame recognition
  - DTZ (Distance to Zeroing) awareness

### Changed
- **Architecture Overhaul**
  - Service-oriented design with clear separation of concerns
  - 73.4% reduction in MainForm complexity
  - Better testability and maintainability
  - Cleaner dependency injection

### Fixed
- Removed unused `UpdateUIWithMoveResults()` method
- Removed unused `ConvertPvToSan()` method from MainForm
- Fixed engine path discovery logic
- Improved theme application consistency

---

## [1.6.0] - 2026-01-10

### Added
- **ChessUtilities.cs** - Consolidated shared utility functions
  - `GetPieceValue()`, `GetPieceName()` - Piece operations
  - `CanAttackSquare()`, `IsSquareDefended()` - Attack detection
  - `IsDiagonalClear()`, `IsLineClear()`, `IsPathClear()` - Path validation
  - `IsPiecePinned()`, `CountAttackers()` - Advanced helpers

- **BoardCache.cs** - Performance optimization layer
  - Caches piece locations by color (O(1) lookups)
  - Pre-builds attack maps for instant queries
  - Provides `GetPieces()`, `GetPiecesByType()`, `IsSquareAttacked()`
  - **4-10x faster tactical analysis**

- **ExplanationFormatter.cs** - User experience enhancements
  - Complexity levels: Beginner, Intermediate, Advanced, Master
  - Feature toggles for all analysis types
  - Color-coded move quality (Excellent, Good, Neutral, Questionable, Bad, Blunder)
  - Win percentage display with color coding

- **UIHelpers.cs** - User interface utilities
  - Quick info panels for analysis summary
  - Tooltip helpers for better UX
  - Visual feedback (flashing controls, progress indicators)

### Changed
- **MovesExplanation.cs**
  - Fixed skewer detection (now validates MORE valuable piece in front)
  - Fixed X-ray attack detection (validates first piece under attack)
  - Fixed exchange sacrifice false positives (uses SEE validation)
  - Removed 120+ lines of duplicate helper methods

- **MoveEvaluation.cs**
  - Enhanced `DetectWinningCapture()` with trade vs win detection
  - Uses SEE + defender analysis to distinguish trades from material wins
  - Reports "trades knight" instead of "wins knight" for equal exchanges
  - Removed 90+ lines of duplicate helper methods

- **PositionalEvaluation.cs**
  - Fixed outpost detection (now enforces mandatory pawn support)
  - Removed 110+ lines of duplicate helper methods

- **StockfishFeatures.cs** - CRITICAL PERFORMANCE FIX
  - `BuildThreatArray()` optimized from O(n^3) to O(n^2)
  - Uses BoardCache instead of triple-nested loops
  - **~100x faster in typical positions** (262,144 to ~2,000 iterations)
  - Removed 110+ lines of duplicate helper methods

### Performance
- Eliminated **410+ lines of duplicate code** across 4 files
- Reduced complexity from O(n^3) to O(n^2) in critical algorithms
- Expected overall performance: **4-10x faster** for tactical analysis
- Memory usage increased by ~2KB per position (negligible trade-off)

### Fixed
- Skewer detection now correctly identifies MORE valuable piece in front
- X-ray attacks no longer trigger for generic piece alignments
- Exchange sacrifices properly validated with SEE (no false positives on recaptures)
- "Wins knight" vs "trades knight" correctly distinguished using defender analysis
- Build succeeds with **0 warnings, 0 errors**

### Removed
- Duplicate implementations of `CanAttackSquare()` (4 files)
- Duplicate implementations of `IsSquareDefended()` (4 files)
- Duplicate implementations of `GetPieceValue()` (5+ files)
- Duplicate implementations of `GetPieceName()` (4+ files)
- Duplicate implementations of `IsPathClear()` variants (4 files)

---

## [1.0.0] - 2026-01-08

### Added
- Initial release
- UCI engine integration
- Computer vision board detection (OpenCV/EmguCV)
- Multi-PV analysis (up to 3 lines)
- Basic move explanations
- Dark/Light theme support
- Hotkey support (Alt+X for analysis)
- Support for Chess.com, Lichess, and custom templates
