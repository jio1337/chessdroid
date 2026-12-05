using ChessDroid.Models;
using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests
{
    /// <summary>
    /// PGN reading and writing, moved from AnalysisBoardForm into Core (PgnReader, PgnWriter,
    /// PgnText). Verified identical to the old form code on all 270 repo games plus edge cases
    /// before these tests were written; they pin that behaviour.
    /// </summary>
    public class PgnReaderWriterTests
    {
        private const string Gambit =
            "[Event \"Test\"]\n[White \"Anderssen\"]\n[Black \"Kieseritzky\"]\n[Result \"1-0\"]\n\n" +
            "1. e4 e5 2. f4 exf4 (2... d5 3. exd5 (3. Nc3) 3... Qxd5) 3. Bc4 Qh4+ 4. Kf1 1-0\n";

        private static readonly string[] ExfAndD5 = { "exf4", "d5" };
        private static readonly string[] DxdAndNc3 = { "exd5", "Nc3" };
        private static readonly string[] QxdOnly = { "Qxd5" };
        private static readonly string[] FiveSkipped = { "Zz9", "Qx9", "Ka9", "Kb9", "Kc9" };
        private static readonly string[] Castles960 = { "b1a1", "b8a8" };

        private const string BlackToMove =
            "[FEN \"r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 3 3\"]\n[SetUp \"1\"]\n\n" +
            "3... Nf6 4. Nc3 (4. d3 Bc5) 4... Bb4 *";

        private static string Sans(IEnumerable<MoveNode> nodes) => string.Join(" ", nodes.Select(n => n.SanMove));

        [Fact]
        public void ReadsHeadersMainLineAndNestedVariations()
        {
            var game = PgnReader.Read(Gambit);
            Assert.Equal("Anderssen", game.Headers["White"]);
            Assert.Equal("1-0", game.Headers["Result"]);
            Assert.Equal(GameSession.StartingFen, game.StartFen);
            Assert.False(game.Chess960);
            Assert.Equal("e4 e5 f4 exf4 Bc4 Qh4+ Kf1", Sans(game.Tree.GetMainLine()));

            var afterF4 = game.Tree.GetMainLine()[2];
            Assert.Equal(ExfAndD5, afterF4.Children.Select(c => c.SanMove));
            var d5 = afterF4.Children[1];
            Assert.Equal(DxdAndNc3, d5.Children.Select(c => c.SanMove));     // (3. Nc3) replaces 3. exd5
            Assert.Equal(QxdOnly, d5.Children[0].Children.Select(c => c.SanMove));
            Assert.Equal(0, game.SkippedMoves);
        }

        [Fact]
        public void NagsAndCommentsAttachToTheMoveBeforeThem()
        {
            var game = PgnReader.Read("1. e4 $1 { first } { [+0.35] Best } e5 $2 2. Nf3 *");
            Assert.Equal(("e4", "$1", "[+0.35] Best"), (game.Annotations[0].Node.SanMove, game.Annotations[0].Nag, game.Annotations[0].Comment));
            Assert.Equal(("e5", "$2", ""), (game.Annotations[1].Node.SanMove, game.Annotations[1].Nag, game.Annotations[1].Comment));
            Assert.Equal(("Nf3", "", ""), (game.Annotations[2].Node.SanMove, game.Annotations[2].Nag, game.Annotations[2].Comment));
            Assert.True(game.HasAnnotations);
        }

        [Fact]
        public void CachedAnalysisCommentsAreKeptApartFromAnnotations()
        {
            var game = PgnReader.Read("1. e4 { [%cda d=12;b=e2e4] } { [+0.30] Good } e5 *");
            Assert.Single(game.CachedAnalysisComments);
            Assert.Equal("e4", game.CachedAnalysisComments[0].Node.SanMove);
            Assert.Equal("[+0.30] Good", game.Annotations[0].Comment);
        }

        [Fact]
        public void ACommentRightAfterAVariationStartIsIgnored()
        {
            var game = PgnReader.Read("1. d4 ({ odd } 1. e4 e5) 1... d5 *");
            Assert.All(game.Annotations, a => Assert.Equal("", a.Comment));
            Assert.Equal("d4 d5", Sans(game.Tree.GetMainLine()));
        }

        [Fact]
        public void UnreadableMovesAreSkippedAndCounted()
        {
            var game = PgnReader.Read("1. e4 e5 2. Zz9 Qx9 Ka9 Kb9 Kc9 Kd9 2. Nf3 *");
            Assert.Equal(6, game.SkippedMoves);
            Assert.Equal(FiveSkipped, game.SkippedSamples);
            Assert.Equal("e4 e5 Nf3", Sans(game.Tree.GetMainLine()));
        }

        [Fact]
        public void OddButCommonTokensAreRead()
        {
            // Move numbers stuck to moves ("1.e4", "3...a6"), the result inside the text.
            var game = PgnReader.Read("1.e4 e5 2.Nf3 Nc6 3.Bb5 3...a6 1/2-1/2");
            Assert.Equal("e4 e5 Nf3 Nc6 Bb5 a6", Sans(game.Tree.GetMainLine()));
        }

        // A ";" comment runs to the end of its line. The reader joined the lines first, so one
        // ";" comment swallowed every move after it.
        [Fact]
        public void ASemicolonCommentEndsAtTheEndOfItsLine()
        {
            var game = PgnReader.Read("[Event \"x\"]\n\n1. e4 e5 2. Nf3 ; a line comment\nNc6 3. Bb5 ; another\r\na6 *");
            Assert.Equal("e4 e5 Nf3 Nc6 Bb5 a6", Sans(game.Tree.GetMainLine()));
        }

        // A "{" comment never closed (a PGN cut short) runs to the end of the text. It ended
        // one character early, and a "{" as the very last character failed the whole import
        // ("length ('-1') must be a non-negative value").
        [Theory]
        [InlineData("1. e4 e5 { cut short", "cut short")]
        [InlineData("1. e4 e5 {", "")]
        public void AnUnclosedCommentRunsToTheEnd(string pgn, string comment)
        {
            var game = PgnReader.Read(pgn);
            Assert.Equal("e4 e5", Sans(game.Tree.GetMainLine()));
            Assert.Equal(comment, game.Annotations[^1].Comment);
        }

        [Fact]
        public void ACommentSpanningLinesReadsAsOneLine()
        {
            var game = PgnReader.Read("1. e4 { first line\r\nsecond line } e5 *");
            Assert.Equal("first line  second line", game.Annotations[0].Comment);
        }

        [Fact]
        public void CheckMarksComeFromThePosition()
        {
            // Old records write mate as "+"; some leave checks unmarked.
            var game = PgnReader.Read("1. f3 e5 2. g4 Qh4+ *");
            Assert.Equal("Qh4#", game.Tree.GetMainLine()[^1].SanMove);
        }

        [Theory]
        [InlineData("[Variant \"Chess960\"]\n[FEN \"rbnkbrnq/pppppppp/8/8/8/8/PPPPPPPP/RBNKBRNQ w AFaf - 0 1\"]\n\n1. d3 *")]
        [InlineData("[Variant \"Fischerandom\"]\n[FEN \"rbnkbrnq/pppppppp/8/8/8/8/PPPPPPPP/RBNKBRNQ w AFaf - 0 1\"]\n\n1. d3 *")]
        [InlineData("[FEN \"rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1\"]\n\n1. O-O-O *")]
        public void Chess960IsRecognisedFromTheVariantOrTheFen(string pgn)
        {
            var game = PgnReader.Read(pgn);
            Assert.True(game.Chess960);
            Assert.Equal(0, game.SkippedMoves);
        }

        [Fact]
        public void Chess960CastlingIsReadKingTakesRook()
        {
            var game = PgnReader.Read("[FEN \"rk2r1bq/ppp1pppp/3p4/8/8/3P4/PPP1PPPP/RK2R1BQ w KQkq - 0 1\"]\n\n1. O-O-O O-O-O *");
            Assert.Equal(Castles960, game.Tree.GetMainLine().Select(n => n.UciMove));
            Assert.StartsWith("2kr", game.Tree.GetMainLine()[^1].FEN);
        }

        // Games from a FEN used to be numbered from 1, and a black-to-move start had every
        // colour swapped ("1. Nf6 Nc3" for 3... Nf6 4. Nc3).
        [Fact]
        public void AGameFromAFenKeepsItsMoveNumbersAndColours()
        {
            var game = PgnReader.Read(BlackToMove);
            var line = game.Tree.GetMainLine();
            Assert.False(line[0].IsWhiteMove);
            Assert.Equal((3, "Nf6"), (line[0].MoveNumber, line[0].SanMove));
            Assert.True(line[1].IsWhiteMove);
            Assert.Equal((4, "Nc3"), (line[1].MoveNumber, line[1].SanMove));
            Assert.Equal("3... Nf6 4. Nc3 ( 4. d3 Bc5 ) 4... Bb4",
                PgnWriter.MoveText(game.Tree.Root, (_, m) => m));
        }

        [Fact]
        public void AWhiteToMoveFenKeepsItsMoveNumber()
        {
            var game = PgnReader.Read("[FEN \"r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3\"]\n\n3. Bb5 a6 *");
            Assert.Equal("3. Bb5 a6", PgnWriter.MoveText(game.Tree.Root, (_, m) => m));
        }

        [Fact]
        public void AFenWithoutMoveCountersStartsAtMoveOne()
            => Assert.Equal(0, new MoveTree("8/8/8/8/8/8/8/K6k b").Root.HalfMove);

        // ── Writer ───────────────────────────────────────────────────────────

        [Fact]
        public void MoveTextWritesVariationsWithMoveNumbers()
        {
            var game = PgnReader.Read("1. e4 e5 2. f4 exf4 (2... d5 3. exd5 Qxd5) 3. Bc4 (3. Nf3) 3... Qh4+ 4. Kf1 *");
            Assert.Equal("1. e4 e5 2. f4 exf4 ( 2... d5 3. exd5 Qxd5 ) 3. Bc4 ( 3. Nf3 ) 3... Qh4+ 4. Kf1",
                PgnWriter.MoveText(game.Tree.Root, (_, move) => move));
        }

        // A variation inside a variation was written twice, the first copy before the move it
        // replaces ("2... d5 ( 3. Nc3 ) 3. exd5 ( 3. Nc3 )"); re-importing then skipped moves.
        [Fact]
        public void AVariationInsideAVariationIsWrittenOnceAfterTheMoveItReplaces()
        {
            var game = PgnReader.Read(Gambit);
            string text = PgnWriter.MoveText(game.Tree.Root, (_, move) => move);
            Assert.Equal("1. e4 e5 2. f4 exf4 ( 2... d5 3. exd5 ( 3. Nc3 ) 3... Qxd5 ) 3. Bc4 Qh4+ 4. Kf1", text);
            Assert.Equal(0, PgnReader.Read(text + " 1-0").SkippedMoves);
        }

        [Fact]
        public void DeeplyNestedVariationsRoundTripWithoutSkippedMoves()
        {
            const string pgn = "1. e4 e5 2. Nf3 Nc6 (2... d6 3. d4 (3. Bc4 Be7 (3... h6 4. d4)) 3... exd4) (2... Nf6) 3. Bb5 *";
            var first = PgnReader.Read(pgn);
            string text = PgnWriter.MoveText(first.Tree.Root, (_, m) => m);
            var again = PgnReader.Read(text + " *");
            Assert.Equal(0, again.SkippedMoves);
            static IEnumerable<string> All(MoveNode n) => n.Children.SelectMany(c => new[] { c.UciMove }.Concat(All(c)));
            Assert.Equal(All(first.Tree.Root), All(again.Tree.Root));
        }

        [Fact]
        public void TheTokenCallbackAddsAnnotations()
        {
            var game = PgnReader.Read("1. e4 e5 *");
            Assert.Equal("1. e4 $1 e5", PgnWriter.MoveText(game.Tree.Root, (n, move) => n.SanMove == "e4" ? move + " $1" : move));
        }

        [Fact]
        public void LongMoveTextWrapsAt80Columns()
        {
            var game = PgnReader.Read(
                "1. e4 e5 2. Nf3 Nc6 3. Bb5 a6 4. Ba4 Nf6 5. O-O Be7 6. Re1 b5 7. Bb3 d6 8. c3 O-O 9. h3 Nb8 10. d4 Nbd7 *");
            var lines = PgnWriter.MoveText(game.Tree.Root, (_, m) => m).Replace("\r\n", "\n").Split('\n');
            Assert.True(lines.Length > 1);
            Assert.All(lines, l => Assert.True(l.Length <= 80, l));
        }

        [Fact]
        public void WrittenMoveTextReadsBackToTheSameTree()
        {
            var first = PgnReader.Read(Gambit);
            var again = PgnReader.Read(PgnWriter.MoveText(first.Tree.Root, (_, m) => m) + " 1-0");
            static IEnumerable<string> All(MoveNode n) => n.Children.SelectMany(c => new[] { c.UciMove + ":" + c.SanMove }.Concat(All(c)));
            Assert.Equal(All(first.Tree.Root), All(again.Tree.Root));
        }

        [Fact]
        public void PgnTextHelpersMapSymbolsAndNags()
        {
            Assert.Equal("$3", PgnText.GetNagForSymbol("!!"));
            Assert.Equal("?!", PgnText.GetSymbolForNag("$6"));
            Assert.Equal("Nf3", PgnText.StripAnnotationSymbols("Nf3!?"));
            Assert.Equal("??", PgnText.GetInlineSymbol("Qxh7??"));
        }
    }
}
