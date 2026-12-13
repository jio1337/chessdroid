using System.Reflection;
using ChessDroid.Services;

namespace ChessDroid.Tests.App;

/// <summary>
/// The ⚔ column repeated what the explanation already said: "forks king and queen | ⚔ forks king
/// and queen, gives check" (Bc4+ Qxc4 Nxc4, found in live testing).
/// </summary>
public class ThreatColumnRedundancyTests
{
    private static bool Redundant(string threat, string explanation) => (bool)typeof(ConsoleOutputFormatter)
        .GetMethod("IsThreatRedundantWithExplanation", BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, new object[] { threat, explanation })!;

    [Fact]
    public void AForkAlreadyExplainedIsNotRepeated()
    {
        var (exp, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("e2c4",
            "r7/pp2pk1p/2n3p1/2p5/8/2b1B3/q1PNBPPP/1R1R2K1 w - - 0 17",
            new List<string> { "e2c4 a2c4 d2c4 b7b6 g1f1 c6b4" }, "+4.38", "+4.38", includeThreats: true);
        Assert.Contains("forks king and queen", exp);
        Assert.DoesNotContain("fork", threats);
        Assert.DoesNotContain("gives check", threats);
    }

    [Theory]
    [InlineData("forks rook and king", "forks king and rook")]
    [InlineData("forks queen and king", "royal fork (king and queen)")]
    [InlineData("attacks knight on e4", "forks knight and knight, controls center")]
    [InlineData("attacks bishop on d5", "pins bishop to king (absolute)")]
    [InlineData("attacks rook on f1", "discovered attack on rook")]
    [InlineData("gives check", "forks king and bishop, wins pawn")]
    public void SaidInTheExplanation(string threat, string explanation) => Assert.True(Redundant(threat, explanation));

    [Theory]
    [InlineData("forks bishop and rook", "forks king and rook")]
    [InlineData("attacks pawn on d5", "attacks pawn on b7")]
    [InlineData("gives check", "forks queen and rook")]
    public void NotSaidInTheExplanation(string threat, string explanation) => Assert.False(Redundant(threat, explanation));

    // Rd8+ Qxd8 Rxd8+: the queen takes the "forking" rook, so the fork claim is dropped, and the
    // check it used to hide stays (Schottlaender–Mackenzie 1876).
    [Fact]
    public void ACheckStaysWhenTheClaimThatCoveredItIsDropped()
    {
        var (exp, threats, _) = ConsoleOutputFormatter.ComposeMoveLine("d2d8",
            "r1q1k2r/ppp2pp1/1b3nnp/4p3/4P3/1PN1BN2/1PPRQPPP/3R2K1 w kq - 0 16",
            new List<string> { "d2d8 c8d8 d1d8 a8d8 e3b6 a7b6 e2b5 c7c6" }, "+0.99", "+1.85", includeThreats: true);
        Assert.DoesNotContain("fork", exp);
        Assert.Contains("gives check", threats);
    }
}
