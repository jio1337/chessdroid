using ChessDroid.Models;

namespace ChessDroid.Tests;

/// <summary>
/// Which of the tree's next moves get their own "Game move" / "Variation move" line in the
/// analysis output: the ones the engine's top lines don't already show, labelled game move
/// only for the first child of a position on the game's own line.
/// </summary>
public class TreeNextMovesTests
{
    // FENs don't matter for the selection; only the tree shape and the moves do.
    private static readonly string[] Club10TopLines = { "h6h5", "e6f5", "e6c4" };

    private static MoveNode Add(MoveNode parent, string uci) => parent.AddChild(uci, uci, "");

    [Fact]
    public void GameLine_FirstChildIsTheGameMove_OthersAreVariations()
    {
        var root = new MoveNode();
        Add(root, "e2e4");  // played
        Add(root, "d2d4");  // user's variations
        Add(root, "c2c4");

        var moves = root.GetUnlistedNextMoves(Array.Empty<string>(), 3);

        Assert.Equal(new[] { ("e2e4", true), ("d2d4", false), ("c2c4", false) }, moves);
    }

    [Fact]
    public void MovesAlreadyInTheTopLines_AreSkipped()
    {
        // Club10 before 52...h5: h5 was played and is the best line, so only ...b2 and ...Bd5 show.
        var root = new MoveNode();
        Add(root, "h6h5");
        Add(root, "b3b2");
        Add(root, "e6d5");

        var moves = root.GetUnlistedNextMoves(Club10TopLines, 3);

        Assert.Equal(new[] { ("b3b2", false), ("e6d5", false) }, moves);
    }

    [Fact]
    public void InsideAVariation_TheNextMoveIsAVariationMove()
    {
        var root = new MoveNode();
        var played = Add(root, "e2e4");
        Add(played, "e7e5");
        var variation = Add(root, "d2d4");
        Add(variation, "d7d5");

        Assert.True(played.IsOnGameLine);
        Assert.False(variation.IsOnGameLine);
        Assert.Equal(new[] { ("e7e5", true) }, played.GetUnlistedNextMoves(Array.Empty<string>(), 3));
        Assert.Equal(new[] { ("d7d5", false) }, variation.GetUnlistedNextMoves(Array.Empty<string>(), 3));
    }

    [Fact]
    public void DeepInsideAVariation_StaysAVariationMove()
    {
        // A first child of a variation node is still off the game's line.
        var root = new MoveNode();
        Add(root, "e2e4");
        var v1 = Add(root, "d2d4");
        var v2 = Add(v1, "d7d5");
        Add(v2, "c2c4");

        Assert.Equal(new[] { ("c2c4", false) }, v2.GetUnlistedNextMoves(Array.Empty<string>(), 3));
    }

    [Fact]
    public void AtMostMaxMoves_AndNoneAtTheEndOfALine()
    {
        var root = new MoveNode();
        foreach (var m in new[] { "a2a3", "b2b3", "c2c3", "d2d3", "e2e3" })
            Add(root, m);

        Assert.Equal(3, root.GetUnlistedNextMoves(Array.Empty<string>(), 3).Count);
        Assert.Empty(root.Children[0].GetUnlistedNextMoves(Array.Empty<string>(), 3));
    }
}
