using ChessDroid.Services;

namespace ChessDroid.Tests;

/// <summary>
/// RepetitionTracker: threefold repetition for engine matches, bot games and drill Watch Engines.
/// </summary>
public class RepetitionTrackerTests
{
    private const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    // After 1.e4: the FEN names e3, but no black pawn can take there.
    private const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";
    private const string AfterE4NoEp = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 2 3";

    [Fact]
    public void StartingPositionCountsAsTheFirstOccurrence()
    {
        var t = new RepetitionTracker();
        t.Reset(Start);
        Assert.Equal(2, t.Record("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 4 3"));
        Assert.Equal(3, t.Record("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 8 5"));
    }

    // 1.e4 Nf6 2.Nf3 Ng8 3.Ng1: the same position as after 1.e4, now without the e3 square.
    [Fact]
    public void EnPassantSquareThatNoPawnCanUseIsIgnored()
    {
        var t = new RepetitionTracker();
        t.Reset(AfterE4);
        Assert.Equal(2, t.Record(AfterE4NoEp));
    }

    [Fact]
    public void LegalEnPassantCaptureMakesADifferentPosition()
    {
        const string withEp = "4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 2";
        const string withoutEp = "4k3/8/8/3pP3/8/8/8/4K3 w - - 4 4";
        Assert.NotEqual(RepetitionTracker.Key(withEp), RepetitionTracker.Key(withoutEp));
    }

    // bxc6 e.p. would empty the fifth rank between the a5 king and the h5 rook.
    [Fact]
    public void EnPassantCaptureThatExposesTheKingDoesNotCount()
    {
        const string pinned = "7k/8/8/KPp4r/8/8/8/8 w - c6 0 2";
        Assert.Equal(RepetitionTracker.Key("7k/8/8/KPp4r/8/8/8/8 w - - 0 2"), RepetitionTracker.Key(pinned));
    }

    [Fact]
    public void SideToMoveAndCastlingRightsStillDistinguishPositions()
    {
        Assert.NotEqual(RepetitionTracker.Key(Start), RepetitionTracker.Key(Start.Replace(" w ", " b ")));
        Assert.NotEqual(RepetitionTracker.Key(Start), RepetitionTracker.Key(Start.Replace("KQkq", "Kkq")));
    }

    [Fact]
    public void AForgottenPositionNoLongerCounts()
    {
        var t = new RepetitionTracker();
        t.Reset(Start);
        t.Record(AfterE4);
        t.Forget(AfterE4);                       // 1.e4 taken back
        t.Forget(AfterE4);                       // and again: never below zero
        Assert.Equal(1, t.Record(AfterE4));
        t.Forget(Start);
        Assert.Equal(1, t.Record(Start));        // the start was counted once; now forgotten
    }
}
