using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App.FormTests;

/// <summary>
/// Import PGN (pasted, from a file, several games), Export PGN, Save, Library and Openings in
/// the real main window, through their dialogs as a user would. The library is a temporary
/// folder. Written against the code before PGN/library moved out of the form, and passing on
/// both. No engine: runs on CI.
/// </summary>
[Collection("Form")]
public sealed class PgnLibraryFormTests
{
    private const string KingsGambit =
        "[Event \"Test\"]\n[White \"Anderssen\"]\n[Black \"Kieseritzky\"]\n[Result \"1-0\"]\n\n" +
        "1. e4 e5 2. f4 exf4 (2... d5 3. exd5) 3. Bc4 Qh4+ 4. Kf1 1-0\n";

    private static readonly string[] KingsGambitRows =
        { "1. e4 | e5", "2. f4 | exf4", "3. Bc4 | Qh4+", "4. Kf1", "(2...d5", "3. exd5" };
    private static readonly string[] D4Nf6C4G6Rows = { "1. d4 | Nf6", "2. c4 | g6" };
    private static readonly string[] E4E5Rows = { "1. e4 | e5" };
    private static readonly string[] D4D5Rows = { "1. d4 | d5" };
    private static readonly string[] AnnAndCat = { "Ann", "Cat" };
    private static readonly string[] GameRecordButtons = { "Import PGN", "Library", "Openings" };

    private const string TwoGames =
        "[Event \"One\"]\n[White \"Ann\"]\n[Black \"Ben\"]\n[Result \"1-0\"]\n\n1. e4 e5 2. Nf3 1-0\n\n" +
        "[Event \"Two\"]\n[White \"Cat\"]\n[Black \"Dan\"]\n[Result \"0-1\"]\n\n1. d4 Nf6 2. c4 g6 0-1\n";

    private const string Annotated =
        "[Event \"Review\"]\n[White \"Ann\"]\n[Black \"Ben\"]\n[Annotator \"Stockfish 18\"]\n[Result \"*\"]\n\n" +
        "1. e4 $1 { [+0.30] Best } e5 { [+0.25] Book } 2. Qh5 $4 { [-1.50] Blunder } Nc6 { [%cda d=12;b=g1f3;e=+0.40] } *\n";

    private static string NewFolder() => Directory.CreateTempSubdirectory("chessdroid-pgn-").FullName;

    // Exported PGN without the [Date] line (it is today's date).
    private static string WithoutDate(string pgn)
        => string.Join("\n", pgn.Replace("\r\n", "\n").Split('\n').Where(l => !l.StartsWith("[Date ", StringComparison.Ordinal))).Trim();

    private static List<SavedGame> Library(string folder) => new GameLibraryService(folder).LoadAll();

    // ── Import ───────────────────────────────────────────────────────────

    [Fact]
    public void ImportPgnLoadsThePastedGame() => FormTestHost.Run(d =>
    {
        d.LoadFen("4k3/8/8/8/8/8/8/4K3 b - - 0 1");
        d.ClickImportPgn(KingsGambit);
        Assert.Equal("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", d.FenBox);
        Assert.Equal("White to move", d.TurnLabel);
        Assert.Equal("Imported 7 moves from PGN", d.Status);
        Assert.Equal(KingsGambitRows, d.MoveListRows);
        Assert.Equal(("Anderssen", "Kieseritzky"), d.PlayerLabels);
    });

    [Fact]
    public void ACancelledOrEmptyImportLeavesTheGame() => FormTestHost.Run(d =>
    {
        d.ClickImportPgn(KingsGambit);
        d.ClickImportPgn(TwoGames, cancel: true);
        d.ClickImportPgn("   ");
        Assert.Equal(KingsGambitRows, d.MoveListRows);
        Assert.Equal("Imported 7 moves from PGN", d.Status);
    });

    [Fact]
    public void ImportPgnOpensAFile() => FormTestHost.Run(d =>
    {
        string path = Path.Combine(NewFolder(), "game.pgn");
        File.WriteAllText(path, KingsGambit);
        d.ClickImportPgnFromFile(path);
        Assert.Equal(KingsGambitRows, d.MoveListRows);
    });

    [Fact]
    public void SeveralPastedGamesAskWhichOneToLoad() => FormTestHost.Run(d =>
    {
        d.ClickImportPgn(TwoGames, false, FormDriver.PickGame(1));
        Assert.Equal(D4Nf6C4G6Rows, d.MoveListRows);
        Assert.Equal(("Cat", "Dan"), d.PlayerLabels);
        Assert.Equal("Imported 4 moves from PGN", d.Status);
    });

    [Fact]
    public void ThePickerSavesGamesToTheLibrary() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        d.UseLibrary(folder);
        d.ClickImportPgn(TwoGames, false, FormDriver.SaveGamesToLibraryFromPicker(0, 1));
        Assert.Equal(AnnAndCat, Library(folder).Select(g => g.White).OrderBy(w => w));
        Assert.Empty(d.MoveListRows);                          // nothing loaded
    });

    [Fact]
    public void AnAnnotatedGameShowsItsReviewAndExportsItAgain() => FormTestHost.Run(d =>
    {
        d.ImportPgn(Annotated);
        Assert.Equal("Imported 4 moves from PGN (with annotations)", d.Status);
        Assert.Equal("!", d.ReviewSymbol(1));
        Assert.Equal("??", d.ReviewSymbol(3));
        Assert.Null(d.ReviewSymbol(4));
        Assert.Equal((0.30, -1.50), (d.MoveEvaluation(1)!.Value, d.MoveEvaluation(3)!.Value));   // the eval graph's
        string pgn = d.ExportPgn();
        Assert.Contains("[Annotator \"Stockfish 18\"]", pgn, StringComparison.Ordinal);
        Assert.Contains("2. Qh5 $4 { [-1.50] Blunder }", pgn, StringComparison.Ordinal);
        Assert.Contains("Nc6 { [%cda d=12;b=g1f3;e=+0.40] }", pgn, StringComparison.Ordinal);   // the cached analysis
        Assert.DoesNotContain("Accuracy", pgn, StringComparison.Ordinal);   // not known: not made up
    });

    // A reviewed game exported and imported again lost its Game Review summary: the PGN had
    // no accuracy, and the import showed only the move list's symbols.
    private static readonly string AnnotatedWithAccuracy =
        Annotated.Replace("[Result \"*\"]", "[WhiteAccuracy \"91.5\"]\n[BlackAccuracy \"40.2\"]\n[Result \"*\"]", StringComparison.Ordinal);

    [Fact]
    public void AReviewedGamesPgnBringsBackItsSummary() => FormTestHost.Run(d =>
    {
        d.ImportPgn(AnnotatedWithAccuracy);
        Assert.Contains($"White  {91.5:F1}%        Black  {40.2:F1}%", d.AnalysisText, StringComparison.Ordinal);
        Assert.True(d.ReviewLinkShown);
        Assert.Equal("??", d.ReviewSymbol(3));
    });

    [Fact]
    public void AReviewedGameExportsItsAccuracy() => FormTestHost.Run(d =>
    {
        d.ImportPgn(AnnotatedWithAccuracy);
        string pgn = d.ExportPgn();
        Assert.Contains("[WhiteAccuracy \"91.5\"]", pgn, StringComparison.Ordinal);
        Assert.Contains("[BlackAccuracy \"40.2\"]", pgn, StringComparison.Ordinal);
    });

    [Fact]
    public void IllegalMovesAreSkippedAndCounted() => FormTestHost.Run(d =>
    {
        d.ImportPgn("[Result \"*\"]\n\n1. e4 e5 2. Ke3 Nc6 *\n");
        Assert.Equal("Imported 2 moves (2 skipped: Ke3, Nc6)", d.Status);
        Assert.Equal(E4E5Rows, d.MoveListRows);
    });

    [Fact]
    public void TheImportedResultLastsWhileTheGameEndsWhereItDid() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        Assert.EndsWith("Kf1 1-0", WithoutDate(d.ExportPgn()), StringComparison.Ordinal);
        d.Key(Keys.End);
        d.UserMove("g8f6");
        Assert.EndsWith("Kf1 Nf6 *", WithoutDate(d.ExportPgn()), StringComparison.Ordinal);
    });

    // ── Export ───────────────────────────────────────────────────────────

    [Fact]
    public void ExportPgnWritesTheGameToAFile() => FormTestHost.Run(d =>
    {
        d.ImportPgn(KingsGambit);
        string path = Path.Combine(NewFolder(), "out.pgn");
        d.ClickExportPgn(path);
        Assert.Equal("PGN saved to out.pgn", d.Status);
        Assert.Equal(WithoutDate(d.ExportPgn()), WithoutDate(File.ReadAllText(path)));
    });

    // ── Save and Library ─────────────────────────────────────────────────

    [Fact]
    public void SaveKeepsTheGameAndSavingAgainUpdatesIt() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        d.UseLibrary(folder);
        d.Click("Save");
        Assert.Equal("No game to save", d.Status);
        Assert.Empty(Library(folder));

        d.ImportPgn(KingsGambit);
        d.Click("Save");
        Assert.Equal("Saved \"Anderssen vs Kieseritzky\" to library", d.Status);
        var game = Assert.Single(Library(folder));
        Assert.Equal(("Anderssen", "Kieseritzky", "Test", "1-0"), (game.White, game.Black, game.Event, game.Result));
        Assert.Equal("C33: King's Bishop Gambit Accepted", game.Opening);
        Assert.False(game.HasClassification);
        Assert.Equal(("Unknown Engine", 15), (game.EngineName, game.EngineDepth));   // no engine running
        Assert.Equal(WithoutDate(d.ExportPgn()), WithoutDate(game.Pgn));

        d.Key(Keys.End);
        d.UserMove("g8f6");
        d.Click("Save");
        game = Assert.Single(Library(folder));                // the same record
        Assert.Equal("*", game.Result);
        Assert.Contains("Kf1 Nf6 *", game.Pgn, StringComparison.Ordinal);
    });

    [Fact]
    public void ANewPositionIsSavedAsANewGame() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        d.UseLibrary(folder);
        d.ImportPgn(KingsGambit);
        d.Click("Save");
        d.LoadFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
        d.UserMove("d2d4");
        d.Click("Save");
        d.Click("New Game");
        d.UserMove("c2c4");
        d.Click("Save");
        Assert.Equal(3, Library(folder).Count);
    });

    // Loading a FEN (or the Position Editor's Apply, or a new bot game) after a game kept that
    // game's players and review: the board still named them, and Export / Save wrote them,
    // with the old game's accuracy, into the unrelated new position.
    [Fact]
    public void ANewPositionDropsThePreviousGamesPlayersAndReview() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        d.UseLibrary(folder);
        d.ImportPgn(Annotated);
        d.LoadFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
        Assert.Equal(((string?)null, (string?)null), d.PlayerLabels);

        d.UserMove("d2d4");
        string pgn = d.ExportPgn();
        Assert.Contains("[Event \"Chess Analysis\"]", pgn, StringComparison.Ordinal);
        Assert.Contains("[White \"?\"]", pgn, StringComparison.Ordinal);
        Assert.DoesNotContain("Annotator", pgn, StringComparison.Ordinal);

        d.Click("Save");
        Assert.Equal("Saved \"game\" to library", d.Status);
        Assert.False(Assert.Single(Library(folder)).HasClassification);
    });

    [Fact]
    public void OpeningASavedGameShowsItsPlayersAndSavingUpdatesIt() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        var library = new GameLibraryService(folder);
        var saved = new SavedGame { White = "Alice", Black = "Bob", Result = "*", Pgn = "[Result \"*\"]\n\n1. d4 d5 *\n" };
        library.Save(saved);
        d.UseLibrary(folder);

        d.OpenFromLibrary(saved.Id);
        Assert.Equal(D4D5Rows, d.MoveListRows);
        Assert.Equal(("Alice", "Bob"), d.PlayerLabels);

        d.Click("Save");
        Assert.Equal("Saved \"Alice vs Bob\" to library", d.Status);
        var game = Assert.Single(Library(folder));
        Assert.Equal((saved.Id, "Alice", "Bob"), (game.Id, game.White, game.Black));
        Assert.Contains("[White \"Alice\"]", game.Pgn, StringComparison.Ordinal);
    });

    [Fact]
    public void SavingAReviewedGameKeepsItReviewed() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        d.UseLibrary(folder);
        d.ImportPgn(Annotated);
        d.Click("Save");
        Assert.True(Assert.Single(Library(folder)).HasClassification);
    });

    // A game saved without names, renamed in the Library afterwards: saving it again keeps
    // the Library's names instead of writing "?" over them.
    [Fact]
    public void ResavingKeepsNamesGivenInTheLibrary() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        var library = new GameLibraryService(folder);
        var saved = new SavedGame { White = "?", Black = "?", Result = "*", Pgn = "[Result \"*\"]\n\n1. d4 d5 *\n" };
        library.Save(saved);
        d.UseLibrary(folder);
        d.OpenFromLibrary(saved.Id);
        saved.White = "Alice"; saved.Black = "Bob";
        library.Save(saved);                                   // renamed in the Library meanwhile
        d.Click("Save");
        var game = Assert.Single(Library(folder));
        Assert.Equal(("Alice", "Bob"), (game.White, game.Black));
    });

    [Fact]
    public void AGameImportedAfterOpeningASavedOneIsSavedApart() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        var library = new GameLibraryService(folder);
        var saved = new SavedGame { White = "Alice", Black = "Bob", Result = "*", Pgn = "[Result \"*\"]\n\n1. d4 d5 *\n" };
        library.Save(saved);
        d.UseLibrary(folder);
        d.OpenFromLibrary(saved.Id);
        d.ImportPgn(KingsGambit);
        d.Click("Save");
        Assert.Equal(2, Library(folder).Count);
    });

    [Theory]
    [InlineData("Light", -1, -1)]                               // white, white
    [InlineData("Dark", -14145488, -14803421)]                  // (40,40,48), (30,30,35)
    public void TheImportDialogFollowsTheTheme(string theme, int dialog, int box) => FormTestHost.Run(d =>
    {
        d.SetTheme(theme);
        var colors = d.ImportDialogColors();
        Assert.Equal((dialog, box), (colors.dialog.ToArgb(), colors.box.ToArgb()));
    });

    [Fact]
    public void OpeningAReviewedGameShowsItsAccuracy() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        var library = new GameLibraryService(folder);
        var saved = new SavedGame
        {
            White = "Ann", Black = "Ben", Result = "*", Pgn = Annotated,
            HasClassification = true, WhiteAccuracy = 91.5, BlackAccuracy = 40.25,
        };
        library.Save(saved);
        d.UseLibrary(folder);

        d.OpenFromLibrary(saved.Id);
        Assert.Contains($"White  {91.5:F1}%        Black  {40.25:F1}%", d.AnalysisText, StringComparison.Ordinal);
        Assert.Equal("??", d.ReviewSymbol(3));
    });

    // After a review, loading another game left the console's "[← Game Review]" link on: it
    // led nowhere (the review was gone with its game).
    [Fact]
    public void AnotherGameEndsTheReviewLink() => FormTestHost.Run(d =>
    {
        string folder = NewFolder();
        var library = new GameLibraryService(folder);
        var saved = new SavedGame { White = "Ann", Black = "Ben", Result = "*", Pgn = Annotated, HasClassification = true, WhiteAccuracy = 90, BlackAccuracy = 80 };
        library.Save(saved);
        d.UseLibrary(folder);
        d.OpenFromLibrary(saved.Id);
        Assert.True(d.ReviewLinkShown);

        d.ImportPgn(KingsGambit);
        Assert.False(d.ReviewLinkShown);
    });

    // ── Openings ─────────────────────────────────────────────────────────

    [Fact]
    public void OpeningsLoadsTheLineAndShowsItsEnd() => FormTestHost.Run(d =>
    {
        string moves = d.LoadOpening("King's Gambit Accepted");
        var sans = PgnImportService.FilterSanTokens(moves);
        Assert.Equal(sans, d.MainLine());
        Assert.Equal(sans[^1], d.CurrentSan);                  // at the line's end
        Assert.Equal(d.CurrentNodeFen, d.Fen);
        Assert.Contains("[Event \"Opening Explorer\"]", d.ExportPgn(), StringComparison.Ordinal);
    });

    // ── Not while a mode plays ───────────────────────────────────────────

    [Fact]
    public void DuringATrainingRoundTheGameButtonsAreOff() => FormTestHost.Run(d =>
    {
        d.OpenTrainingMode(TrainingSubMode.Square);
        d.PressTrainingStart();
        foreach (var b in GameRecordButtons)
            Assert.False(d.Enabled(b), b);
    });

    [EngineFact]
    public void DuringABotGameTheGameButtonsAreOff() => FormTestHost.Run(async d =>
    {
        await d.StartBotAsync(new BotSettings { EloTarget = 1500, BotPlaysWhite = false });
        Assert.True(d.BotActive);
        foreach (var b in GameRecordButtons)
            Assert.False(d.Enabled(b), b);
    });
}
