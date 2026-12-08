using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Engine matches in the real main window, Stockfish 18 against Stockfish 8 at a fixed
/// depth (deterministic, so the games are the same every run). Skipped where the engines
/// are absent (CI). Written before the match code was moved out of the form.
/// </summary>
[Collection("Form")]
public class EngineMatchFormTests
{
    private const string Sf18 = "stockfish18.exe", Sf8 = "stockfish8.exe";

    private static FormDriver OpenPanel(FormDriver d)
    {
        d.Config.ShowAnimations = false;
        d.Click("Match");
        return d;
    }

    // Closing the window during a match disposes the match controller, which cancels the
    // game; the game's end then came back to a window already gone ("Cannot access a
    // disposed object" on the match log, in the crash log). It must not come back.
    [Fact]
    public void AMatchCancelledByClosingTheWindowDoesNotReportBack() => FormTestHost.Run(
        c => c.EnginesFolder = DrillFormTests.FakeEngines("fakeuciengine", "fakeuciengine-hang"), async d =>
    {
        // Black never answers: the game is still on when the window "closes".
        OpenPanel(d).SetUpMatch("fakeuciengine.exe", "fakeuciengine-hang.exe", depth: 1, adjudicate: false);
        d.StartMatch();
        await FormDriver.WaitUntil(() => d.MatchOn && d.MoveCount >= 1, "White's first move", 30);
        string log = d.AnalysisText;

        d.DisposeMatchController();                          // what closing the window does
        await Task.Delay(1500);
        Assert.Equal(log, d.AnalysisText);
    });

    // ── Random book openings ─────────────────────────────────────────────
    // "Random" used to play the Polyglot book's top two moves (always 1.e4 c5). It now picks
    // a named opening from the same catalog as "Choose" and plays its whole line.

    private static readonly Lazy<List<OpeningEntry>> Catalog =
        new(() => OpeningCatalog.Browse(Path.Combine(AppContext.BaseDirectory, "Books")));

    /// <summary>The "Opening: ECO  Name (random)" line(s) in the match log.</summary>
    private static List<string> OpeningLines(FormDriver d)
        => d.AnalysisText.Split('\n').Where(l => l.StartsWith("Opening: ", StringComparison.Ordinal)).ToList();

    private static List<string> SanMoves(string moves)
        => moves.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => !char.IsDigit(t[0])).ToList();

    [EngineFact]
    public void ARandomOpeningIsPlayedInFullAndVariesFromMatchToMatch() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf18, Sf8, depth: 8, useBook: true);
        var names = new HashSet<string>();
        for (int i = 0; i < 6; i++)
        {
            d.StartMatch();
            await FormDriver.WaitUntil(() => d.MatchOn, "the match to start", 30);
            string line = Assert.Single(OpeningLines(d));
            Assert.EndsWith(" (random)", line, StringComparison.Ordinal);
            names.Add(line);

            // The whole line is in the move list from move 1, as with a chosen opening.
            var opening = Catalog.Value.First(o => line == $"Opening: {o.Eco}  {o.Name} (random)");
            var expected = SanMoves(opening.Moves);
            Assert.Equal(expected, d.MainLine().Take(expected.Count));
            d.StopMatch();
            await FormDriver.WaitUntil(() => !d.MatchOn, "the match to stop", 30);
        }
        Assert.True(names.Count >= 4, "only " + string.Join(" | ", names));
    });

    [EngineFact]
    public void InASeriesBothEnginesPlayTheRandomOpeningWithEachColour() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf18, Sf8, depth: 3, games: 2, useBook: true);
        d.StartMatch();
        await d.WaitForMatchEndAsync();
        var lines = OpeningLines(d);
        Assert.Equal(2, lines.Count);                          // game 1's header, game 2's header
        Assert.Equal(lines[0], lines[1]);
    });

    [EngineFact]
    public void ASeriesSwapsColoursEachGameAndKeepsTheScore() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf18, Sf8, depth: 3, games: 2);
        d.StartMatch();
        Assert.False(d.Enabled("New Game"));
        await d.WaitForMatchEndAsync();

        Assert.StartsWith("Engine Match: stockfish18 vs stockfish8\nSeries: 2 games\nTime Control: Depth 3\n", d.AnalysisText, StringComparison.Ordinal);
        Assert.Contains("— Game 2/2: stockfish8 (W) vs stockfish18 (B) —", d.AnalysisText, StringComparison.Ordinal);
        Assert.Matches(@"^\(2/2\)  [0-2]([.,]5)? – [0-2]([.,]5)?$", d.SeriesScore);   // decimal point per locale
        Assert.Contains("[White \"stockfish8\"]", d.ExportPgn(), StringComparison.Ordinal);   // the last game
        Assert.True(d.Enabled("New Game"));
    });

    // Games 2+ of a series ran with the match marked as not running: the clocks lost their
    // highlight, and the Match button hid the panel mid-match instead of refusing.
    [EngineFact]
    public void TheSecondGameOfASeriesIsStillARunningMatch() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf18, Sf8, depth: 8, games: 2);
        d.StartMatch();
        await FormDriver.WaitUntil(() => d.SeriesScore.StartsWith("(1/2)", StringComparison.Ordinal), "game 1 to end", 120);
        await FormDriver.WaitUntil(() => d.MoveCount >= 2, "game 2 to get going", 60);

        var scheme = ThemeService.GetColorScheme(d.Config.Theme);
        Assert.Contains(scheme.ClockActiveBackColor.ToArgb(), new[] { d.WhiteClockBack.ToArgb(), d.BlackClockBack.ToArgb() });
        d.Click("Match");
        Assert.Equal("Stop the match first", d.Status);
        Assert.True(d.MatchPanelVisible);
        d.StopMatch();
        await FormDriver.WaitUntil(() => !d.MatchOn, "the match to stop", 30);
    });

    [EngineFact]
    public void StoppingAGameEndsTheMatchAsStoppedByTheUser() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf18, Sf8, depth: 8, games: 2, adjudicate: false);
        d.StartMatch();
        await FormDriver.WaitUntil(() => d.MoveCount >= 6, "a few moves", 60);
        d.StopMatch();
        await FormDriver.WaitUntil(() => !d.MatchOn, "the match to stop", 30);
        Assert.Matches(@"^\* \(stopped by user\) after \d+ moves$", d.Status);
        Assert.Equal("", d.SeriesScore);                       // a stopped game isn't scored
        Assert.True(d.Enabled("New Game"));
    });

    [EngineFact]
    public void AChess960MatchPlaysTheChosenPosition() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf8, Sf18, depth: 3, chess960: true, chess960Position: "100");
        d.StartMatch();
        await d.WaitForMatchEndAsync();
        Assert.Contains("Chess960 position 100\n", d.AnalysisText, StringComparison.Ordinal);
        Assert.True(d.Is960 && d.BadgeVisible);
        Assert.Contains($"[FEN \"{Chess960Service.GetStartFen(100)}\"]", d.ExportPgn(), StringComparison.Ordinal);
    });

    [EngineFact]
    public void BrowsingDuringAMatchKeepsTheBoardAndReturningShowsTheLog() => FormTestHost.Run(async d =>
    {
        OpenPanel(d).SetUpMatch(Sf18, Sf8, depth: 8, games: 1, adjudicate: false);
        d.StartMatch();
        await FormDriver.WaitUntil(() => d.MoveCount >= 6, "six moves", 60);
        d.Click("Previous"); d.Click("Previous");
        string browsed = d.Fen;
        int seen = d.MoveCount;
        await FormDriver.WaitUntil(() => d.MoveCount >= seen + 2, "more moves", 60);
        Assert.Equal(browsed, d.Fen);                          // the board stays where the viewer is

        d.SetAnalysisText("(the browsed position's analysis)"); // as an analysis engine would
        d.Key(Keys.End);                                       // back to the live game
        Assert.StartsWith("Engine Match:", d.AnalysisText, StringComparison.Ordinal);

        // The live game's moves belong to the engines.
        int before = d.MoveCount;
        d.Click("Take Back");
        Assert.Equal("Can't take back the engines' moves during a match", d.Status);
        Assert.True(d.MoveCount >= before);
        d.StopMatch();
        await FormDriver.WaitUntil(() => !d.MatchOn, "the match to stop", 30);
    });

    [EngineFact]
    public void DrillWatchEnginesPlaysTheDrillPositionAndStopsBackToTheDrill() => FormTestHost.Run(async d =>
    {
        d.Config.ShowAnimations = false;
        await d.StartDrillWatchAsync(Sf18, Sf8);
        Assert.Equal("⏹ Stop Watch", d.DrillWatchButtonText);
        Assert.StartsWith("Engine Watch — ", d.AnalysisText, StringComparison.Ordinal);
        Assert.Contains("stockfish18 vs stockfish8  |  60+0", d.AnalysisText, StringComparison.Ordinal);
        Assert.False(d.Enabled("New Game"));
        await FormDriver.WaitUntil(() => d.MoveCount >= 4, "a few moves", 60);

        d.ClickDrillWatchButton();                             // Stop Watch
        await FormDriver.WaitUntil(() => !d.DrillWatchActive, "the watch to stop", 30);
        Assert.Matches(@"^\* \(stopped by user\) after \d+ moves$", d.Status);
        Assert.Equal("⚙ Watch engines", d.DrillWatchButtonText);
        Assert.True(d.TrainingOpen);                           // still in the drill panel
        Assert.False(d.Enabled("New Game"));                   // Training's own restrictions
    });
}
