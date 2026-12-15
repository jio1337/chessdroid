using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// Opening training picks any catalog opening at random, so every one must be playable. Twenty
/// are written without a space after the move number ("1.h4 a5"); the numbers were dropped
/// together with White's moves, and training said "Could not parse the opening line."
/// </summary>
public class OpeningCatalogMovesTests
{
    private static readonly string[] Glued = { "h4", "a5", "Nf3", "d5" };

    [Theory]
    [InlineData("1.h4 a5 2.Nf3 d5")]
    [InlineData("1. h4 a5 2. Nf3 d5 *")]
    [InlineData("1.h4 1...a5 2. Nf3 2... d5 1-0")]
    public void MoveNumbersGoAndTheirMovesStay(string moves)
        => Assert.Equal(Glued, PgnImportService.FilterSanTokens(moves));

    [Fact]
    public void EveryCatalogOpeningPlaysToItsEnd()
    {
        var all = OpeningCatalog.Browse(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Books"));
        Assert.NotEmpty(all);
        var broken = new List<string>();
        foreach (var entry in all)
        {
            var session = new GameSession();
            var moves = PgnImportService.FilterSanTokens(entry.Moves);
            bool plays = moves.Count > 0;
            foreach (string san in moves)
            {
                string? uci = PgnImportService.ConvertSanToUci(san, session.GetFen());
                if (uci == null) { plays = false; break; }
                session.ExecuteMove(uci);
            }
            if (!plays) broken.Add($"{entry.Eco} {entry.Name}: {entry.Moves}");
        }
        Assert.Empty(broken);
    }
}
