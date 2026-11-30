using ChessDroid.Models;
using ChessDroid.Views;

namespace ChessDroid.Tests.App;

/// <summary>
/// The move list (Views/MoveListView), extracted from AnalysisBoardForm. Row building is a pure
/// function of the move tree; updating the list only touches rows from the first change on.
/// It used to clear and refill every row on every move, which grew quadratically over long
/// engine matches.
/// </summary>
public class MoveListViewTests
{
    private const string AnyFen = "8/8/8/8/8/8/8/8 w - - 0 1";

    // Appends SAN moves as a single line under `from`; returns the last node.
    private static MoveNode Line(MoveNode from, params string[] sans)
    {
        var node = from;
        foreach (var san in sans) node = node.AddChild(san, san, AnyFen);
        return node;
    }

    private static string[] Texts(IEnumerable<MoveListRow> rows) => rows.Select(r => r.Text).ToArray();

    private static void AssertRows(IEnumerable<string> actual, params string[] expected) => Assert.Equal(expected, actual);

    [Fact]
    public void MainLineIsPairedWhiteAndBlack()
    {
        var tree = new MoveTree(AnyFen);
        Line(tree.Root, "e4", "e5", "Nf3");
        var rows = MoveListView.BuildRows(tree.Root);
        AssertRows(Texts(rows), "1. e4 | e5", "2. Nf3");
        Assert.Equal("e5", rows[0].Black!.SanMove);
        Assert.Null(rows[1].Black);
    }

    [Fact]
    public void VariationsFollowTheirMainLineRowIndented()
    {
        var tree = new MoveTree(AnyFen);
        var e4 = tree.Root.AddChild("e4", "e4", AnyFen);
        var e5 = e4.AddChild("e5", "e5", AnyFen);
        Line(e5, "f4", "exf4");
        Line(e4, "d5", "exd5");            // 1... d5 2. exd5 instead of 1... e5
        Line(tree.Root, "d4", "d5");        // 1. d4 d5 instead of 1. e4
        var rows = MoveListView.BuildRows(tree.Root);
        AssertRows(Texts(rows), "1. e4 | e5", "2. f4 | exf4", "(1...d5", "2. exd5", "1. d4 | d5");
        Assert.True(rows[2].IsVariation && rows[2].IsVariationStart && rows[2].IndentLevel == 1);
        Assert.True(rows[3].IsVariation && !rows[3].IsVariationStart);
        Assert.True(rows[4].IsVariationStart);
    }

    [Fact]
    public void AGameStartingWithBlackToMoveStartsWithASingleRow()
    {
        var tree = new MoveTree(AnyFen);
        tree.Root.HalfMove = 4;                 // black to move at move 3
        Line(tree.Root, "Nc6", "Bb5", "a6");
        AssertRows(Texts(MoveListView.BuildRows(tree.Root)), "3...Nc6", "4. Bb5 | a6");
    }

    [Fact]
    public void EngineLinesWithoutAPlayedMoveShowAsVariations()
    {
        var tree = new MoveTree(AnyFen);
        var pv = Line(tree.Root, "e4", "e5");
        tree.Root.Children[0].IsFromPv = true;
        var rows = MoveListView.BuildRows(tree.Root);
        AssertRows(Texts(rows), "1. e4 | e5");
        Assert.True(rows[0].IsVariation);
        Assert.Same(pv, rows[0].Black);
    }

    [Fact]
    public void AddingAMoveToALongGameOnlyTouchesTheLastRow()
    {
        var tree = new MoveTree(AnyFen);
        var last = tree.Root;
        for (int i = 0; i < 160; i++) last = last.AddChild("m" + i, "m" + i, AnyFen);   // 80 full moves
        using var view = new MoveListView();
        view.ShowTree(tree);
        Assert.Equal(80, view.Items.Count);
        Assert.Equal(80, view.LastUpdateChangedRows);

        last = last.AddChild("w", "w", AnyFen);          // white's 81st move: a new row
        view.ShowTree(tree);
        Assert.Equal(1, view.LastUpdateChangedRows);
        Assert.Equal("81. w", view.Items[80]);

        last.AddChild("b", "b", AnyFen);                   // black's reply completes that row
        view.ShowTree(tree);
        Assert.Equal(1, view.LastUpdateChangedRows);
        Assert.Equal("81. w | b", view.Items[80]);
        Assert.Equal(81, view.Items.Count);
    }

    [Fact]
    public void AVariationInTheMiddleReplacesRowsFromThereOn()
    {
        var tree = new MoveTree(AnyFen);
        var e4 = tree.Root.AddChild("e4", "e4", AnyFen);
        Line(e4, "e5", "Nf3", "Nc6", "Bb5", "a6");
        using var view = new MoveListView();
        view.ShowTree(tree);
        Line(e4, "c5");                                   // 1... c5 variation, shown after the main line
        view.ShowTree(tree);
        Assert.Equal(1, view.LastUpdateChangedRows);
        AssertRows(view.Items.Cast<string>().ToArray(), "1. e4 | e5", "2. Nf3 | Nc6", "3. Bb5 | a6", "(1...c5");
    }
}
