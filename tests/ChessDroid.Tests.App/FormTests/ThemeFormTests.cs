using ChessDroid.Services;
using ChessDroid.Views;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>Switching the colour theme in the real main window.</summary>
[Collection("Form")]
public class ThemeFormTests
{
    // The Match panel's "Games" box was never themed: white with black text in dark themes,
    // next to the dark Depth/Time boxes.
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Nord")]
    public void TheMatchGamesBoxLooksLikeTheOtherNumberBoxes(string theme) => FormTestHost.Run(d =>
    {
        d.SetTheme(theme);
        Assert.Equal(d.MatchDepthBox.BackColor.ToArgb(), d.MatchGamesBox.BackColor.ToArgb());
        Assert.Equal(d.MatchDepthBox.ForeColor.ToArgb(), d.MatchGamesBox.ForeColor.ToArgb());
    });

    // The Training drill's description box was never themed: light grey with black text in
    // dark themes.
    [Fact]
    public void TheDrillDescriptionReadsAsPartOfTheTrainingPanel() => FormTestHost.Run(d =>
    {
        var box = d.ShowDrillDescription("A drill's description.");
        d.SetTheme("Dark");
        var dark = ThemeService.GetColorScheme("Dark");
        Assert.Equal(dark.FormBackColor.ToArgb(), box.BackColor.ToArgb());
        Assert.Equal(dark.TextColor.ToArgb(), box.ForeColor.ToArgb());
    });

    // "Variant:" sat to the right, in the middle of the check boxes, lined up with nothing.
    [Fact]
    public void TheEngineMatchFieldsLineUpInOneColumn() => FormTestHost.Run(d =>
    {
        var rows = new (string label, string field)[]
        {
            ("lblWhiteEngine", "cmbWhiteEngine"), ("lblBlackEngine", "cmbBlackEngine"),
            ("lblTimeControl", "cmbTimeControlType"), ("lblMatchVariant", "cmbMatchVariant"), ("lblGames", "numGames"),
        };
        Rectangle InPanel(Control c) => c.Parent is Panel inner && c.Parent.Name == "pnlTimeParams"
            ? new Rectangle(c.Left + inner.Left, c.Top + inner.Top, c.Width, c.Height) : c.Bounds;
        int depth = InPanel(d.MatchControl("numDepth")).Left;       // inside the time control's own panel
        foreach (var (label, field) in rows)
        {
            Assert.Equal(InPanel(d.MatchControl(rows[0].label)).Left, InPanel(d.MatchControl(label)).Left);
            Assert.Equal(depth, InPanel(d.MatchControl(field)).Left);
            Assert.InRange(InPanel(d.MatchControl(label)).Top - InPanel(d.MatchControl(field)).Top, 0, 4);   // on its field's row
        }
        var ys = rows.Select(r => InPanel(d.MatchControl(r.field)).Top).ToList();
        Assert.Equal(ys.OrderBy(y => y), ys);                        // top to bottom in this order
        Assert.True(InPanel(d.MatchControl("cmbMatchVariant")).Bottom < InPanel(d.MatchControl("chkFromPosition")).Top);
    });

    // The eval graph kept a fixed near-black background: a black box in Miami, Nord, Dracula...
    [Theory]
    [InlineData("Miami")]
    [InlineData("Light")]
    public void TheEvalGraphTakesTheThemesBackground(string theme) => FormTestHost.Run(d =>
    {
        d.SetTheme(theme);
        var graph = d.AllControls().Single(c => c.Name == "evalGraph");
        using var picture = new Bitmap(graph.Width, graph.Height);
        graph.DrawToBitmap(picture, new Rectangle(Point.Empty, graph.Size));
        Assert.Equal(ThemeService.GetColorScheme(theme).FormBackColor.ToArgb(),
                     picture.GetPixel(graph.Width / 2, graph.Height / 4).ToArgb());   // no game: empty above the centre line
    });

    private static HashSet<int> SchemeColors(string theme)
        => typeof(ColorScheme).GetProperties()
            .Where(p => p.PropertyType == typeof(Color))
            .Select(p => ((Color)p.GetValue(ThemeService.GetColorScheme(theme))!).ToArgb())
            .ToHashSet();

    // A control the theme pass misses keeps the previous theme's colours after a switch.
    [Theory]
    [InlineData("Light", "Dark")]
    [InlineData("Dark", "Light")]
    [InlineData("Light", "Nord")]
    public void SwitchingThemeLeavesNoControlInThePreviousTheme(string from, string to) => FormTestHost.Run(d =>
    {
        d.ShowDrillDescription("A drill's description.");
        d.SetTheme(from);
        d.SetTheme(to);
        var stale = SchemeColors(from);
        stale.ExceptWith(SchemeColors(to));
        stale.Remove(Color.White.ToArgb());   // fixed text on the Start/Stop buttons
        var left = d.AllControls()
            .Where(c => c is Label or ButtonBase or ListControl or UpDownBase or TextBoxBase or GroupBox or Panel)
            .Where(c => Theming.RoleOf(c) != ThemeRole.Untouched)   // fixed colours (the Chess960 badge)
            .Where(c => stale.Contains(c.BackColor.ToArgb())
                        || (c is not Panel && stale.Contains(c.ForeColor.ToArgb())))   // a panel shows no text
            .Select(c => $"{c.GetType().Name} '{c.Name}' '{c.Text}'")
            .ToList();
        Assert.Empty(left);
    });
}
