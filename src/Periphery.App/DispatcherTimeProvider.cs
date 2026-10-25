using System.Windows.Threading;

namespace Periphery.App;

/// <summary>A <see cref="TimeProvider"/> whose timers are <see cref="DispatcherTimer"/>s, so callbacks run on the UI thread.</summary>
sealed class DispatcherTimeProvider(Dispatcher dispatcher) : TimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(dispatcher, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    sealed class Timer : ITimer
    {
        readonly DispatcherTimer _timer;
        TimeSpan _period = Timeout.InfiniteTimeSpan;

        public Timer(Dispatcher dispatcher, TimerCallback callback, object? state)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            _timer.Tick += (_, _) =>
            {
                if (_period == Timeout.InfiniteTimeSpan) _timer.Stop();
                else _timer.Interval = _period;
                callback(state);
            };
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _timer.Stop();
            _period = period;
            if (dueTime == Timeout.InfiniteTimeSpan) return true;
            _timer.Interval = dueTime;
            _timer.Start();
            return true;
        }

        public void Dispose() => _timer.Stop();

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
