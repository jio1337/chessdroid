using System.Runtime.InteropServices;

namespace ChessDroid.Controls
{
    /// <summary>
    /// Calls back on the control's thread about every 5 ms while running: frames for a short animation.
    /// A Windows Forms timer can't do that, its ticks come every 16 to 31 ms and only when the message
    /// queue is empty. A frame is asked for only once the last one ran, so a busy window gets fewer
    /// frames, not a backlog.
    /// </summary>
    internal sealed class FrameClock : IDisposable
    {
        private const int PeriodMs = 5;

        private readonly Control _control;
        private readonly Action _frame;
        private readonly System.Threading.Timer _timer;
        private volatile bool _running;
        private int _pending;

        public FrameClock(Control control, Action frame)
        {
            _control = control;
            _frame = frame;
            _timer = new System.Threading.Timer(_ => Request(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _ = timeBeginPeriod(1);   // Windows rounds timers to 15.6 ms otherwise; only while animating
            _timer.Change(PeriodMs, PeriodMs);
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            _ = timeEndPeriod(1);
        }

        private void Request()
        {
            if (!_running || !_control.IsHandleCreated || Interlocked.Exchange(ref _pending, 1) == 1) return;
            try
            {
                _control.BeginInvoke(() =>
                {
                    Interlocked.Exchange(ref _pending, 0);
                    if (_running) _frame();
                });
            }
            catch (InvalidOperationException) { Interlocked.Exchange(ref _pending, 0); }   // the window just closed
        }

        public void Dispose()
        {
            Stop();
            _timer.Dispose();
        }

        [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
    }
}
