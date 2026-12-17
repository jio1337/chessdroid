using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ChessDroid.Models;
using ChessDroid.Services;

namespace ChessDroid.Tests.App.ExplanationAudit;

/// <summary>
/// The console line for each Lichess puzzle's first solution move (the app's Puzzles files:
/// position after the setup move, the forced solution as the engine line), against the
/// puzzle's themes. No engine needed: 20,000 puzzles take about ten seconds.
/// Off unless CHESSDROID_PUZZLE_AUDIT=&lt;out dir&gt;; CHESSDROID_PUZZLE_COUNT (default 20000).
/// Writes puzzle-audit-summary.txt (each theme: how often chessdroid says it; each claim: how
/// often no theme backs it, with samples) and puzzle-audit-full.txt. Themes are sparse — a
/// claim without one isn't wrong by itself; look at the samples.
/// </summary>
public class PuzzleAuditHarness
{
    // Lichess theme -> what chessdroid would say if it saw it.
    private static readonly (string theme, Regex says)[] Themes =
    {
        ("fork", new(@"fork", RegexOptions.IgnoreCase)),
        ("pin", new(@"\bpins?\b|pinned", RegexOptions.IgnoreCase)),
        ("skewer", new(@"skewer", RegexOptions.IgnoreCase)),
        ("discoveredAttack", new(@"discovered", RegexOptions.IgnoreCase)),
        ("doubleCheck", new(@"double check", RegexOptions.IgnoreCase)),
        ("discoveredCheck", new(@"discovered check|double check", RegexOptions.IgnoreCase)),
        ("attraction", new(@"decoy", RegexOptions.IgnoreCase)),
        ("deflection", new(@"deflect", RegexOptions.IgnoreCase)),
        ("smotheredMate", new(@"smothered", RegexOptions.IgnoreCase)),
        ("backRankMate", new(@"back-rank mate", RegexOptions.IgnoreCase)),
        ("anastasiaMate", new(@"Anastasia's mate", RegexOptions.IgnoreCase)),
        ("hookMate", new(@"hook mate", RegexOptions.IgnoreCase)),
        ("arabianMate", new(@"Arabian mate", RegexOptions.IgnoreCase)),
        ("bodenMate", new(@"Boden's mate", RegexOptions.IgnoreCase)),
        ("doubleBishopMate", new(@"double-bishop mate", RegexOptions.IgnoreCase)),
        ("dovetailMate", new(@"dovetail mate", RegexOptions.IgnoreCase)),
        ("operaMate", new(@"Opera mate", RegexOptions.IgnoreCase)),
        ("pillsburysMate", new(@"Pillsbury's mate", RegexOptions.IgnoreCase)),
        ("swallowstailMate", new(@"swallow's tail mate", RegexOptions.IgnoreCase)),
        ("epauletteMate", new(@"epaulette mate", RegexOptions.IgnoreCase)),
        ("cornerMate", new(@"corner mate", RegexOptions.IgnoreCase)),
        ("morphysMate", new(@"Morphy's mate", RegexOptions.IgnoreCase)),
        ("killBoxMate", new(@"kill box mate", RegexOptions.IgnoreCase)),
        ("vukovicMate", new(@"Vuković mate", RegexOptions.IgnoreCase)),
        ("blindSwineMate", new(@"blind swine mate", RegexOptions.IgnoreCase)),
        ("triangleMate", new(@"triangle mate", RegexOptions.IgnoreCase)),
        ("balestraMate", new(@"Balestra mate", RegexOptions.IgnoreCase)),
        ("interference", new(@"interference|\bcuts\b", RegexOptions.IgnoreCase)),
        ("clearance", new(@"\bclears\b", RegexOptions.IgnoreCase)),
        ("sacrifice", new(@"sacrific|gives up", RegexOptions.IgnoreCase)),
        ("enPassant", new(@"en passant", RegexOptions.IgnoreCase)),
        ("xRayAttack", new(@"x-ray", RegexOptions.IgnoreCase)),
        ("trappedPiece", new(@"trap", RegexOptions.IgnoreCase)),
        ("capturingDefender", new(@"removes defender|removal of the defender", RegexOptions.IgnoreCase)),
        ("intermezzo", new(@"zwischenzug", RegexOptions.IgnoreCase)),
        ("promotion", new(@"promot", RegexOptions.IgnoreCase)),
        ("mateIn1", new(@"checkmate", RegexOptions.IgnoreCase)),
        ("mateIn2", new(@"forced checkmate", RegexOptions.IgnoreCase)),
        ("mateIn3", new(@"forced checkmate", RegexOptions.IgnoreCase)),
        ("hangingPiece", new(@"undefended|hanging|\bwins\b|captures", RegexOptions.IgnoreCase)),
    };

    // chessdroid claims -> Lichess themes that would back them (for "said but not tagged").
    private static readonly (string claim, Regex says, string[] backedBy)[] Claims =
    {
        ("fork", new(@"fork", RegexOptions.IgnoreCase), new[] { "fork" }),
        ("pin", new(@"\bpins\b", RegexOptions.IgnoreCase), new[] { "pin" }),
        ("pinned", new(@"wins pinned", RegexOptions.IgnoreCase), new[] { "pin" }),
        ("skewer", new(@"skewers", RegexOptions.IgnoreCase), new[] { "skewer" }),
        ("discovered", new(@"discovered", RegexOptions.IgnoreCase), new[] { "discoveredAttack", "discoveredCheck", "doubleCheck" }),
        ("double check", new(@"double check", RegexOptions.IgnoreCase), new[] { "doubleCheck" }),
        ("decoy", new(@"decoy", RegexOptions.IgnoreCase), new[] { "attraction", "sacrifice" }),
        ("deflects", new(@"deflect", RegexOptions.IgnoreCase), new[] { "deflection" }),
        ("sacrifices", new(@"sacrific", RegexOptions.IgnoreCase), new[] { "sacrifice", "attraction", "deflection", "clearance" }),
        ("x-ray", new(@"x-ray", RegexOptions.IgnoreCase), new[] { "xRayAttack" }),
        ("traps", new(@"\btraps\b|is trapped", RegexOptions.IgnoreCase), new[] { "trappedPiece" }),
        ("removes defender", new(@"removes defender", RegexOptions.IgnoreCase), new[] { "capturingDefender", "deflection" }),
        ("zwischenzug", new(@"zwischenzug", RegexOptions.IgnoreCase), new[] { "intermezzo" }),
        ("smothered", new(@"smothered", RegexOptions.IgnoreCase), new[] { "smotheredMate" }),
        ("back-rank mate", new(@"back-rank mate", RegexOptions.IgnoreCase), new[] { "backRankMate" }),
        ("Anastasia's mate", new(@"Anastasia's mate", RegexOptions.IgnoreCase), new[] { "anastasiaMate" }),
        ("hook mate", new(@"hook mate", RegexOptions.IgnoreCase), new[] { "hookMate" }),
        ("Arabian mate", new(@"Arabian mate", RegexOptions.IgnoreCase), new[] { "arabianMate" }),
        ("Boden's mate", new(@"Boden's mate", RegexOptions.IgnoreCase), new[] { "bodenMate" }),
        ("double-bishop mate", new(@"double-bishop mate", RegexOptions.IgnoreCase), new[] { "doubleBishopMate" }),
        ("dovetail mate", new(@"dovetail mate", RegexOptions.IgnoreCase), new[] { "dovetailMate" }),
        ("Opera mate", new(@"Opera mate", RegexOptions.IgnoreCase), new[] { "operaMate" }),
        ("Pillsbury's mate", new(@"Pillsbury's mate", RegexOptions.IgnoreCase), new[] { "pillsburysMate" }),
        ("swallow's tail mate", new(@"swallow's tail mate", RegexOptions.IgnoreCase), new[] { "swallowstailMate" }),
        ("epaulette mate", new(@"epaulette mate", RegexOptions.IgnoreCase), new[] { "epauletteMate" }),
        ("corner mate", new(@"corner mate", RegexOptions.IgnoreCase), new[] { "cornerMate" }),
        ("Morphy's mate", new(@"Morphy's mate", RegexOptions.IgnoreCase), new[] { "morphysMate" }),
        ("kill box mate", new(@"kill box mate", RegexOptions.IgnoreCase), new[] { "killBoxMate" }),
        ("Vuković mate", new(@"Vuković mate", RegexOptions.IgnoreCase), new[] { "vukovicMate" }),
        ("blind swine mate", new(@"blind swine mate", RegexOptions.IgnoreCase), new[] { "blindSwineMate" }),
        ("triangle mate", new(@"triangle mate", RegexOptions.IgnoreCase), new[] { "triangleMate" }),
        ("Balestra mate", new(@"Balestra mate", RegexOptions.IgnoreCase), new[] { "balestraMate" }),
        ("interference", new(@"interference|\bcuts\b", RegexOptions.IgnoreCase), new[] { "interference" }),
        ("clears", new(@"\bclears\b", RegexOptions.IgnoreCase), new[] { "clearance", "discoveredAttack", "discoveredCheck" }),
        ("forced checkmate", new(@"forced checkmate", RegexOptions.IgnoreCase), new[] { "mate" }),
    };

    [Fact]
    public void Run()
    {
        string? outDir = Environment.GetEnvironmentVariable("CHESSDROID_PUZZLE_AUDIT");
        if (outDir == null) return;
        int count = int.TryParse(Environment.GetEnvironmentVariable("CHESSDROID_PUZZLE_COUNT"), out int c) ? c : 20000;
        string csv = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "ChessDroid.App", "Puzzles", "puzzles_001.csv");

        var tagged = new Dictionary<string, int>(); var found = new Dictionary<string, int>();
        var claimed = new Dictionary<string, int>(); var unbacked = new Dictionary<string, int>();
        var missedSamples = new Dictionary<string, List<string>>(); var unbackedSamples = new Dictionary<string, List<string>>();
        var errors = new List<string>();
        var full = new StringBuilder();
        int done = 0;

        foreach (string raw in File.ReadLines(csv).Skip(1))
        {
            if (done >= count) break;
            var f = raw.Split(',');
            if (f.Length < 8) continue;
            string fen0 = f[1]; string[] moves = f[2].Split(' ');
            var themes = new HashSet<string>(f[7].Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (moves.Length < 2) continue;
            done++;
            try
            {
                var s = new GameSession(); s.LoadFen(fen0); s.ExecuteMove(moves[0]);
                string fen = s.GetFen();
                bool whiteMoves = fen.Split(' ')[1] == "w";
                string pv = string.Join(' ', moves.Skip(1));
                string eval = themes.FirstOrDefault(t => t.StartsWith("mateIn", StringComparison.Ordinal)) is string mt
                    ? $"Mate in {(whiteMoves ? "+" : "-")}{mt["mateIn".Length..]}"
                    : themes.Contains("crushing") ? (whiteMoves ? "+4.00" : "-4.00")
                    : themes.Contains("advantage") ? (whiteMoves ? "+2.00" : "-2.00") : "+0.00";
                var (exp, thr, def) = ConsoleOutputFormatter.ComposeMoveLine(moves[1], fen, new List<string> { pv }, eval, eval,
                    includeThreats: true, previous: PreviousMove.Of(fen0, moves[0]));
                string said = $"{exp} | {thr} | {def}";
                string san = ChessNotationService.ConvertFullPvToSan(pv, fen, ChessRulesService.ApplyUciMove, ChessRulesService.CanReachSquare, ChessRulesService.FindAllPiecesOfSameType);
                string line = $"{f[0]}  [{f[7]}]  {eval}  {san}\n    -> {said}  https://lichess.org/training/{f[0]}";
                full.AppendLine(line);

                foreach (var (theme, says) in Themes)
                {
                    if (!themes.Contains(theme)) continue;
                    tagged[theme] = tagged.GetValueOrDefault(theme) + 1;
                    if (says.IsMatch(said)) found[theme] = found.GetValueOrDefault(theme) + 1;
                    else { var l = missedSamples.TryGetValue(theme, out var x) ? x : missedSamples[theme] = new(); if (l.Count < 40) l.Add(line); }
                }
                foreach (var (claim, says, backedBy) in Claims)
                {
                    if (!says.IsMatch(exp)) continue;
                    claimed[claim] = claimed.GetValueOrDefault(claim) + 1;
                    bool backed = backedBy.Any(b => b == "mate" ? themes.Any(t => t.StartsWith("mate", StringComparison.Ordinal)) : themes.Contains(b));
                    if (!backed)
                    {
                        unbacked[claim] = unbacked.GetValueOrDefault(claim) + 1;
                        var l = unbackedSamples.TryGetValue(claim, out var x) ? x : unbackedSamples[claim] = new(); if (l.Count < 40) l.Add(line);
                    }
                }
            }
            catch (Exception ex) { if (errors.Count < 50) errors.Add($"{f[0]}: {ex.GetType().Name} {ex.Message}"); }
        }

        var inv = CultureInfo.InvariantCulture;
        var sum = new StringBuilder(string.Create(inv, $"{done} puzzles\n\nTHEME (Lichess) -> chessdroid says it\n"));
        foreach (var (theme, _) in Themes)
            if (tagged.TryGetValue(theme, out int n))
                sum.AppendLine(inv, $"  {theme,-18} {found.GetValueOrDefault(theme),6} / {n,6}  ({100.0 * found.GetValueOrDefault(theme) / n,5:0.0}%)");
        sum.AppendLine("\nCLAIM (chessdroid) -> no backing theme");
        foreach (var (claim, _, _) in Claims)
            if (claimed.TryGetValue(claim, out int n))
                sum.AppendLine(inv, $"  {claim,-18} {unbacked.GetValueOrDefault(claim),6} / {n,6} unbacked  ({100.0 * unbacked.GetValueOrDefault(claim) / n,5:0.0}%)");
        sum.AppendLine(inv, $"\nerrors: {errors.Count}"); foreach (var e in errors) sum.AppendLine("  " + e);
        foreach (var kv in missedSamples) { sum.AppendLine(inv, $"\n=== MISSED {kv.Key}"); foreach (var l in kv.Value) sum.AppendLine(l); }
        foreach (var kv in unbackedSamples) { sum.AppendLine(inv, $"\n=== UNBACKED {kv.Key}"); foreach (var l in kv.Value) sum.AppendLine(l); }
        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "puzzle-audit-summary.txt"), sum.ToString());
        File.WriteAllText(Path.Combine(outDir, "puzzle-audit-full.txt"), full.ToString());
    }
}
