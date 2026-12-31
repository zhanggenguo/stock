using System.Net;
using System.Net.Http;
using System.Globalization;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

public sealed record DeviationPeriodOption(string Label, int Months);

public sealed class MarketDeviationViewModel : ViewModelBase, IDisposable
{
    private readonly MarketStatisticsClient _client;
    private CancellationTokenSource? _request;
    private DateTime? _baseDate;
    private string _customDays = "30";
    private DeviationPeriodOption? _selectedPeriod;
    private MarketDeviationSeries? _series;

    public MarketDeviationViewModel(MarketStatisticsClient client)
    {
        _client = client;
        _selectedPeriod = Periods[0];
        QueryCommand = new AsyncRelayCommand(_ => QueryAsync(), ex => ReportError(ex.Message));
    }

    public DateTime? BaseDate { get => _baseDate; set => SetField(ref _baseDate, value); }
    public IReadOnlyList<DeviationPeriodOption> Periods { get; } =
    [
        new("最近 1 个月", 1), new("最近 3 个月", 3), new("最近 6 个月", 6),
        new("最近 1 年", 12), new("最近 2 年", 24), new("最近 3 年", 36), new("自定义", 0)
    ];
    public DeviationPeriodOption? SelectedPeriod
    {
        get => _selectedPeriod;
        set
        {
            if (SetField(ref _selectedPeriod, value)) OnPropertyChanged(nameof(IsCustomPeriod));
        }
    }
    public bool IsCustomPeriod => SelectedPeriod?.Months == 0;
    /// <summary>自定义区间包含基准日的自然日数量。</summary>
    public string CustomDays { get => _customDays; set => SetField(ref _customDays, value); }
    public DateTime LatestDate => MarketDateRange.ChinaToday().ToDateTime(TimeOnly.MinValue);
    public ICommand QueryCommand { get; }

    public MarketDeviationSeries? Series
    {
        get => _series;
        private set
        {
            if (SetField(ref _series, value))
                OnPropertyChanged(nameof(RangeText));
        }
    }

    public string RangeText => Series is { } result
        ? $"基准日 {result.BaseDate:yyyy-MM-dd} · 实际截止 {result.ActualEndDate:yyyy-MM-dd}"
            + (result.ActualEndDate == result.RequestedEndDate ? "" : $"（所选结束日 {result.RequestedEndDate:yyyy-MM-dd}）")
        : "";

    public void OpenFrom(DateOnly date)
    {
        BaseDate = date.ToDateTime(TimeOnly.MinValue);
        QueryCommand.Execute(null);
    }

    public async Task QueryAsync()
    {
        CancelRequest();
        ErrorText = "";
        Series = null;

        if (BaseDate is not DateTime start)
        {
            ErrorText = "请选择基准日。";
            return;
        }

        var from = DateOnly.FromDateTime(start);
        var today = MarketDateRange.ChinaToday();
        if (from > today || SelectedPeriod is not { } period)
        {
            ErrorText = "请选择有效区间，基准日不能晚于今天。";
            return;
        }
        DateOnly to;
        if (period.Months == 0)
        {
            if (!int.TryParse(CustomDays, NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days < 1)
            {
                ErrorText = "自定义天数须为正整数。";
                return;
            }
            to = from.AddDays(Math.Min(days - 1, today.DayNumber - from.DayNumber));
        }
        else
        {
            int monthsUntilToday = (today.Year - from.Year) * 12 + today.Month - from.Month;
            to = period.Months > monthsUntilToday ? today : from.AddMonths(period.Months).AddDays(-1);
            if (to > today) to = today;
        }

        using var request = new CancellationTokenSource();
        _request = request;
        IsBusy = true;
        try
        {
            var result = await _client.QueryAsync(from, to, request.Token);
            if (_request != request) return;

            Series = MarketDeviation.Calculate(from, to, result.Items);
            if (Series is null)
                ErrorText = "基准日没有完整的正值成交额和市值比。请选择有数据的交易日。";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            if (_request == request) ErrorText = "当前 API 版本未提供综合统计，请更新并重启 API。";
        }
        catch (Exception)
        {
            if (_request == request) ErrorText = "偏离度查询失败，请检查 API 和数据库后重试。";
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
                IsBusy = false;
            }
        }
    }

    private void CancelRequest()
    {
        var previous = _request;
        _request = null;
        previous?.Cancel();
        IsBusy = false;
    }

    public void Dispose() => CancelRequest();
}
