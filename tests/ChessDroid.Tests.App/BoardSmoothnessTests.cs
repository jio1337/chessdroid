using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using ChessDroid.Controls;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>The board's animation, the piece sets' cache and what continuous analysis leaves for the window.</summary>
[Collection("Form")]
public sealed class BoardSmoothnessTests : IDisposable
{
    private readonly string _set = "ZzTest" + Guid.NewGuid().ToString("N")[..8];
    private string Folder => Path.Combine(AppContext.BaseDirectory, "Templates", _set);

    public void Dispose()
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
    }

    private void WriteSet(string colour)
    {
        Directory.CreateDirectory(Folder);
        foreach (var (_, stem) in PieceSources.Stems)
            File.WriteAllText(Path.Combine(Folder, stem + ".svg"),
                $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 45 45\"><rect width=\"45\" height=\"45\" fill=\"{colour}\"/></svg>");
    }

    private static Color Middle(Dictionary<char, Bitmap?> set) => set['K']!.GetPixel(20, 20);

    private static void Release(Dictionary<char, Bitmap?> set)
    {
        foreach (var image in set.Values) image?.Dispose();
    }

    // The piece moved a fixed step per timer tick, and ticks come late: 150 ms took 260.
    [Fact]
    public void TheAnimationTakesTheTimeItIsSetTo()
    {
        var times = new List<double>();
        int redraws = 0;
        RunOnForm(async board =>
        {
            board.AnimationDurationMs = 300;
            board.Invalidated += (_, _) => redraws++;
            for (int i = 0; i < 4; i++)
            {
                board.LoadFEN("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1");
                var done = new TaskCompletionSource();
                void Completed(object? s, EventArgs e) => done.TrySetResult();
                board.AnimationCompleted += Completed;
                var clock = Stopwatch.StartNew();
                board.StartAnimation("e2e4");
                await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
                times.Add(clock.Elapsed.TotalMilliseconds);
                board.AnimationCompleted -= Completed;
            }
        });
        Assert.All(times, t => Assert.True(t >= 299, $"ended early: {t:0} ms"));
        Assert.True(times.Min() < 360, "took " + string.Join(", ", times.Select(t => $"{t:0}")) + " ms for 300");
        Assert.True(redraws / 4 >= 25, $"only {redraws / 4} frames each");   // a Forms timer gives at most 19
    }

    // A position loaded halfway (stepping fast) ends the animation there, with no late "completed".
    [Fact]
    public void LoadingAPositionStopsTheAnimation()
    {
        int completed = 0;
        RunOnForm(async board =>
        {
            board.AnimationDurationMs = 100;
            board.AnimationCompleted += (_, _) => completed++;
            board.LoadFEN("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1");
            board.StartAnimation("e2e4");
            await Task.Delay(20);
            board.LoadFEN("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
            await Task.Delay(250);
        });
        Assert.Equal(0, completed);
    }

    [Fact]
    public void APieceSetIsReadOnceForEachSize()
    {
        WriteSet("#ff0000");
        PieceSources? first = null, second = null, other = null;
        var a = PieceImageCache.Get(_set, 40, ref first);
        var b = PieceImageCache.Get(_set, 40, ref second);
        var c = PieceImageCache.Get(_set, 60, ref other);
        Assert.NotNull(first);
        Assert.Null(second);      // from the cache: no file read
        Assert.NotNull(other);    // another size has to be made
        Assert.Equal(12, b.Count);
        Assert.Equal(Middle(a).ToArgb(), Middle(b).ToArgb());
        Assert.Equal(60, c['K']!.Width);

        Release(a);               // each caller owns its copy
        Assert.Equal(Color.Red.ToArgb(), Middle(b).ToArgb());
        Release(b); Release(c);
        first!.Dispose(); other!.Dispose();
    }

    // Someone drawing a set sees the changed file without restarting.
    [Fact]
    public void AnEditedPieceSetIsLoadedAgain()
    {
        WriteSet("#ff0000");
        PieceSources? before = null, after = null;
        Release(PieceImageCache.Get(_set, 40, ref before));
        WriteSet("#0000ff");
        File.SetLastWriteTimeUtc(Path.Combine(Folder, "wK.svg"), DateTime.UtcNow.AddMinutes(1));
        var edited = PieceImageCache.Get(_set, 40, ref after);
        Assert.Equal(Color.Blue.ToArgb(), Middle(edited).ToArgb());
        Release(edited);
        before!.Dispose(); after!.Dispose();
    }

    [Fact]
    public async Task PreloadedSetsAreReady()
    {
        WriteSet("#00ff00");
        PieceImageCache.Preload(new[] { _set, "NoSuchSet" }, 44);
        for (int i = 0; i < 100; i++)
        {
            await Task.Delay(50);
            // Asking before it's ready would make it here; look only once the thread had time.
            if (i < 20) continue;
            PieceSources? sources = null;
            var set = PieceImageCache.Get(_set, 44, ref sources);
            Assert.Null(sources);
            Assert.Equal(Color.Lime.ToArgb(), Middle(set).ToArgb());
            Release(set);
            return;
        }
    }

    // A missing set draws the letters instead: no images, no exception.
    [Fact]
    public void AMissingPieceSetHasNoImages()
    {
        PieceSources? sources = null;
        var set = PieceImageCache.Get("NoSuchSet", 40, ref sources);
        Assert.All(set.Values, Assert.Null);
        sources?.Dispose();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 3)]
    [InlineData(8, 6)]
    [InlineData(16, 12)]
    public void ContinuousAnalysisLeavesThreadsForTheWindow(int processors, int threads)
        => Assert.Equal(threads, ChessEngineService.ContinuousThreads(processors));

    // Behind the window only once continuous analysis runs; a fixed-depth search (engine games) leaves the
    // priority alone. Not always Normal: an engine started below normal, as on CI, inherits that.
    [Fact]
    public async Task ContinuousAnalysisRunsBehindTheWindow()
    {
        const string fen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        using var svc = new ChessEngineService(new AppConfig { EngineResponseTimeoutMs = 5000, MaxEngineRetries = 2 });
        await svc.InitializeAsync(FakeEngineFixture.NormalPath);
        var process = (Process)typeof(ChessEngineService).GetField("engineProcess", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(svc)!;
        var started = process.PriorityClass;
        await svc.GetBestMoveAsync(fen, depth: 5, multiPV: 1);
        process.Refresh();
        Assert.Equal(started, process.PriorityClass);

        using var cts = new CancellationTokenSource();
        var streamed = new TaskCompletionSource();
        var run = svc.RunContinuousAnalysisAsync(fen, 1, (_, _, _, _, _, _) => streamed.TrySetResult(), cts.Token);
        await streamed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        process.Refresh();
        Assert.Equal(ProcessPriorityClass.BelowNormal, process.PriorityClass);
        await cts.CancelAsync();
        await run;
    }

    private static void RunOnForm(Func<ChessBoardControl, Task> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false, Size = new Size(500, 500) };
            var board = new ChessBoardControl { Dock = DockStyle.Fill };
            form.Controls.Add(board);
            form.Shown += async (_, _) =>
            {
                try { await Task.Delay(100); await body(board); }
                catch (Exception ex) { error = ex; }
                finally { form.Close(); }
            };
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "the window did not close");
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
