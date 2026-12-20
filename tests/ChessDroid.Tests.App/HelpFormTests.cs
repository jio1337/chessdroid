using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Settings' Help said v3.17.0, 22 piece sets, 6 themes and Stockfish 18 long after each
/// changed. What it can, it now takes from the build; the rest is checked here.
/// </summary>
public class HelpFormTests
{
    private static readonly string Help = HelpForm.BuildHelpText();

    [Fact]
    public void TheHelpNamesThisBuildsVersion()
        => Assert.StartsWith($"CHESSDROID v{Application.ProductVersion.Split('+')[0]} -", Help, StringComparison.Ordinal);

    [Fact]
    public void TheHelpListsEveryTheme()
    {
        Assert.Contains($"{ThemeService.ThemeNames.Length} UI themes", Help, StringComparison.Ordinal);
        foreach (string theme in ThemeService.ThemeNames)
            Assert.Contains(theme, Help, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHelpCountsThePieceSets()
    {
        // Templates\ is not in git: checked where it is (not on CI).
        string templates = Path.Combine(AppContext.BaseDirectory, "Templates");
        if (!Directory.Exists(templates)) return;
        Assert.Contains($"{Directory.GetDirectories(templates).Length} piece sets", Help, StringComparison.Ordinal);
    }

    // "[See line]" was replaced long ago: the evaluation plays the line out, "..." shows the rest.
    [Fact]
    public void TheHelpSaysHowToPlayALineOut()
    {
        Assert.DoesNotContain("See line", Help, StringComparison.Ordinal);
        Assert.Contains("Click a line's evaluation to play it out", Help, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHelpNamesTheBundledEngines()
    {
        Assert.Contains("Bundled: Stockfish 19 (default), Stockfish 8, Berserk 13,", Help, StringComparison.Ordinal);
        Assert.DoesNotContain("Stockfish 18", Help, StringComparison.Ordinal);
    }
}
