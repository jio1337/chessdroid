# Credits and licences

chessdroid is free, open-source software released under the MIT License (see `LICENSE`).
It is, and will stay, non-commercial.

It ships with chess engines, piece sets, data and sounds made by other people. Each keeps
its own licence. The full licence texts are in the `licenses/` folder. Thank you to everyone
below for making their work available.

## Chess engines

The engines are separate programs that chessdroid talks to over the UCI protocol. Each is
licensed under the GNU General Public License v3 (`licenses/GPL-3.0.txt`). The complete
source code of the exact version shipped is at the link given for each one.

| File | Engine | Authors | Source code |
|---|---|---|---|
| `Engines/stockfish19.exe` | Stockfish 19 | The Stockfish developers (see their AUTHORS file) | https://github.com/official-stockfish/Stockfish/tree/sf_19 |
| `Engines/stockfish8.exe` | Stockfish 8 | Tord Romstad, Marco Costalba, Joona Kiiski, Gary Linscott | https://github.com/official-stockfish/Stockfish/tree/sf_8 |
| `Engines/Berserk13.exe` | Berserk 13 | Jay Honnold | https://github.com/jhonnold/berserk/tree/13 |
| `Engines/Ethereal1440.exe` | Ethereal 14.40 | Andrew Grant, Alayan & Laldon | https://github.com/AndyGrant/Ethereal/tree/0e47e9b67f |

## Piece sets

All piece sets come from the Lichess project ([lichess-org/lila](https://github.com/lichess-org/lila)),
whose `COPYING.md` lists the author and licence of each one.

| Folder | Author | Licence |
|---|---|---|
| `Lichess` (cburnett) | Colin M.L. Burnett | GPLv2+ (`licenses/GPL-2.0.txt`) |
| `merida` | Armando Hernandez Marroquin | GPLv2+ (`licenses/GPL-2.0.txt`) |
| `mpchess` | Maxime Chupin | GPLv3+ (`licenses/GPL-3.0.txt`) |
| `letter` | usolando | AGPLv3+ (`licenses/AGPL-3.0.txt`) |
| `pixel` | therealqtpi | AGPLv3+ (`licenses/AGPL-3.0.txt`) |
| `chessnut` | Alexis Luengas | Apache 2.0 (`licenses/Apache-2.0.txt`) |
| `celtic` | Maurizio Monge | MIT (`licenses/MIT-chess-art.txt`) |
| `totoy` | Kosal Sen | CC BY 4.0 (`licenses/CC-BY-4.0.txt`) |
| `anarcandy` | caderek | CC BY-NC-SA 4.0 (`licenses/CC-BY-NC-SA-4.0.txt`) |
| `california` | Jerry S. | CC BY-NC-SA 4.0 |
| `cardinal` | sadsnake1 | CC BY-NC-SA 4.0 |
| `fresca` | sadsnake1 | CC BY-NC-SA 4.0 |
| `gioco` | sadsnake1 | CC BY-NC-SA 4.0 |
| `icpieces` | sadsnake1 | CC BY-NC-SA 4.0 |
| `maestro` | sadsnake1 | CC BY-NC-SA 4.0 |
| `staunty` | sadsnake1 | CC BY-NC-SA 4.0 |
| `tatiana` | sadsnake1 | CC BY-NC-SA 4.0 |
| `alpha` | Eric Bentzen | Free for personal, non-commercial use |
| `chess7` | Style-7 (Sizenko Alexander) | Freeware |
| `companion` | David L. Brown | Freeware |
| `leipzig` | Armando Hernandez Marroquin | Freeware |

The sets are included unmodified.

## Puzzles

`Puzzles/` holds part of the [Lichess puzzle database](https://database.lichess.org/#puzzles),
released under CC0 (`licenses/CC0-1.0.txt`).

## Drills

The drills in `Drills/` come from these Lichess studies. The text and annotations are the
work of their authors. Each chapter's `ChapterURL` and `Annotator` tags link back to its source.

| File | Study | Author |
|---|---|---|
| `01_tactics_pins.pgn` | [Tactics: Pin (and win!)](https://lichess.org/study/PzRdZth2) | [silurianblue](https://lichess.org/@/silurianblue) |
| `02_tactics_backrank.pgn` | [Tactics: Back-rank](https://lichess.org/study/GxOEyGDh) | [silurianblue](https://lichess.org/@/silurianblue) |
| `03_tactics_forks.pgn` | [Tactics: Double Attacks (Forks)](https://lichess.org/study/iuRuGw9B) | [silurianblue](https://lichess.org/@/silurianblue) |
| `04_tactics_discovered.pgn` | [Intermediate: Tactics: Discovered Attack/Check](https://lichess.org/study/OqvmgOXT) | [jomega](https://lichess.org/@/jomega) |
| `05_tactics_checkmates.pgn` | [37 Checkmate Patterns That All Chess Players Should Know](https://lichess.org/study/qqwWQNXO) | [Capta1n_Amer1ca](https://lichess.org/@/Capta1n_Amer1ca) |
| `06_endgames_beginner.pgn` | [Beginner Endgames You Must Know!](https://lichess.org/study/wukLYIXj) | [NoseKnowsAll](https://lichess.org/@/NoseKnowsAll) |
| `07_endgames_intermediate.pgn` | [Intermediate Endgames You Must Know!](https://lichess.org/study/UsqmCsgC) | [NoseKnowsAll](https://lichess.org/@/NoseKnowsAll) |
| `08_endgames_advanced.pgn` | [Advanced Endgames You Must Know!](https://lichess.org/study/UO2zqigQ) | [NoseKnowsAll](https://lichess.org/@/NoseKnowsAll) |
| `09_endgames_more.pgn` | [More Endgames You Must Know!](https://lichess.org/study/xtDSXkyi) | [NoseKnowsAll](https://lichess.org/@/NoseKnowsAll) |
| `10_endgames_rook_database.pgn` | [Endgames' Database](https://lichess.org/study/R3Qq55Ux) | [pietro2009](https://lichess.org/@/pietro2009) |

## Opening data

- `Books/codekiddy.bin`: a Polyglot opening book from the
  [CodeKiddy Polyglot book collection](https://sourceforge.net/projects/codekiddy-chess/files/Books/Polyglot%20books/),
  obtained through [ChrisWhittington/polyglot-books](https://github.com/ChrisWhittington/polyglot-books).
  It remains the work of its authors and is included as distributed.
- `Books/ecoA.json` … `ecoE.json`: opening names from [eco.json](https://github.com/hayatbiralem/eco.json)
  by Ömür Yanıkoğlu, MIT (`licenses/MIT-eco.json.txt`). Its main source is
  [lichess-org/chess-openings](https://github.com/lichess-org/chess-openings), CC0.

## Sounds

The sounds in `Audio/` are built from [Kenney](https://kenney.nl)'s Impact Sounds and
Interface Sounds packs, by Kenney Vleugels, released under CC0 (`licenses/Kenney-CC0.txt`).

## Libraries

| Library | Version | Licence |
|---|---|---|
| [Svg](https://github.com/svg-net/SVG) (svg-net contributors) | 3.4.7 | Ms-PL (`licenses/MS-PL-Svg.txt`) |
| [ExCSS](https://github.com/TylerBrinks/ExCSS) (Tyler Brinks) | 4.2.3 | MIT (`licenses/MIT-ExCSS.txt`) |

chessdroid runs on the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (MIT),
which is not included and is installed separately.

## Ideas and formulas

- [Lichess](https://lichess.org/): the win-probability formula behind the accuracy score.
- [Stockfish](https://stockfishchess.org/), [Ethereal](https://github.com/AndyGrant/Ethereal) and
  [Leela Chess Zero](https://lczero.org/): inspiration for the evaluation explanations and the WDL display.
- [Chess.com](https://www.chess.com/): inspiration for the move classification symbols.

chessdroid is an independent project, not affiliated with or endorsed by Lichess, Chess.com
or any of the projects above. All trademarks belong to their owners.
