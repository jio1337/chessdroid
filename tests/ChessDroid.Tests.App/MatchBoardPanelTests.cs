using System.Reflection;
using ChessDroid.Controls;

namespace ChessDroid.Tests.App;

/// <summary>
/// The tournament boards' eval bars got pawns where the bar takes centipawns: +1.50 moved
/// the bar as far as +0.015, so it hardly left the middle. The analysis board's bar
/// multiplied by 100; this one didn't.
/// </summary>
public class MatchBoardPanelTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

    private static (bool mate, int mateIn, double cp) BarAfter(string eval)
    {
        (bool, int, double) result = default;
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                using var panel = new MatchBoardPanel();
                typeof(MatchBoardPanel).GetMethod("ApplyEval", Flags)!.Invoke(panel, [eval]);
                var bar = (EvalBarControl)typeof(MatchBoardPanel).GetField("_evalBar", Flags)!.GetValue(panel)!;
                T F<T>(string name) => (T)typeof(EvalBarControl).GetField(name, Flags)!.GetValue(bar)!;
                result = (F<bool>("isMate"), F<int>("mateIn"), F<double>("_targetEvaluation"));
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
        return result;
    }

    [Theory]
    [InlineData("+1.50", 150)]
    [InlineData("-0.35", -35)]
    [InlineData("+0.00", 0)]
    public void TheEvalBarGetsCentipawns(string eval, double cp)
    {
        var (mate, _, target) = BarAfter(eval);
        Assert.False(mate);
        Assert.Equal(cp, target);
    }

    [Theory]
    [InlineData("Mate in +3", 3)]
    [InlineData("Mate in -2", -2)]
    public void AMateShowsAsAMate(string eval, int mateIn)
    {
        var (mate, n, _) = BarAfter(eval);
        Assert.True(mate);
        Assert.Equal(mateIn, n);
    }

    private static void OnSta(Action body)
    {
        Exception? error = null;
        var t = new Thread(() => { try { body(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new InvalidOperationException(error.Message, error);
    }

    private static T Field<T>(object o, string name)
        => (T)o.GetType().GetField(name, Flags)!.GetValue(o)!;

    // Each game of a series gets a new match service; the annotator was only handed to the
    // one there when the board was expanded, so from the second game on the expanded board
    // got no evals and its bar stayed on the last game's final eval.
    [Fact]
    public void TheNextGameOfTheSeriesKeepsTheAnnotator()
    {
        OnSta(() =>
        {
            using var panel = new MatchBoardPanel();
            using var annotator = new ChessDroid.Services.ChessEngineService(new AppConfig());
            panel.StartSeries(FakeEngineFixture.HangPath, FakeEngineFixture.HangPath, "W", "B",
                new ChessDroid.Models.EngineMatchTimeControl { Type = ChessDroid.Models.TimeControlType.FixedTimePerMove, MoveTimeMs = 10 },
                "", new AppConfig(), gamesTotal: 2, adjudicate: false, updateRatings: false);
            panel.AnnotatorEngine = annotator;

            typeof(MatchBoardPanel).GetMethod("BeginGame", Flags)!.Invoke(panel, null); // the series' next game
            var service = Field<ChessDroid.Services.EngineMatchService>(panel, "_service");
            Assert.Same(annotator, service.AnnotatorEngine);
            panel.StopSeries();
        });
    }

    // The annotator's eval of the final position arrived after the bar was reset for the
    // next game ("M0" left standing).
    [Fact]
    public void AnEvalFromAFinishedGameIsIgnored()
    {
        OnSta(() =>
        {
            using var panel = new MatchBoardPanel();
            int game = Field<int>(panel, "_gameId");
            typeof(MatchBoardPanel).GetMethod("OnAnnotatorEval", Flags)!.Invoke(panel, ["Mate in 0", game - 1]);
            var bar = Field<EvalBarControl>(panel, "_evalBar");
            Assert.False(Field<bool>(bar, "isMate"));
            Assert.Equal(0.0, Field<double>(bar, "_targetEvaluation"));
        });
    }

    // Move times followed the Windows locale ("(1,5s)") beside evals that never do ("+0.32"),
    // and the comma went into the tournament's PGN.
    [Fact]
    public void MoveTimesUseADecimalPointWhateverTheLocale()
    {
        OnSta(() =>
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            using var panel = new MatchBoardPanel();
            int game = Field<int>(panel, "_gameId");
            typeof(MatchBoardPanel).GetMethod("OnMovePlayed", Flags)!.Invoke(panel,
                ["e2e4", "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1", 1500L, "+0.32", game]);
            var moves = Field<List<string>>(panel, "_currentGameMoves");
            Assert.Equal("e4 { +0.32 (1.5s) }", Assert.Single(moves));
        });
    }

    // On a board nobody watches, a move's eval is the moving engine's own; on the bar the
    // two engines' views would take turns. The bar shows the annotator alone.
    [Fact]
    public void TheBarIgnoresTheMovesOwnEval()
    {
        OnSta(() =>
        {
            using var panel = new MatchBoardPanel();
            int game = Field<int>(panel, "_gameId");
            typeof(MatchBoardPanel).GetMethod("OnMovePlayed", Flags)!.Invoke(panel,
                ["e2e4", "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1", 100L, "+3.00", game]);
            var bar = Field<EvalBarControl>(panel, "_evalBar");
            Assert.Equal(0.0, Field<double>(bar, "_targetEvaluation"));
        });
    }
}
