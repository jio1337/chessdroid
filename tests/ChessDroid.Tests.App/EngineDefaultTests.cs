using ChessDroid;
using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// A fresh install shipped four engines but opened with "No engine configured". On launch an
/// unset engine now becomes the newest Stockfish in the Engines folder.
/// </summary>
public sealed class EngineDefaultTests : IDisposable
{
    private readonly string _engines = Path.Combine(Path.GetTempPath(), "chessdroid-engines-" + Guid.NewGuid().ToString("N"));

    public EngineDefaultTests() => Directory.CreateDirectory(_engines);

    public void Dispose()
    {
        try { Directory.Delete(_engines, recursive: true); } catch (IOException) { }
    }

    [Theory]
    [InlineData("stockfish19.exe", "Berserk13.exe", "Ethereal1440.exe", "stockfish19.exe", "stockfish8.exe")]   // the release
    [InlineData("stockfish18.exe", "stockfish8.exe", "stockfish18.exe")]      // by number, not by text ("8" > "18")
    [InlineData("Stockfish_17.exe", "Berserk13.exe", "Stockfish_17.exe")]      // any spelling of the name
    [InlineData("stockfish19_avx2.exe", "stockfish18_x86-64.exe", "stockfish19_avx2.exe")]   // the first number only (not 192 vs 188664)
    [InlineData("stockfish.exe", "Berserk13.exe", "stockfish.exe")]            // no number
    [InlineData("Berserk13.exe", "Ethereal1440.exe", "Berserk13.exe")]         // no Stockfish: the first by name
    public void TheDefaultIsTheNewestStockfish(string expected, params string[] files) =>
        Assert.Equal(expected, EnginePathResolver.PickDefaultEngine(files));

    [Fact]
    public void ThereIsNoDefaultWithoutEngines() => Assert.Null(EnginePathResolver.PickDefaultEngine(Array.Empty<string>()));

    [Fact]
    public void AnUnsetEngineIsSetOnLaunch()
    {
        foreach (var f in new[] { "Berserk13.exe", "stockfish19.exe", "stockfish8.exe" }) File.WriteAllText(Path.Combine(_engines, f), "");
        var config = new AppConfig { EnginesFolder = _engines, SelectedEngine = "" };

        Assert.True(new EnginePathResolver(config).PickDefaultIfUnset());
        Assert.Equal("stockfish19.exe", config.SelectedEngine);
    }

    [Fact]
    public void AChosenEngineIsKept()
    {
        File.WriteAllText(Path.Combine(_engines, "stockfish19.exe"), "");
        var config = new AppConfig { EnginesFolder = _engines, SelectedEngine = "Berserk13.exe" };

        Assert.False(new EnginePathResolver(config).PickDefaultIfUnset());
        Assert.Equal("Berserk13.exe", config.SelectedEngine);
    }

    [Fact]
    public void AnEmptyEnginesFolderLeavesItUnset()
    {
        var config = new AppConfig { EnginesFolder = _engines, SelectedEngine = "" };

        Assert.False(new EnginePathResolver(config).PickDefaultIfUnset());
        Assert.Equal("", config.SelectedEngine);
    }
}
