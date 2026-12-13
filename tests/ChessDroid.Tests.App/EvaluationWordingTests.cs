using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// The evaluation in words. The "Position:" header and the move explanations used two different
/// ladders: at -1.72 the header said "clear advantage" and the move "decisive advantage"; at +1.58
/// a move read "balanced position (sharp tactical position)" under a "clear advantage" header.
/// "Sharp" came from the evaluation alone and said nothing about tactics.
/// </summary>
public class EvaluationWordingTests
{
    [Theory]
    [InlineData(0.00, "equal position")]
    [InlineData(0.29, "equal position")]
    [InlineData(0.30, "slight edge")]
    [InlineData(0.70, "clear advantage")]
    [InlineData(1.49, "clear advantage")]
    [InlineData(1.50, "winning position")]
    [InlineData(-0.45, "slight disadvantage")]
    [InlineData(-1.00, "clear disadvantage")]
    [InlineData(-3.00, "losing position")]
    public void TheLadderUsesTheUsualSteps(double pawns, string words)
        => Assert.Equal(words, WDLUtilities.Describe(pawns));

    // The move's own words match the header's for the same evaluation, from the mover's side.
    [Theory]
    [InlineData("+1.58", true)]
    [InlineData("-1.72", false)]
    [InlineData("+0.45", false)]
    [InlineData("-0.10", true)]
    public void TheMoveTextAndTheHeaderAgree(string eval, bool whiteMoved)
    {
        double pawns = MovesExplanation.ParseEvaluation(eval)!.Value;
        Assert.Equal(WDLUtilities.Describe(whiteMoved ? pawns : -pawns),
            MovesExplanation.DescribeEvaluation(new ChessBoard(), eval, whiteMoved));
    }

    // Rh8+ Kd7 Rxc8 Kxc8 at +1.58 (found in live testing).
    [Fact]
    public void NoSharpTacticalPosition()
    {
        string exp = MovesExplanation.GenerateMoveExplanation("h5h8", "2r1k3/p1p2p2/1p3P2/2prP1PR/7p/1P6/P5P1/6K1 w - - 1 33",
            new List<string> { "h5h8 e8d7 h8c8 d7c8 e5e6 d5d8 g5g6 f7e6" }, "+1.58");
        Assert.DoesNotContain("sharp", exp);
        Assert.DoesNotContain("balanced", exp);
    }
}
