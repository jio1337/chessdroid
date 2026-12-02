using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests
{
    /// <summary>
    /// PgnText.MainLineMoveCount (the Game Library's "Moves" column): counted from the move
    /// text without replaying it. Matched PgnReader's main line on a 208-game library.
    /// </summary>
    public class PgnMoveCountTests
    {
        [Fact]
        public void AGameEndingOnWhitesMoveCountsThatMove()
            => Assert.Equal(3, PgnText.MainLineMoveCount("[White \"A\"]\n[Black \"B\"]\n\n1. e4 e5 2. Nf3 Nc6 3. Bb5 1/2-1/2"));

        [Fact]
        public void AGameEndingOnBlacksMoveCountsThatMove()
            => Assert.Equal(2, PgnText.MainLineMoveCount("1. e4 e5 2. Nf3 Nc6 *"));

        [Fact]
        public void AGameFromAPositionCountsTheMovesPlayedFromThere()
        {
            Assert.Equal(2, PgnText.MainLineMoveCount("[FEN \"6k1/5ppp/8/8/8/8/5PPP/R5K1 b - - 0 30\"]\n\n30... h6 31. Ra8+ Kh7 *"));
            Assert.Equal(2, PgnText.MainLineMoveCount("[FEN \"6k1/5ppp/8/8/8/8/5PPP/R5K1 w - - 0 30\"]\n\n30. Ra8+ Kh7 31. h3 *"));
        }

        [Fact]
        public void VariationsCommentsAndNagsAreNotMoves()
            => Assert.Equal(3, PgnText.MainLineMoveCount(
                "1. e4 { best by test } e5 $1 2. Nf3 (2. f4 exf4 (2... d5) 3. Nf3) 2... Nc6 ; a line comment 2... Nf6\n3. Bb5 *"));

        [Fact]
        public void AGameWithoutMovesHasNoCount()
        {
            Assert.Null(PgnText.MainLineMoveCount("[White \"?\"]\n\n*"));
            Assert.Null(PgnText.MainLineMoveCount(""));
        }
    }
}
