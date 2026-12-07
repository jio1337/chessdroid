using ChessDroid.Models;
using ChessDroid.Modes;

namespace ChessDroid.Tests.App;

/// <summary>
/// A game against the bot (Modes/BotSession.cs), with a scripted engine and a recording
/// window: what the bot does on its turn, how each kind of game end is decided, and stopping
/// or taking back while the bot is thinking. The same flows run against Stockfish in the real
/// window in FormTests/BotGameFormTests.
/// </summary>
public class BotSessionTests
{
    private const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
    private const string BlackMated = "R6k/6pp/8/8/8/8/8/6K1 b - - 1 1";     // after Ra8#
    private const string WhiteMated = "6k1/8/8/8/8/8/5PPP/r5K1 w - - 1 1";   // after ...Ra1#
    private const string BlackStalemated = "7k/5K2/6Q1/8/8/8/8/8 b - - 1 1";

    private static readonly string[] BotTurn =
        { "board: off", "status: Bot thinking...", "play: e2e4 0.30", "board: on", "status: Your turn — 1500 Elo", "bot moved" };
    private static readonly string[] BotTurnFailed =
        { "board: off", "status: Bot thinking...", "status: Bot error — try again", "board: on" };

    private sealed class Window : IBotHost
    {
        public readonly List<string> Calls = new();
        public string Fen { get; set; } = Start;
        public IReadOnlyCollection<string> LegalMoves => BotSession.LegalMovesOf(Fen);
        public string? FenAfterBotMove;
        public string? Result;
        public bool Checkmate;

        public void SetStatus(string text) { lock (Calls) Calls.Add("status: " + text); }
        public void SetBoardInteraction(bool enabled) { lock (Calls) Calls.Add("board: " + (enabled ? "on" : "off")); }
        public void PlayBotMove(string uciMove, string? eval)
        {
            lock (Calls) Calls.Add($"play: {uciMove} {eval}");
            if (FenAfterBotMove != null) Fen = FenAfterBotMove;
        }
        public void BotMoved() { lock (Calls) Calls.Add("bot moved"); }
        public void BotGameOver(string result, bool checkmate) { lock (Calls) Calls.Add("over: " + result); Result = result; Checkmate = checkmate; }
    }

    private sealed class Engine : IBotEngine
    {
        public Func<CancellationToken, Task<(string?, string?)>> Answer = _ => Task.FromResult<(string?, string?)>(("e2e4", "0.30"));
        public bool SupportsEloTargeting { get; set; } = true;
        public bool IsBroken { get; set; }
        public bool Disposed;
        public int Requests;
        public Task<(string? move, string? eval)> GetMoveAsync(string fen, string goCommand, int timeoutMs, CancellationToken ct)
        { Requests++; return Answer(ct); }
        public void Dispose() => Disposed = true;

        /// <summary>Thinks until cancelled, then throws like the real engine does.</summary>
        public static async Task<(string?, string?)> ThinkForever(CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return (null, null);
        }
    }

    private static (BotSession bot, Window window, Engine engine) NewGame(
        bool botPlaysWhite = true, string fen = Start, AppConfig? config = null)
    {
        var window = new Window { Fen = fen };
        var engine = new Engine();
        var bot = new BotSession(window, config ?? new AppConfig(),
            new BotSettings { EloTarget = 1500, BotPlaysWhite = botPlaysWhite }, isDrill: false, replyDelayMs: 0);
        bot.UseEngine(engine);
        bot.Begin(fen);
        return (bot, window, engine);
    }

    [Fact]
    public async Task OnItsTurnTheBotPlaysItsMoveAndHandsTheBoardBack()
    {
        var (bot, window, _) = NewGame();
        window.FenAfterBotMove = AfterE4;
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Equal(BotTurn, window.Calls);
    }

    [Fact]
    public async Task ABotMoveThatMatesWinsForTheBot()
    {
        var (bot, window, engine) = NewGame(fen: "7k/6pp/8/8/8/8/8/R5K1 w - - 0 1");
        engine.Answer = _ => Task.FromResult<(string?, string?)>(("a1a8", "M1"));
        window.FenAfterBotMove = BlackMated;
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Equal("Checkmate — Bot wins!", window.Result);
        Assert.True(window.Checkmate);
        Assert.True(engine.Disposed);
    }

    [Theory]
    [InlineData(WhiteMated, true, "Checkmate — You win!", true)]      // the bot (White) is mated
    [InlineData(BlackStalemated, false, "Stalemate — Draw!", false)]  // the bot (Black) can't move
    public async Task NoMoveFromAHealthyEngineMeansTheBotIsMatedOrStalemated(
        string fen, bool botPlaysWhite, string result, bool checkmate)
    {
        var (bot, window, engine) = NewGame(botPlaysWhite, fen);
        engine.Answer = _ => Task.FromResult<(string?, string?)>((null, null));
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Equal(result, window.Result);
        Assert.Equal(checkmate, window.Checkmate);
    }

    [Fact]
    public async Task NoMoveFromACrashedEngineIsABotErrorNotAResult()
    {
        var (bot, window, engine) = NewGame();
        engine.Answer = _ => Task.FromResult<(string?, string?)>((null, null));
        engine.IsBroken = true;
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Equal("Bot error — engine timed out or crashed", window.Result);
        Assert.False(window.Checkmate);
    }

    [Theory]
    [InlineData(Start, "e2e5")]                                   // no such pawn move
    [InlineData("7k/4P3/8/8/8/8/8/K7 w - - 0 1", "e7e8")]       // a promotion without its piece
    public async Task AnIllegalMoveFromTheEngineIsABotErrorAndIsNotPlayed(string fen, string move)
    {
        var (bot, window, engine) = NewGame(fen: fen);
        engine.Answer = _ => Task.FromResult<(string?, string?)>((move, "0.30"));
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.DoesNotContain(window.Calls, c => c.StartsWith("play:", StringComparison.Ordinal));
        Assert.Equal($"Bot error — engine played an illegal move ({move})", window.Result);
        Assert.False(window.Checkmate);
    }

    [Fact]
    public async Task AnEngineFailureLetsTheUserCarryOn()
    {
        var (bot, window, engine) = NewGame();
        engine.Answer = _ => throw new InvalidOperationException("pipe broken");
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Equal(BotTurnFailed, window.Calls);
        Assert.Null(window.Result);
    }

    [Theory]
    [InlineData("4k3/8/8/8/8/8/8/3K4 b - - 0 40", "Draw — insufficient material")]
    [InlineData("4k3/8/8/8/8/8/8/R2K4 b - - 100 90", "Draw — 50-move rule")]
    public void TheUsersMoveCanEndTheGameInADraw(string fenAfterUserMove, string result)
    {
        var (bot, window, engine) = NewGame(botPlaysWhite: false);
        bot.UserMoved(fenAfterUserMove);
        Assert.Equal(result, window.Result);
        Assert.Equal(0, engine.Requests);
    }

    [Fact]
    public async Task TheThirdTimeAPositionAppearsIsADraw()
    {
        // The kings shuffle: the user's move always gives a, the bot's always gives b.
        const string b = "3k4/8/8/8/8/8/8/R3K3 w - - 2 2", a = "3k4/8/8/8/8/8/8/R2K4 b - - 3 2";
        var (bot, window, engine) = NewGame(botPlaysWhite: false, fen: b);   // b once
        engine.Answer = _ => Task.FromResult<(string?, string?)>(("d8e8", null));
        window.FenAfterBotMove = b;
        window.Fen = a;
        bot.UserMoved(a);                                   // a once
        await bot.MoveInProgress;                           // b twice
        Assert.Null(window.Result);
        window.Fen = a;
        bot.UserMoved(a);                                   // a twice
        await bot.MoveInProgress;                           // b three times
        Assert.Equal("Draw — threefold repetition", window.Result);
    }

    [Fact]
    public async Task StoppingWhileTheBotThinksPlaysNothingAndFreesTheEngineAfterwards()
    {
        var (bot, window, engine) = NewGame();
        engine.Answer = Engine.ThinkForever;
        bot.RequestBotMove();
        await Task.Delay(50);
        Assert.Equal(1, engine.Requests);
        bot.Stop();
        await bot.MoveInProgress;
        await Task.Delay(50);
        Assert.True(engine.Disposed);
        Assert.DoesNotContain(window.Calls, c => c.StartsWith("play", StringComparison.Ordinal) || c.StartsWith("over", StringComparison.Ordinal));
        int callsBefore = window.Calls.Count;
        bot.RequestBotMove();                              // a stopped game does nothing more
        await bot.MoveInProgress;
        Assert.Equal(1, engine.Requests);
        Assert.Equal(callsBefore, window.Calls.Count);
    }

    [Fact]
    public async Task TakingBackWhileTheBotThinksAbandonsThatMoveOnly()
    {
        var (bot, window, engine) = NewGame();
        engine.Answer = Engine.ThinkForever;
        bot.RequestBotMove();
        await Task.Delay(50);
        bot.CancelPendingMove();
        await bot.MoveInProgress;
        Assert.DoesNotContain(window.Calls, c => c.StartsWith("play", StringComparison.Ordinal));

        engine.Answer = _ => Task.FromResult<(string?, string?)>(("e2e4", null));
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Contains("play: e2e4 ", window.Calls);
        Assert.False(engine.Disposed);
    }

    [Fact]
    public void TheDifficultyIsTheEloTargetOrTheEnginesOwnRating()
    {
        var config = new AppConfig { SelectedEngine = "berserk.exe" };
        var (bot, _, engine) = NewGame(config: config);
        Assert.Equal("1500 Elo", bot.DifficultyLabel());
        engine.SupportsEloTargeting = false;
        Assert.Equal("full strength", bot.DifficultyLabel());
        config.EngineProfiles["berserk.exe"] = new EngineProfile { Elo = 3650 };
        Assert.Equal("~3650 CCRL", bot.DifficultyLabel());
    }

    // A busy engine (still stopping a cancelled search) answered "no move", and the game was
    // scored a stalemate and ended although the bot had moves.
    [Fact]
    public async Task NoMoveWhileTheBotHasMovesIsAnEngineErrorNotAStalemate()
    {
        var (bot, window, engine) = NewGame();
        engine.Answer = _ => Task.FromResult<(string?, string?)>((null, null));
        bot.RequestBotMove();
        await bot.MoveInProgress;
        Assert.Equal("Bot error — engine timed out or crashed", window.Result);
    }

    // The engine can answer "no move" without throwing when the request is cancelled early
    // (while waiting its turn): a taken-back move ends nothing.
    [Fact]
    public async Task AnAnswerToATakenBackMoveIsIgnored()
    {
        var (bot, window, engine) = NewGame();
        var answer = new TaskCompletionSource<(string?, string?)>();
        engine.Answer = _ => answer.Task;
        bot.RequestBotMove();
        await Task.Delay(50);
        bot.CancelPendingMove();
        answer.SetResult((null, null));
        await bot.MoveInProgress;
        Assert.Null(window.Result);
        Assert.DoesNotContain(window.Calls, c => c.StartsWith("play", StringComparison.Ordinal));
    }

    // Positions from the start; the user plays White against the bot (Black) unless stated.
    private const string W1 = "8/8/8/8/8/8/8/8 w - - 0 1", B1 = "8/8/8/8/8/8/8/8 b - - 0 1";

    [Theory]
    [InlineData(false, new[] { W1, B1, W1 }, 2)]       // the bot replied: its move and the user's
    [InlineData(false, new[] { W1, B1, W1, B1 }, 1)]   // the bot hasn't replied: the user's move only
    [InlineData(false, new[] { W1 }, 0)]               // the user hasn't moved
    [InlineData(true, new[] { W1, B1 }, 0)]            // only the bot's (White's) first move
    [InlineData(true, new[] { W1, B1, W1 }, 1)]        // the user (Black) moved, no reply yet
    [InlineData(true, new[] { W1, B1, W1, B1 }, 2)]
    public void TakeBackGoesBackToBeforeTheUsersLastMove(bool botPlaysWhite, string[] fens, int expected)
    {
        var (bot, _, _) = NewGame(botPlaysWhite);
        Assert.Equal(expected, bot.MovesToTakeBack(fens));
    }

    [Theory]
    [InlineData("7k/6pp/8/8/8/8/8/R5K1 w - - 0 1", true)]
    [InlineData(BlackMated, false)]
    [InlineData(BlackStalemated, false)]
    public void HasAnyLegalMoveTellsPlayablePositionsFromFinishedOnes(string fen, bool expected)
        => Assert.Equal(expected, BotSession.HasAnyLegalMove(fen));

    // Positions taken back used to stay counted: a move played and taken back three times
    // was a threefold repetition, and the game ended as a draw.
    [Fact]
    public void PositionsTakenBackDoNotCountTowardsRepetition()
    {
        var (bot, window, engine) = NewGame(botPlaysWhite: false);
        engine.Answer = Engine.ThinkForever;
        for (int i = 0; i < 5; i++)
        {
            bot.UserMoved(AfterE4);
            bot.TookBack(new[] { AfterE4 });
        }
        Assert.Null(window.Result);
    }
}
