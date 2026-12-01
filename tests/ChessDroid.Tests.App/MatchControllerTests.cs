using System.Globalization;
using ChessDroid.Modes;

namespace ChessDroid.Tests.App;

/// <summary>Text the Engine Match panel shows (Modes/MatchController.cs).</summary>
public class MatchControllerTests
{
    [Theory]
    [InlineData(1, 4, 1.0, 0.0, "(1/4)  1 – 0")]
    [InlineData(3, 4, 2.5, 0.5, "(3/4)  2.5 – 0.5")]
    [InlineData(2, 2, 1.0, 1.0, "(2/2)  1 – 1")]
    public void TheSeriesScoreShowsGamesPlayedAndEachEnginesPoints(int played, int total, double s1, double s2, string expected)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;   // the decimal point follows the user's locale
        try { Assert.Equal(expected, MatchController.SeriesScoreText(played, total, s1, s2)); }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Theory]
    [InlineData(0, "0:00.0")]
    [InlineData(-5, "0:00.0")]
    [InlineData(59_950, "0:59.9")]
    [InlineData(61_000, "1:01.0")]
    [InlineData(905_420, "15:05.4")]
    public void ClocksShowMinutesSecondsAndTenths(long ms, string expected)
        => Assert.Equal(expected, MatchController.FormatClock(ms));
}
