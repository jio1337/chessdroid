namespace ChessDroid.Tests.App;

/// <summary>
/// A test that runs a real engine (Stockfish 18 from src/ChessDroid.App/Engines). That
/// folder is gitignored, so CI has no engines: there the test is reported as skipped
/// (with this reason) instead of timing out. Locally, with the engine present, it runs.
/// </summary>
public sealed class EngineFactAttribute : FactAttribute
{
    public static string EnginesFolder => Path.Combine(RepoRoot(), "src", "ChessDroid.App", "Engines");

    public EngineFactAttribute()
    {
        if (!File.Exists(Path.Combine(EnginesFolder, "stockfish18.exe")))
            Skip = "Needs Engines/stockfish18.exe (gitignored; not available on CI)";
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "tests", "ChessDroid.Tests.App"))) d = d.Parent;
        return d?.FullName ?? "";
    }
}

/// <summary>An <see cref="EngineFactAttribute"/> for a theory: skipped without Engines/stockfish18.exe.</summary>
public sealed class EngineTheoryAttribute : TheoryAttribute
{
    public EngineTheoryAttribute()
    {
        if (!File.Exists(Path.Combine(EngineFactAttribute.EnginesFolder, "stockfish18.exe")))
            Skip = "Needs Engines/stockfish18.exe (gitignored; not available on CI)";
    }
}
