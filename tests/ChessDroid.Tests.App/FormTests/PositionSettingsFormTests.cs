using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Setting up a position (Edit Position, Load FEN, Copy FEN, the Chess960 browser) and the
/// board options the saved settings and Settings apply, in the real main window. Written
/// against the code before these moved out of the form, and passing on both. No engine:
/// runs on CI.
/// </summary>
[Collection("Form")]
public sealed class PositionSettingsFormTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string KingPawn = "8/8/8/4k3/8/8/4P3/4K3 w - - 0 1";
    private const string Fen960 = "rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1";

    // What the board shows for these settings (the driver's BoardOptions format).
    private static string Expected(AppConfig c, bool mono)
        => $"labels={c.ShowSquareLabels} noCoords={!c.ShowCoordinates} lastMove={c.ShowLastMoveHighlight} legal={c.ShowLegalMoves} " +
           $"movement={c.MovementMode} anim={c.AnimationDurationMs} mono={mono} gradient={c.GradientBoard} " +
           $"vignette={c.BoardVignette}/{c.VignetteAlpha} glow={c.PieceGlow} frame={c.BoardFrame}/{c.BoardFrameWidth}/{ColorTranslator.FromHtml(c.BoardFrameColor).ToArgb()} " +
           $"squares={ColorTranslator.FromHtml(c.LightSquareColor).ToArgb()}/{ColorTranslator.FromHtml(c.DarkSquareColor).ToArgb()}";

    // ── Setting up a position ───────────────────────────────────────────

    [Fact]
    public void EditPositionPutsTheEditedPositionOnTheBoard() => FormTestHost.Run(async d =>
    {
        d.LoadFen(KingPawn);
        d.UserMove("e2e4");
        d.EditPosition("btnStartPos", apply: true);
        await FormDriver.WaitUntil(() => d.Status != "Restarting engine...", "the engine restart");
        Assert.Equal(StartFen.Split(' ')[0], d.Fen.Split(' ')[0]);
        Assert.Equal(d.Fen, d.StartFen);                       // a new game from it
        Assert.Empty(d.MoveListRows);
        Assert.Equal(d.Fen, d.FenBox);
        Assert.Equal("White to move", d.TurnLabel);
    });

    [Fact]
    public void ACancelledEditLeavesTheBoard() => FormTestHost.Run(d =>
    {
        d.LoadFen(KingPawn);
        d.EditPosition("btnClear", apply: false);
        Assert.Equal(KingPawn, d.Fen);
        Assert.Equal("Position loaded from FEN", d.Status);
    });

    [Fact]
    public void TheEditorWaitsForAChess960Game() => FormTestHost.Run(d =>
    {
        d.LoadFen(Fen960);
        Assert.False(d.ClickShowsADialog("Edit Position"));
        Assert.Equal("Position Editor doesn't support Chess 960 positions yet", d.Status);
    });

    // Load FEN accepted any text: "not a fen" put a board of "not5/8/..." up, started the
    // game from the text itself and switched Chess960 on.
    [Fact]
    public void AnUnreadableFenIsReportedAndTheBoardKept() => FormTestHost.Run(d =>
    {
        d.LoadFen(KingPawn);
        d.LoadFen("not a fen");
        Assert.Equal("Invalid FEN: the board needs 8 ranks separated by '/'", d.Status);
        Assert.Equal(KingPawn, d.Fen);
        Assert.Equal(KingPawn, d.StartFen);                    // the game too
        Assert.False(d.Is960);
    });

    // The clipboard can be busy for a moment: right after a copy, clipboard history or another
    // program reads it. GetText then returns "" (no exception) and setting it throws, so each
    // touch is retried for up to two seconds. (Without this the test failed now and then.)
    private static T WithClipboard<T>(Func<T> read, Func<T, bool> done)
    {
        T value = default!;
        for (int i = 0; i < 40; i++)
        {
            try { value = read(); if (done(value)) return value; }
            catch (System.Runtime.InteropServices.ExternalException) { }
            Thread.Sleep(50);
        }
        return value;
    }

    private static string ReadClipboard() => WithClipboard(Clipboard.GetText, text => text.Length > 0);

    [Fact]
    public void CopyFenPutsThePositionOnTheClipboard() => FormTestHost.Run(d =>
    {
        string before = WithClipboard(() => Clipboard.ContainsText() ? Clipboard.GetText() : "", _ => true);
        try
        {
            d.LoadFen(KingPawn);
            d.Click("Copy FEN");
            Assert.Equal("FEN copied to clipboard", d.Status);
            Assert.Equal(KingPawn, ReadClipboard());
        }
        finally
        {
            // Give back what was there; best effort, not what this test checks.
            WithClipboard(() =>
            {
                if (before.Length > 0) Clipboard.SetText(before); else Clipboard.Clear();
                return true;
            }, ok => ok);
        }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr owner);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [Fact]
    public void CopyFenWhileAnotherProgramHoldsTheClipboardSaysSo() => FormTestHost.Run(d =>
    {
        // Another thread opens the clipboard and keeps it, as a clipboard manager or a
        // remote-desktop session can. Copy FEN used to throw out of the click.
        using var opened = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        bool held = false;
        var holder = new Thread(() =>
        {
            // Another program may have it this instant (clipboard history reads it after
            // every copy): keep trying until it's ours.
            for (int i = 0; i < 3000 && !(held = OpenClipboard(IntPtr.Zero)); i++) Thread.Sleep(1);
            opened.Set();
            release.Wait();
            if (held) CloseClipboard();
        });
        holder.Start();
        try
        {
            opened.Wait();
            Assert.True(held, "the test couldn't take the clipboard to hold it");
            d.LoadFen(KingPawn);
            d.Click("Copy FEN");
            Assert.Equal("Couldn't copy the FEN: another program is using the clipboard", d.Status);
        }
        finally
        {
            release.Set();
            holder.Join();
        }
    });

    [Fact]
    public void TheChess960BrowserStartsAGameAndKnowsItsPosition() => FormTestHost.Run(async d =>
    {
        d.ImportPgn("[White \"Ann\"]\n[Black \"Ben\"]\n[Result \"*\"]\n\n1. e4 e5 *\n");
        Assert.DoesNotContain("current", d.Chess960BrowserTitle(), StringComparison.Ordinal);

        await d.PickChess960Async(100);
        Assert.Equal("Chess 960 — Position 100 (SP-100)", d.Status);
        Assert.True(d.Is960 && d.BadgeVisible);
        Assert.Empty(d.MoveListRows);
        Assert.Equal(((string?)null, (string?)null), d.PlayerLabels);
        Assert.Equal(Chess960Service.GetStartFen(100), d.FenBox);
        Assert.EndsWith("(current: 100)", d.Chess960BrowserTitle(), StringComparison.Ordinal);
    });

    [Fact]
    public void Chess960VsBotWithNoEngineSaysSo() => FormTestHost.Run(async d =>
    {
        await d.PickChess960Async(7, vsBot: true);
        await FormDriver.WaitUntil(() => d.Status == "No engine configured — click ⚙ to set up", "the message");
        Assert.True(d.Is960);
        Assert.False(d.BotActive);
    });

    [Fact]
    public void PlayBotWithNoEngineSaysSo() => FormTestHost.Run(d =>
    {
        Assert.False(d.ClickShowsADialog("Play Bot"));
        Assert.Equal("No engine configured — click ⚙ to set up", d.Status);
    });

    [Fact]
    public void ControlFFlipsTheBoardWhileFlipDoes() => FormTestHost.Run(d =>
    {
        Assert.True(d.Key(Keys.F | Keys.Control));
        Assert.True(d.BoardFlipped);
        d.Click("Training");                                   // Flip is off in Training
        Assert.False(d.Key(Keys.F | Keys.Control));
        Assert.True(d.BoardFlipped);
    });

    // ── Board options ───────────────────────────────────────────────────

    [Fact]
    public void TheBoardStartsWithTheSavedOptions() => FormTestHost.Run(c =>
    {
        c.ShowSquareLabels = true; c.ShowCoordinates = false; c.ShowLastMoveHighlight = false; c.ShowLegalMoves = false;
        c.MovementMode = "Click"; c.AnimationDurationMs = 300; c.MonochromeBoard = true; c.GradientBoard = true;
        c.BoardVignette = true; c.VignetteAlpha = 50; c.PieceGlow = true; c.BoardFrame = true; c.BoardFrameWidth = 12;
        c.BoardFrameColor = "#112233"; c.LightSquareColor = "#EEEEEE"; c.DarkSquareColor = "#445566";
    }, d =>
    {
        Assert.Equal(Expected(d.Config, mono: true), d.BoardOptions);
    });

    [Fact]
    public void AnUnreadableFrameColourFallsBackToBrown() => FormTestHost.Run(c => { c.BoardFrameColor = "not a colour"; }, d =>
    {
        Assert.Contains($"/{Color.FromArgb(80, 50, 25).ToArgb()} ", d.BoardOptions, StringComparison.Ordinal);
    });

    [Fact]
    public void ThePlayerLabelsAndStripsFollowTheTheme() => FormTestHost.Run(d =>
    {
        int dark = Color.FromArgb(200, 200, 200).ToArgb(), light = Color.FromArgb(70, 70, 70).ToArgb();
        Assert.Equal((dark, true), d.StripLook(top: true));
        d.SetTheme("Light");
        Assert.Equal((light, light), d.PlayerLabelColors);
        Assert.Equal((light, false), d.StripLook(top: true));
        Assert.Equal((light, false), d.StripLook(top: false));
        d.SetTheme("Dark");
        Assert.Equal((dark, dark), d.PlayerLabelColors);
        Assert.Equal((dark, true), d.StripLook(top: false));
    });

    [Fact]
    public void TheEvalGraphStartsAsSet() => FormTestHost.Run(c => { c.ShowEvalGraph = false; }, d =>
    {
        Assert.False(d.ShownFlag("_evalGraph"));
    });

    [Fact]
    public void SettingsApplyTheConsoleFontAndBoardColours() => FormTestHost.Run(async d =>
    {
        var preset = SettingsForm.ColorPresets[2];
        d.Config.ConsoleFontSize = 13f;
        d.Config.LightSquareColor = preset.Light;
        d.Config.DarkSquareColor = preset.Dark;
        await d.ApplySettingsAsync(_ => { });
        Assert.Equal(13f, d.MoveListFontSize);
        Assert.True(d.MoveListFontUsable);
        Assert.Equal(2, d.BoardColorPicked);                   // the picker shows the preset
    });

    [Fact]
    public void SettingsChangeTheBoardOptions() => FormTestHost.Run(async d =>
    {
        bool mono = d.BoardMonochrome;
        await d.ApplySettingsAsync(get =>
        {
            ((CheckBox)get("chkSquareLabels")).Checked ^= true;
            ((CheckBox)get("chkCoordinates")).Checked ^= true;
            ((CheckBox)get("chkLastMoveHighlight")).Checked ^= true;
            ((CheckBox)get("chkShowLegalMoves")).Checked ^= true;
            ((NumericUpDown)get("numAnimationMs")).Value = 250;
            ((CheckBox)get("chkGradient")).Checked ^= true;
            ((CheckBox)get("chkVignette")).Checked ^= true;
            ((CheckBox)get("chkPieceGlow")).Checked ^= true;
            ((CheckBox)get("chkBoardFrame")).Checked ^= true;
        });
        Assert.Equal(250, d.Config.AnimationDurationMs);
        Assert.Equal(Expected(d.Config, mono), d.BoardOptions);
    });
}
