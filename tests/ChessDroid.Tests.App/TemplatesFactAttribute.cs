namespace ChessDroid.Tests.App;

/// <summary>
/// A test that needs the piece sets in Templates/ (gitignored, like the engines): skipped where
/// they are absent (CI) instead of failing, run locally.
/// </summary>
public sealed class TemplatesFactAttribute : FactAttribute
{
    public TemplatesFactAttribute()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Templates");
        if (!Directory.Exists(folder) || Directory.GetDirectories(folder).Length < 2)
            Skip = "Needs at least two piece sets in Templates/ (gitignored; not available on CI)";
    }
}
