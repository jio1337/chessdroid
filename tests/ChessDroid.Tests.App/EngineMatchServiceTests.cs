using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Regression tests for audit §2.2: GetMoveForMatchAsync returning a null move used to be
/// indistinguishable from "no legal move," so a hung or crashed engine got scored as a
/// stalemate/checkmate and fed into the Elo ladder and PGN. Fix: only treat a null move as
/// stalemate/checkmate when the engine is still healthy; otherwise end the match as
/// MatchTermination.EngineError.
/// </summary>
public class EngineMatchServiceTests
{
    [Fact]
    public async Task HungOpponentEngine_EndsMatchAsEngineError_NotStalemateOrCheckmate()
    {
        var config = new AppConfig();
        var service = new EngineMatchService(config);
        var resultTcs = new TaskCompletionSource<EngineMatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.OnMatchEnded += r => resultTcs.TrySetResult(r);

        var timeControl = new EngineMatchTimeControl
        {
            Type = TimeControlType.FixedTimePerMove,
            MoveTimeMs = 10 // GetTimeoutMs adds a fixed +5000ms floor regardless, but keep this small
        };

        // White responds normally; Black hangs on every "go" — the match must stall on
        // Black's first move and come back as EngineError, not a drawn/lost game on the board.
        var matchTask = service.StartMatchAsync(
            FakeEngineFixture.NormalPath, FakeEngineFixture.HangPath,
            "White", "Black", timeControl);

        var completed = await Task.WhenAny(resultTcs.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.Same(resultTcs.Task, completed);

        var result = await resultTcs.Task;
        Assert.Equal(MatchTermination.EngineError, result.Termination);
        Assert.NotEqual(MatchTermination.Stalemate, result.Termination);
        Assert.NotEqual(MatchTermination.Checkmate, result.Termination);

        await matchTask;
        service.Dispose();
    }

    // The match controller disposes its service when a game ends and when the window closes;
    // a game ended by closing got both, and the second Dispose threw (Cancel on a disposed
    // CancellationTokenSource) out of the window's closing.
    [Fact]
    public async Task DisposingTwiceIsHarmless()
    {
        var service = new EngineMatchService(new AppConfig());
        await service.StartMatchAsync(FakeEngineFixture.CrashPath, FakeEngineFixture.CrashPath, "White", "Black",
            new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 });
        service.Dispose();
        service.Dispose();
    }

    [Fact]
    public async Task CrashedOpponentEngine_EndsMatchAsEngineError()
    {
        var config = new AppConfig();
        var service = new EngineMatchService(config);
        var resultTcs = new TaskCompletionSource<EngineMatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.OnMatchEnded += r => resultTcs.TrySetResult(r);

        var timeControl = new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 };

        var matchTask = service.StartMatchAsync(
            FakeEngineFixture.NormalPath, FakeEngineFixture.CrashPath,
            "White", "Black", timeControl);

        var completed = await Task.WhenAny(resultTcs.Task, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.Same(resultTcs.Task, completed);

        var result = await resultTcs.Task;
        Assert.Equal(MatchTermination.EngineError, result.Termination);

        await matchTask;
        service.Dispose();
    }

    /// <summary>
    /// Regression test for a real bug found via live testing of Tournament mode (4 concurrent
    /// matches): StartMatchAsync opened a match-debug log file at a FIXED path
    /// ("match_debug.txt" in the exe directory), outside its own try/catch. StreamWriter opens
    /// with exclusive write access by default, so when multiple EngineMatchService instances
    /// started within the same instant (as Tournament mode's 4 panels do), only the first to
    /// win the race could actually open the file — the other 3 threw IOException before even
    /// reaching engine initialization, and since the exception was outside the try block, it
    /// propagated out of this (fire-and-forget, in production) async method as a silent
    /// unobserved task exception. Symptom: only 1 of 4 tournament boards ever played a move;
    /// Task Manager showed only 2 engine processes (1 match's worth) instead of 8.
    /// Fixed by giving each match's log file a unique name and moving the file-open inside the
    /// try block. This test starts 4 EngineMatchService instances concurrently (mirroring
    /// Tournament mode exactly) and asserts all 4 reach OnMatchEnded normally — before the fix,
    /// this reliably failed with an unhandled IOException on at least one of the 4 tasks.
    /// </summary>
    [Fact]
    public async Task FourConcurrentMatches_AllStartWithoutLogFileCollision()
    {
        var config = new AppConfig();
        var timeControl = new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 };

        var services = Enumerable.Range(0, 4).Select(_ => new EngineMatchService(config)).ToArray();
        var endedTcs = services.Select(_ => new TaskCompletionSource<EngineMatchResult>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        for (int i = 0; i < services.Length; i++)
        {
            var tcs = endedTcs[i];
            services[i].OnMatchEnded += r => tcs.TrySetResult(r);
        }

        // NullMovePath reports no legal move immediately, so each match terminates fast — this
        // test only cares that all 4 survive engine startup without the log-file race, not that
        // a full game plays out.
        var startTasks = services.Select(s => s.StartMatchAsync(
            FakeEngineFixture.NullMovePath, FakeEngineFixture.NullMovePath,
            "White", "Black", timeControl)).ToArray();

        var allEnded = Task.WhenAll(endedTcs.Select(t => t.Task));
        await Task.WhenAny(allEnded, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.True(endedTcs.All(t => t.Task.IsCompletedSuccessfully),
            "Not all 4 concurrent matches reached OnMatchEnded within the timeout — at least one likely died silently during startup.");

        // StartMatchAsync's own task must not have faulted either — that's exactly the shape
        // the original bug took (IOException thrown before the try block).
        await Task.WhenAll(startTasks);

        foreach (var s in services) s.Dispose();
    }

    // Closing the window mid-match disposes the service while its loop is still running on
    // another thread. Dispose closed the match log first, so the loop's next log line threw
    // ObjectDisposedException and the game ended as an engine error (seen in the log once
    // handled exceptions were written to it).
    [Fact]
    public async Task DisposingMidMatchIsAStopNotAnEngineError()
    {
        for (int round = 0; round < 8; round++)
        {
            var service = new EngineMatchService(new AppConfig());
            var moved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var ended = new TaskCompletionSource<EngineMatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            service.OnMovePlayed += (_, _, _, _) => moved.TrySetResult();
            service.OnMatchEnded += r => ended.TrySetResult(r);

            // Black thinks until stopped. (It used to be the normal fake engine, which answers
            // e2e4 for Black too: an illegal move, so when the close came late the match had
            // rightly ended as an engine error already — the test's own flakiness on CI.)
            var match = service.StartMatchAsync(FakeEngineFixture.NormalPath, FakeEngineFixture.HangPath, "White", "Black",
                new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 });
            Assert.Same(moved.Task, await Task.WhenAny(moved.Task, Task.Delay(TimeSpan.FromSeconds(20))));

            await Task.Delay(round * 7); // the window closes at different points of Black's move
            service.Dispose();
            await Task.WhenAny(match, Task.Delay(TimeSpan.FromSeconds(20)));
            if (ended.Task.IsCompleted)
                Assert.NotEqual(MatchTermination.EngineError, (await ended.Task).Termination);
        }
    }

    // The loop checks for the stop at the top of each move; closing the window just after that
    // check took the engines away, the loop found none, and the game ended as an engine error
    // (seen on CI as an occasional failure of the test above). Pinned without the timing: an
    // engine error reported once the match is stopped is a stop.
    [Fact]
    public async Task AnEngineErrorReportedAfterTheStopIsAStop()
    {
        var service = new EngineMatchService(new AppConfig());
        var results = new List<EngineMatchResult>();
        service.OnMatchEnded += r => { lock (results) results.Add(r); };
        var match = service.StartMatchAsync(FakeEngineFixture.HangPath, FakeEngineFixture.HangPath, "White", "Black",
            new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 });
        await Task.Delay(500);
        service.Dispose();
        await Task.WhenAny(match, Task.Delay(TimeSpan.FromSeconds(20)));

        typeof(EngineMatchService).GetMethod("EndMatch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(service, [MatchTermination.EngineError, MatchOutcome.BlackWins]);

        lock (results)
        {
            Assert.NotEmpty(results);
            Assert.All(results, r => Assert.Equal(MatchTermination.UserStopped, r.Termination));
        }
    }

    // Whatever the loop throws once the window has closed (Dispose takes the engines and the
    // cancellation source it is using) went to the catch-all and ended the game as an engine
    // error, bypassing EndMatch. Forced here: the move handler closes the match, then throws.
    [Fact]
    public async Task AnErrorThrownAfterTheStopIsAStop()
    {
        var service = new EngineMatchService(new AppConfig());
        var ended = new TaskCompletionSource<EngineMatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.OnMatchEnded += r => ended.TrySetResult(r);
        service.OnMovePlayed += (_, _, _, _) =>
        {
            service.Dispose();
            throw new ObjectDisposedException("engine");
        };
        var match = service.StartMatchAsync(FakeEngineFixture.NormalPath, FakeEngineFixture.NormalPath, "White", "Black",
            new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 });

        Assert.Same(ended.Task, await Task.WhenAny(ended.Task, Task.Delay(TimeSpan.FromSeconds(20))));
        Assert.Equal(MatchTermination.UserStopped, (await ended.Task).Termination);
        await Task.WhenAny(match, Task.Delay(TimeSpan.FromSeconds(20)));
    }

    // Adjudication reads the evals in centipawns. "+0.29" came out as 28: the
    // pawns were multiplied by 100 and truncated, and 0.29 * 100 is 28.999999999999996.
    [Theory]
    [InlineData("+0.29", 29)]
    [InlineData("+0.57", 57)]
    [InlineData("-2.01", -201)]
    [InlineData("+0.00", 0)]
    [InlineData("Mate in +3", 30000)]
    [InlineData("Mate in -3", -30000)]
    [InlineData("#-2", -30000)]
    public void AdjudicationReadsEvalsToTheCentipawn(string eval, int cp)
        => Assert.Equal(cp, EngineMatchService.ParseEvalCp(eval));

    // A move's eval came only from the annotator, which a tournament runs on the expanded
    // board alone: every other game went into the PGN without evals and was never
    // adjudicated (won positions played on for 100+ moves). The moving engine's own eval
    // is there in every game.
    [Fact]
    public async Task AGameWithoutAnAnnotatorStillGetsTheEnginesEval()
    {
        var service = new EngineMatchService(new AppConfig());
        var firstEval = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.OnMovePlayed += (_, _, _, eval) => firstEval.TrySetResult(eval);

        var match = service.StartMatchAsync(FakeEngineFixture.NormalPath, FakeEngineFixture.HangPath, "White", "Black",
            new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 });
        Assert.Same(firstEval.Task, await Task.WhenAny(firstEval.Task, Task.Delay(TimeSpan.FromSeconds(20))));

        Assert.Equal("+0.15", await firstEval.Task); // the fake's "score cp 15", White to move
        service.Dispose();
        await Task.WhenAny(match, Task.Delay(TimeSpan.FromSeconds(20)));
    }

    // With an annotator running it stays the one judge: the engines' own evals, each from
    // its own point of view, would swing the eval bar, the eval graph and the brilliant-move
    // check from one view to the other move by move.
    // The annotator that never answers stands for a slow one: the service waits only 300 ms
    // for its first result, and then the move carries no eval.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithAnAnnotatorTheMovesEvalIsNeverTheEngines(bool annotatorAnswers)
    {
        using var annotator = new ChessEngineService(new AppConfig());
        await annotator.InitializeAsync(annotatorAnswers ? FakeEngineFixture.NormalPath : FakeEngineFixture.HangPath);

        var service = new EngineMatchService(new AppConfig()) { AnnotatorEngine = annotator };
        var annotatorFirst = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var moveEval = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.OnAnnotatorEvalUpdated += eval => annotatorFirst.TrySetResult(eval);
        // The first move is the only one: Black never answers.
        service.OnMovePlayed += (_, _, _, eval) => moveEval.TrySetResult(eval);

        var match = service.StartMatchAsync(FakeEngineFixture.NormalPath, FakeEngineFixture.HangPath, "White", "Black",
            new EngineMatchTimeControl { Type = TimeControlType.FixedTimePerMove, MoveTimeMs = 10 });
        Assert.Same(moveEval.Task, await Task.WhenAny(moveEval.Task, Task.Delay(TimeSpan.FromSeconds(20))));

        string? reported = await moveEval.Task;
        Assert.NotEqual("+0.15", reported);            // never the moving engine's own view
        if (!annotatorAnswers) Assert.Null(reported);
        // A slow computer can miss the 300 ms with an annotator that does answer, too.
        else if (reported != null) Assert.Equal(await annotatorFirst.Task, reported);
        service.Dispose();
        await Task.WhenAny(match, Task.Delay(TimeSpan.FromSeconds(20)));
    }
}
