namespace ChessDroid.Services
{
    /// <summary>
    /// Minimal file logger. Writes to logs/chessdroid-&lt;date&gt;.log next to the executable.
    /// Intentionally has no dependencies on AppConfig or WinForms so it can run even if those
    /// have failed to initialize.
    ///
    /// <see cref="LogException"/> is for crashes and lost data: every call is written.
    /// <see cref="LogHandled"/> is for exceptions the app catches and carries on from (an
    /// explanation detector that threw, an engine that stopped answering): they used to go to
    /// Debug.WriteLine only, invisible outside the debugger. Each distinct one is written once
    /// per session, up to <see cref="MaxHandledPerSession"/>, so a detector that throws on
    /// every move can't flood the log.
    /// </summary>
    public static class CrashLogger
    {
        internal const int MaxHandledPerSession = 50;

        private static readonly object _lock = new object();
        private static readonly HashSet<string> _handledSeen = new(StringComparer.Ordinal);

        internal static string LogFilePath => Path.Combine(
            AppContext.BaseDirectory, "logs", $"chessdroid-{DateTime.Now:yyyy-MM-dd}.log");

        public static void LogException(Exception ex, string context)
            => Write($"{context}{Environment.NewLine}{ex}");

        /// <summary>
        /// An exception the app caught and recovered from. Cancellations aren't errors and are
        /// skipped; the same context, type and message is written only once per session.
        /// <paramref name="detail"/> (the position, the move) is written with it but doesn't
        /// make it a different error.
        /// </summary>
        public static void LogHandled(Exception ex, string context, string? detail = null)
        {
            string where = string.IsNullOrEmpty(detail) ? context : $"{context} ({detail})";
            System.Diagnostics.Debug.WriteLine($"{where}: {ex}");
            if (ex is OperationCanceledException) return;
            if (!FirstTimeThisSession($"{context}|{ex.GetType().FullName}|{ex.Message}")) return;
            Write($"[handled] {where}{Environment.NewLine}{ex}");
        }

        /// <summary>Something wrong that isn't an exception (an engine's illegal move); once per session per message.</summary>
        public static void LogWarning(string message)
        {
            System.Diagnostics.Debug.WriteLine(message);
            if (!FirstTimeThisSession("warning|" + message)) return;
            Write($"[warning] {message}");
        }

        private static bool FirstTimeThisSession(string key)
        {
            lock (_lock)
            {
                if (_handledSeen.Count >= MaxHandledPerSession) return false;
                return _handledSeen.Add(key);
            }
        }

        /// <summary>Tests only: forget what has been written this session.</summary>
        internal static void ResetSessionForTests()
        {
            lock (_lock) _handledSeen.Clear();
        }

        private static void Write(string text)
        {
            try
            {
                lock (_lock)
                {
                    string dir = Path.Combine(AppContext.BaseDirectory, "logs");
                    Directory.CreateDirectory(dir);
                    string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {text}{Environment.NewLine}{Environment.NewLine}";
                    File.AppendAllText(LogFilePath, entry);
                }
            }
            catch
            {
                // Logging must never throw during exception handling; nothing further we can do.
            }
        }
    }
}
