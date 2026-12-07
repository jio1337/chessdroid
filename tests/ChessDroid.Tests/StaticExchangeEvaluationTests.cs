using ChessDroid.Models;
using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests;

/// <summary>
/// SEE's back-propagation had its two arguments swapped, so any capture the opponent could take
/// back came out as minus the captured piece's value, whatever happened next: a pawn taking a
/// guarded knight read -3 instead of +2, a knight-for-knight trade -3 instead of 0. Found through
/// a rook recapture explained as an "exchange sacrifice".
/// </summary>
public class StaticExchangeEvaluationTests
{
    [Theory]
    [InlineData("6k1/8/8/3n4/8/2N5/8/6K1 w - - 0 1", "c3d5", 3)]                          // undefended knight
    [InlineData("6k1/8/4p3/3n4/8/2N5/8/6K1 w - - 0 1", "c3d5", 0)]                        // knight for knight
    [InlineData("6k1/8/4p3/3n4/4P3/8/8/6K1 w - - 0 1", "e4d5", 2)]                        // pawn takes a guarded knight
    [InlineData("6k1/8/4p3/3n4/8/8/8/3R2K1 w - - 0 1", "d1d5", -2)]                       // rook for knight
    [InlineData("3r2k1/pp3ppp/2p5/3N4/8/8/PPP2PPP/3Q2K1 b - - 0 1", "d8d5", 3)]           // Qxd5 would lose the queen to ...cxd5
    [InlineData("3q2k1/pp1r1ppp/8/3N4/8/8/PPP2PPP/3R2K1 b - - 0 1", "d7d5", 3)]           // Rxd5 Qxd5 only trades rooks
    [InlineData("6k1/8/2p1p3/3n4/4P3/2N5/8/6K1 w - - 0 1", "e4d5", 2)]                    // exd5 exd5 Nxd5 cxd5: pawn for knight
    public void TheExchangeIsCountedToItsEnd(string fen, string uci, int expected)
    {
        var board = ChessBoard.FromFEN(fen);
        int sc = uci[0] - 'a', sr = 8 - (uci[1] - '0'), dc = uci[2] - 'a', dr = 8 - (uci[3] - '0');
        char piece = board.GetPiece(sr, sc);

        int see = MoveEvaluation.StaticExchangeEvaluation(board, dr, dc, piece, char.IsUpper(piece), sr, sc);

        Assert.Equal(expected, see);
    }
}
