namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// The main window's layout in the real form: the three panels and their splitters, the
/// board with its eval bar, material strips and player labels, the toolbar, and the piece-set
/// and board-colour pickers. Written before the layout code was moved out of the form.
/// </summary>
[Collection("Form")]
public class LayoutFormTests
{
    private static readonly string[] Layouts = { "BMA", "BAM", "MBA", "MAB", "ABM", "AMB" };

    private static Task SetLayout(FormDriver d, string code)
        => d.ApplySettingsAsync(get => ((ComboBox)get("cmbPanelLayout")).SelectedIndex = Array.IndexOf(Layouts, code));

    /// <summary>The board, eval bar, strips and labels fit together as one group.</summary>
    private static void AssertBoardGroup(FormDriver d, bool evalBar, bool strips)
    {
        var board = d.BoundsOf("boardControl");
        Assert.Equal(board.Width, board.Height);
        Assert.True(board.Width >= 300, "board " + board);

        Assert.Equal(evalBar, d.ShownFlag("evalBar"));
        if (evalBar)
        {
            var bar = d.BoundsOf("evalBar");
            Assert.Equal((board.Top, board.Height, 24), (bar.Top, bar.Height, bar.Width));
            Assert.Equal(board.Left - 8, bar.Right);
        }

        Assert.Equal(strips, d.ShownFlag("_materialTop"));
        Assert.Equal(strips, d.ShownFlag("_materialBottom"));
        if (strips)
        {
            var top = d.BoundsOf("_materialTop");
            var bottom = d.BoundsOf("_materialBottom");
            Assert.Equal((board.Left, board.Width, 22), (top.Left, top.Width, top.Height));
            Assert.Equal(board.Top - 2, top.Bottom);
            Assert.Equal((board.Left, board.Width, 22), (bottom.Left, bottom.Width, bottom.Height));
            Assert.Equal(board.Bottom + 2, bottom.Top);
        }
    }

    [Fact]
    public void TheThreePanelsFollowTheLayoutSetting() => FormTestHost.Run(async d =>
    {
        Assert.Equal("BMA", d.PanelOrder);
        AssertBoardGroup(d, evalBar: true, strips: true);
        foreach (var code in Layouts.Skip(1).Append("BMA"))
        {
            await SetLayout(d, code);
            Assert.Equal(code, d.PanelOrder);
            Assert.Equal(code, d.Config.PanelLayout);
            AssertBoardGroup(d, evalBar: true, strips: true);
        }
    });

    [Fact]
    public void TheEvalBarAndStripsSettingsShowAndHideThem() => FormTestHost.Run(async d =>
    {
        var before = d.BoundsOf("boardControl");
        await d.ApplySettingsAsync(get => ((CheckBox)get("chkEvalBar")).Checked = false);
        AssertBoardGroup(d, evalBar: false, strips: true);
        await d.ApplySettingsAsync(get => ((CheckBox)get("chkMaterialStrips")).Checked = false);
        AssertBoardGroup(d, evalBar: false, strips: false);
        Assert.True(d.BoundsOf("boardControl").Width >= before.Width);   // the room goes to the board
        await d.ApplySettingsAsync(get =>
        {
            ((CheckBox)get("chkEvalBar")).Checked = true;
            ((CheckBox)get("chkMaterialStrips")).Checked = true;
        });
        AssertBoardGroup(d, evalBar: true, strips: true);
        Assert.Equal(before, d.BoundsOf("boardControl"));
    });

    [Fact]
    public void ThePlayerLabelsSitOnTheStripOfTheirSide() => FormTestHost.Run(d =>
    {
        var top = d.BoundsOf("_materialTop");
        var bottom = d.BoundsOf("_materialBottom");
        Assert.Equal(top.Top, d.BoundsOf("_lblBlackEngineInfo").Top);
        Assert.Equal(bottom.Top, d.BoundsOf("_lblWhiteEngineInfo").Top);
        Assert.Equal(top.Right, d.BoundsOf("_lblBlackEngineInfo").Right);   // right-aligned on the strip

        d.Click("Flip");                                       // White now at the top
        Assert.Equal(top.Top, d.BoundsOf("_lblWhiteEngineInfo").Top);
        Assert.Equal(bottom.Top, d.BoundsOf("_lblBlackEngineInfo").Top);
    });

    [Fact]
    public void AResizedWindowResizesTheBoard() => FormTestHost.Run(d =>
    {
        d.SetWindowSize(700, 420);                             // never below 300
        Assert.Equal(300, d.BoundsOf("boardControl").Width);

        // Sizes that fit a 1024x768 screen (CI's): Windows caps a window at the screen, so
        // larger ones would all come out the same. A wide board panel leaves the height to
        // decide the board's size.
        d.SetWindowSize(1020, 600);
        d.MoveSplitter(outer: true, 700);
        int small = d.BoundsOf("boardControl").Width;
        d.SetWindowSize(1020, 760);
        int large = d.BoundsOf("boardControl").Width;
        Assert.True(large > small, $"{small} -> {large}");
        AssertBoardGroup(d, evalBar: true, strips: true);
    });

    [Fact]
    public void MovedSplittersAreRemembered() => FormTestHost.Run(d =>
    {
        d.MoveSplitter(outer: true, 620);
        Assert.Equal(620, d.Config.BoardSplitterDistance);
        int inner = d.SplitterDistance(outer: false) - 20;
        d.MoveSplitter(outer: false, inner);
        Assert.Equal(inner, d.Config.SplitterDistance);
    });

    // Switching to a layout with another panel on the left moved the splitters for it, and
    // that was saved as the board's widths: back on the board-first layout, the board's
    // panel came back squeezed to the other panel's width.
    [Fact]
    public void TheBoardsWidthsComeBackWithItsLayout() => FormTestHost.Run(async d =>
    {
        d.MoveSplitter(outer: true, 620);
        int inner = d.SplitterDistance(outer: false) - 20;
        d.MoveSplitter(outer: false, inner);

        await SetLayout(d, "MBA");
        Assert.Equal(200, d.SplitterDistance(outer: true));   // the move list, at its panel's minimum
        await SetLayout(d, "BMA");
        Assert.Equal(620, d.SplitterDistance(outer: true));
        Assert.Equal(inner, d.SplitterDistance(outer: false));
        Assert.Equal((620, inner), (d.Config.BoardSplitterDistance, d.Config.SplitterDistance));
    });

    [Fact]
    public void TheChess960BadgeShowsOnlyInChess960AndTheTurnLabelGivesWayWhenNarrow() => FormTestHost.Run(d =>
    {
        Assert.False(d.ShownFlag("lblChess960Badge"));
        d.LoadFen("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1");
        Assert.True(d.ShownFlag("lblChess960Badge"));
        Assert.True(d.BoundsOf("lblChess960Badge").Left > d.BoundsOf("btnStats").Right);
        d.Click("New Game");
        Assert.False(d.ShownFlag("lblChess960Badge"));

        Assert.True(d.ShownFlag("lblTurn"));
        d.MoveSplitter(outer: true, 1200);                     // squeeze the toolbar's panel
        d.MoveSplitter(outer: false, 60);
        d.SetWindowSize(900, 700);
        Assert.False(d.ShownFlag("lblTurn") && d.BoundsOf("lblTurn").Right > d.BoundsOf("cmbBoardColor").Left);
    });

    private static readonly string[] BoardButtons = { "btnNewGame", "btnFlipBoard", "btnTakeBack", "btnPrevMove", "btnNextMove", "btnAutoPlay", "btnPlayBot" };
    private static readonly int[] BoardButtonGaps = { 4, 4, 4, 2, 2, 4 };
    private static readonly string[] Launchers = { "btnEditPosition", "btnTraining", "btnMatch", "btnTournament", "btnChess960", "btnStats" };

    [Fact]
    public void TheToolbarRowsFitItsWidth() => FormTestHost.Run(d =>
    {
        foreach (var size in new[] { new Size(1400, 900), new Size(1700, 1000) })
        {
            d.SetWindowSize(size.Width, size.Height);
            int w = d.LocalBoundsOf("pnlBoardControls").Width;

            // Row 1: the pickers at the right.
            var pieces = d.LocalBoundsOf("cmbPieces");
            Assert.Equal((w - 4, 0, 95), (pieces.Right, pieces.Top, pieces.Width));
            var colors = d.LocalBoundsOf("cmbBoardColor");
            Assert.Equal((d.LocalBoundsOf("lblPieces").Left - 4, 110), (colors.Right, colors.Width));
            Assert.Equal(new Point(4, 3), d.LocalBoundsOf("lblTurn").Location);

            // Row 2: the board's buttons, then the launchers; 40 x 28 each.
            void Row(string[] buttons, int[] gaps, int y)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    var b = d.LocalBoundsOf(buttons[i]);
                    int x = i == 0 ? 4 : d.LocalBoundsOf(buttons[i - 1]).Right + gaps[i - 1];
                    Assert.Equal(new Rectangle(x, y, 40, 28), b);
                }
            }
            Row(BoardButtons, BoardButtonGaps, 28);
            Row(Launchers, Launchers.Select(_ => 4).ToArray(), 60);

            // Row 3: FEN box filling the width, then Load, Copy and Settings.
            Assert.Equal(new Point(4, 94), d.LocalBoundsOf("lblFen").Location);
            var fen = d.LocalBoundsOf("txtFen");
            Assert.Equal((39, 91, w - 4 - 35 - 100 - 28 - 16), (fen.X, fen.Y, fen.Width));
            var load = d.LocalBoundsOf("btnLoadFen");
            var copy = d.LocalBoundsOf("btnCopyFen");
            Assert.Equal((fen.Right + 4, 91, 50), (load.X, load.Y, load.Width));
            Assert.Equal((load.Right + 4, 91, 50), (copy.X, copy.Y, copy.Width));
            Assert.Equal(new Point(copy.Right + 4, 91), d.LocalBoundsOf("btnSettings").Location);

            // Row 4: the status line across the width.
            var status = d.LocalBoundsOf("lblStatus");
            Assert.Equal((4, 121, w - 8), (status.X, status.Y, status.Width));
        }

        // The Chess960 badge stays through a resize.
        d.LoadFen("rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1");
        d.SetWindowSize(1400, 900);
        Assert.True(d.ShownFlag("lblChess960Badge"));
    });

    [Fact]
    public void TheStripsShowTheCapturedPiecesAndTheLead() => FormTestHost.Run(d =>
    {
        // White has taken a pawn, a knight and a bishop; Black a pawn and a bishop.
        d.LoadFen("r1bqk2r/ppppp1pp/5n2/8/8/8/PP1PPPPP/RN1QKBNR w KQkq - 0 1");
        Assert.Equal(("PB", 0, "pnb", 3), d.MaterialStrips);     // top: Black's captures, bottom: White's
        d.Click("Flip");
        Assert.Equal(("pnb", 3, "PB", 0), d.MaterialStrips);
        d.Click("Flip");

        d.UserMove("d1a4");                                    // no capture: nothing changes
        Assert.Equal(("PB", 0, "pnb", 3), d.MaterialStrips);
        d.UserMove("f6e4");
        d.UserMove("a4a7");                                    // White takes a pawn
        Assert.Equal(("PB", 0, "ppnb", 4), d.MaterialStrips);
        d.Click("Previous");
        Assert.Equal(("PB", 0, "pnb", 3), d.MaterialStrips);
    });

    [Fact]
    public void TheBoardColourPickerSetsAndRemembersTheColours() => FormTestHost.Run(d =>
    {
        Assert.Equal(SettingsForm.ColorPresets.Length + 3, d.BoardColorChoices.Count);
        Assert.Equal(0, d.BoardColorPicked);                   // Brown, the default

        d.PickBoardColor(1);                                   // Green
        var (_, light, dark) = SettingsForm.ColorPresets[1];
        Assert.Equal((ColorTranslator.FromHtml(light), ColorTranslator.FromHtml(dark), false, false, false), d.BoardColors);
        Assert.Equal((light, dark), (d.Config.LightSquareColor, d.Config.DarkSquareColor));

        int rainbow = SettingsForm.ColorPresets.Length;
        d.PickBoardColor(rainbow);
        Assert.True(d.BoardColors.rainbow);
        d.PickBoardColor(rainbow + 1);                         // Wave
        Assert.Equal((false, true), (d.BoardColors.rainbow, d.BoardColors.wave));
        d.PickBoardColor(rainbow + 2);                         // Monochromatic
        Assert.True(d.BoardColors.mono);
        Assert.True(d.Config.MonochromeBoard);
        d.PickBoardColor(1);
        Assert.Equal((false, false, false), (d.BoardColors.rainbow, d.BoardColors.wave, d.BoardColors.mono));
        Assert.False(d.Config.MonochromeBoard);

        // Hovering previews; closing the list without picking puts the colours back.
        d.BrowsePickerWithoutPicking("colors", board =>
        {
            board.RainbowMode = true;
            board.SetSquareColors(Color.Red, Color.Blue);
        });
        Assert.Equal((ColorTranslator.FromHtml(light), ColorTranslator.FromHtml(dark), false, false, false), d.BoardColors);
        Assert.Equal(1, d.BoardColorPicked);
    });

    [TemplatesFact]
    public void ThePieceSetPickerSetsTheBoardAndStripsAndIsRemembered() => FormTestHost.Run(d =>
    {
        var sets = Directory.GetDirectories(Path.Combine(AppContext.BaseDirectory, "Templates")).Select(p => Path.GetFileName(p)!).ToList();
        Assert.Equal(sets, d.PieceSetChoices);
        Assert.Equal("Lichess", d.PieceSetPicked);
        Assert.Equal(("Lichess", "Lichess", "Lichess"), d.PieceSets);

        string other = sets.First(s => s != "Lichess")!;
        d.PickPieceSet(other);
        Assert.Equal((other, other, other), d.PieceSets);
        Assert.Equal(other, d.Config.SelectedSite);

        // Hovering previews; closing the list without picking puts the set back.
        string third = sets.First(s => s != "Lichess" && s != other)!;
        d.BrowsePickerWithoutPicking("pieces", board => board.SetTemplateSet(third));
        Assert.Equal((other, other, other), d.PieceSets);
        Assert.Equal(other, d.PieceSetPicked);

        d.PickPieceSet("Lichess");
        Assert.Equal("Lichess", d.Config.SelectedSite);
    });

    // A saved set whose folder is gone (3.23.0 drops "Chess.com") showed another set on the main
    // board but left the config naming the missing one, which the position editor and the
    // tournament boards read, so they drew no pieces. Falls back to Lichess and says so.
    [TemplatesFact]
    public void AMissingSavedPieceSetFallsBackToLichessEverywhere() => FormTestHost.Run(c => c.SelectedSite = "No Such Set", d =>
    {
        Assert.Equal("Lichess", d.PieceSetPicked);
        Assert.Equal(("Lichess", "Lichess", "Lichess"), d.PieceSets);
        Assert.Equal("Lichess", d.Config.SelectedSite);
    });
}
