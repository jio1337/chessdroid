// Minimal fake UCI engine used by ChessDroid.Tests.App to verify ChessEngineService /
// EngineMatchService behavior against a real child process, without depending on a real
// chess engine binary being present in CI. Behavior is selected by the exe's own file name
// (ProcessStartInfo in ChessEngineService doesn't pass arguments), so FakeEngineFixture
// copies this build to differently-named files:
//   fakeuciengine.exe         - normal: responds to uci/isready/go depth/go infinite/stop
//   fakeuciengine-hang.exe    - never responds to "go" (simulates a hung engine)
//   fakeuciengine-crash.exe   - exits the process shortly after starting (simulates a crash)
//   fakeuciengine-nullmove.exe - always answers "go" with bestmove 0000 (no legal move)
//   fakeuciengine-dieidle.exe - completes the handshake normally, then exits while idle

string exeName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").ToLowerInvariant();
bool hang = exeName.Contains("hang");
bool crash = exeName.Contains("crash");
bool nullMove = exeName.Contains("nullmove");
bool dieIdle = exeName.Contains("dieidle");

// Optional: when set, every line received on stdin is appended here. Lets tests (e.g. the
// §3.3 setoption-caching regression test) assert on exactly what ChessEngineService sent
// without needing to parse stdout. Set via the test process's own environment before
// starting the engine — inherited by the child process like any other env var.
string? receivedLog = Environment.GetEnvironmentVariable("CHESSDROID_FAKEENGINE_LOG");
void LogReceived(string line)
{
    if (receivedLog == null) return;
    try { File.AppendAllText(receivedLog, line + Environment.NewLine); } catch { /* best effort */ }
}

if (crash)
{
    // Look alive just long enough for the caller to see uciok/readyok, then die.
    Console.Out.WriteLine("id name FakeEngine");
    Console.Out.WriteLine("uciok");
    Console.Out.Flush();
    await Task.Delay(150);
    Environment.Exit(1);
    return;
}

var stdout = Console.Out;
void Send(string s) { stdout.WriteLine(s); stdout.Flush(); }

int multiPvSetting = 1;
bool stopRequested = false;

async Task RunGoDepth(int depth, string? searchMove = null)
{
    stopRequested = false;
    if (hang)
    {
        while (!stopRequested) await Task.Delay(50);
        Send("bestmove 0000");
        return;
    }
    if (nullMove)
    {
        Send("info depth 1 seldepth 1 multipv 1 score cp 0 pv 0000");
        Send("bestmove 0000");
        return;
    }
    for (int d = 1; d <= depth; d++)
    {
        for (int mpv = 1; mpv <= multiPvSetting; mpv++)
        {
            int cp = 25 + d * 3 - mpv; // PV1 always best for white
            string pv = searchMove != null ? $"{searchMove} e7e5" : mpv == 1 ? "e2e4 e7e5" : "d2d4 d7d5";
            Send($"info depth {d} seldepth {d + 2} multipv {mpv} score cp {cp} wdl {500 + d} {300 - d} {200} pv {pv}");
        }
        await Task.Delay(1);
        if (stopRequested) break;
    }
    Send(searchMove != null ? $"bestmove {searchMove}" : "bestmove e2e4 ponder e7e5");
}

async Task RunGoInfinite()
{
    stopRequested = false;
    int d = 0;
    while (!stopRequested)
    {
        d++;
        for (int mpv = 1; mpv <= multiPvSetting; mpv++)
        {
            int cp = 10 + d * 2 - mpv;
            string pv = mpv == 1 ? "g1f3 g8f6" : "c2c4 c7c5";
            Send($"info depth {d} seldepth {d + 1} multipv {mpv} score cp {cp} wdl {480 + d} {310} {210 - d} pv {pv}");
        }
        await Task.Delay(5);
        if (d > 500) break; // safety valve
    }
    Send("bestmove g1f3 ponder g8f6");
}

string? line;
while ((line = Console.In.ReadLine()) != null)
{
    line = line.Trim();
    LogReceived(line);
    if (line == "uci")
    {
        Send("id name FakeEngine");
        Send("id author harness");
        Send("option name UCI_ShowWDL type check default false");
        Send("uciok");
    }
    else if (line == "isready")
    {
        Send("readyok");
        if (dieIdle)
            _ = Task.Run(async () => { await Task.Delay(1000); Environment.Exit(1); });
    }
    else if (line.StartsWith("setoption name MultiPV value"))
    {
        var parts = line.Split(' ');
        if (int.TryParse(parts[^1], out int mpv)) multiPvSetting = mpv;
    }
    else if (line.StartsWith("setoption")) { /* ignore other options */ }
    else if (line.StartsWith("position")) { /* stateless fake */ }
    else if (line.StartsWith("ucinewgame")) { /* ignore */ }
    else if (line.StartsWith("go depth"))
    {
        // "go depth N [searchmoves m1 ...]": answer with the first searched move when given
        var parts = line.Split(' ');
        int depth = parts.Length > 2 && int.TryParse(parts[2], out int dd) ? dd : 5;
        int sm = Array.IndexOf(parts, "searchmoves");
        string? searchMove = sm >= 0 && sm + 1 < parts.Length ? parts[sm + 1] : null;
        _ = Task.Run(() => RunGoDepth(depth, searchMove));
    }
    else if (line.StartsWith("go infinite"))
    {
        _ = Task.Run(RunGoInfinite);
    }
    else if (line.StartsWith("go movetime"))
    {
        var parts = line.Split(' ');
        int ms = int.TryParse(parts[^1], out int m) ? m : 100;
        _ = Task.Run(async () =>
        {
            stopRequested = false;
            if (hang) { while (!stopRequested) await Task.Delay(50); Send("bestmove 0000"); return; }
            await Task.Delay(Math.Min(ms, 50));
            Send("info depth 3 seldepth 3 multipv 1 score cp 15 pv e2e4 e7e5");
            Send(nullMove ? "bestmove 0000" : "bestmove e2e4");
        });
    }
    else if (line == "stop")
    {
        stopRequested = true;
    }
    else if (line == "quit")
    {
        break;
    }
}
