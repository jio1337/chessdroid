using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Regression test for audit §3.2: DisplayAnalysisResults used to run MovesExplanation /
/// ThreatDetection / DefenseDetection / Brilliant-move detection inline on the UI thread,
/// interleaved with RichTextBox writes. Fixed by splitting it into BuildAnalysisReport (pure
/// compute, runs via Task.Run) and RenderAnalysisReport (RichTextBox-only), wired together by
/// DisplayAnalysisResultsAsync.
///
/// [StaFact] (Xunit.StaFact) only guarantees the test body runs on an STA thread — it does
/// NOT run a WinForms message loop. DisplayAnalysisResultsAsync's Task.Run continuation
/// resumes via WindowsFormsSynchronizationContext.Post, which requires an active message
/// pump (Application.Run) to actually dispatch; without one it deadlocks forever (this is
/// exactly what happened the first time the throwaway verification harness for this fix was
/// written, before it was wrapped in Application.Run). So this test drives its own
/// Application.Run loop on a plain [Fact] thread instead of relying on [StaFact] alone.
/// </summary>
public class AnalysisReportRenderTests
{
    private const string Fen = "r1bqkbnr/pp1ppppp/2n5/2p5/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 2 3";

    [Fact]
    public void DisplayAnalysisResultsAsync_RendersRealContent_AndResumesOnUiThread()
    {
        Exception? failure = null;
        string? text = null;
        bool resumedOnUiThread = false;

        var thread = new Thread(() =>
        {
            var richTextBox = new RichTextBox();
            using var hostForm = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            hostForm.Controls.Add(richTextBox);

            hostForm.Load += async (_, _) =>
            {
                try
                {
                    var config = new AppConfig
                    {
                        ShowMoveQuality = true,
                        ShowThreats = true,
                        ShowWDL = true,
                        PlayStyleEnabled = true,
                        Aggressiveness = 75, // non-balanced -> exercises the "Recommended" section
                        ShowOpeningName = true,
                        ShowBookMoves = true,
                        ShowExplanations = true,
                        ShowBestLine = true,
                        ShowSecondLine = true,
                        ShowThirdLine = true,
                    };

                    var formatter = new ConsoleOutputFormatter(richTextBox, config, MovesExplanation.GenerateMoveExplanation);

                    var pvs = new List<string> { "d7d6 d2d4 c5d4 f3d4", "g8f6 e4e5 f6d5", "e7e6 d2d4 d7d5" };
                    var evals = new List<string> { "+0.45", "+0.20", "-0.10" };
                    var wdl = new WDLInfo(420, 380, 200);

                    int uiThreadId = Environment.CurrentManagedThreadId;

                    await formatter.DisplayAnalysisResultsAsync("d7d6", "+0.45", pvs, evals, Fen,
                        showBestLine: true, showSecondLine: true, showThirdLine: true, wdl, bookMoves: null);

                    resumedOnUiThread = Environment.CurrentManagedThreadId == uiThreadId;
                    text = richTextBox.Text;
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Application.Exit();
                }
            };

            Application.Run(hostForm);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "render test thread did not complete in time");

        Assert.Null(failure);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("+0.45", text);
        Assert.Contains("Style:", text); // Aggressiveness=75, non-balanced -> Recommended section
        // Black to move at +0.45: the header speaks for Black, on the move text's ladder.
        Assert.Contains("(slight disadvantage)", text);
        Assert.True(resumedOnUiThread, "rendering must happen back on the UI thread, not a thread-pool thread");
    }
    // The game's own move outside the top lines (searched with UCI searchmoves) renders as a
    // fourth line, graded against the best line: …a6 at +1.50 vs best +0.45 is an inaccuracy.
    [Fact]
    public void DisplayAnalysisResultsAsync_WithGameMove_RendersGradedGameMoveLine()
    {
        Exception? failure = null;
        string? text = null;

        var thread = new Thread(() =>
        {
            var richTextBox = new RichTextBox();
            using var hostForm = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            hostForm.Controls.Add(richTextBox);

            hostForm.Load += async (_, _) =>
            {
                try
                {
                    var config = new AppConfig { ShowMoveQuality = true, ShowExplanations = true };
                    var formatter = new ConsoleOutputFormatter(richTextBox, config, MovesExplanation.GenerateMoveExplanation);
                    var pvs = new List<string> { "d7d6 d2d4 c5d4 f3d4", "g8f6 e4e5 f6d5", "e7e6 d2d4 d7d5" };
                    var evals = new List<string> { "+0.45", "+0.50", "+0.55" };

                    await formatter.DisplayAnalysisResultsAsync("d7d6", "+0.45", pvs, evals, Fen,
                        showBestLine: true, showSecondLine: true, showThirdLine: true,
                        extraMoves: new[] { new ConsoleOutputFormatter.ExtraMoveLine("a7a6 d2d4 c5d4", "+1.50", IsGameMove: true) });
                    text = richTextBox.Text;
                }
                catch (Exception ex) { failure = ex; }
                finally { Application.Exit(); }
            };

            Application.Run(hostForm);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "render test thread did not complete in time");

        Assert.Null(failure);
        Assert.Contains("▶ Game move:", text);
        Assert.Contains("+1.50 a6", text);
        Assert.Contains("?!", text);
    }
    // Second and third lines are graded whenever they drop enough, not only next to an
    // "only winning move": 12...Nd3+ (+5.00) and 12...Nc2+ (+5.14) next to 12...Qxa8 (+1.06)
    // are blunders though Black is worse either way (Berserk 13 vs Ethereal 14.40, 2026).
    [Fact]
    public void AlternativesThatThrowTheGameAwayAreLabelled()
    {
        Exception? failure = null;
        string? text = null;

        var thread = new Thread(() =>
        {
            var richTextBox = new RichTextBox();
            using var hostForm = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            hostForm.Controls.Add(richTextBox);

            hostForm.Load += async (_, _) =>
            {
                try
                {
                    var config = new AppConfig { ShowMoveQuality = true, ShowExplanations = true };
                    var formatter = new ConsoleOutputFormatter(richTextBox, config, MovesExplanation.GenerateMoveExplanation);
                    const string fen = "R2qkbnr/3b1ppp/1p2p3/1P6/1n6/4PN2/1B1P2PP/1N1QKB1R b Kk - 0 12";
                    var pvs = new List<string>
                    {
                        "d8a8 f1c4 a8e4 c4e2 g8f6 e1g1 f8e7 f3e5 e4b7 d1a4",
                        "b4d3 f1d3 d8a8 e1g1 g8f6 d1c2 f8d6 b2e5 a8b8 e5d6",
                        "b4c2 d1c2 d8a8 f1e2 g8f6 e1g1 f8d6 g1h1 e8g8 c2d3",
                    };
                    var evals = new List<string> { "+1.06", "+5.00", "+5.14" };

                    await formatter.DisplayAnalysisResultsAsync("d8a8", "+1.06", pvs, evals, fen,
                        showBestLine: true, showSecondLine: true, showThirdLine: true);
                    text = richTextBox.Text;
                }
                catch (Exception ex) { failure = ex; }
                finally { Application.Exit(); }
            };

            Application.Run(hostForm);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "render test thread did not complete in time");

        Assert.Null(failure);
        Assert.Contains("BLUNDER loses knight (Bxd3)", text);
        Assert.Contains("BLUNDER loses knight (Qxc2)", text);
    }
    // Continuous mode: the side-engine game-move line joins the live lines (with its quality
    // tag) while it isn't one of them, and disappears once the live search lists it.
    [Fact]
    public void LiveLines_ShowGameMoveOnlyWhileItIsNotAmongThem()
    {
        Exception? failure = null;
        string? shown = null, hidden = null;

        var thread = new Thread(() =>
        {
            var richTextBox = new RichTextBox();
            using var hostForm = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            hostForm.Controls.Add(richTextBox);

            hostForm.Load += (_, _) =>
            {
                try
                {
                    var formatter = new ConsoleOutputFormatter(richTextBox, new AppConfig { ShowMoveQuality = true },
                        MovesExplanation.GenerateMoveExplanation);
                    var evals = new List<string> { "+0.45", "+0.50", "+0.55" };

                    formatter.DisplayLiveLines(Fen, "+0.45",
                        new List<string> { "d7d6 d2d4", "g8f6 e4e5", "e7e6 d2d4" }, evals, null, 20);
                    formatter.SetLiveExtraMoves(Fen, new[] { new ConsoleOutputFormatter.ExtraMoveLine("a7a6 d2d4 c5d4", "+1.50", IsGameMove: true) });
                    shown = richTextBox.Text;

                    formatter.DisplayLiveLines(Fen, "+0.45",
                        new List<string> { "d7d6 d2d4", "a7a6 d2d4", "e7e6 d2d4" }, evals, null, 21);
                    hidden = richTextBox.Text;
                }
                catch (Exception ex) { failure = ex; }
                finally { Application.Exit(); }
            };

            Application.Run(hostForm);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "render test thread did not complete in time");

        Assert.Null(failure);
        Assert.Contains("▶ +1.50", shown);
        Assert.Contains("?!  (game move)", shown);
        Assert.DoesNotContain("(game move)", hidden);
    }
    // A variation the user added (…b2 beside the played …h5) gets its own line, labelled as a
    // variation move, both in the full report and in the live lines.
    [Fact]
    public void VariationMove_IsLabelledApartFromTheGameMove()
    {
        Exception? failure = null;
        string? report = null, live = null;

        var thread = new Thread(() =>
        {
            var richTextBox = new RichTextBox();
            using var hostForm = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            hostForm.Controls.Add(richTextBox);

            hostForm.Load += async (_, _) =>
            {
                try
                {
                    var config = new AppConfig { ShowMoveQuality = true, ShowExplanations = true };
                    var formatter = new ConsoleOutputFormatter(richTextBox, config, MovesExplanation.GenerateMoveExplanation);
                    var pvs = new List<string> { "d7d6 d2d4 c5d4 f3d4", "g8f6 e4e5 f6d5", "e7e6 d2d4 d7d5" };
                    var evals = new List<string> { "+0.45", "+0.50", "+0.55" };
                    var extra = new[]
                    {
                        new ConsoleOutputFormatter.ExtraMoveLine("a7a6 d2d4 c5d4", "+1.50", IsGameMove: true),
                        new ConsoleOutputFormatter.ExtraMoveLine("h7h6 d2d4 c5d4", "+0.90", IsGameMove: false),
                    };

                    await formatter.DisplayAnalysisResultsAsync("d7d6", "+0.45", pvs, evals, Fen,
                        showBestLine: true, showSecondLine: true, showThirdLine: true, extraMoves: extra);
                    report = richTextBox.Text;

                    formatter.DisplayLiveLines(Fen, "+0.45", pvs, evals, null, 20);
                    formatter.SetLiveExtraMoves(Fen, extra);
                    live = richTextBox.Text;
                }
                catch (Exception ex) { failure = ex; }
                finally { Application.Exit(); }
            };

            Application.Run(hostForm);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "render test thread did not complete in time");

        Assert.Null(failure);
        Assert.Contains("▶ Game move:", report);
        Assert.Contains("▷ Variation move:", report);
        Assert.Contains("+0.90 h6", report);
        Assert.Contains("(game move)", live);
        Assert.Contains("▷ +0.90", live);
        Assert.Contains("(variation move)", live);
    }

    // Explanations off (raw fixed-depth view): the game-move line still shows, graded.
    [Fact]
    public void RawResults_WithGameMove_RenderGradedGameMoveLine()
    {
        Exception? failure = null;
        string? text = null;

        var thread = new Thread(() =>
        {
            var richTextBox = new RichTextBox();
            using var hostForm = new Form { WindowState = FormWindowState.Minimized, ShowInTaskbar = false };
            hostForm.Controls.Add(richTextBox);

            hostForm.Load += (_, _) =>
            {
                try
                {
                    var formatter = new ConsoleOutputFormatter(richTextBox, new AppConfig { ShowMoveQuality = true },
                        MovesExplanation.GenerateMoveExplanation);
                    formatter.DisplayAnalysisResultsRaw("d7d6", "+0.45",
                        new List<string> { "d7d6 d2d4", "g8f6 e4e5", "e7e6 d2d4" },
                        new List<string> { "+0.45", "+0.50", "+0.55" }, Fen,
                        showBestLine: true, showSecondLine: true, showThirdLine: true, depth: 15,
                        extraMoves: new[] { new ConsoleOutputFormatter.ExtraMoveLine("a7a6 d2d4 c5d4", "+1.50", IsGameMove: true) });
                    text = richTextBox.Text;
                }
                catch (Exception ex) { failure = ex; }
                finally { Application.Exit(); }
            };

            Application.Run(hostForm);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "render test thread did not complete in time");

        Assert.Null(failure);
        Assert.Contains("▶ Game move:", text);
        Assert.Contains("+1.50 a6", text);
        Assert.Contains("?!", text);
    }
}
