using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests;

/// <summary>
/// ChessUtilities.IsSafeEscapeSquare: where an attacked piece can run to without losing material.
/// The trapped-piece and hanging-piece claims depend on it.
/// </summary>
public class SafeEscapeSquareTests
{
    // Mackenzie–Hosmer after 9.Qxd4: White queen d4, bishop c1; Black knight e4, bishop e7, White pawn e5.
    private const string AfterQxd4 = "r1bqk2r/1pppbppp/p7/4P3/B2Qn3/8/PPP2PPP/RNB2RK1 b kq - 0 9";

    private static (int r, int c) Sq(string s) => (8 - (s[1] - '0'), s[0] - 'a');

    private static bool Safe(string fen, string from, string to)
    {
        var board = ChessBoard.FromFEN(fen);
        var (fr, fc) = Sq(from);
        var (tr, tc) = Sq(to);
        char piece = board.GetPiece(fr, fc);
        return ChessUtilities.IsSafeEscapeSquare(board, fr, fc, tr, tc, piece, char.IsUpper(piece));
    }

    // Qxc5 Bxc5 would lose the queen for a knight.
    [Fact]
    public void DefendedSquare_AttackedOnlyByABiggerPiece_IsSafe()
        => Assert.True(Safe(AfterQxd4, "e4", "c5"));

    // g5 is hit by Bc1 but covered by Be7: at worst a bishop for a knight.
    [Fact]
    public void DefendedSquare_AttackedByAnEqualPiece_IsSafe()
        => Assert.True(Safe(AfterQxd4, "e4", "g5"));

    // f6 is covered by Be7, but the e5 pawn takes there.
    [Fact]
    public void DefendedSquare_AttackedByACheaperPiece_IsNotSafe()
        => Assert.False(Safe(AfterQxd4, "e4", "f6"));

    // d2 is hit by the queen, bishop and knight, and nothing of Black's covers it.
    [Fact]
    public void UndefendedAttackedSquare_IsNotSafe()
        => Assert.False(Safe(AfterQxd4, "e4", "d2"));

    [Fact]
    public void UnattackedSquare_IsSafe()
        => Assert.True(Safe("4k3/8/8/8/4n3/8/8/4K3 b - - 0 1", "e4", "c5"));

    // From e4 the knight itself "covers" c5; once it has moved there, only the c1 rook matters.
    [Fact]
    public void PieceDoesNotCoverItsOwnEscapeSquare()
        => Assert.False(Safe("4k3/8/8/8/4n3/8/8/2R1K3 b - - 0 1", "e4", "c5"));
}
