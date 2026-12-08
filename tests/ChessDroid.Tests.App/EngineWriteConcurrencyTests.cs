using ChessDroid;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Commands reach the engine from several places at once (a "stop" from the UI while a search
/// sends "position"/"go", the annotator, the match loop). Two overlapping WriteLineAsync calls
/// on the engine's input threw "The stream is currently in use by a previous operation" and the
/// second command was lost (found in the log once handled exceptions were written to it).
/// </summary>
public class EngineWriteConcurrencyTests
{
    [Fact]
    public async Task ConcurrentCommandsAllReachTheEngine()
    {
        string log = Path.Combine(Path.GetTempPath(), $"fakeengine-{Guid.NewGuid():N}.log");
        Environment.SetEnvironmentVariable("CHESSDROID_FAKEENGINE_LOG", log);
        var svc = new ChessEngineService(new AppConfig { EngineResponseTimeoutMs = 5000, MaxEngineRetries = 2 });
        try
        {
            await svc.InitializeAsync(FakeEngineFixture.NormalPath);
            const int n = 400;
            bool[] sent = await Task.WhenAll(Enumerable.Range(0, n)
                .Select(i => Task.Run(() => svc.SafeWriteLineAsync($"setoption name Probe value {i}"))));

            Assert.All(sent, Assert.True);
            await Task.Delay(500); // let the engine log what it read
            var received = File.ReadAllLines(log).Where(l => l.StartsWith("setoption name Probe", StringComparison.Ordinal)).ToList();
            Assert.Equal(n, received.Count);
        }
        finally
        {
            svc.Dispose();
            try { File.Delete(log); } catch (IOException) { }
        }
    }
}
