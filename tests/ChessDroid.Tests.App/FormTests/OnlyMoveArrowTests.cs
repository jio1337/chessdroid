using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// The "Only moves" engine-arrow setting: the best move's arrow only when it is the only good
/// one (the console's "only good move"), nothing otherwise.
/// </summary>
[Collection("Form")]
public sealed class OnlyMoveArrowTests
{
    // MacDonnell-Mackenzie (London 1862) before 24...Rh5: the only move that keeps the win
    // (-4.62, the next best +0.95).
    private const string OnlyRh5 = "5rk1/pp3qpp/2pB4/3b1r2/8/2P4Q/PP1NR1P1/R6K b - - 0 24";
    // A drawn pawn ending: plenty of moves, none of them the only one.
    private const string QuietEnding = "4k3/pp6/8/8/8/8/PP6/4K3 w - - 0 1";

    [EngineFact]
    public void TheArrowShowsOnlyForAnOnlyMove() => FormTestHost.Run(async d =>
    {
        d.Config.EngineArrowCount = ChessDroid.AppConfig.OnlyMoveArrows;
        await d.StartAnalysisEngineAsync(10);

        await d.AnalyseAfter(() => d.LoadFen(OnlyRh5));
        Assert.Equal("f5h5", Assert.Single(d.EngineArrows));

        await d.AnalyseAfter(() => d.LoadFen(QuietEnding));
        Assert.Empty(d.EngineArrows);
    });

    // The rule the console's "only good move" uses, from either side.
    [Theory]
    [InlineData("+9.10", "+0.20", "w", true)]    // the best wins, the next is level
    [InlineData("+0.35", "+0.25", "w", false)]   // two good moves
    [InlineData("+0.00", "-2.10", "w", true)]    // the only move that holds
    [InlineData("-9.10", "-0.20", "b", true)]    // the same for Black
    [InlineData("-0.35", "-0.25", "b", false)]
    [InlineData("+0.00", "+2.10", "b", true)]
    [InlineData("Mate in +2", "+0.50", "w", true)]
    public void OnlyMoveFromEitherSide(string best, string second, string side, bool only)
        => Assert.Equal(only, ConsoleOutputFormatter.IsOnlyMove(best, second, $"8/8/8/8/8/8/8/8 {side} - - 0 1"));
}
