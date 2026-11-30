using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests
{
    /// <summary>
    /// Exports always wrote [Result "*"], so a game that ended in checkmate on the board, or an
    /// imported decided game saved again, lost its result (and with it the review's "Elo
    /// change" line, which needs one).
    /// </summary>
    public class GameResultTests
    {
        private const string FoolsMate = "rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3";       // White mated
        private const string BackRankMate = "3R2k1/5ppp/8/8/8/8/5PPP/6K1 b - - 1 1";                            // Black mated
        private const string Stalemate = "7k/5Q2/6K1/8/8/8/8/8 b - - 0 1";
        private const string Ongoing = "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2";

        [Theory]
        [InlineData(FoolsMate, "0-1")]
        [InlineData(BackRankMate, "1-0")]
        [InlineData(Stalemate, "1/2-1/2")]
        [InlineData(Ongoing, null)]
        public void FromFinalPosition(string fen, string? expected)
            => Assert.Equal(expected, GameResult.FromFinalPosition(fen));

        [Fact]
        public void Chess960MateIsRecognised()
            // Same back-rank mate, read under Chess960 rules (no castling rights involved).
            => Assert.Equal("1-0", GameResult.FromFinalPosition(BackRankMate, chess960: true));

        [Fact]
        public void BoardMateBeatsAnImportedOpenResult()
            => Assert.Equal("1-0", GameResult.ForExport(BackRankMate, false, "*", null));

        [Fact]
        public void ImportedResignationIsKeptWhileTheGameStillEndsThere()
            // Move counters may differ; the position is the same.
            => Assert.Equal("1-0", GameResult.ForExport(Ongoing, false, "1-0",
                   "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 9"));

        [Fact]
        public void ImportedResultIsDroppedOnceTheMovesChange()
            => Assert.Equal("*", GameResult.ForExport(Ongoing, false, "1-0",
                   "rnbqkbnr/pppp1ppp/8/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 1 2"));

        [Theory]
        [InlineData(null)]
        [InlineData("*")]
        [InlineData("")]
        public void NoDecidedResultMeansAnOpenOne(string? imported)
            => Assert.Equal("*", GameResult.ForExport(Ongoing, false, imported, Ongoing));
    }
}
