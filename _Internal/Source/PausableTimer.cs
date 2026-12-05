namespace WorkChatMini;

// A periodic thread-pool timer that is fully disarmed while there is nothing to observe.
// SetRunning(true) fires once straight away, so work that is already blocking is still seen.
// SetRunning and Dispose are called from the UI thread.
internal sealed class PausableTimer : IDisposable
{
    private readonly System.Threading.Timer _timer;
    private readonly TimeSpan _interval;
    private bool _disposed;

    internal PausableTimer(Action tick, TimeSpan interval)
    {
        _interval = interval;
        _timer = new System.Threading.Timer(_ => tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    internal bool IsRunning { get; private set; }

    internal void SetRunning(bool running)
    {
        if (_disposed || running == IsRunning)
            return;
        IsRunning = running;
        if (running)
            _timer.Change(TimeSpan.Zero, _interval);
        else
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        IsRunning = false;
        _timer.Dispose();
    }
}
