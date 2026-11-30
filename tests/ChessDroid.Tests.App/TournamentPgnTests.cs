using ChessDroid.Controls;

namespace ChessDroid.Tests.App;

/// <summary>
/// Tournament PGNs used to number every game from "1." and leave out the start position, so
/// a game from a book opening (or, now, a Chess960 position) couldn't be replayed. The move
/// text now follows the start FEN's move number and side to move; the headers carry
/// [SetUp]/[FEN] (and [Variant "Chess960"]).
/// </summary>
public class TournamentPgnTests
{
    private static readonly string[] Moves = { "e4 { +0.3 }", "e5", "Nf3", "Nc6" };

    [Fact]
    public void StandardStartIsNumberedFromOne()
        => Assert.Equal("1. e4 { +0.3 } e5" + Environment.NewLine + "2. Nf3 Nc6",
            MatchBoardPanel.PgnMoveText(Moves, null));

    [Fact]
    public void BookPositionWithWhiteToMoveKeepsItsMoveNumber()
        => Assert.Equal("5. e4 { +0.3 } e5" + Environment.NewLine + "6. Nf3 Nc6",
            MatchBoardPanel.PgnMoveText(Moves, "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 5"));

    [Fact]
    public void BookPositionWithBlackToMoveStartsWithEllipsis()
        => Assert.Equal("3... e4 { +0.3 }" + Environment.NewLine + "4. e5 Nf3" + Environment.NewLine + "5. Nc6",
            MatchBoardPanel.PgnMoveText(Moves, "rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 1 3"));
}
