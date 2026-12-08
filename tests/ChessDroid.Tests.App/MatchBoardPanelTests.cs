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
}
