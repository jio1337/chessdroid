using ChessDroid.Models;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Bot games in the real main window against Stockfish 18 (skipped where the engine is
/// absent, e.g. CI). Written against the code before the bot game was moved out of the form
/// (BotSession), and passing on both: the bot's replies, take-backs, stopping, challenge
/// mode, and how each kind of game end is reported.
/// </summary>
[Collection("Form")]
public class BotGameFormTests
{
    private static readonly string[] FirstMoves = { "e2e4", "d2d4", "c2c4", "g1f3", "b1c3" };
    private const string BackRankMate = "7k/6pp/8/8/8/8/8/R5K1 w - - 0 1";   // Ra8#

    private static readonly string[] MateAndVariation = { "Ra8#", "Ra7" };

    [EngineFact]
    public void TheBotRepliesTakeBackUndoesBothMovesAndStopEndsTheGame() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = true });
        Assert.True(d.BotActive);
        Assert.True(d.BoardFlipped);                          // the user plays Black
        Assert.Equal("⏹", d.PlayBotButton);
        Assert.False(d.Enabled("New Game"));
        Assert.True(d.Enabled("Take Back"));                  // friendly game

        await FormDriver.WaitUntil(() => d.MoveCount == 1 && d.BoardInteractive, "the bot's first move");
        Assert.Equal("Your turn — 1500 Elo", d.Status);

        d.UserMove(d.LegalMoves[0]);
        await FormDriver.WaitUntil(() => d.MoveCount == 3 && d.BoardInteractive, "the bot's reply");
        Assert.Equal("Your turn — 1500 Elo", d.Status);

        d.Click("Take Back");
        Assert.Equal(1, d.MoveCount);
        Assert.Equal("Your turn — move taken back", d.Status);
        Assert.True(d.BoardInteractive);

        d.Click("Play Bot");                                  // ⏹ stops the game
        Assert.False(d.BotActive);
        Assert.Equal("♞", d.PlayBotButton);
        Assert.True(d.Enabled("New Game"));
        Assert.True(d.BoardInteractive);
        await Task.Delay(1500);
        Assert.Equal(1, d.MoveCount);                          // nothing more from the bot
    });

    [EngineFact]
    public void ChallengeModeHidesTheAidsAndBlocksTakeBackUntilTheGameEnds() => FormTestHost.Run(async d =>
    {
        Assert.True(d.Config.ShowEvalBar && d.Config.ShowBestLine);
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false, ChallengeMode = true });
        Assert.False(d.BoardFlipped);
        Assert.Equal("Bot mode — 1500 Elo", d.Status);
        Assert.False(d.Config.ShowEvalBar || d.Config.ShowBestLine);
        Assert.False(d.Enabled("Take Back"));

        d.UserMove("e2e4");
        await FormDriver.WaitUntil(() => d.MoveCount == 2 && d.BoardInteractive, "the bot's reply");
        d.Click("Take Back");                                 // ignored in challenge mode
        Assert.Equal(2, d.MoveCount);
        d.PressBackspace();                                   // the key too (it skips the button)
        Assert.Equal(2, d.MoveCount);

        d.Click("Play Bot");
        Assert.True(d.Config.ShowEvalBar && d.Config.ShowBestLine);   // settings restored
        Assert.Equal("Bot mode stopped — analysis restored", d.Status);
        Assert.True(d.Enabled("Take Back"));
    });

    [EngineFact]
    public void TheBotMatingTheUserEndsTheGame() => FormTestHost.Run(async d =>
    {
        d.LoadFen(BackRankMate);
        await d.StartBotAsync(new BotSettings { EloTarget = 2500, BotPlaysWhite = true }, fromCurrentPosition: true);
        await FormDriver.WaitUntil(() => !d.BotActive, "the game to end");
        Assert.Equal("Ra8#", Assert.Single(d.MainLine()));
        Assert.Equal("Checkmate — Bot wins!", d.Status);
        Assert.Equal("♞", d.PlayBotButton);
        Assert.True(d.BoardInteractive);                       // back to analysis
        Assert.True(d.Enabled("New Game"));
    });

    [EngineFact]
    public void TheUserMatingTheBotEndsTheGame() => FormTestHost.Run(async d =>
    {
        d.LoadFen(BackRankMate);
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false }, fromCurrentPosition: true);
        d.UserMove("a1a8");
        await FormDriver.WaitUntil(() => !d.BotActive, "the game to end");
        Assert.Equal("Checkmate — You win!", d.Status);

        // Going back and trying another move makes a variation (the board stayed locked).
        Assert.True(d.BoardInteractive);
        d.Click("Previous");
        d.ClickMove("a1a7");
        Assert.Equal("Ra7", d.CurrentSan);
        Assert.Equal(MateAndVariation, d.StartChildren);
    });

    [EngineFact]
    public void StalematingTheBotIsADraw() => FormTestHost.Run(async d =>
    {
        d.LoadFen("7k/5K2/8/6Q1/8/8/8/8 w - - 0 1");
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false }, fromCurrentPosition: true);
        d.UserMove("g5g6");
        await FormDriver.WaitUntil(() => !d.BotActive, "the game to end");
        Assert.Equal("Stalemate — Draw!", d.Status);
    });

    [EngineFact]
    public void TakingTheLastPieceIsADrawByInsufficientMaterial() => FormTestHost.Run(async d =>
    {
        d.LoadFen("4k3/8/8/8/8/8/3n4/4K3 w - - 0 1");
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false }, fromCurrentPosition: true);
        d.UserMove("e1d2");
        Assert.False(d.BotActive);                             // decided on the user's move
        Assert.Equal("Draw — insufficient material", d.Status);
        Assert.Equal("♞", d.PlayBotButton);
    });

    // Taking back while the bot was thinking cancelled its engine read, which leaves the
    // engine marked as failed: the bot's next move then ended the game as a "Bot error".
    [EngineFact]
    public void TakingBackWhileTheBotThinksLetsTheGameGoOn() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 2500, BotPlaysWhite = false });   // 2 s per move
        d.UserMove("e2e4");
        await FormDriver.WaitUntil(() => d.Status == "Bot thinking...", "the bot to start thinking");
        await Task.Delay(300);
        d.Click("Take Back");
        Assert.Equal(0, d.MoveCount);

        d.UserMove("d2d4");
        await FormDriver.WaitUntil(() => d.MoveCount == 2 || !d.BotActive, "the bot's reply", seconds: 30);
        Assert.True(d.BotActive, "the game ended: " + d.Status);
        Assert.Equal("d4", d.MainLine()[0]);
        Assert.StartsWith("Your turn", d.Status, StringComparison.Ordinal);
    });

    // Take back always removed two moves (the bot's reply and the user's move). Taken back
    // before the bot replied, it removed the user's move and the bot's previous one: the bot
    // was left to move, nothing asked it to, and the user moved the bot's pieces.
    [EngineFact]
    public void TakingBackBeforeTheBotRepliesReturnsToTheUsersTurn() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false });
        d.UserMove("e2e4");
        await FormDriver.WaitUntil(() => d.MoveCount == 2 && d.BoardInteractive, "the bot's reply");
        string afterBotReply = d.Fen;

        d.UserMove("d2d4");
        d.Click("Take Back");                                  // at once: the bot hasn't replied
        Assert.Equal(2, d.MoveCount);
        Assert.Equal(afterBotReply, d.Fen);                    // White (the user) to move
        Assert.Equal("Your turn — move taken back", d.Status);

        d.UserMove("g1f3");
        await FormDriver.WaitUntil(() => d.MoveCount == 4 || !d.BotActive, "the bot's reply", seconds: 30);
        Assert.True(d.BotActive, "the game ended: " + d.Status);
        Assert.Equal(" w ", d.Fen.Substring(d.Fen.IndexOf(' '), 3));   // the bot played Black
    });

    // Taking back the bot's first move when the user has not moved yet: nothing of the
    // user's to take back, so the game stays as it is.
    [EngineFact]
    public void TakeBackWithNoUserMoveLeavesTheGameAlone() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = true });
        await FormDriver.WaitUntil(() => d.MoveCount == 1 && d.BoardInteractive, "the bot's first move");
        string fen = d.Fen;
        d.Click("Take Back");
        Assert.Equal(1, d.MoveCount);
        Assert.Equal(fen, d.Fen);
    });

    // Taking back mid-think and moving again at once: the engine was still stopping the
    // cancelled search, answered "no move", and the game was scored a stalemate and ended.
    [EngineFact]
    public void RapidTakeBacksWhileTheBotThinksKeepTheGameGoing() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 2500, BotPlaysWhite = false });
        foreach (var move in FirstMoves)
        {
            d.UserMove(move);
            await FormDriver.WaitUntil(() => d.Status == "Bot thinking...", "the bot to start thinking");
            d.Click("Take Back");
            Assert.True(d.BotActive, "the game ended: " + d.Status);
            Assert.Equal(0, d.MoveCount);
        }
        d.UserMove("e2e4");
        await FormDriver.WaitUntil(() => d.MoveCount == 2 || !d.BotActive, "the bot's reply", seconds: 30);
        Assert.True(d.BotActive, "the game ended: " + d.Status);
    });

    // Playing a move and taking it back at once, again and again: the positions taken back
    // stayed counted, and on the third time the game ended as a threefold repetition.
    [EngineFact]
    public void AMoveTakenBackAgainAndAgainIsNotARepetition() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false });
        for (int i = 0; i < 5; i++)
        {
            d.UserMove("e2e4");
            await Task.Delay(i * 100);           // before and while the bot thinks
            d.Click("Take Back");
            Assert.True(d.BotActive, "the game ended: " + d.Status);
        }
        d.UserMove("e2e4");
        await FormDriver.WaitUntil(() => d.MoveCount == 2 || !d.BotActive, "the bot's reply", seconds: 30);
        Assert.True(d.BotActive, "the game ended: " + d.Status);
    });
}
