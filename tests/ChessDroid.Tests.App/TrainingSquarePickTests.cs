using ChessDroid.Modes.Training;

namespace ChessDroid.Tests.App;

/// <summary>
/// Square training and Board Vision never ask about the same square twice in a row (it
/// happened about once every 64 questions and looked like the answer hadn't registered),
/// while every square still comes up.
/// </summary>
public class TrainingSquarePickTests
{
    [Fact]
    public void SquareTrainingNeverAsksForTheSameSquareTwiceInARow()
    {
        var rng = new Random(1);
        var seen = new HashSet<(int, int)>();
        var previous = (-1, -1);
        for (int i = 0; i < 10_000; i++)
        {
            var next = SquareController.PickTarget(rng, previous.Item1, previous.Item2);
            Assert.NotEqual(previous, next);
            Assert.InRange(next.row, 0, 7);
            Assert.InRange(next.col, 0, 7);
            seen.Add(next);
            previous = next;
        }
        Assert.Equal(64, seen.Count);
    }

    [Fact]
    public void BoardVisionNeverAsksAboutTheSameSquareTwiceInARow()
    {
        var rng = new Random(1);
        var seen = new HashSet<string>();
        string? previous = null;
        for (int i = 0; i < 10_000; i++)
        {
            string next = VisionController.PickSquare(rng, previous);
            Assert.NotEqual(previous, next);
            Assert.Matches("^[a-h][1-8]$", next);
            seen.Add(next);
            previous = next;
        }
        Assert.Equal(64, seen.Count);
    }
}
