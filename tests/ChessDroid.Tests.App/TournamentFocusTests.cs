using System.Reflection;
using ChessDroid;
using ChessDroid.Controls;
using ChessDroid.Models;

namespace ChessDroid.Tests.App;

/// <summary>
/// When the expanded board's series ended, the tournament forgot which board was expanded
/// but the board stayed expanded: the next board clicked expanded beside it, and the old
/// one kept its move list and eval bar squeezed into its small cell.
/// </summary>
public class TournamentFocusTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void OnlyOneBoardIsExpandedAfterTheWatchedSeriesEnds()
    {
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                using var form = new TournamentForm(new AppConfig());
                var type = typeof(TournamentForm);
                var panels = (MatchBoardPanel[])type.GetField("_panels", Flags)!.GetValue(form)!;
                type.GetField("_finished", Flags)!.SetValue(form, true); // no results file

                void Focus(MatchBoardPanel p) => type.GetMethod("FocusPanel", Flags)!.Invoke(form, [p]);

                Focus(panels[1]);
                type.GetMethod("OnSeriesEnded", Flags)!.Invoke(form,
                    [panels[1], new TournamentStanding(), new TournamentStanding()]);
                Focus(panels[0]);

                Assert.Equal([true, false, false, false], panels.Select(p => p.IsExpanded));
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw new InvalidOperationException(error.Message, error);
    }
}
