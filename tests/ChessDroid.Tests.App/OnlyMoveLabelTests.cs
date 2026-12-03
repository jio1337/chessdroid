using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// The "⚡ only … move" label on the best line: "only winning move" when the side to move is
/// already clearly winning (+1.50 or more), "only good move" for a smaller edge, "only saving
/// move" when it keeps a worse position together. A line with no explanation (only 🛡/⚔ notes)
/// used to say "only winning move" whatever the edge, and one with nothing else to say showed
/// no label at all.
/// </summary>
public class OnlyMoveLabelTests
{
    private const string WhiteToMove = "6k1/5ppp/8/8/8/8/5PPP/6K1 w - - 0 1";
    private const string BlackToMove = "6k1/5ppp/8/8/8/8/5PPP/6K1 b - - 0 1";

    private static string Render(string eval, string fen, string explanation, bool saving = false,
        string defenses = "blocks attack on knight")
    {
        using var box = new RichTextBox();
        var formatter = new ConsoleOutputFormatter(box, new AppConfig { ShowMoveQuality = true }, MovesExplanation.GenerateMoveExplanation);
        formatter.DisplayMoveLine("Best line", "Kf1", eval, fen, explanation, "", defenses,
            Color.White, Color.Gray, isOnlyWinningMove: true, isSavingMove: saving);
        return box.Text;
    }

    [Theory]
    [InlineData("+0.80", WhiteToMove, "⚡ only good move")]
    [InlineData("+2.10", WhiteToMove, "⚡ only winning move")]
    [InlineData("-0.80", BlackToMove, "⚡ only good move")]
    [InlineData("-3.31", BlackToMove, "⚡ only winning move")]
    public void TheLabelFollowsTheEdgeWithOrWithoutAnExplanation(string eval, string fen, string expected)
    {
        foreach (var explanation in new[] { "improves king", "" })
        {
            string text = Render(eval, fen, explanation);
            Assert.True(text.Contains(expected, StringComparison.Ordinal), $"[{explanation}] {text}");
            string other = expected.Contains("good", StringComparison.Ordinal) ? "only winning move" : "only good move";
            Assert.False(text.Contains(other, StringComparison.Ordinal), $"[{explanation}] {text}");
        }
    }

    [Fact]
    public void ASavingMoveSaysSoWithOrWithoutAnExplanation()
    {
        foreach (var explanation in new[] { "improves king", "" })
            Assert.Contains("⚡ only saving move", Render("+0.10", WhiteToMove, explanation, saving: true));
    }

    [Theory]
    [InlineData("+0.80", WhiteToMove, false, "  → ⚡ only good move")]
    [InlineData("-3.31", BlackToMove, false, "  → ⚡ only winning move")]
    [InlineData("+0.10", WhiteToMove, true, "  → ⚡ only saving move")]
    public void ALineWithNothingElseToSayStillShowsTheLabel(string eval, string fen, bool saving, string expected)
    {
        string text = Render(eval, fen, "", saving, defenses: "");
        Assert.Contains(expected, text);
        Assert.DoesNotContain(" | ", text);
    }

    [Fact]
    public void AnOrdinaryLineWithNothingToSayStaysAMoveOnly()
    {
        using var box = new RichTextBox();
        var formatter = new ConsoleOutputFormatter(box, new AppConfig { ShowMoveQuality = true }, MovesExplanation.GenerateMoveExplanation);
        formatter.DisplayMoveLine("Best line", "Kf1", "+0.80", WhiteToMove, "", "", "", Color.White, Color.Gray);
        Assert.Equal("+0.80 Kf1", box.Text.Trim());
    }
}
