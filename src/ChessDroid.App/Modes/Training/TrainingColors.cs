namespace ChessDroid.Modes.Training
{
    /// <summary>The square highlights every Training mode uses.</summary>
    internal static class TrainingColors
    {
        public static readonly Color Hint  = Color.FromArgb(120, 255, 235, 80);
        public static readonly Color Error = Color.FromArgb(175, 215, 50, 50);
        public static readonly Color Ok    = Color.FromArgb(175, 50, 205, 50);
    }

    /// <summary>The board Training's square-naming modes play on.</summary>
    internal static class TrainingBoard
    {
        public const string EmptyFen = "8/8/8/8/8/8/8/8 w - - 0 1";
    }
}
