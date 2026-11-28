using ChessDroid;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// The side engine continuous analysis uses for game/variation-move searches: started once and
/// reused, replaced when the engine changes or dies, one start at a time, and never left running
/// (or started) after the host is disposed. Runs against real FakeUciEngine processes.
/// </summary>
public class SideEngineHostTests
{
    private static AppConfig Config() => new() { EngineResponseTimeoutMs = 5000, MaxEngineRetries = 2 };

    // Counts the engines the host creates and keeps them, so the test can check each one's process.
    private sealed class CountingFactory
    {
        public readonly List<ChessEngineService> Created = new();
        public ChessEngineService Create()
        {
            var e = new ChessEngineService(Config());
            lock (Created) Created.Add(e);
            return e;
        }
    }

    [Fact]
    public async Task SecondRequest_ReusesTheRunningEngine()
    {
        var factory = new CountingFactory();
        using var host = new SideEngineHost(factory.Create);

        var first = await host.GetAsync(FakeEngineFixture.NormalPath);
        var second = await host.GetAsync(FakeEngineFixture.NormalPath);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Single(factory.Created);
        Assert.Equal(EngineState.Ready, first!.State);
    }

    [Fact]
    public async Task DifferentEngine_ReplacesAndStopsTheOldOne()
    {
        var factory = new CountingFactory();
        using var host = new SideEngineHost(factory.Create);

        var normal = await host.GetAsync(FakeEngineFixture.NormalPath);
        var other = await host.GetAsync(FakeEngineFixture.NullMovePath);

        Assert.NotNull(normal);
        Assert.NotNull(other);
        Assert.NotSame(normal, other);
        Assert.False(normal!.IsEngineAlive());
        Assert.True(other!.IsEngineAlive());
    }

    [Fact]
    public async Task EngineThatDies_IsNotHandedOutAgain()
    {
        // fakeuciengine-crash answers uciok, then exits.
        var factory = new CountingFactory();
        using var host = new SideEngineHost(factory.Create);

        var crashed = await host.GetAsync(FakeEngineFixture.CrashPath);
        await Task.Delay(500); // whatever init made of it, the process is gone by now
        var again = await host.GetAsync(FakeEngineFixture.CrashPath);

        Assert.All(new[] { crashed, again }, e => Assert.True(e == null || e.IsEngineAlive()));
        Assert.All(factory.Created.Where(e => e != again), e => Assert.False(e.IsEngineAlive()));

        // And a working engine still starts afterwards.
        var normal = await host.GetAsync(FakeEngineFixture.NormalPath);
        Assert.NotNull(normal);
        Assert.True(normal!.IsEngineAlive());
    }

    [Fact]
    public async Task EngineThatExitedWhileIdle_IsRestarted()
    {
        // A dead engine that never failed a command still reports Ready; the host must notice
        // the process is gone instead of handing it out again.
        var factory = new CountingFactory();
        using var host = new SideEngineHost(factory.Create);

        var first = await host.GetAsync(FakeEngineFixture.DieIdlePath);
        Assert.NotNull(first);
        for (int i = 0; i < 50 && first!.IsEngineAlive(); i++) await Task.Delay(100);
        Assert.False(first!.IsEngineAlive());
        Assert.Equal(EngineState.Ready, first.State);

        var second = await host.GetAsync(FakeEngineFixture.DieIdlePath);

        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.True(second!.IsEngineAlive());
    }

    [Fact]
    public async Task ConcurrentRequests_StartOneEngine()
    {
        var factory = new CountingFactory();
        using var host = new SideEngineHost(factory.Create);

        var results = await Task.WhenAll(
            host.GetAsync(FakeEngineFixture.NormalPath),
            host.GetAsync(FakeEngineFixture.NormalPath),
            host.GetAsync(FakeEngineFixture.NormalPath));

        Assert.Single(factory.Created);
        Assert.All(results, r => Assert.Same(results[0], r));
    }

    [Fact]
    public async Task Dispose_StopsTheEngine_AndNoneStartsAfterwards()
    {
        var factory = new CountingFactory();
        var host = new SideEngineHost(factory.Create);

        var engine = await host.GetAsync(FakeEngineFixture.NormalPath);
        host.Dispose();

        Assert.NotNull(engine);
        Assert.False(engine!.IsEngineAlive());
        Assert.Null(await host.GetAsync(FakeEngineFixture.NormalPath));
        Assert.Single(factory.Created);
    }

    [Fact]
    public async Task DisposeWhileStarting_LeavesNoProcessBehind()
    {
        // The form closes while a live search is still starting the side engine.
        var factory = new CountingFactory();
        var host = new SideEngineHost(factory.Create);

        var pending = host.GetAsync(FakeEngineFixture.NormalPath);
        host.Dispose();
        var result = await pending;

        Assert.Null(result);
        Assert.All(factory.Created, e => Assert.False(e.IsEngineAlive()));
    }
}
