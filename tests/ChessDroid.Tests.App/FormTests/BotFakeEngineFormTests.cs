using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Play vs Bot through its button and dialog, against the fake UCI engine (copied to a temp
/// Engines folder, so it also runs on CI): the game it starts, an engine that fails to start,
/// and a game the engine ends. Written against the code before the bot moved out of the form,
/// and passing on both.
/// </summary>
[Collection("Form")]
public sealed class BotFakeEngineFormTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private static void UseFakeEngine(FormDriver d, string engine)
    {
        d.Config.ShowAnimations = false;
        // A variant runs from the normal fake engine's files, so they go in the folder too.
        d.UseEngines(DrillFormTests.FakeEngines("fakeuciengine", engine), engine + ".exe");
    }

    private static readonly string[] GameMoveAndVariation = { "e4", "d4" };

    [Fact]
    public void PlayBotStartsANewGameFromTheStart() => FormTestHost.Run(async d =>
    {
        UseFakeEngine(d, "fakeuciengine");
        d.ImportPgn("[Result \"*\"]\n\n1. e4 e5 2. Nf3 *\n");
        d.Key(Keys.End);

        await d.ClickPlayBotAsync();
        Assert.True(d.BotActive);
        Assert.Equal("Bot mode — full strength", d.Status);
        Assert.Equal(("⏹", "Stop Bot"), (d.PlayBotButton, d.ToolTipOf("Play Bot")));
        Assert.Equal(StartFen, d.StartFen);                    // a new game, not the imported one
        Assert.Empty(d.MoveListRows);
        Assert.StartsWith(Header, d.AnalysisText, StringComparison.Ordinal);
        Assert.True(d.BoardInteractive);

        d.Click("Play Bot");                                   // Stop
        Assert.False(d.BotActive);
        Assert.Equal(("♞", "Play vs Bot"), (d.PlayBotButton, d.ToolTipOf("Play Bot")));
    });

    private const string Header = "Bot Mode: You play White vs fakeuciengine\nDifficulty: full strength  |  Friendly";

    // The two lines saying who you play were wiped by the first analysis update, at the
    // moment the status line changed too: nothing on screen said what the game was.
    [Fact]
    public void TheBotGameHeaderStaysAboveTheAnalysisUntilTheGameStops() => FormTestHost.Run(async d =>
    {
        UseFakeEngine(d, "fakeuciengine");
        await d.ClickPlayBotAsync();
        Assert.True(d.BotActive);

        await FormDriver.WaitUntil(() => d.AnalysisText.Contains("Nf3", StringComparison.Ordinal), "the analysis of the start", 30);
        Assert.StartsWith(Header, d.AnalysisText, StringComparison.Ordinal);

        d.Click("Play Bot");                                   // Stop
        d.LoadFen(StartFen);                                   // analysed again (the fake engine plays Nf3)
        Assert.DoesNotContain("Nf3", d.AnalysisText, StringComparison.Ordinal);
        await FormDriver.WaitUntil(() => d.AnalysisText.Contains("Nf3", StringComparison.Ordinal),
                                   "the analysis after the game", 30);     // the fake engine's line
        Assert.DoesNotContain("Bot Mode", d.AnalysisText, StringComparison.Ordinal);
    });

    [Fact]
    public void ABotGameFromAChess960GameStartsFromItsPosition() => FormTestHost.Run(async d =>
    {
        UseFakeEngine(d, "fakeuciengine");
        await d.PickChess960Async(100);
        d.UserMove(d.LegalMoves[0]);
        await d.ClickPlayBotAsync();
        Assert.True(d.BotActive);
        Assert.Equal(Chess960Service.GetStartFen(100), d.StartFen);
        Assert.Empty(d.MoveListRows);
    });

    [Fact]
    public void ABotEngineThatFailsToStartLeavesNoGame() => FormTestHost.Run(async d =>
    {
        UseFakeEngine(d, "fakeuciengine-crash");
        await d.ClickPlayBotAsync();
        Assert.Matches("^(Failed to start bot engine|Bot engine error: .+)$", d.Status);   // as soon as it dies, or mid-handshake
        Assert.False(d.BotActive);
        Assert.Equal("♞", d.PlayBotButton);
        Assert.True(d.Enabled("New Game"));                    // the toolbar is back
    });

    // The board stayed locked after the game: going back through it and trying another move
    // did nothing, until Take Back or New Game.
    [Fact]
    public void AfterAGameEndsTheBoardTakesMovesForVariations() => FormTestHost.Run(async d =>
    {
        UseFakeEngine(d, "fakeuciengine-nullmove");
        await d.ClickPlayBotAsync();
        d.UserMove("e2e4");
        await FormDriver.WaitUntil(() => !d.BotActive, "the game to end", 30);
        Assert.Equal("Bot error — engine timed out or crashed", d.Status);
        Assert.Contains("Bot error — engine timed out or crashed", d.AnalysisText, StringComparison.Ordinal);
        Assert.True(d.BoardInteractive);
        Assert.Equal("♞", d.PlayBotButton);

        d.Click("Previous");
        d.ClickMove("d2d4");                                   // with the mouse, as a user does
        Assert.Equal("d4", d.CurrentSan);
        Assert.Equal(GameMoveAndVariation, d.StartChildren);   // a variation beside the game's move
    });
}
