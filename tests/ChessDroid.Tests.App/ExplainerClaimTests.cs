using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// Claims the move explainer made that the position didn't support, found by auditing
/// MovesExplanation against the explanation corpus (33,372 engine lines).
/// </summary>
public class ExplainerClaimTests
{
    private static string Explain(string fen, string uci, string eval = "+0.50", params string[] pv)
        => MovesExplanation.GenerateMoveExplanation(uci, fen,
            new List<string> { pv.Length > 0 ? string.Join(' ', pv) : uci }, eval);

    // ------------------------------------------------------------ pawn weaknesses

    [Fact]
    public void APawnThatWasAlreadyIsolatedIsNotCreatedIsolated()
    {
        // Bxc6: the d7 pawn had no c- or e-pawn neighbours before the capture either.
        string exp = Explain("4k3/3p4/2n5/1B6/8/8/8/4K3 w - - 0 1", "b5c6");
        Assert.DoesNotContain("isolated", exp);
    }

    [Fact]
    public void ACaptureThatLeavesANeighbourAloneCreatesAnIsolatedPawn()
    {
        // Rxc7 takes the d7 pawn's only neighbour.
        string exp = Explain("4k3/2pp4/8/8/8/8/8/2R1K3 w - - 0 1", "c1c7");
        Assert.Contains("creates isolated d-pawn for opponent", exp);
    }

    [Fact]
    public void PawnsThatWereAlreadyDoubledAreNotCreatedDoubled()
    {
        // Rxd6 next to c7/c6, doubled long before this move.
        string exp = Explain("4k3/2p5/2pn4/8/8/8/8/3RK3 w - - 0 1", "d1d6");
        Assert.DoesNotContain("doubled", exp);
    }

    [Fact]
    public void APawnRecaptureInTheLineDoublesThePawns()
    {
        // Bxc6 bxc6: the recapture leaves c7 and c6 on one file.
        string exp = Explain("4k3/1ppp4/2n5/1B6/8/8/8/4K3 w - - 0 1", "b5c6", "+0.50", "b5c6", "b7c6");
        Assert.Contains("creates doubled c-pawns for opponent", exp);
    }

    // ------------------------------------------------------------ en passant threat

    [Fact]
    public void AnEnPassantChanceIsGoneOnceAnotherMoveIsPlayed()
    {
        // exd6 e.p. was possible, but White plays Ke2: the right expires with that move.
        string fen = "4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1";
        var (_, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("e1e2", fen,
            new List<string> { "e1e2" }, "+0.50", "+0.50", includeThreats: true);
        Assert.DoesNotContain("en passant", threats);
    }
}
