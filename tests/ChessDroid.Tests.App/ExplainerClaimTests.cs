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
