using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Engine matches from a Chess960 position never told the engines to play Chess960, so they
/// sent castling as "king to g1" (d1g1) instead of king-takes-rook (d1h1). With the king on
/// d1 and the rook on h1, the match board read d1g1 as a plain king move: the king jumped to
/// g1, the rook stayed on h1, and the game went on from a corrupted position. The match now
/// sets UCI_Chess960 and keeps its position in the same GameSession as the analysis board.
/// Runs real Stockfish 18 from the repo's Engines folder.
/// </summary>
public class EngineMatchChess960Tests
{
    // Taken from a real match: White (king d1, rook h1) castled kingside here.
    private const string BeforeCastle = "r2kqbnr/pb1p2pp/1p6/3pPp2/2Pp4/3B4/PP1BQPPP/RN1K3R w HAha - 0 11";

    [Fact]
    public async Task CastlingOntoAnEmptySquareMovesKingAndRook()
    {
        var (move, fen) = await FirstMoveAsync(BeforeCastle, chess960: true);

        Assert.Equal("d1h1", move);
        Assert.Equal("RN3RK1", fen.Split(' ')[0].Split('/')[7]);
        Assert.Equal("ah", fen.Split(' ')[2]);
    }

    [Fact]
    public async Task StandardMatchMovesAreUnchanged()
    {
        const string start = "r3k2r/ppp2ppp/2n1bn2/3pp3/3PP3/2N1BN2/PPP2PPP/R3K2R w KQkq - 0 1";
        var (move, fen) = await FirstMoveAsync(start, chess960: false);

        var expected = new GameSession();
        expected.LoadFen(start);
        Assert.Contains(move, expected.GetAllLegalMovesUci());
        expected.ExecuteMove(move);
        Assert.Equal(expected.GetFen(), fen);
    }

    private static async Task<(string Move, string Fen)> FirstMoveAsync(string startFen, bool chess960)
    {
        string engine = Path.Combine(RepoRoot(), "src", "ChessDroid.App", "Engines", "stockfish18.exe");
        using var svc = new EngineMatchService(new AppConfig());
        var first = new TaskCompletionSource<(string, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        svc.OnMovePlayed += (uci, fen, _, _) => { if (first.TrySetResult((uci, fen))) svc.StopMatch(); };
        svc.OnMatchEnded += _ => ended.TrySetResult();

        var tc = new EngineMatchTimeControl { Type = TimeControlType.FixedDepth, Depth = 7 };
        _ = svc.StartMatchAsync(engine, engine, "white", "black", tc, startFen, chess960);

        var result = await first.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return result;
    }

    internal static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "tests", "ChessDroid.Tests.App"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
