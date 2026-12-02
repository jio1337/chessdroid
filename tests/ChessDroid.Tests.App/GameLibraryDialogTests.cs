using System.Reflection;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>The Game Library's "Moves" column: each saved game's length.</summary>
public class GameLibraryDialogTests : IDisposable
{
    private const string SteinitzGame =
        "[White \"Mackenzie, George Henry\"]\n[Black \"Steinitz, William\"]\n[Result \"1/2-1/2\"]\n\n" +
        "1. e4 e5 2. Nf3 Nc6 3. Bb5 a6 4. Ba4 Nge7 5. d4 exd4 6. Nxd4 Nxd4 7. Qxd4 b5 " +
        "8. Bb3 d6 9. c3 c5 10. Qe3 Bb7 11. Nd2 Ng6 12. O-O Be7 13. f4 O-O 14. Nf3 Bf6 " +
        "15. f5 Ne5 16. Nxe5 Bxe5 17. Qf3 Re8 18. Qh5 c4 19. Bc2 Bf6 20. Qg4 Qe7 21. Re1 " +
        "d5 { [%cda d=15;b=e4e5;e=-1.85] } 22. e5 Bxe5 23. f6 Qxf6 24. Bg5 Qb6+ 25. Kh1 g6 26. Rf1 Qe6 27. Qh4 Bg7 " +
        "28. Rae1 Qc6 29. Qf2 Rxe1 30. Rxe1 Re8 31. Rf1 d4 32. cxd4 Bxd4 33. Qxf7+ Kh8 34. Be4 " +
        "Qxe4 35. Bf6+ Bxf6 36. Qxf6+ 1/2-1/2";

    private readonly string _appFolder = Path.Combine(Path.GetTempPath(), "chessdroid-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_appFolder, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void AGameEndingOnWhitesMoveCountsThatMove() => Assert.Equal(36, GameLibraryDialog.MoveCount(SteinitzGame));

    [Fact]
    public void AGameEndingOnBlacksMoveCountsThatMove() => Assert.Equal(2, GameLibraryDialog.MoveCount("1. e4 e5 2. Nf3 Nc6 *"));

    [Fact]
    public void AGameFromAPositionCountsTheMovesPlayedFromThere()
        => Assert.Equal(2, GameLibraryDialog.MoveCount(
            "[FEN \"6k1/5ppp/8/8/8/8/5PPP/R5K1 b - - 0 30\"]\n\n30... h6 31. Ra8+ Kh7 *"));

    [Fact]
    public void AGameWithoutMovesHasNoCount()
    {
        Assert.Null(GameLibraryDialog.MoveCount("[White \"?\"]\n\n*"));
        Assert.Null(GameLibraryDialog.MoveCount(""));
    }

    [Fact]
    public void TheMovesColumnShowsEachGamesLength()
    {
        var library = new GameLibraryService(_appFolder);
        library.Save(new SavedGame { Id = "g1", White = "Mackenzie, George Henry", Black = "Steinitz, William", Pgn = SteinitzGame });
        library.Save(new SavedGame { Id = "g2", White = "?", Black = "?", Pgn = "*" });

        using var dialog = new GameLibraryDialog(library, isDark: true);
        var list = (ListView)typeof(GameLibraryDialog).GetField("_listView", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
        int col = list.Columns.Cast<ColumnHeader>().Single(c => c.Text == "Moves").Index;
        var moves = list.Items.Cast<ListViewItem>().ToDictionary(i => ((SavedGame)i.Tag!).Id, i => i.SubItems[col].Text);
        Assert.Equal("36", moves["g1"]);
        Assert.Equal("—", moves["g2"]);
    }
}
