using ChessDroid.Models;
using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// "recaptures" vs "wins" used to be guessed from the material alone: a capture that brings the
/// material back to about level was called a recapture. With Black already two pawns down,
/// 1.Nxd5 Rxd5 — a plain knight trade — read "wins knight". The move tree knows the move that
/// led to the position, and when it is known it decides.
/// </summary>
public class RecaptureWordingTests
{
    // Black two pawns down; White's knight on c3, Black's on d5.
    private const string BeforeNxd5 = "3r1rk1/ppp2p2/8/3n4/8/2N5/PPP2PPP/4RRK1 w - - 0 1";
    private const string AfterNxd5 = "3r1rk1/ppp2p2/8/3N4/8/8/PPP2PPP/4RRK1 b - - 0 1";

    private static MoveTree TreeAfter(string startFen, string uci, string fenAfter)
    {
        var tree = new MoveTree(startFen);
        tree.AddMove(uci, uci, fenAfter);
        return tree;
    }

    [Fact]
    public void TheTreeSaysWhichSquareThePreviousMoveCapturedOn()
    {
        var tree = TreeAfter(BeforeNxd5, "c3d5", AfterNxd5);
        Assert.Equal("d5", PreviousMove.For(tree.CurrentNode, AfterNxd5)!.CapturedOn);
        // The move counters don't make it another position.
        Assert.Equal("d5", PreviousMove.For(tree.CurrentNode, "3r1rk1/ppp2p2/8/3N4/8/8/PPP2PPP/4RRK1 b - - 7 30")!.CapturedOn);
    }

    [Fact]
    public void AQuietMoveCapturedNothing()
    {
        var tree = TreeAfter(BeforeNxd5, "c3e4", "3r1rk1/ppp2p2/8/3n4/4N3/8/PPP2PPP/4RRK1 b - - 1 1");
        Assert.Null(PreviousMove.For(tree.CurrentNode, "3r1rk1/ppp2p2/8/3n4/4N3/8/PPP2PPP/4RRK1 b - - 1 1")!.CapturedOn);
    }

    [Fact]
    public void EnPassantIsACapture()
    {
        var tree = TreeAfter("4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1", "e5d6", "4k3/8/3P4/8/8/8/8/4K3 b - - 0 1");
        Assert.Equal("d6", PreviousMove.For(tree.CurrentNode, "4k3/8/3P4/8/8/8/8/4K3 b - - 0 1")!.CapturedOn);
    }

    [Fact]
    public void AChess960KingTakingItsOwnRookIsCastling()
    {
        var tree = TreeAfter("4k3/8/8/8/8/8/8/4K2R w K - 0 1", "e1h1", "4k3/8/8/8/8/8/8/5RK1 b - - 1 1");
        Assert.Null(PreviousMove.For(tree.CurrentNode, "4k3/8/8/8/8/8/8/5RK1 b - - 1 1")!.CapturedOn);
    }

    [Fact]
    public void WithoutAMoveIntoThePositionNothingIsKnown()
    {
        var tree = new MoveTree(AfterNxd5);                                   // a loaded FEN
        Assert.Null(PreviousMove.For(tree.CurrentNode, AfterNxd5));
        var moved = TreeAfter(BeforeNxd5, "c3d5", AfterNxd5);
        Assert.Null(PreviousMove.For(moved.CurrentNode, BeforeNxd5));        // another position
    }

    private static string Compose(string fen, string pv, PreviousMove? previous)
    {
        var (text, _, _) = ConsoleOutputFormatter.ComposeMoveLine(pv.Split(' ')[0], fen, new List<string> { pv },
            "-0.10", "-0.10", includeThreats: false, previous: previous);
        return text;
    }

    [Fact]
    public void TakingBackOnTheSquareThePreviousMoveCapturedOnIsARecapture()
    {
        // The material guess says "wins knight" (Black stays two pawns down).
        Assert.Contains("recaptures knight", Compose(AfterNxd5, "d8d5", new PreviousMove("d5")));
    }

    [Fact]
    public void AfterAMoveThatCapturedNothingACaptureWins()
    {
        // Material level before Nxd5, so the guess says "recaptures"; but here White's previous
        // move was quiet: the knight on d5 is simply taken.
        const string level = "3r1rk1/ppp2ppp/8/3N4/8/8/PPP2PPP/4RRK1 b - - 0 1";
        string text = Compose(level, "d8d5", new PreviousMove(CapturedOn: null));
        Assert.Contains("wins knight", text);
        Assert.DoesNotContain("recaptures", text);
    }

    [Fact]
    public void WithoutContextTheMaterialGuessStays()
    {
        const string level = "3r1rk1/ppp2ppp/8/3N4/8/8/PPP2PPP/4RRK1 b - - 0 1";
        Assert.Contains("recaptures knight", Compose(level, "d8d5", previous: null));
    }
}
