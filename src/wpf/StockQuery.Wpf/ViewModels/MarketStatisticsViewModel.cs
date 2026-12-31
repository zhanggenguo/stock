using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

public static class MarketDateRange
{
    public static DateOnly ChinaToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
    public static (DateOnly From, DateOnly To) Preset(string mode, DateOnly today) => mode switch
    {
        "最近 30 天" => (today.AddDays(-29), today),
        "最近 60 天" => (today.AddDays(-59), today),
        "最近 120 天" => (today.AddDays(-119), today),
        "1 年" => (today.AddYears(-1), today),
        "2 年" => (today.AddYears(-2), today),
        "3 年" => (today.AddYears(-3), today),
        _ => throw new ArgumentException("未知查询区间。", nameof(mode))
    };
    public static (DateOnly From, DateOnly To)? Custom(int sy, int sm, int ey, int em, DateOnly today)
    {
        if (sy < 1900 || ey > 9999 || sm is < 1 or > 12 || em is < 1 or > 12 || sy > 9999 || ey < 1900)
            return null;
        var from = new DateOnly(sy, sm, 1);
        var endMonth = new DateOnly(ey, em, 1);
        if (from > endMonth || endMonth > today) return null;
        var to = new DateOnly(ey, em, DateTime.DaysInMonth(ey, em));
        return (from, to > today ? today : to);
    }
}

public sealed class MarketStatisticsViewModel : ViewModelBase, IDisposable
{
    private readonly MarketStatisticsClient _client;
    private CancellationTokenSource? _request;
    private bool _initialized;
    private string _mode = "3 年";
    private string _rangeText = "";
    private int _startYear, _startMonth, _endYear, _endMonth;
    public string[] Modes { get; } = ["最近 30 天", "最近 60 天", "最近 120 天", "1 年", "2 年", "3 年", "自定义"];
    public int[] Years { get; } = Enumerable.Range(1900, MarketDateRange.ChinaToday().Year - 1899).Reverse().ToArray();
    public int[] Months { get; } = Enumerable.Range(1, 12).ToArray();
    public IReadOnlyList<MarketStatisticsPoint> Points { get; private set; } = [];
    public event Action? PointsChanged;
    public string Mode
    {
        get => _mode;
        set
        {
            if (!SetField(ref _mode, value)) return;
            OnPropertyChanged(nameof(IsCustom));
            if (value != "自定义") ApplyCommand.Execute(null);
        }
    }
    public bool IsCustom => Mode == "自定义";
    public int StartYear { get => _startYear; set => SetField(ref _startYear, value); }
    public int StartMonth { get => _startMonth; set => SetField(ref _startMonth, value); }
    public int EndYear { get => _endYear; set => SetField(ref _endYear, value); }
    public int EndMonth { get => _endMonth; set => SetField(ref _endMonth, value); }
    public string RangeText { get => _rangeText; private set => SetField(ref _rangeText, value); }
    public ICommand LoadedCommand { get; }
    public ICommand ApplyCommand { get; }

    public MarketStatisticsViewModel(MarketStatisticsClient client)
    {
        _client = client;
        var today = MarketDateRange.ChinaToday();
        _startYear = today.Year - 3; _startMonth = today.Month;
        _endYear = today.Year; _endMonth = today.Month;
        ApplyCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        LoadedCommand = new RelayCommand(_ =>
        {
            if (_initialized) return;
            _initialized = true;
            ApplyCommand.Execute(null);
        });
    }

    private async Task LoadAsync()
    {
        var today = MarketDateRange.ChinaToday();
        var range = IsCustom ? MarketDateRange.Custom(StartYear, StartMonth, EndYear, EndMonth, today)
            : MarketDateRange.Preset(Mode, today);
        if (range is null) { ErrorText = "请选择有效的起止年月，结束月份不能晚于当前月份。"; return; }
        _request?.Cancel();
        var request = new CancellationTokenSource();
        _request = request;
        IsBusy = true; ErrorText = "";
        try
        {
            var result = await _client.QueryAsync(range.Value.From, range.Value.To, request.Token);
            if (request != _request) return;
            Points = result.Items.OrderBy(p => p.TradeDate, StringComparer.Ordinal).ToList();
            RangeText = $"{result.From} 至 {result.To} · {Points.Count:N0} 个交易日";
            if (Points.Count == 0) ErrorText = "所选范围暂无数据。";
            else if (Points.Any(p => p.TotalCap is null || p.FloatCap is null || p.TurnoverAmount is null))
                ErrorText = "部分日期指标缺失，图中保留空缺。";
            PointsChanged?.Invoke();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            if (request == _request) ErrorText = "当前 API 版本未提供综合统计，请更新并重启 API。";
        }
        catch (Exception) { if (request == _request) ErrorText = "统计查询失败，请检查 API 和数据库后重试。"; }
        finally
        {
            if (request == _request) { IsBusy = false; _request = null; }
            request.Dispose();
        }
    }
    public void Dispose() { _request?.Cancel(); _request = null; }
}
