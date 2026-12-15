using ChessDroid.Services;

namespace ChessDroid.Models
{
    public class CachedAnalysis
    {
        public string BestMove { get; set; } = "";
        public string Evaluation { get; set; } = "";
        public List<string> PVs { get; set; } = new();
        public List<string> Evaluations { get; set; } = new();
        public WDLInfo? WDL { get; set; }
        public int Depth { get; set; }

        /// <summary>
        /// An engine match's judge was cut short by the next move: shown as it is, at its own
        /// depth, until the background search replaces it (AnalysisController.FinishMatch).
        /// </summary>
        public bool Provisional { get; set; }
    }
}
