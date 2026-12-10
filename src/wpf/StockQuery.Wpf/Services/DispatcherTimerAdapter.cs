using System.Windows.Threading;

namespace StockQuery.Wpf.Services;

/// <summary>IPollTimer 的 DispatcherTimer 实现，确保 Tick 在 UI 线程触发。</summary>
public sealed class DispatcherTimerAdapter : IPollTimer
{
    private readonly DispatcherTimer _timer;

    public DispatcherTimerAdapter(TimeSpan interval)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = interval
        };
        _timer.Tick += (_, _) => Tick?.Invoke(this, EventArgs.Empty);
    }

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();
    public event EventHandler? Tick;
}
