using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Training's Drills in the real main window: the study and position lists, Load position,
/// and Practice vs Bot against the fake UCI engine (so they also run on CI). Written before
/// the drill code was moved out of the form. Watch Engines is in EngineMatchFormTests.
/// </summary>
[Collection("Form")]
public class DrillFormTests
{
    private static readonly Lazy<List<EndgameChapter>> Chapters =
        new(() => EndgameDrillService.LoadFromFolder(Path.Combine(AppContext.BaseDirectory, "Drills")));

    private static List<EndgameChapter> Study(string name) => Chapters.Value.Where(c => c.StudyName == name).ToList();

    /// <summary>The first study with a position where Black is to move, and that position's index.</summary>
    private static (int study, int position) FirstBlackToMove()
    {
        var studies = EndgameDrillService.GetStudyNames(Chapters.Value);
        for (int s = 0; s < studies.Count; s++)
        {
            int p = Study(studies[s]).FindIndex(c => !c.WhiteToMove);
            if (p >= 0) return (s, p);
        }
        throw new InvalidOperationException("No drill with Black to move");
    }

    /// <summary>A folder holding only the given copies of the fake engine (fakeuciengine, fakeuciengine-crash, ...).</summary>
    internal static string FakeEngines(params string[] names)
    {
        _ = FakeEngineFixture.NormalPath;   // makes the variants
        string dir = Path.Combine(Path.GetTempPath(), "chessdroid-drill-engines-" + string.Join("-", names));
        Directory.CreateDirectory(dir);
        foreach (var name in names)
            foreach (var ext in new[] { ".exe", ".dll", ".runtimeconfig.json", ".deps.json" })
            {
                string src = Path.Combine(AppContext.BaseDirectory, name + ext);
                if (File.Exists(src)) File.Copy(src, Path.Combine(dir, name + ext), overwrite: true);
            }
        return dir;
    }

    [Fact]
    public void TheStudiesAndTheirPositionsAreListedAndAPickedPositionIsShown() => FormTestHost.Run(d =>
    {
        d.OpenDrills();
        var studies = EndgameDrillService.GetStudyNames(Chapters.Value);
        Assert.Equal(studies, d.DrillStudies);

        // A study other than the first, and in it a position (not its first) with a description.
        int st = Enumerable.Range(1, studies.Count - 1).First(i => Study(studies[i]).Skip(1).Any(c => c.Description.Length > 0));
        d.SelectDrillStudy(st);
        var chosen = Study(studies[st]);
        Assert.Equal(chosen.Select((c, i) => $"Ch.{i + 1}: {c.ChapterName}"), d.DrillPositions);

        // Picking a position shows its description and puts it on the board.
        int p = chosen.FindIndex(1, c => c.Description.Length > 0);
        d.SelectDrillPosition(p);
        Assert.Equal(chosen[p].Fen, d.Fen);
        Assert.Equal(chosen[p].Description, d.DrillDescription);
        Assert.True(d.DrillDescriptionHeight > 0);
        Assert.True(d.TrainingOpen);
    });

    // Training remembers Drills as its mode; reopening it filled the position list, which put
    // the first drill on the board before the Chess960 game was saved, so closing Training
    // brought back that drill (in Chess960 mode) instead of the game.
    [Fact]
    public void ReopeningTrainingOnDrillsStillBringsTheChess960GameBack() => FormTestHost.Run(d =>
    {
        d.OpenDrills();
        d.Click("Training");                                   // closed, Drills remembered
        d.LoadFen("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1");
        Assert.True(d.Is960);
        string game = d.Fen;

        d.Click("Training");                                   // opens on Drills
        d.Click("Training");                                   // closes
        Assert.True(d.Is960);
        Assert.Equal(game, d.Fen);
    });

    // Opening Training fills the position list; only in Drills does that put a drill on the board.
    [Fact]
    public void OpeningTrainingOnAnotherModeLeavesTheBoardAlone() => FormTestHost.Run(d =>
    {
        d.LoadFen("8/8/8/4k3/8/8/4P3/4K3 w - - 0 1");
        string fen = d.Fen;
        d.Click("Training");                                   // opens on Square
        Assert.Equal(fen, d.Fen);
    });

    private const string NamedGame =
        "[Event \"Test\"]\n[White \"Anderssen\"]\n[Black \"Kieseritzky\"]\n[Result \"1-0\"]\n\n1. e4 e5 2. f4 exf4 1-0\n";

    // A drill put on the board after another game kept that game's players: the board still
    // named them, and Export / Save wrote them into the drill.
    [Fact]
    public void ALoadedDrillIsNotThePreviousGame() => FormTestHost.Run(d =>
    {
        d.ImportPgn(NamedGame);
        d.OpenDrills();
        d.PressTrainingStart();                                // "Load position"
        Assert.Equal(((string?)null, (string?)null), d.PlayerLabels);
        string pgn = d.ExportPgn();
        Assert.Contains("[Event \"Chess Analysis\"]", pgn, StringComparison.Ordinal);
        Assert.Contains("[White \"?\"]", pgn, StringComparison.Ordinal);
    });

    [Fact]
    public void ADrillPracticeGameIsNotThePreviousGame() => FormTestHost.Run(async d =>
    {
        d.Config.ShowAnimations = false;
        d.UseEngines(FakeEngines("fakeuciengine"), "fakeuciengine.exe");
        d.ImportPgn(NamedGame);
        d.OpenDrills();
        await d.StartDrillPracticeAsync();
        Assert.True(d.DrillBotActive);
        Assert.Equal(((string?)null, (string?)null), d.PlayerLabels);
        Assert.Contains("[White \"?\"]", d.ExportPgn(), StringComparison.Ordinal);
    });

    // Training remembers a Chess960 game to bring back; a drill loaded from Training replaces it.
    [Fact]
    public void ADrillLoadedAfterAChess960GameIsStandardChess() => FormTestHost.Run(d =>
    {
        d.LoadFen("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1");
        d.OpenDrills();
        var drill = Chapters.Value[0];
        d.PressTrainingStart();                                // "Load position"
        Assert.False(d.TrainingOpen);
        Assert.False(d.Is960);
        Assert.Equal(drill.Fen, d.Fen);
    });

    [Fact]
    public void LoadPositionLeavesTrainingWithTheDrillOnTheBoardFromItsSideToMove() => FormTestHost.Run(d =>
    {
        d.OpenDrills();
        var (s, p) = FirstBlackToMove();
        d.SelectDrillStudy(s);
        d.SelectDrillPosition(p);
        var drill = Study(EndgameDrillService.GetStudyNames(Chapters.Value)[s])[p];

        d.PressTrainingStart();                                // "Load position"
        Assert.False(d.TrainingOpen);
        Assert.Equal(drill.Fen, d.Fen);
        Assert.Equal(drill.Fen, d.StartFen);                   // a new game from the drill
        Assert.Equal(drill.Fen, d.FenBox);
        Assert.Empty(d.MoveListRows);
        Assert.True(d.BoardFlipped);                           // Black to move: seen from Black
        Assert.Equal(drill.ChapterName, d.Status);

        // A White-to-move drill turns the board back.
        d.OpenDrills();
        d.SelectDrillStudy(0);
        int w = Study(EndgameDrillService.GetStudyNames(Chapters.Value)[0]).FindIndex(c => c.WhiteToMove);
        d.SelectDrillPosition(w);
        d.PressTrainingStart();
        Assert.False(d.BoardFlipped);
        Assert.True(d.Enabled("New Game"));
    });

    // The engine ends a drill's game (here it has no move): back on the drill, as after Stop.
    [Fact]
    public void ADrillGameTheEngineEndsGoesBackToTheDrill() => FormTestHost.Run(async d =>
    {
        d.Config.ShowAnimations = false;
        d.UseEngines(FakeEngines("fakeuciengine", "fakeuciengine-nullmove"), "fakeuciengine-nullmove.exe");
        d.OpenDrills();
        await d.StartDrillPracticeAsync();
        Assert.True(d.DrillBotActive);
        Assert.Equal(("⏹", "Stop Bot"), (d.PlayBotButton, d.ToolTipOf("Play Bot")));
        Assert.False(d.Config.ShowBestLine);                   // a Challenge game

        d.UserMove(d.LegalMoves[0]);
        await FormDriver.WaitUntil(() => !d.DrillBotActive, "the game to end", 30);
        Assert.Equal("Bot error — engine timed out or crashed", d.Status);
        Assert.Equal("⚔ Practice vs Bot", d.DrillPracticeButtonText);
        Assert.All(d.DrillLocks, kv => Assert.True(kv.Value, kv.Key + " is still disabled"));
        Assert.True(d.Config.ShowBestLine);                    // the settings come back
        Assert.True(d.TrainingOpen);
    });

    [Fact]
    public void TheMatchPanelWaitsForTheDrillGame() => FormTestHost.Run(async d =>
    {
        d.Config.ShowAnimations = false;
        d.UseEngines(FakeEngines("fakeuciengine"), "fakeuciengine.exe");
        d.OpenDrills();
        var (s, p) = FirstBlackToMove();
        d.SelectDrillStudy(s);
        d.SelectDrillPosition(p);
        await d.StartDrillPracticeAsync();

        // Match opens its panel; Training can't close mid-game, so the drill goes on.
        d.Click("Match");
        Assert.True(d.MatchPanelVisible);
        Assert.True(d.TrainingOpen && d.DrillBotActive);
        Assert.Equal("Stop the drill first", d.Status);

        d.ClickDrillPractice();                                // Stop Practice
        d.Click("Training");                                   // Training closes...
        Assert.False(d.TrainingOpen);
        Assert.True(d.MatchPanelVisible);                      // ...and the Match panel stays
    });

    [Fact]
    public void PracticeVsBotLocksTheDrillPanelUntilItIsStopped() => FormTestHost.Run(async d =>
    {
        d.Config.ShowAnimations = false;
        d.UseEngines(FakeEngines("fakeuciengine"), "fakeuciengine.exe");
        d.OpenDrills();
        var (s, p) = FirstBlackToMove();
        d.SelectDrillStudy(s);
        d.SelectDrillPosition(p);
        var drill = Study(EndgameDrillService.GetStudyNames(Chapters.Value)[s])[p];
        Assert.True(d.Config.ShowBestLine && d.Config.ShowEvalBar);

        await d.StartDrillPracticeAsync();
        Assert.True(d.DrillBotActive);
        Assert.Equal(drill.Fen, d.StartFen);                   // a new game from the drill
        Assert.False(d.Config.ShowBestLine || d.Config.ShowEvalBar);   // always a challenge
        Assert.Equal("⏹ Stop Practice", d.DrillPracticeButtonText);
        Assert.All(d.DrillLocks, kv => Assert.False(kv.Value, kv.Key + " is still enabled"));
        Assert.True(d.TrainingOpen);                           // the panel stays during the game
        Assert.Equal(drill.Fen, d.Fen);
        Assert.True(d.BoardFlipped);                           // the player has the side to move
        Assert.True(d.BoardInteractive);
        Assert.StartsWith($"Drill — {drill.ChapterName}  |  ", d.Status);
        Assert.EndsWith("  |  You play Black", d.Status);
        Assert.Equal(0, d.MoveCount);                          // the bot waits for the player

        // Training can't be left mid-game: the drill has its own Stop.
        Assert.False(d.Enabled("Training"));

        d.ClickDrillPractice();                                // Stop Practice
        Assert.False(d.DrillBotActive);
        Assert.Equal("Drill stopped", d.Status);
        Assert.True(d.Config.ShowBestLine && d.Config.ShowEvalBar);    // the settings come back
        Assert.Equal("⚔ Practice vs Bot", d.DrillPracticeButtonText);
        Assert.All(d.DrillLocks, kv => Assert.True(kv.Value, kv.Key + " is still disabled"));
        Assert.True(d.TrainingOpen);

        // Back on the drill panel, Training closes as usual.
        Assert.True(d.Enabled("Training"));
        d.Click("Training");
        Assert.False(d.TrainingOpen);
    });

    [Fact]
    public void APracticeWhoseEngineFailsGivesTheDrillPanelBack() => FormTestHost.Run(async d =>
    {
        d.UseEngines(FakeEngines("fakeuciengine-crash"), "fakeuciengine-crash.exe");
        d.OpenDrills();
        d.SelectDrillPosition(0);

        await d.StartDrillPracticeAsync();
        Assert.False(d.DrillBotActive);
        Assert.True(d.Status.Contains("bot engine", StringComparison.OrdinalIgnoreCase), d.Status);
        Assert.Equal("⚔ Practice vs Bot", d.DrillPracticeButtonText);
        Assert.All(d.DrillLocks, kv => Assert.True(kv.Value, kv.Key + " is still disabled"));
        Assert.True(d.TrainingOpen);
    });

    [Fact]
    public void CancellingThePracticeDialogChangesNothing() => FormTestHost.Run(async d =>
    {
        d.UseEngines(FakeEngines("fakeuciengine"), "fakeuciengine.exe");
        d.OpenDrills();
        d.SelectDrillPosition(1);
        string fen = d.Fen;

        await d.StartDrillPracticeAsync(cancel: true);
        Assert.False(d.DrillBotActive);
        Assert.Equal("⚔ Practice vs Bot", d.DrillPracticeButtonText);
        Assert.All(d.DrillLocks, kv => Assert.True(kv.Value, kv.Key + " is disabled"));
        Assert.Equal(fen, d.Fen);
    });

    [Fact]
    public void PracticeWithNoEngineConfiguredSaysSo() => FormTestHost.Run(d =>
    {
        d.OpenDrills();
        d.ClickDrillPractice();                                // the host has no engine set
        Assert.Equal("No engine configured — click ⚙ to set up", d.Status);
        Assert.False(d.DrillBotActive);
    });

    [Fact]
    public void WatchEnginesLocksTheDrillPanelUntilItIsStopped() => FormTestHost.Run(async d =>
    {
        d.Config.ShowAnimations = false;
        d.UseEngines(FakeEngines("fakeuciengine"), "fakeuciengine.exe");
        d.Click("Flip");                                       // seen from Black before
        await d.StartDrillWatchAsync("fakeuciengine.exe", "fakeuciengine.exe");
        var drill = Chapters.Value[0];

        Assert.Equal("⏹ Stop Watch", d.DrillWatchButtonText);
        Assert.All(d.DrillLocks.Where(kv => kv.Key != "Watch engines"),
            kv => Assert.False(kv.Value, kv.Key + " is still enabled"));
        Assert.True(d.TrainingOpen);
        Assert.Equal(drill.Fen, d.StartFen);
        Assert.Equal(drill.WhiteToMove, !d.BoardFlipped);

        Assert.False(d.Enabled("Training"));                   // the watch has its own Stop
        d.ClickDrillWatchButton();                             // Stop Watch
        await FormDriver.WaitUntil(() => !d.DrillWatchActive, "the watch to stop", 30);
        Assert.Equal("⚙ Watch engines", d.DrillWatchButtonText);
        Assert.All(d.DrillLocks, kv => Assert.True(kv.Value, kv.Key + " is still disabled"));
        Assert.True(d.TrainingOpen);
    });

    [Fact]
    public void WatchEnginesWithNoEnginesSaysSo() => FormTestHost.Run(d =>
    {
        string empty = Path.Combine(Path.GetTempPath(), "chessdroid-drill-no-engines");
        Directory.CreateDirectory(empty);
        foreach (var f in Directory.GetFiles(empty)) File.Delete(f);
        d.UseEngines(empty, "");
        d.OpenDrills();
        d.ClickDrillWatchButton();
        Assert.Equal("No engines found in Engines folder", d.Status);
        Assert.False(d.DrillWatchActive);
        Assert.Equal("⚙ Watch engines", d.DrillWatchButtonText);
    });
}
