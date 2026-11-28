using ChessDroid;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>Pipeline smoke test — confirms the App ProjectReference + FakeUciEngine wiring works end to end.</summary>
public class EngineServiceSmokeTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    [Fact]
    public async Task GetBestMoveAsync_AgainstFakeEngine_ReturnsExpectedMove()
    {
        var config = new AppConfig { EngineResponseTimeoutMs = 5000, MaxEngineRetries = 2 };
        var svc = new ChessEngineService(config);
        try
        {
            await svc.InitializeAsync(FakeEngineFixture.NormalPath);
            Assert.Equal(EngineState.Ready, svc.State);

            var (bestMove, eval, pvs, _, _) = await svc.GetBestMoveAsync(StartFen, depth: 5, multiPV: 2);

            Assert.Equal("e2e4", bestMove);
            Assert.Equal("+0.39", eval);
            Assert.Equal(2, pvs.Count);
        }
        finally
        {
            svc.Dispose();
        }
    }

    // The game-move line: "go depth N searchmoves <move>" restricts the search to that move,
    // so a move outside the top lines (2.f4) still gets an eval and a PV.
    [Fact]
    public async Task GetBestMoveAsync_WithSearchMoves_SearchesOnlyThatMove()
    {
        string log = Path.Combine(Path.GetTempPath(), $"fakeengine-{Guid.NewGuid():N}.log");
        Environment.SetEnvironmentVariable("CHESSDROID_FAKEENGINE_LOG", log);
        var svc = new ChessEngineService(new AppConfig { EngineResponseTimeoutMs = 5000, MaxEngineRetries = 2 });
        try
        {
            await svc.InitializeAsync(FakeEngineFixture.NormalPath);

            var (bestMove, _, pvs, evals, _) = await svc.GetBestMoveAsync(StartFen, depth: 4, multiPV: 1, searchMoves: "f2f4");

            Assert.Equal("f2f4", bestMove);
            Assert.StartsWith("f2f4", pvs[0]);
            Assert.Single(evals);
            Assert.Contains("go depth 4 searchmoves f2f4", File.ReadAllLines(log));
        }
        finally
        {
            svc.Dispose();
            Environment.SetEnvironmentVariable("CHESSDROID_FAKEENGINE_LOG", null);
            try { File.Delete(log); } catch { /* best effort */ }
        }
    }
}
