namespace ChessDroid.Services
{
    /// <summary>
    /// Checks a FEN typed by the user before it goes on the board. The board itself reads any
    /// text, so without this "not a fen" became a board. Accepts what a FEN may leave out (the
    /// counters, as in EPD, or everything after the pieces); checks what is there.
    /// </summary>
    public static class FenValidator
    {
        private const string Pieces = "pnbrqkPNBRQK";

        /// <summary>What is wrong with <paramref name="fen"/>, or null when it can be loaded.</summary>
        public static string? Problem(string fen)
        {
            string[] fields = (fen ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length == 0) return "it is empty";
            if (fields.Length > 6) return $"it has {fields.Length} fields; a FEN has at most 6";

            string[] ranks = fields[0].Split('/');
            if (ranks.Length != 8) return "the board needs 8 ranks separated by '/'";
            int whiteKings = 0, blackKings = 0;
            for (int r = 0; r < 8; r++)
            {
                int squares = 0;
                foreach (char c in ranks[r])
                {
                    if (c >= '1' && c <= '8') squares += c - '0';
                    else if (Pieces.Contains(c))
                    {
                        squares++;
                        if (c == 'K') whiteKings++;
                        if (c == 'k') blackKings++;
                    }
                    else return $"rank {8 - r} has '{c}', which is not a piece";
                }
                if (squares != 8) return $"rank {8 - r} has {squares} squares, not 8";
            }
            if (whiteKings == 0) return "White has no king";
            if (blackKings == 0) return "Black has no king";
            if (whiteKings > 1) return $"White has {whiteKings} kings";
            if (blackKings > 1) return $"Black has {blackKings} kings";

            if (fields.Length > 1 && fields[1] != "w" && fields[1] != "b")
                return "the side to move must be 'w' or 'b'";
            if (fields.Length > 2 && fields[2] != "-" && !fields[2].All(c => "KQkq".Contains(c) || (c >= 'A' && c <= 'H') || (c >= 'a' && c <= 'h')))
                return $"castling '{fields[2]}' is not 'KQkq', file letters or '-'";
            if (fields.Length > 3 && fields[3] != "-"
                && !(fields[3].Length == 2 && fields[3][0] >= 'a' && fields[3][0] <= 'h' && (fields[3][1] == '3' || fields[3][1] == '6')))
                return $"en passant '{fields[3]}' is not a third- or sixth-rank square or '-'";
            for (int i = 4; i < fields.Length; i++)
                if (!uint.TryParse(fields[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _))
                    return "the move counters must be whole numbers";
            return null;
        }
    }
}
