using ChessDroid.Models;
using Xunit;

namespace ChessDroid.Tests
{
    public class GameSessionTests
    {
        private static GameSession Load(string fen, bool chess960)
        {
            var s = new GameSession { Chess960Mode = chess960 };
            s.LoadFen(fen);
            return s;
        }

        [Theory]
        // King c1, rooks b1/g1 (Chess960): the g1 rook moving drops the kingside right.
        [InlineData("1rk3r1/pppppppp/8/8/8/8/PPPPPPP1/1RK3R1 w GBgb - 0 1", "g1h1", "Bbg")]
        // The b1 rook moving drops the queenside right.
        [InlineData("1rk3r1/pppppppp/8/8/8/8/1PPPPPPP/1RK3R1 w GBgb - 0 1", "b1a1", "Gbg")]
        // King moving drops both.
        [InlineData("1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1RK3R1 w GBgb - 0 1", "c1d1", "bg")]
        public void Chess960RookOrKingMoveDropsTheRightCastlingRight(string fen, string move, string expected)
        {
            var s = Load(fen, chess960: true);
            s.ExecuteMove(move);
            Assert.Equal(expected, s.GetFen().Split(' ')[2]);
        }

        [Fact]
        public void Chess960RookCapturedOnItsStartSquareDropsTheRight()
        {
            // Black rook on g8 (Chess960 start file) captured by the white rook on g1's file.
            var s = Load("1rk3r1/pppppp1p/8/8/8/8/PPPPPP1P/1RK3R1 w GBgb - 0 1", chess960: true);
            s.ExecuteMove("g1g8");
            Assert.Equal("Bb", s.GetFen().Split(' ')[2]);
        }

        [Fact]
        public void Chess960CastlingMovesKingAndRookAndDropsBothRights()
        {
            var s = Load("1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1RK3R1 w GBgb - 0 1", chess960: true);
            var (isCapture, isCastle) = s.ExecuteMove("c1g1");
            Assert.False(isCapture);
            Assert.True(isCastle);
            Assert.Equal("1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1R3RK1 b bg - 1 1", s.GetFen());
        }

        [Fact]
        public void StandardGameRoundTripsCountersAndEnPassant()
        {
            var s = Load(GameSession.StartingFen, chess960: false);
            s.ExecuteMove("e2e4");
            Assert.Equal("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1", s.GetFen());
            s.ExecuteMove("g8f6");
            s.ExecuteMove("g1f3");
            Assert.Equal("rnbqkb1r/pppppppp/5n2/8/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 2 2", s.GetFen());
        }
    }
}
