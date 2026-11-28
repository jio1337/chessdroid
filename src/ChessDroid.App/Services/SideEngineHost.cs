using System.Diagnostics;

namespace ChessDroid.Services
{
    /// <summary>
    /// The second engine process continuous analysis uses for game/variation-move searches,
    /// while the main engine is busy with "go infinite". Started on first use and reused;
    /// replaced when a different engine is selected or the old one died (crashed mid-search, or
    /// exited while idle); one start at a time; never started again once disposed, so a search
    /// still in flight when the form closes can't leave a process behind.
    /// </summary>
    public sealed class SideEngineHost : IDisposable
    {
        private readonly Func<ChessEngineService> _factory;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private ChessEngineService? _engine;
        private string? _path;
        private readonly object _disposeLock = new();
        private volatile bool _disposed;

        public SideEngineHost(AppConfig config) : this(() => new ChessEngineService(config)) { }

        public SideEngineHost(Func<ChessEngineService> factory) => _factory = factory;

        /// <summary>A ready engine at <paramref name="path"/>, or null when it can't be started or the host is disposed.</summary>
        public async Task<ChessEngineService?> GetAsync(string path)
        {
            if (_disposed) return null;
            await _gate.WaitAsync();
            try
            {
                if (_disposed) return null;
                if (_engine != null && _path == path && _engine.State != EngineState.Error && _engine.IsEngineAlive())
                    return _engine;

                _engine?.Dispose(); // first use, a different engine selected, or it died
                _engine = null;
                _path = null;

                var engine = _factory();
                try
                {
                    await engine.InitializeAsync(path);
                }
                catch
                {
                    engine.Dispose();
                    throw;
                }
                if (engine.State != EngineState.Ready || !engine.IsEngineAlive())
                {
                    engine.Dispose();
                    return null;
                }
                lock (_disposeLock)
                {
                    if (!_disposed) // not closed while this one was starting
                    {
                        _engine = engine;
                        _path = path;
                        return engine;
                    }
                }
                engine.Dispose();
                return null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SideEngine] failed to start: {ex.Message}");
                return null;
            }
            finally { _gate.Release(); }
        }

        public void Dispose()
        {
            ChessEngineService? engine;
            lock (_disposeLock)
            {
                if (_disposed) return;
                _disposed = true;
                engine = _engine;
                _engine = null;
            }
            engine?.Dispose();
        }
    }
}
