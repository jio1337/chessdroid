using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// A rook taking back a minor piece was called an "exchange sacrifice (rook for minor piece)"
/// even when nothing was given up: White's Nxd5 has just taken Black's knight, Black recaptures
/// Rxd5, and White's Qxd5 would only lose the queen to ...cxd5. The detector ran its exchange
/// count on the board after the move, where the "captured piece" on d5 is Black's own rook.
/// </summary>
public class ExchangeSacrificeTests
{
    private static string Explain(string fen, string move, string eval) =>
        MovesExplanation.GenerateMoveExplanation(move, fen, new List<string> { move }, eval);

    [Theory]
    // ...Rxd5: White's queen could take the rook, but ...cxd5 wins the queen.
    [InlineData("3r2k1/pp3ppp/2p5/3N4/8/8/PPP2PPP/3Q2K1 b - - 0 1", "d8d5")]
    // ...Rxd5: White's Rxd5 would only trade rooks, Black's queen on d8 takes back.
    [InlineData("3q2k1/pp1r1ppp/8/3N4/8/8/PPP2PPP/3R2K1 b - - 0 1", "d7d5")]
    public void ARecaptureThatGivesNothingUpIsNotAnExchangeSacrifice(string fen, string move)
    {
        string text = Explain(fen, move, "-0.10");
        Assert.DoesNotContain("exchange sacrifice", text);
    }

    [Theory]
    // ...Rxd5 Rxd5: the rook for the knight, and the engine says Black is fine.
    [InlineData("3r2k1/ppp2ppp/8/3N4/8/8/PPP2PPP/3R2K1 b - - 0 1", "d8d5", "-0.10")]
    // 27...Rxe4 fxe4 (Nxe4 to follow): the exchange for a pawn, SEE -1 (a real game; it used to be
    // excused by a "-1 tolerance" that only made sense while SEE was broken).
    [InlineData("1b1rrkn1/pp3pp1/2p2n1R/5P2/3PN3/3BBP2/PP5P/6RK b - - 0 27", "e8e4", "-3.55")]
    public void ARookGivenForAMinorPieceIsStillAnExchangeSacrifice(string fen, string move, string eval)
    {
        string text = Explain(fen, move, eval);
        Assert.Contains("exchange sacrifice (rook for minor piece)", text);
    }
}
