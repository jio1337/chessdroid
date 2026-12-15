using System.Text.Json;
using ChessDroid.Services;

namespace ChessDroid.Tests.App.ExplanationAudit;

/// <summary>
/// Regressions from the corpus audit (see ExplanationAuditHarness), replayed through exactly
/// what the app shows for a line (ConsoleOutputFormatter.ComposeMoveLine) using the recorded
/// Stockfish lines in corpus.json — no engine needed. Each case names the game, the position
/// (the move played from it), and the candidate line being explained.
/// </summary>
public class ExplanationAuditRegressionTests
{
    private static readonly Lazy<List<ExplanationAuditHarness.Position>> Corpus = new(() =>
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "tests", "ChessDroid.Tests.App"))) d = d.Parent;
        string dir = Path.Combine(d!.FullName, "tests", "ChessDroid.Tests.App", "ExplanationAudit");
        return Directory.GetFiles(dir, "corpus*.json").OrderBy(f => f)
            .SelectMany(f => JsonSerializer.Deserialize<List<ExplanationAuditHarness.Position>>(File.ReadAllText(f))!)
            .ToList();
    });

    private static string Explain(string game, string label, string move)
    {
        int index = Corpus.Value.FindIndex(p => p.Game == game && p.Label == label);
        var pos = Corpus.Value[index];
        var line = pos.Lines.Single(l => l.Pv.Split(' ')[0] == move);
        var (exp, _, _) = ConsoleOutputFormatter.ComposeMoveLine(
            move, pos.Fen, pos.Lines.Select(l => l.Pv).ToList(), line.Eval, pos.Lines[0].Eval, includeThreats: true,
            previous: ExplanationAuditHarness.PreviousFor(Corpus.Value, index));
        return exp;
    }

    [Theory]
    // The originally reported position (after 18.Ne5): every Black move drops material.
    [InlineData("Mackenzie-Paulsen", "18...Nd5", "d7e8", "still loses queen for rook (Rxd8)")]
    [InlineData("Mackenzie-Paulsen", "18...Nd5", "e7f5", "still loses bishop (Rxd7)")]
    // Two-move tactic: …Bxe6 "wins pawn | saves bishop", but Bh7+ uncovers Rd1 on the queen.
    [InlineData("Mackenzie-Paulsen", "16...fxe6", "d7e6", "still loses queen for rook and pawn (Rxd8)")]
    // Moved piece simply taken: …Nb5 "attacks bishop" — the bishop takes it.
    [InlineData("Paulsen-Mackenzie", "23...Kh8", "c7b5", "loses knight (Bxb5)")]
    // Losing capture: …Qxf1+ "pins bishop, captures rook" — Qxf1 and Black is a queen for a rook down.
    [InlineData("Mackenzie-Blackburne", "22...Qh6", "h3f1", "loses queen for rook (Qxf1)")]
    // Check-fork one move later: …Rd7 "attacks queen | defends h7" — Qa8+ and Qxe8.
    [InlineData("Chigorin-Mackenzie", "30...e5", "d8d7", "loses rook (Qxe8)")]
    // Like-for-like swaps cancelled: not "bishop for bishop" — the real loss is axb4.
    [InlineData("MacDonnell-Mackenzie", "25...Bb6", "c5b4", "loses bishop for pawn (axb4)")]
    // Two of the same piece in return: "two pawns", not "pawn and pawn".
    [InlineData("Mackenzie-Judd (USA-03.Congress 1874 r1)", "23...Bg5", "b4c3", "loses rook for two pawns (fxe7)")]
    public void LineThatLosesMaterialSaysSo(string game, string label, string move, string expected)
        => Assert.Equal(expected, Explain(game, label, move));

    // ---- second corpus (games2.pgn): attack claims from a piece that's simply taken (A),
    // a refuted "hangs" (B), promotions (C), fake skewers (D), and the sacrifice wording.

    [Theory]
    // A: 13...b5 "creates threat on bishop" — Bxb5 just takes the pawn.
    [InlineData("Haughton-Mackenzie (USA-02.Congress 1871 r2)", "13...d6", "b7b5", "gives up pawn (Bxb5)")]
    // A: 19.Nc7+ "traps rook | wins rook on a8" — Qxc7; White is still winning, so it's a sacrifice.
    [InlineData("Mackenzie-Haughton (USA-02.Congress 1871 r1)", "19.Nc3", "d5c7", "sacrifices knight")]
    // C: 28.Rxc1? bxc1=Q — the rook swaps cancel out; the promotion is the loss.
    [InlineData("Mackenzie-Zukertort (London 1883)", "28.Qxd1", "b1c1", "allows promotion (bxc1=Q)")]
    // Mackenzie's 17.Qh6+!! against Mason (Paris 1878): the queen draws the king to h6 (Kxh6 Nf5+).
    [InlineData("Mackenzie-Mason", "17.Qh6+", "h5h6", "decoy sacrifice (queen), forced checkmate (mate in 6)")]
    public void SecondCorpusExplanation(string game, string label, string move, string expected)
        => Assert.Equal(expected, Explain(game, label, move));

    [Theory]
    // B: 23.c5! opens the a6-bishop onto the queen, but the engine line loses nothing.
    [InlineData("Mackenzie-Bird (Paris playoff-4pl 1878 r2)", "23.c5", "c4c5", "hangs")]
    // D: 20...Bxe3+ "skewers king (to the g1 rook)" — the king just takes it.
    [InlineData("Kennicott-Mackenzie (USA-03.Congress+ 1874 r1)", "20...Qe7", "b6e3", "skewer")]
    // 6...Bg4+ "skewers king, wins material" (Ke2 to Qd1) — Nf3 just blocks.
    [InlineData("Bock-Mackenzie (USA-03.Congress 1874 r1)", "6...Bg4+", "c8g4", "skewer")]
    // A trade (Bxc6 dxc6) is not a sacrifice.
    [InlineData("Mackenzie-Smith (USA-02.Congress 1871 r1)", "15.Bxc6", "a8c6", "sacrific")]
    public void SecondCorpusRefutedClaimIsGone(string game, string label, string move, string absent)
        => Assert.DoesNotContain(absent, Explain(game, label, move));

    // Reported live (Mackenzie–Bird, Paris 1878, after 21.Rf7), with the app's own engine lines:
    // 21...Qc6 read "loses bishop (Kxg2)", but that bishop is lost to Black's own later choice
    // deep in the PV (Qc6 Qg4 Qd6 Rxg7 Bxg2 Kxg2), not to Qc6 — the line is only 0.20 worse.
    [Fact]
    public void LossFromMoversOwnLaterChoiceIsNotBlamedOnTheMove()
    {
        string fen = ChessNotationService.GetFenAfterSanMoves(
            "e4 e6 d4 b6 Bd3 Bb7 Nh3 c5 c3 cxd4 cxd4 Nc6 Be3 Bb4+ Nc3 Nf6 O-O Bxc3 bxc3 Na5 " +
            "e5 Nd5 Qg4 Qc7 Rac1 O-O-O c4 f5 Qe2 Nxe3 fxe3 d6 Nf4 Rhe8 Nxe6 Rxe6 Bxf5 dxe5 " +
            "Bxe6+ Kb8 Rf7");
        var pvs = new List<string>
        {
            "c7d6 e6d5 b7a6 d4e5 d6a3 e2e1 a5c4 d5c4 a6c4 c1c4 a3a2",
            "c7c6 e2g4 c6d6 f7g7 b7g2 g1g2",
            "c7f7 e6f7 a7a6 c1d1 b7e4 e2h5 a5c6",
        };
        string Line(int i, string eval) =>
            ConsoleOutputFormatter.ComposeMoveLine(pvs[i].Split(' ')[0], fen, pvs, eval, "+4.49", includeThreats: true).explanation;

        Assert.DoesNotContain("loses", Line(1, "+4.69"));                  // …Qc6: no longer "loses bishop"
        Assert.Equal("loses queen for rook (Bxf7)", Line(2, "+6.32"));     // …Qxf7: a real loss, unchanged
    }

    // Reported live, same game after 22.d5: 22...Qc5 claimed "x-ray attack on rook" (c1) through
    // the c4 pawn — a pawn can't leave a file, and Nxc4 only swaps one blocker for another.
    // 22...Ba6 against Qe2 through the same pawn is a diagonal: c4-c5 does open it, so it stays.
    [Fact]
    public void NoXrayThroughPawnOnAFile()
    {
        string fen = ChessNotationService.GetFenAfterSanMoves(
            "e4 e6 d4 b6 Bd3 Bb7 Nh3 c5 c3 cxd4 cxd4 Nc6 Be3 Bb4+ Nc3 Nf6 O-O Bxc3 bxc3 Na5 " +
            "e5 Nd5 Qg4 Qc7 Rac1 O-O-O c4 f5 Qe2 Nxe3 fxe3 d6 Nf4 Rhe8 Nxe6 Rxe6 Bxf5 dxe5 " +
            "Bxe6+ Kb8 Rf7 Qd6 d5");
        var pvs = new List<string> { "b7a6 e2e1 a5c4 e1c3 d6c5 f7g7 c4e3 c3c5 b6c5 h2h4", "d6c5 h2h3 b7a6 g1h2 e5e4 e2f2 c5d6 f2f4 d6f4 e3f4" };

        Assert.DoesNotContain("x-ray", MovesExplanation.GenerateMoveExplanation("d6c5", fen, pvs, "+4.41"));
        Assert.Contains("x-ray attack on queen", MovesExplanation.GenerateMoveExplanation("b7a6", fen, pvs, "+4.28"));
    }

    // Reported live (Bock–Mackenzie, USA-03.Congress 1874, after 8...Bc5), with the app's own
    // engine lines: 9.Qe1 read "decoy sacrifice (traps piece)". It only offers a queen trade —
    // …Qxe1 Kxe1 — and the "trapped" queen on e1 is just recaptured.
    [Fact]
    public void QueenTradeOfferIsNotADecoy()
    {
        string fen = ChessNotationService.GetFenAfterSanMoves(
            "e4 e5 Nc3 Nc6 f4 exf4 d4 Qh4+ Ke2 d5 exd5 Bg4+ Nf3 O-O-O dxc6 Bc5");
        var pvs = new List<string>
        {
            "d1e1 h4h5 e2d1 g4f3 g2f3 h5f3 f1e2 d8d4 c1d2 d4d2",
            "c3b5 g4f3 g2f3 b7c6 c2c3 c6b5 d1d3 g8f6 e2d1 h4f2",
            "c6b7 c8b8 c3b5 g4f3 g2f3 a7a6 c2c3 a6b5 a2a4 b5b4",
        };
        string exp = ConsoleOutputFormatter.ComposeMoveLine("d1e1", fen, pvs, "+0.12", "+0.12", includeThreats: true).explanation;
        Assert.DoesNotContain("decoy", exp);
    }

    [Theory]
    // A piece given up to draw the king in, which is checked at once.
    [InlineData("Thompson-Mackenzie (GBR-ch 1868)", "10...Rb8", "f2d4")]               // …Qxd4+ Kxd4 Bg7+
    [InlineData("Metger-Mackenzie (DSB-05.Kongress 1887 r15)", "19...Qh4", "g3h2")]   // …Bh2+ Kxh2 Qh4+
    [InlineData("Mackenzie-Judd (Toledo m 1887)", "25.f4+", "h2h4")]                  // h4+ Kxh4 Nf5+
    public void KingDrawnInAndCheckedIsADecoy(string game, string label, string move)
        => Assert.Contains("decoy sacrifice", Explain(game, label, move));

    // Reported live (Thompson–Mackenzie, GBR-ch 1868, after 11.Rf1), with the app's own line:
    // 11...Qxd4+!! read "sacrifices queen for decisive advantage" — the Brilliant wording replaced
    // the mate, and the decoy went unmentioned because the engine's defence declines it (Kd2).
    // Taking (12.Kxd4, as played) walks into Bg7+.
    private const string ThompsonAfterRf1 =
        "e4 e5 f4 exf4 Nf3 g5 d4 g4 Ne5 Qh4+ Kd2 Qf2+ Kc3 Nc6 a3 d6 Nxc6 bxc6 Bd3 Rb8 Rf1";
    private static readonly List<string> ThompsonPvs = new() { "f2d4 c3d2 d4e3 d2c3 f8g7 e4e5 g7e5 c3c4 e3d4" };

    [Fact]
    public void ForcedMateDecoyIsNamed_EvenWhenTheLineDeclinesIt()
    {
        string fen = ChessNotationService.GetFenAfterSanMoves(ThompsonAfterRf1);
        Assert.Equal("decoy sacrifice (queen), forced checkmate (mate in 5)",
            MovesExplanation.GenerateMoveExplanation("f2d4", fen, ThompsonPvs, "Mate in -5"));
    }

    [Fact]
    public void BrilliantMateSacrificeKeepsTheMateAndTheDecoy()
    {
        string fen = ChessNotationService.GetFenAfterSanMoves(ThompsonAfterRf1);
        var (exp, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("f2d4", fen, ThompsonPvs, "Mate in -5", "Mate in -5",
            includeThreats: true, overrideExplanation: "sacrifices queen for decisive advantage");
        Assert.Equal("decoy sacrifice (queen), forced checkmate (mate in 5)", exp);
        Assert.Equal("", threats); // a forced mate needs no "⚔ gives check" — for Black too
    }

    // A forced mate where the king can't take the piece is not a decoy (18.Nhf5+ Bxf5).
    [Fact]
    public void ForcedMateWithoutAKingCaptureIsNotADecoy()
        => Assert.Equal("forced checkmate (mate in 5)", Explain("Mackenzie-Mason", "18.Nhf5+", "h4f5"));

    // The side to move is getting mated: not "forced checkmate", and no "🛡 stops checkmate threat".
    [Fact]
    public void SideBeingMatedIsNotSaidToMate()
    {
        var pos = Corpus.Value.Single(p => p.Game == "Mackenzie-Mason" && p.Label == "17...Kxh6");
        var line = pos.Lines.Single(l => l.Pv.Split(' ')[0] == "g7h6");
        var (exp, threats, defenses) = ConsoleOutputFormatter.ComposeMoveLine(
            "g7h6", pos.Fen, pos.Lines.Select(l => l.Pv).ToList(), line.Eval, pos.Lines[0].Eval, includeThreats: true);
        Assert.Equal("can't avoid checkmate (mate in 5)", exp);
        Assert.Equal(("", ""), (threats, defenses));
    }

    [Theory]
    // Queen trade offers / recaptures the old static check called "traps piece".
    [InlineData("Bock-Mackenzie (USA-03.Congress 1874 r1)", "9.Qd3", "d1e1")]
    [InlineData("Smith-Mackenzie (USA-02.Congress 1871 r2)", "17...Qxg6+", "e8g6")]
    [InlineData("Mackenzie-Judd (Toledo m 1887) #2", "5.Nd5", "d1e1")]
    // A check the king answers by stepping away, not by taking the bait.
    [InlineData("Mackenzie-Judd (Toledo m 1887)", "25.f4+", "f2f4")]
    // Trades the king recaptures, then a check: nothing was given away.
    [InlineData("Mackenzie-Smith (USA-02.Congress 1871 r1)", "20.Rxf8+", "f1f8")]     // Rxf8+ Kxf8 Rf1+
    [InlineData("Englisch-Mackenzie (Vienna 1882 r9)", "19.Rfd1", "d5d7")]           // Qxd7+ Kxd7 Rfd1+
    [InlineData("Kennicott-Mackenzie (USA-03.Congress+ 1874 r1)", "20...Qe7", "b6e3")] // …Bxe3+ Kxe3
    public void NoDecoyWithoutTheBaitBeingTakenAndPunished(string game, string label, string move)
        => Assert.DoesNotContain("decoy", Explain(game, label, move));

    // ---- third corpus (games3.pgn): positional/endgame games — Rubinstein, Capablanca,
    // Petrosian, Karpov, Carlsen.

    // A line that throws away a big edge is not "compensated" just because it's still ≈0:
    // 51.Ra7?? / 51.Rb7?? hang the c6 bishop, +5.41 → 0.00 (Carlsen–Vachier-Lagrave, Shamkir 2015).
    [Theory]
    [InlineData("Carlsen-Vachier Lagrave (Vugar Gashimov Mem 2015 2015)", "51.Rc7", "h7a7")]
    [InlineData("Carlsen-Vachier Lagrave (Vugar Gashimov Mem 2015 2015)", "51.Rc7", "h7b7")]
    public void LineFarBelowBestThatDropsMaterialSaysSo(string game, string label, string move)
        => Assert.Equal("loses bishop (Rxc6)", Explain(game, label, move));

    // Prophylaxis is a quiet push that takes away a square the opponent wanted: h3 vs …Bg4 hitting Nf3.
    [Fact]
    public void QuietPushAgainstAnActivePieceIsProphylactic()
        => Assert.Contains("prophylactic — prevents Bg4", Explain("Mackenzie-Paulsen", "9.Nc3", "h2h3"));

    // Not prophylaxis: a capture (…dxc4 only stops Bd3 as a by-product), a push that attacks a piece
    // (…h6 hits the g5 bishop), and a square the piece already stands next to (15.c3 "prevents Nb4"
    // with Black's queen already on b4 — the push attacks it).
    [Theory]
    [InlineData("Djurhuus-Carlsen (ch-NOR 2006)", "5...dxc4", "d5c4")]
    [InlineData("MacDonnell-Mackenzie (London m3 1862 r7)", "8...Nbd7", "h7h6")]
    [InlineData("Whitaker-Capablanca (New York National 1913)", "15.Qe2", "c2c3")]
    public void CapturesAndAttackingPushesAreNotProphylactic(string game, string label, string move)
        => Assert.DoesNotContain("prophylactic", Explain(game, label, move));

    // 15.c3 is defended by Qe1, but …Nxc3 wins it (Qxc3?? Qxc3): a pawn sacrifice, not "attacks queen".
    [Fact]
    public void DefendedPawnThatTheLineWinsIsASacrifice()
        => Assert.StartsWith("sacrifices pawn",
            Explain("Whitaker-Capablanca (New York National 1913)", "15.Qe2", "c2c3"));

    // ---- fourth corpus (games4.pgn): club-level games (1300-2000), names anonymised.

    // A sacrificed passed pawn is gone: no "creates dangerous passed b-pawn | b-pawn threatens
    // promotion" after …b2 Bxb2.
    [Fact]
    public void SacrificedPassedPawnMakesNoPassedPawnClaims()
    {
        var (exp, threats, _) = ComposeWithThreats("Club10 1677-1704 (German Amateur Ch 2026/27 Group E r4.22)", "52...h5", "b3b2");
        Assert.Equal("sacrifices pawn", exp);
        Assert.DoesNotContain("promotion", threats);
    }

    // The h-pawn was passed before …h5 (White has no g- or h-pawns): pushing it doesn't create one.
    [Fact]
    public void PushingAnAlreadyPassedPawnDoesNotCreateOne()
    {
        var (exp, _, _) = ComposeWithThreats("Club10 1677-1704 (German Amateur Ch 2026/27 Group E r4.22)", "52...h5", "h6h5");
        Assert.DoesNotContain("creates passed", exp);
        Assert.Contains("advances passed h-pawn", exp);
    }

    // 50.Be7+ is a real discovered check and Bxg5 takes a rook, but …Kxf7 takes one back:
    // a quiet move's "wins rook" needs the line to keep it.
    [Fact]
    public void QuietMoveDoesNotWinWhatTheLineGivesBack()
        => Assert.Equal("discovered check, clears f-file for rook",
            Explain("Club12 1546-1533 (German Amateur Ch 2026/27 Group F r3.8)", "50.Bxg5+", "f6e7"));

    // A rook for a bishop is the exchange: 50.Bxg5+ Kxg5, and 50.Bd8+ Ke4 Bxg5 Rxg5.
    [Theory]
    [InlineData("f6g5", "discovered check, wins the exchange")]
    [InlineData("f6d8", "discovered check, wins the exchange, clears f-file for rook")]
    public void RookForAMinorPieceWinsTheExchange(string move, string expected)
        => Assert.Equal(expected, Explain("Club12 1546-1533 (German Amateur Ch 2026/27 Group F r3.8)", "50.Bxg5+", move));

    // 12...Nd3+ Bxd3 Qxa8 wins back the rook like 12...Qxa8, but gives the knight first: not a
    // "zwischenzug" (Berserk 13 vs Ethereal 14.40, chessdroid engine match 2026).
    [Theory]
    [InlineData("b4d3", "loses knight (Bxd3)")]
    [InlineData("b4c2", "loses knight (Qxc2)")]
    public void CheckThatGivesAPieceBeforeRecapturingLosesIt(string move, string expected)
    {
        const string fen = "R2qkbnr/3b1ppp/1p2p3/1P6/1n6/4PN2/1B1P2PP/1N1QKB1R b Kk - 0 12";
        var pvs = new List<string>
        {
            "d8a8 f1c4 a8e4 c4e2 g8f6 e1g1 f8e7 f3e5 e4b7 d1a4",
            "b4d3 f1d3 d8a8 e1g1 g8f6 d1c2 f8d6 b2e5 a8b8 e5d6",
            "b4c2 d1c2 d8a8 f1e2 g8f6 e1g1 f8d6 g1h1 e8g8 c2d3",
        };
        var evals = new[] { "+1.06", "+5.00", "+5.14" };
        int i = pvs.FindIndex(p => p.StartsWith(move, StringComparison.Ordinal));
        var (exp, _, _) = ConsoleOutputFormatter.ComposeMoveLine(move, fen, pvs, evals[i], evals[0], includeThreats: true);
        Assert.Equal(expected, exp);
    }

    // A zwischenzug improves on taking back at once. 18...Nh6+ Qxh6 gxh6 just gives the knight
    // that 18...hxg6 keeps (-2.85 vs -7.45); 14.Re1+ before Qxf6 is the real thing (best line).
    [Fact]
    public void CheckThatDoesWorseThanRecapturingIsNoZwischenzug()
        => Assert.DoesNotContain("zwischenzug", Explain("Smith-Mackenzie (USA-02.Congress 1871 r2)", "18...hxg6", "f5h6"));

    // Same position, 18...Be2+ Nxe2 hxg6 (-4.73): a bishop thrown away, but in a won position
    // only an Inaccuracy, so the material comparison with 18...hxg6 has to catch it.
    [Fact]
    public void CheckThatEndsMaterialBehindTheBestLineIsNoZwischenzug()
        => Assert.Equal("sacrifices bishop", Explain("Smith-Mackenzie (USA-02.Congress 1871 r2)", "18...hxg6", "a6e2"));

    [Fact]
    public void ACheckThatOnlyMakesTheCapturePossibleIsNoZwischenzug()
        => Assert.DoesNotContain("zwischenzug", Explain("Mackenzie-Hosmer", "14.Re1+", "f1e1"));

    // A gain promised by a line a Mistake below best, whose continuation wins nothing, isn't
    // real: 14.Re1 (-4.17 vs 14.Qxd2 -0.83) "traps knight" — the d2 knight is never taken.
    [Fact]
    public void ClaimedGainOnAMistakeLineThatWinsNothingIsDropped()
        => Assert.Equal("rook on half-open e-file", Explain("Club10 1677-1704 (German Amateur Ch 2026/27 Group E r4.22)", "14.Qxd2", "f1e1"));

    // CCRL Blitz: 23.Bd2 (+0.98 vs 23.Ra3 +3.73) "traps queen | ⚔ wins queen on c3" — the
    // queen walks out with …Nd4 Nxd4 Qxd4+. The line wins nothing, so neither claim stands.
    [Fact]
    public void ThreatToWinAPieceTheLineNeverTakesIsDroppedOnAMistake()
    {
        var pos = Corpus.Value.Single(p => p.Game.StartsWith("CCRL22 ", StringComparison.Ordinal) && p.Label == "23.Ra3");
        var line = pos.Lines.Single(l => l.Pv.Split(' ')[0] == "e3d2");
        var (exp, threats, _) = ConsoleOutputFormatter.ComposeMoveLine(
            "e3d2", pos.Fen, pos.Lines.Select(l => l.Pv).ToList(), line.Eval, pos.Lines[0].Eval, includeThreats: true);
        Assert.Equal("creates threat on queen", exp);
        Assert.DoesNotContain("wins queen", threats);
    }

    // A moved piece the reply takes threatens nothing, even when it is taken back:
    // 7.e5 "creates threat on knight" — …dxe5 (then dxe5).
    [Fact]
    public void ThreatsOfAPieceThatIsTakenAreDropped()
        => Assert.Equal("e-pawn break", Explain("Mackenzie-Haughton (USA-02.Congress 1871 r1)", "7.e5", "e4e5"));

    // …but threats from other pieces stand: 22.Neg5 Bxg5 Nxg5 keeps the threat to f4 — as an
    // attack, since the line (…Qxg5) never takes the pawn.
    [Fact]
    public void ThreatsOfOtherPiecesSurviveTheCapture()
    {
        const string game = "Elder-Mackenzie (USA-02.Congress 1871 r3)";
        var pos = Corpus.Value.Single(p => p.Game == game && p.Label == "22.Nc3");
        var line = pos.Lines.Single(l => l.Pv.Split(' ')[0] == "e4g5");
        var (_, threats, _) = ConsoleOutputFormatter.ComposeMoveLine(
            "e4g5", pos.Fen, pos.Lines.Select(l => l.Pv).ToList(), line.Eval, pos.Lines[0].Eval, includeThreats: true);
        Assert.Contains("attacks pawn on f4", threats);
    }

    // 17...Be7 Nxe4 Qc7 Nc5 Bxc5 dxc5 (and Bf8 likewise): one bishop is lost, the other is
    // traded for the knight. Not "loses two bishops for knight".
    [Theory]
    [InlineData("b4e7")]
    [InlineData("b4f8")]
    public void BishopTradedForKnightIsNotCountedAsLost(string move)
        => Assert.Equal("loses bishop (Nxe4)",
            Explain("Club12 1546-1533 (German Amateur Ch 2026/27 Group F r3.8)", "17...Bxc3", move));

    // 9.Qxd4 takes back the knight from 8...Nxd4, and the e4 knight it hits isn't trapped:
    // …Nc5 is attacked only by the queen and defended by Be7 (the line plays it).
    [Fact]
    public void RecaptureIsNotAWin_AndAKnightWithADefendedEscapeIsNotTrapped()
    {
        var (exp, threats, _) = ComposeWithThreats("Mackenzie-Hosmer", "9.Qxd4", "d1d4");
        Assert.Equal("recaptures knight, controls center", exp);
        Assert.Equal("attacks knight on e4", threats);
    }

    // 11.axb3 after 10...Nxb3 only levels the material.
    [Fact]
    public void TakingBackTheBishopsCapturerRecapturesIt()
        => Assert.Equal("recaptures knight, prepares fianchetto Bb2", Explain("Mackenzie-Hosmer", "11.axb3", "a2b3"));

    // Club24 36.Rf2 hits the e2 knight, but …Ng3 is covered by the g6 rook and only the
    // king attacks it: not trapped, so no "traps knight" / "wins knight on e2".
    [Fact]
    public void KnightThatOnlyTheKingCanReachIsNotTrapped()
    {
        var (exp, threats, _) = ComposeWithThreats("Club24 1854-1999 (FIDE World Amateur Ch 2026 U2000 r5.12)", "36.Rf2", "f3f2");
        Assert.DoesNotContain("traps", exp);
        Assert.DoesNotContain("trapped", threats);
        Assert.DoesNotContain("wins knight", threats);
    }

    private static (string exp, string threats, string defenses) ComposeWithThreats(string game, string label, string move)
    {
        var pos = Corpus.Value.Single(p => p.Game == game && p.Label == label);
        var line = pos.Lines.Single(l => l.Pv.Split(' ')[0] == move);
        return ConsoleOutputFormatter.ComposeMoveLine(
            move, pos.Fen, pos.Lines.Select(l => l.Pv).ToList(), line.Eval, pos.Lines[0].Eval, includeThreats: true);
    }

    // A quiet pawn step that supports a neighbour's push into contested ground, which then hits
    // something: …h6 for …g5 against h4 (Djurhuus–Carlsen), 1…c6 for …d5 (Caro-Kann), c3 for d4
    // (Evans Gambit), …b6 for …c5 next to the fianchetto.
    [Theory]
    [InlineData("Djurhuus-Carlsen (ch-NOR 2006)", "41...Kc4", "h7h6", "prepares g5")]
    [InlineData("Chigorin-Mackenzie", "1...e5", "c7c6", "prepares d5")]   // c7 was beside b7 and d7: already connected
    [InlineData("Mackenzie-Paulsen", "5.c3", "c2c3", "creates threat on bishop, prepares d4")]
    [InlineData("Elder-Mackenzie (USA-02.Congress 1871 r3)", "3...Nf6", "b7b6", "prepares c5 and fianchetto Bb7")]
    public void PawnStepPreparesANeighboursPush(string game, string label, string move, string expected)
        => Assert.Equal(expected, Explain(game, label, move));

    // With two pushes to choose from, the one the line plays: 2.c3 against the Sicilian (the Alapin)
    // read "prepares b4", in a line with d4. Without one in the next three moves, the one nearer the
    // centre: 2…e6 doesn't prepare …f5.
    [Theory]
    [InlineData("rnbqkbnr/pp1ppppp/8/2p5/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 2", "c2c3 d7d5 e4d5 d8d5 g1f3 b8c6 d2d4 g8f6 f1e2 c8f5", "prepares d4")]
    [InlineData("rnbqkbnr/pp1ppppp/8/2p5/4P3/8/PPPP1PPP/RNBQKBNR w KQkq - 0 2", "c2c3 g8f6", "prepares d4")]
    [InlineData("rnbqkb1r/pppp2pp/4pn2/5p2/2PP4/2N1P3/PP3PPP/R1BQKBNR b KQkq - 0 4", "c7c6 f1d3 d7d5 g1h3 f8d6", "prepares d5")]
    [InlineData("rnbqkbnr/pp1ppppp/8/2p5/4P3/5N2/PPPP1PPP/RNBQKB1R b KQkq - 1 2", "e7e6 d2d4 c5d4 f3d4 g8f6 b1c3 b8c6 d4b5 f7f5", "prepares d5")]
    public void PawnStepPreparesThePushTheLinePlays(string fen, string line, string expected)
        => Assert.Equal(expected, ConsoleOutputFormatter.ComposeMoveLine(line.Split(' ')[0], fen,
            new List<string> { line }, "+0.35", "+0.35", includeThreats: true).explanation);

    // h3 supports g4, but a pawn on g4 would hit nothing: no plan to name (and h3's real job,
    // stopping …Bg4, keeps its place).
    [Fact]
    public void SupportedPushThatHitsNothingPreparesNothing()
        => Assert.DoesNotContain("prepares g4", Explain("Mackenzie-Paulsen", "9.Nc3", "h2h3"));

    // A pawn push the opponent takes and keeps: "sacrifices pawn" when the engine rates the line
    // sound (b4 Bxb4, +0.01), "gives up pawn (…)" when not — and claims about that pawn being
    // passed or promoting go with it (…a5 Rxa5, 45.e7 Nxe7).
    [Theory]
    [InlineData("Mackenzie-Bird (DSB-04.Kongress 1885 r5)", "8.Ba4", "b2b4", "sacrifices pawn")]
    [InlineData("Rubinstein-Reti (Berlin Tageblatt 1928)", "30...Ke6", "a7a5", "gives up pawn (Rxa5)")]
    [InlineData("Ljubojevic-Karpov (Linares 1981)", "45.Bg5", "e6e7", "gives up pawn (Nxe7)")]
    public void PawnTakenAndKeptIsGivenUp(string game, string label, string move, string expected)
        => Assert.Equal(expected, Explain(game, label, move));

    // 2.f4 exf4 (King's Gambit, Stockfish 18 depth 15: −0.64 vs Nf3 +0.32): an unsound gambit
    // reads "gives up pawn (exf4)", not "advances f-pawn". Not in the corpus — the game-move line.
    [Fact]
    public void KingsGambitGivesUpThePawn()
    {
        const string fen = "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e6 0 2";
        var pvs = new List<string> { "g1f3 b8c6 f1b5 a7a6", "b1c3 b8c6 g1f3 g8f6", "d2d4 e5d4 g1f3 f8b4",
                                     "f2f4 e5f4 f1c4 d8h4 e1f1 g8f6 g1f3 h4h6" };
        var (exp, _, _) = ConsoleOutputFormatter.ComposeMoveLine("f2f4", fen, pvs, "-0.64", "+0.32", includeThreats: true);
        Assert.Equal("gives up pawn (exf4), f-pawn break", exp);
    }

    // Taken but won back: after a check in between (Nc4 Bxc4 Nf5+ Kd8 Qxc4), straight away
    // (Qb6+ Qxb6 axb6), or by winning something else (…Ndb4 Nxb4 Kxg7). Trades, not sacrifices.
    [Theory]
    [InlineData("Kennicott-Mackenzie (USA-03.Congress+ 1874 r1)", "17.Kf2", "d2c4")]
    [InlineData("Haughton-Mackenzie (USA-02.Congress 1871 r2)", "21...Qb6+", "f6b6")]
    [InlineData("Petrosian-Smejkal (IBM 1973)", "13...Kxg7", "d5b4")]
    public void PieceWonBackIsNotASacrifice(string game, string label, string move)
    {
        string exp = Explain(game, label, move);
        Assert.DoesNotContain("sacrific", exp);
        Assert.DoesNotContain("gives up", exp);
    }

    // 8.Bg5 hits the d8 queen: "creates threat on queen" already says it, no ", attacks queen" repeat.
    [Fact]
    public void ThreatIsNotRepeatedAsAPlainAttack()
        => Assert.Equal("creates threat on queen", Explain("Mackenzie-Paulsen", "8.cxd4", "c1g5"));

    // 51.Rc7 slides along the 7th rank from h7: the rook was already there, nothing "penetrates".
    [Fact]
    public void RookAlreadyOnSeventhDoesNotPenetrate()
        => Assert.DoesNotContain("7th rank",
            Explain("Carlsen-Vachier Lagrave (Vugar Gashimov Mem 2015 2015)", "51.Rc7", "h7c7"));

    // A discovered attack whose target just takes the uncovered rook, and a file "cleared" for that
    // rook: 30.Qg2/Qf3/Qb7 …Rxc1 (Petrosian–Smejkal, IBM 1973).
    [Theory]
    [InlineData("c6g2")]
    [InlineData("c6f3")]
    [InlineData("c6b7")]
    public void NoDiscoveredAttackWhenTheTargetTakesTheAttacker(string move)
    {
        string exp = Explain("Petrosian-Smejkal (IBM 1973)", "30.Qg2", move);
        Assert.DoesNotContain("discovered attack", exp);
        Assert.DoesNotContain("clears c-file", exp);
    }

    // 28.Rxe4 Rxc7 is an even trade on the spot; a pawn picked up later doesn't make it "wins".
    [Fact]
    public void CaptureTradedStraightBackIsACaptureNotAWin()
        => Assert.Equal("captures knight, activates rook",
            Explain("Club05 1499-1469 (German Amateur Ch 2026/27 Group G r4.9)", "28.Nb5", "e3e4"));

    // In a line the engine still likes, a piece given to the opponent's very next move is named
    // neutrally. CCRL Blitz 19...Rad8 "saves rook": the c7 knight forked both rooks, Nxe8 Rxe8.
    // Petrosian–Smejkal 30.Qf3 "saves queen": Rxc1, then checks forever.
    [Theory]
    [InlineData("CCRL01", "19...hxg4", "a8d8", "gives up the exchange (Nxe8)")]
    [InlineData("Petrosian-Smejkal (IBM 1973)", "30.Qg2", "c6f3", "gives up rook for perpetual check")]
    public void MaterialGivenInASoundLineIsNamed(string gamePrefix, string label, string move, string expected)
    {
        var pos = Corpus.Value.Single(p => p.Game.StartsWith(gamePrefix, StringComparison.Ordinal) && p.Label == label);
        var line = pos.Lines.Single(l => l.Pv.Split(' ')[0] == move);
        var (exp, _, _) = ConsoleOutputFormatter.ComposeMoveLine(
            move, pos.Fen, pos.Lines.Select(l => l.Pv).ToList(), line.Eval, pos.Lines[0].Eval, includeThreats: true);
        Assert.Equal(expected, exp);
    }

    // 23.Qb4 "wins undefended knight … knight on c4 is trapped": the knight takes the b6 rook and
    // the queen recaptures — rook for knight, not a won knight (Karpov–Kamsky, FIDE-Wch 1996).
    [Fact]
    public void PieceThatEscapesByCapturingIsNotWonOrTrapped()
    {
        string exp = Explain("Karpov-Kamsky (FIDE-Wch 1996)", "23.Qb4", "d2b4");
        Assert.DoesNotContain("wins undefended knight", exp);
        Assert.DoesNotContain("trapped", exp);
        // Karpov gives the exchange on purpose (+0.97): say so rather than list side claims.
        Assert.Equal("gives up the exchange (Nxb6)", exp);
    }

    [Theory]
    // A capture the line gives back is "captures", not "wins": 4...dxc4 (Bxc4) in the QGD,
    // 13...Kxg7 recapturing in a trade (Rubinstein–Réti 1928, Petrosian–Smejkal 1973) — which,
    // with the move before known (13.Bxg7), reads "recaptures".
    [InlineData("Rubinstein-Reti (Berlin Tageblatt 1928)", "4...Nbd7", "d5c4", "captures pawn")]
    [InlineData("Petrosian-Smejkal (IBM 1973)", "13...Kxg7", "g8g7", "recaptures bishop")]
    // Taking back a pawn just taken only levels the material: 8.dxe6 fxe6.
    [InlineData("Rubinstein-Reti (Berlin Tageblatt 1928)", "8...fxe6", "f7e6", "recaptures pawn")]
    public void WinsOnlyWhatTheLineKeeps(string game, string label, string move, string expected)
        => Assert.Equal(expected, Explain(game, label, move));

    // 36.Qg5 gives up a rook to force perpetual check (0.00, best line +1.27): say that, not "loses rook".
    [Fact]
    public void RookGivenForPerpetualCheck()
        => Assert.Equal("gives up rook for perpetual check", Explain("MacDonnell-Mackenzie", "36.Qh3", "g3g5"));

    [Theory]
    // 22.Rxg7+ drops a knight for a pawn but White is still +7.59: not worth calling a loss.
    [InlineData("Paulsen-Mackenzie", "22.Qh6", "g1g7")]
    // Mackenzie's 14.Nxf7 piece sacrifice, the engine's top choice.
    [InlineData("Mackenzie-Blackburne", "14.Nxf7", "d6f7")]
    public void SoundSacrificeIsNotCalledALoss(string game, string label, string move)
        => Assert.DoesNotContain("loses", Explain(game, label, move));
}
