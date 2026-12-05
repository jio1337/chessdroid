namespace ChessDroid.Services
{
    /// <summary>
    /// Handles engine path discovery and resolution
    /// </summary>
    public class EnginePathResolver
    {
        private readonly AppConfig config;

        public EnginePathResolver(AppConfig config)
        {
            this.config = config;
        }

        /// <summary>
        /// On launch, an unset engine (a fresh install, or one never set up) becomes the
        /// default from the Engines folder. Returns whether it set one.
        /// </summary>
        public bool PickDefaultIfUnset()
        {
            if (!string.IsNullOrEmpty(config.SelectedEngine)) return false;
            string? pick = PickDefaultEngine(GetAvailableEngines());
            if (pick == null) return false;
            config.SelectedEngine = pick;
            return true;
        }

        /// <summary>
        /// The default engine among <paramref name="engineFiles"/>: the newest Stockfish (by the
        /// number in its name, so stockfish19 beats stockfish8), otherwise the first by name.
        /// Null when there are none.
        /// </summary>
        public static string? PickDefaultEngine(IEnumerable<string> engineFiles)
        {
            var files = engineFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            var stockfish = files
                .Where(f => f.StartsWith("stockfish", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(VersionIn)
                .FirstOrDefault();
            return stockfish ?? files.FirstOrDefault();

            static int VersionIn(string file)
            {
                // The first number in the name: "stockfish_17_x64" is 17
                string digits = new(Path.GetFileNameWithoutExtension(file).SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
                return int.TryParse(digits,System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0;
            }
        }

        /// <summary>
        /// Gets all available engine executables in the Engines folder
        /// </summary>
        public string[] GetAvailableEngines()
        {
            string enginesFolder = config.GetEnginesPath();

            if (Directory.Exists(enginesFolder))
            {
                return Directory.GetFiles(enginesFolder, "*.exe")
                    .Select(Path.GetFileName)
                    .Where(name => name != null)
                    .Select(name => name!)
                    .ToArray();
            }

            return Array.Empty<string>();
        }
    }
}