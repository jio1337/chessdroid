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
}
