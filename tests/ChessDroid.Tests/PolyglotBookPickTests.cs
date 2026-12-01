using ChessDroid.Services;
using Move = ChessDroid.Services.PolyglotBookService.PolyglotMove;

namespace ChessDroid.Tests;

/// <summary>
/// Random book openings for engine matches pick each move by its weight. They used to take
/// the book's top move every time, so "random" always opened 1.e4 c5.
/// </summary>
public class PolyglotBookPickTests
{
    private static readonly Move[] Book =
    {
        new() { UciMove = "e2e4", Weight = 60 },
        new() { UciMove = "d2d4", Weight = 30 },
        new() { UciMove = "c2c4", Weight = 10 },
        new() { UciMove = "b2b3", Weight = 0 },
    };

    [Fact]
    public void EachMoveComesUpAboutAsOftenAsItsWeight()
    {
        var random = new Random(42);
        var counts = new Dictionary<string, int>();
        for (int i = 0; i < 10_000; i++)
        {
            string uci = PolyglotBookService.PickWeighted(Book, random)!.UciMove;
            counts[uci] = counts.GetValueOrDefault(uci) + 1;
        }
        Assert.InRange(counts["e2e4"], 5_700, 6_300);
        Assert.InRange(counts["d2d4"], 2_700, 3_300);
        Assert.InRange(counts["c2c4"], 800, 1_200);
        Assert.False(counts.ContainsKey("b2b3"));                // weight 0: never
    }

    [Fact]
    public void WithoutWeightsEveryMoveIsEquallyLikely()
    {
        var unweighted = new[] { new Move { UciMove = "a2a3" }, new Move { UciMove = "h2h3" } };
        var random = new Random(7);
        int a3 = Enumerable.Range(0, 2_000).Count(_ => PolyglotBookService.PickWeighted(unweighted, random)!.UciMove == "a2a3");
        Assert.InRange(a3, 850, 1_150);
    }

    [Fact]
    public void OutOfBookThereIsNoMove()
        => Assert.Null(PolyglotBookService.PickWeighted(Array.Empty<Move>(), new Random(1)));
}
