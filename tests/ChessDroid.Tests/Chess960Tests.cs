using ChessDroid.Models;
using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests
{
    public class Chess960Tests
    {
        [Theory]
        [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", false)]
        [InlineData("r3k2r/8/8/8/8/8/8/R3K2R w Kq - 0 1", false)]
        [InlineData("8/8/4k3/8/8/3K4/4R3/8 w - - 0 1", false)]
        [InlineData("bbqnnrkr/pppppppp/8/8/8/8/PPPPPPPP/BBQNNRKR w HFhf - 0 1", true)]   // Shredder letters
        [InlineData("bbqnnrkr/pppppppp/8/8/8/8/PPPPPPPP/BBQNNRKR w KQkq - 0 1", true)]   // X-FEN, king on g-file
        [InlineData("rnbkqbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBKQBNR w KQkq - 0 1", true)]   // X-FEN, king on d-file
        [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w HAha - 0 1", true)]   // SP-518 in Shredder form
        public void RecognisesChess960Fens(string fen, bool expected)
            => Assert.Equal(expected, Chess960Service.IsChess960Position(fen));

        [Fact]
        public void XFenCastlingLettersNameTheOutermostRook()
        {
            // King c1, rooks b1 and g1, written KQkq (Lichess style).
            var s = new GameSession { Chess960Mode = true };
            s.LoadFen("1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1RK3R1 w KQkq - 0 1");
            Assert.Equal(6, s.WhiteKingsideRookFile);
            Assert.Equal(1, s.WhiteQueensideRookFile);
            Assert.Equal(6, s.BlackKingsideRookFile);
            Assert.Equal(1, s.BlackQueensideRookFile);
            Assert.Contains("c1g1", s.GetAllLegalMovesUci());
        }

        [Fact]
        public void StandardGameKeepsAhRookFilesForKQ()
        {
            var s = new GameSession();
            s.LoadFen("1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1RK3R1 w KQkq - 0 1");
            Assert.Equal(7, s.WhiteKingsideRookFile); // unchanged outside Chess960 mode
        }

        [Theory]
        [InlineData("O-O", "rnbkqbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBK3R w HAha - 0 1", "d1h1")]
        [InlineData("O-O-O", "r3kbnr/pppppppp/8/8/8/8/PPPPPPPP/R3KBNR b KQkq - 0 1", "e8a8")]
        [InlineData("O-O", "1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1RK3R1 w KQkq - 0 1", "c1g1")]
        [InlineData("O-O-O+", "1rk3r1/pppppppp/8/8/8/8/PPPPPPPP/1RK3R1 w BGbg - 0 1", "c1b1")]
        public void Chess960CastlingSanBecomesKingTakesRook(string san, string fen, string expected)
            => Assert.Equal(expected, ChessNotationService.ConvertSanToUci(san, fen, chess960: true));

        [Fact]
        public void StandardCastlingSanIsUnchanged()
            => Assert.Equal("e1g1", ChessNotationService.ConvertSanToUci("O-O", "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1"));

        // A whole engine-vs-engine Chess960 game (SP from "rnbkqbnr", king d1, rooks a1/h1)
        // in which both sides castle kingside onto an empty square (d1h1 / d8h8: king to the
        // g-file, rook to the f-file). Written as SAN, as a PGN would store it, and read back
        // the way PGN import reads a [Variant "Chess960"] game.
        private const string Game960Start = "rnbkqbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBKQBNR w HAha - 0 1";
        private const string Game960Moves = "d2d4 b7b6 g1f3 c8b7 e2e4 e7e6 c1d2 b8c6 c2c4 e6e5 d4d5 c6d4 f3d4 e5d4 f1d3 c7c6 e1e2 f7f5 e4e5 c6d5 d1h1 d5c4 d3c4 e8g6 f2f3 g8h6 b1a3 f8a3 b2a3 h6f7 a1d1 d8h8 e2f2 d4d3 g1h1 h7h6 f2d4 b7c6 d1e1 a8b8 e5e6 d7e6 e1e6 b8d8 e6g6 d8d4 g6c6 g8h7 f3f4 f7d6 c4b3 d6e4 d2e3 d4d7 h1g1 d3d2 b3c2 d7e7 f1d1 h7h8 e3d2 e7d7 d2c1 d7d1 c2d1 f8d8 d1h5 e4c5 g1f1 c5d3 h5e2 d3c1 c6c1 d8d2 g2g3 d2a2 c1c3 g7g5 f1f2 g5g4 f2e3 h6h5 e3f2 a7a6 f2e1 a6a5 c3b3 a5a4 b3d3 b6b5 e1f2 b5b4 a3b4 a4a3 d3e3 h8h7 b4b5 h7g7 b5b6 a2b2 e3a3 b2b6 a3a2 g7f6 a2a3 b6b2 f2e3 f6e6 a3a6 e6d5 a6a5 d5e6 a5e5 e6f6 e5b5 b2a2 e2d3 a2h2 e3d4 h2h3 b5f5 f6e6 f5e5 e6f6 e5f5 f6e6 f5e5 e6f6 e5f5";

        // King on b1 with the rook on a1: castling queenside moves the king RIGHT (b1 -> c1).
        // The attacked-square walk stepped left from b1 and never reached c1, so move generation
        // spun forever, freezing a Chess960 tournament a few moves in. Same mirrored for Black.
        [Theory]
        [InlineData("rk2r3/pppppppp/8/8/8/8/PPPPPPPP/RK2R3 w AEae - 0 1", "b1a1", "2KR")]
        [InlineData("rk2r3/pppppppp/8/8/8/8/PPPPPPPP/RK2R3 b AEae - 0 1", "b8a8", "2kr")]
        public async Task CastlingWhereTheKingMovesAwayFromTheRookTerminates(string fen, string castle, string rankStart)
        {
            var work = Task.Run(() =>
            {
                var s = new GameSession { Chess960Mode = true };
                s.LoadFen(fen);
                var moves = s.GetAllLegalMovesUci();
                Assert.Contains(castle, moves);
                s.ExecuteMove(castle);
                return s.GetFen();
            });
            // Throws TimeoutException (failing the test) if move generation never finishes.
            string after = await work.WaitAsync(TimeSpan.FromSeconds(10));
            string rank = fen.Contains(" w ") ? after.Split(' ')[0].Split('/')[7] : after.Split(' ')[0].Split('/')[0];
            Assert.StartsWith(rankStart, rank);
        }

        // ...but not when the king's destination is attacked (c1, by the rook on c8).
        [Fact]
        public void CastlingAwayFromTheRookStillRespectsAttackedSquares()
        {
            var s = new GameSession { Chess960Mode = true };
            s.LoadFen("rkr5/pp1ppppp/8/8/8/8/PP1PPPPP/RK2R3 w AEa - 0 1");
            Assert.DoesNotContain("b1a1", s.GetAllLegalMovesUci());
        }

        // The 960 browser opens on the position being played: its number comes from the game's
        // starting FEN.
        [Fact]
        public void EveryStartPositionMapsBackToItsNumber()
        {
            for (int i = 0; i < 960; i++)
                Assert.Equal(i, Chess960Service.FindStartPosition(Chess960Service.GetStartFen(i)));
        }

        [Theory]
        [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 518)]   // standard start = SP 518
        [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w HAha - 0 1", 518)]   // castling style doesn't matter
        [InlineData("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1", null)] // after a move: no number
        [InlineData("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1", null)]
        public void FindStartPositionOnlyMatchesStartSetups(string fen, int? expected)
            => Assert.Equal(expected, Chess960Service.FindStartPosition(fen));

        [Fact]
        public void Chess960GameRoundTripsThroughSan()
        {
            var s = new GameSession { Chess960Mode = true };
            s.LoadFen(Game960Start);
            int castles = 0;
            foreach (string uci in Game960Moves.Split(' '))
            {
                string fen = s.GetFen();
                Assert.Contains(uci, s.GetAllLegalMovesUci());
                string san = ChessNotationService.ConvertUCIToSAN(uci, fen,
                    ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                if (san.StartsWith("O-O", StringComparison.Ordinal)) castles++;
                Assert.Equal(uci, ChessNotationService.ConvertSanToUci(san, fen, chess960: true));
                s.ExecuteMove(uci);
            }
            Assert.Equal(2, castles);
        }
    }
}
