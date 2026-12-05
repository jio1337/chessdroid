using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests
{
    /// <summary>
    /// Load FEN accepted any text: "not a fen" put a board of "not5/8/..." up, started the game
    /// from the text itself and switched Chess960 on. FenValidator says what is wrong instead.
    /// </summary>
    public class FenValidatorTests
    {
        [Theory]
        [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1")]
        [InlineData("rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2")]
        [InlineData("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w AEae - 0 1")]   // Shredder castling
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 w - -")]                                  // EPD: no counters
        [InlineData("8/8/8/4k3/8/8/4P3/4K3")]                                        // placement only
        [InlineData("  8/8/8/4k3/8/8/4P3/4K3 b - - 3 40  ")]
        public void PositionsThatLoadAreAccepted(string fen) => Assert.Null(FenValidator.Problem(fen));

        [Theory]
        [InlineData("", "it is empty")]
        [InlineData("not a fen", "the board needs 8 ranks separated by '/'")]
        [InlineData("8/8/8/4k3/8/8/4K3 w - - 0 1", "the board needs 8 ranks separated by '/'")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K4 w - - 0 1", "rank 1 has 9 squares, not 8")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K2 w - - 0 1", "rank 1 has 7 squares, not 8")]
        [InlineData("8/8/8/4k3/8/8/4X3/4K3 w - - 0 1", "rank 2 has 'X', which is not a piece")]
        [InlineData("8/8/8/8/8/8/4P3/4K3 w - - 0 1", "Black has no king")]
        [InlineData("8/8/8/4k3/8/8/4P3/3KK3 w - - 0 1", "White has 2 kings")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 x - - 0 1", "the side to move must be 'w' or 'b'")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 w KQz - 0 1", "castling 'KQz' is not 'KQkq', file letters or '-'")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 w - e5 0 1", "en passant 'e5' is not a third- or sixth-rank square or '-'")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 w - - x 1", "the move counters must be whole numbers")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 w - - 0 -1", "the move counters must be whole numbers")]
        [InlineData("8/8/8/4k3/8/8/4P3/4K3 w - - 0 1 extra", "it has 7 fields; a FEN has at most 6")]
        public void ProblemsAreNamed(string fen, string problem) => Assert.Equal(problem, FenValidator.Problem(fen));
    }
}
