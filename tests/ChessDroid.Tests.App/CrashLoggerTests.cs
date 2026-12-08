using ChessDroid.Services;
using Xunit;

namespace ChessDroid.Tests.App;

/// <summary>
/// Exceptions the app catches and carries on from used to go to Debug.WriteLine only, so a
/// detector that threw on every move left no trace outside the debugger. They now reach the
/// log file, once per distinct error per session.
/// </summary>
public class CrashLoggerTests
{
    private static int Count(string text)
    {
        string path = CrashLogger.LogFilePath;
        if (!File.Exists(path)) return 0;
        string log = File.ReadAllText(path);
        int n = 0, i = 0;
        while ((i = log.IndexOf(text, i, StringComparison.Ordinal)) >= 0) { n++; i += text.Length; }
        return n;
    }

    [Fact]
    public void AHandledExceptionIsLoggedOncePerSessionAndCancellationsNotAtAll()
    {
        CrashLogger.ResetSessionForTests();
        string id = Guid.NewGuid().ToString("N");

        CrashLogger.LogHandled(new InvalidOperationException("boom " + id), "Detector " + id);
        CrashLogger.LogHandled(new InvalidOperationException("boom " + id), "Detector " + id);
        Assert.Equal(1, Count("[handled] Detector " + id));
        Assert.Equal(1, Count("boom " + id));

        CrashLogger.LogHandled(new OperationCanceledException("cancel " + id), "Search " + id);
        Assert.Equal(0, Count("cancel " + id));

        CrashLogger.LogWarning("illegal move " + id);
        CrashLogger.LogWarning("illegal move " + id);
        Assert.Equal(1, Count("[warning] illegal move " + id));

        // A flood of different errors stops at the session cap.
        CrashLogger.ResetSessionForTests();
        for (int k = 0; k < CrashLogger.MaxHandledPerSession + 5; k++)
            CrashLogger.LogHandled(new InvalidOperationException($"flood {k} {id}"), "Flood " + id);
        Assert.InRange(Count("[handled] Flood " + id), 1, CrashLogger.MaxHandledPerSession);
        Assert.Equal(0, Count($"flood {CrashLogger.MaxHandledPerSession + 4} {id}"));
        CrashLogger.ResetSessionForTests();
    }
}
