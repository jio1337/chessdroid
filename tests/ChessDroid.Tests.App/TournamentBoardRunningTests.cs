using ChessDroid.Controls;
using ChessDroid.Models;

namespace ChessDroid.Tests.App;

/// <summary>
/// A tournament is complete once the queue is empty and no board is running. A board used to
/// report its match service's flag, which is false while the next game's engines are still
/// loading, so a board finishing its last series during that gap declared the whole
/// tournament complete (disabling Stop) with games still being played, and completion then
/// fired again when the other board finished. A board now counts as running from StartSeries
/// until SeriesEnded.
/// </summary>
public class TournamentBoardRunningTests
{
    [Fact]
    public async Task BoardIsRunningFromSeriesStartUntilSeriesEnds()
    {
        using var panel = new MatchBoardPanel();
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool runningWhenEnded = true;
        panel.SeriesEnded += (_, _) => { runningWhenEnded = panel.IsRunning; ended.TrySetResult(true); };

        // Real Stockfish 18 from the repo: StartSeries returns while its engines are still
        // loading, which is the gap the old flag reported as "not running".
        string engines = Path.Combine(EngineMatchChess960Tests.RepoRoot(), "src", "ChessDroid.App", "Engines");
        panel.StartSeries("stockfish18.exe", "stockfish18.exe", "A", "B",
            new EngineMatchTimeControl { Type = TimeControlType.FixedDepth, Depth = 1 },
            engines, new AppConfig(), gamesTotal: 2, adjudicate: false, updateRatings: false);

        Assert.True(panel.IsRunning);

        panel.StopSeries();   // interrupted game ends the series

        Assert.True(await Task.WhenAny(ended.Task, Task.Delay(30000)) == ended.Task, "series never ended");
        Assert.False(runningWhenEnded);
        Assert.False(panel.IsRunning);
    }
}
