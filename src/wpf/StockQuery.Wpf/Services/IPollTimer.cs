namespace StockQuery.Wpf.Services;

/// <summary>轮询定时器抽象，让 CollectionViewModel 不直接依赖 DispatcherTimer，便于测试。</summary>
public interface IPollTimer
{
    void Start();
    void Stop();
    event EventHandler? Tick;
}
