using ChessDroid.Models;

namespace ChessDroid.Tests;

/// <summary>
/// A finished engine game said "after 130 moves" when its move list ended at move 65:
/// the count is of plies (one per engine move), and a move is a White-Black pair.
/// </summary>
public class MatchResultStringTests
{
    [Theory]
    [InlineData(130, "0-1 (checkmate) after 65 moves")]
    [InlineData(129, "0-1 (checkmate) after 65 moves")] // a game ending on White's 65th move
    [InlineData(1, "0-1 (checkmate) after 1 move")]
    public void TheMoveCountIsInFullMoves(int plies, string expected)
    {
        var result = new EngineMatchResult
        {
            Outcome = MatchOutcome.BlackWins,
            Termination = MatchTermination.Checkmate,
            TotalMoves = plies,
        };
        Assert.Equal(expected, result.GetResultString());
    }
}
