using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using StockQuery.Wpf.Navigation;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 采集管理 ViewModel：基础信息/股价行情两页签、3.5 秒轮询、启动采集确认。
/// 全部经 API（ADR-001）；真 async 调用，不再用 Task.Run 包装同步 API。
/// </summary>
public sealed class CollectionViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;
    private readonly IPollTimer _timer;

    private bool _busy;
    private bool _canStart = true;
    private bool _hasRecords;
    private long? _runningJob;
    private long _lastCompanyJob;
    private long _lastMarketJob;

    private string _companySummary = "";
    private string _marketSummary = "";
    private string _statusText = "";
    private DateTime _startDate = DefaultStartDate();
    private DateTime _endDate = DateTime.Today;
    private int _selectedTabIndex;

    public CollectionViewModel(IApiClient api, IDialogService dialogs, IPollTimer timer)
    {
        _api = api;
        _dialogs = dialogs;
        _timer = timer;
        _timer.Tick += (_, _) => _ = RefreshAsync(false);

        LoadedCommand = new AsyncRelayCommand(_ =>
        {
            _timer.Start();
            return RefreshAsync(true);
        }, ex => ReportError(ex.Message));
        UnloadedCommand = new RelayCommand(_ => _timer.Stop());
        RefreshCommand = new AsyncRelayCommand(_ => RefreshAsync(true), ex => ReportError(ex.Message));
        StartCompanyCommand = new AsyncRelayCommand(_ => StartCompanyAsync(), ex => ReportError(ex.Message));
        StartMarketCommand = new AsyncRelayCommand(_ => StartMarketAsync(), ex => ReportError(ex.Message));
    }

    public ObservableCollection<CompanyCollectionRun> CompanyRuns { get; } = new();
    public ObservableCollection<MarketCollectionDay> MarketDays { get; } = new();
    public ObservableCollection<CollectionJob> CompanyJobs { get; } = new();
    public ObservableCollection<CollectionJob> MarketJobs { get; } = new();

    public string CompanySummary { get => _companySummary; set => SetField(ref _companySummary, value); }
    public string MarketSummary { get => _marketSummary; set => SetField(ref _marketSummary, value); }
    public string StatusText { get => _statusText; set => SetField(ref _statusText, value); }
    public DateTime StartDate { get => _startDate; set => SetField(ref _startDate, value); }
    public DateTime EndDate { get => _endDate; set => SetField(ref _endDate, value); }
    public int SelectedTabIndex { get => _selectedTabIndex; set => SetField(ref _selectedTabIndex, value); }
    public bool CanStart => _canStart && !_busy;

    public ICommand LoadedCommand { get; }
    public ICommand UnloadedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand StartCompanyCommand { get; }
    public ICommand StartMarketCommand { get; }

    private static DateTime DefaultStartDate()
    {
        var date = DateTime.Today;
        int weekdays = 0;
        while (weekdays < 2)
        {
            date = date.AddDays(-1);
            if (date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday)
                weekdays++;
        }
        return date;
    }

    private async Task RefreshAsync(bool records)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await LoadAsync(records);
        }
        catch (Exception ex)
        {
            StatusText = "刷新失败：" + ex.Message;
            _canStart = false;
        }
        finally
        {
            _busy = false;
            OnPropertyChanged(nameof(CanStart));
        }
    }

    private async Task LoadAsync(bool records)
    {
        var companyJobsTask = _api.GetCollectionJobsAsync("company");
        var marketJobsTask = _api.GetCollectionJobsAsync("market");
        await Task.WhenAll(companyJobsTask, marketJobsTask);
        var companyJobs = await companyJobsTask;
        var marketJobs = await marketJobsTask;

        long? runningId = companyJobs.Concat(marketJobs)
            .Where(j => j.Status == "running")
            .Select(j => (long?)j.Id)
            .FirstOrDefault();

        bool changed = runningId != _runningJob
            || LastId(companyJobs) != _lastCompanyJob
            || LastId(marketJobs) != _lastMarketJob;
        bool refreshJobs = records || changed || runningId.HasValue;

        if (refreshJobs)
        {
            Replace(CompanyJobs, companyJobs.Take(100));
            Replace(MarketJobs, marketJobs.Take(100));
            _lastCompanyJob = LastId(companyJobs);
            _lastMarketJob = LastId(marketJobs);
        }
        _runningJob = runningId;
        StatusText = runningId.HasValue
            ? "有采集任务正在执行，状态每 3.5 秒自动刷新。"
            : "采集任务空闲。";

        if (records || changed)
        {
            var statsTask = _api.GetStatsAsync();
            var runsTask = _api.GetCompanyCollectionRunsAsync();
            var daysTask = _api.GetMarketCollectionDaysAsync();
            await Task.WhenAll(statsTask, runsTask, daysTask);

            var stats = await statsTask;
            var runs = await runsTask;
            var days = await daysTask;

            Replace(CompanyRuns, runs);
            Replace(MarketDays, days.OrderByDescending(d => d.TradeDate));

            CompanySummary = "最近采集 " + stats.LatestFetchedAt + "，库内 " + stats.Total + " 家公司，共 "
                + runs.Count + " 个采集批次。";
            MarketSummary = "已入库 " + days.Count + " 个交易日的行情数据。";
            _hasRecords = true;
        }
        _canStart = !runningId.HasValue;
        OnPropertyChanged(nameof(CanStart));
    }

    private static long LastId(IEnumerable<CollectionJob> jobs) =>
        jobs.Select(j => j.Id).DefaultIfEmpty(0).Max();

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private async Task StartCompanyAsync()
    {
        if (_busy) return;
        if (!_dialogs.Confirm("开始更新公司基础信息？有效数据将自动入库。", "采集管理")) return;
        _busy = true;
        OnPropertyChanged(nameof(CanStart));
        try
        {
            StatusText = "正在提交任务…";
            await _api.StartCollectionAsync("company", null, null);
        }
        catch (Exception ex)
        {
            _dialogs.ShowMessage(ex.Message, "采集管理", MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            await RefreshAsync(false);
        }
    }

    private async Task StartMarketAsync()
    {
        if (StartDate.Date > EndDate.Date)
        {
            _dialogs.ShowMessage("开始日期不能晚于结束日期。", "采集管理", MessageBoxImage.Warning);
            return;
        }
        if (_busy) return;
        _busy = true;
        OnPropertyChanged(nameof(CanStart));
        try
        {
            var dates = await _api.GetMarketCollectionDaysAsync();
            var existing = dates.Where(d => d.TradeDate.Date >= StartDate.Date && d.TradeDate.Date <= EndDate.Date)
                .OrderBy(d => d.TradeDate).ToList();
            string overlap = "";
            if (existing.Count > 0)
            {
                string text = string.Join("、", existing.Take(15).Select(d => d.TradeDate.ToString("yyyy-MM-dd")));
                if (existing.Count > 15) text += " 等";
                overlap = "\r\n\r\n已有 " + existing.Count + " 个交易日采集记录（" + text
                    + "），继续后会重新采集并更新已有记录。";
            }
            string message = "采集 " + StartDate.ToString("yyyy-MM-dd") + " 至 "
                + EndDate.ToString("yyyy-MM-dd") + " 的股价行情？" + overlap;
            if (!_dialogs.Confirm(message, "采集管理")) return;

            StatusText = "正在提交任务…";
            await _api.StartCollectionAsync("market", StartDate.Date, EndDate.Date);
        }
        catch (Exception ex)
        {
            _dialogs.ShowMessage(ex.Message, "采集管理", MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            await RefreshAsync(false);
        }
    }
}
