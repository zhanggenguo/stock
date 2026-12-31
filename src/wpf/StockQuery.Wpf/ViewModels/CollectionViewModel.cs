using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using StockQuery.Wpf.Navigation;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

public sealed record CollectionPeriodOption(string Label, int Days, int Months);

/// <summary>
/// 采集管理 ViewModel：管理各类采集任务、3.5 秒轮询和启动确认。
/// 全部经 API（ADR-001）；真 async 调用，不再用 Task.Run 包装同步 API。
/// </summary>
public sealed class CollectionViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;
    private readonly IPollTimer _timer;
    private readonly ICollectionSettings _settings;

    private bool _busy;
    private bool _canStart = true;
    private bool _hasRecords;
    private bool _debugEnabled;
    private string _debugLogText = "";
    private long? _runningJob;
    private long _lastCompanyJob;
    private long _lastMarketJob;
    private long _lastFundJob;
    private long _lastTurnoverJob;

    private string _companySummary = "";
    private string _marketSummary = "";
    private string _fundSummary = "";
    private string _statusText = "";
    private DateTime _startDate = DefaultStartDate();
    private DateTime _endDate = DateTime.Today;
    private int _selectedTabIndex;
    private string _companyInterval;
    private string _marketInterval;
    private string _fundInterval;
    private DateTime _turnoverStartDate;
    private CollectionPeriodOption? _turnoverPeriod;
    private string _turnoverCustomDays = "30";
    private string _turnoverSource;

    public CollectionViewModel(IApiClient api, IDialogService dialogs, IPollTimer timer,
        ICollectionSettings settings)
    {
        _api = api;
        _dialogs = dialogs;
        _timer = timer;
        _settings = settings;
        _companyInterval = FormatInterval(Math.Max(0.5, settings.Values.CompanyIntervalSeconds));
        _marketInterval = FormatInterval(Math.Max(0.5, settings.Values.MarketIntervalSeconds));
        _fundInterval = FormatInterval(Math.Max(0.5, settings.Values.FundIntervalSeconds));
        _turnoverStartDate = settings.Values.TurnoverStartDate?.Date ?? DateTime.Today.AddDays(-30);
        _turnoverPeriod = TurnoverPeriods[4];
        if (settings.Values.TurnoverEndDate is DateTime savedEnd && savedEnd.Date >= _turnoverStartDate)
        {
            _turnoverPeriod = TurnoverPeriods.FirstOrDefault(p => p != TurnoverPeriods[^1]
                && TryTurnoverEnd(_turnoverStartDate, p, "", DateTime.Today, out var end, out var clamped)
                && !clamped && end == savedEnd.Date) ?? TurnoverPeriods[^1];
            _turnoverCustomDays = ((savedEnd.Date - _turnoverStartDate).Days + 1).ToString(CultureInfo.InvariantCulture);
        }
        _turnoverSource = settings.Values.TurnoverSource == "tdx" ? "通达信盘后包" : "交易所汇总";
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
        StartFundCommand = new AsyncRelayCommand(_ => StartFundAsync(), ex => ReportError(ex.Message));
        StartTurnoverCommand = new AsyncRelayCommand(_ => StartTurnoverAsync(), ex => ReportError(ex.Message));
        ToggleDebugCommand = new AsyncRelayCommand(_ => ToggleDebugAsync(), ex => ReportError(ex.Message));
    }

    public ObservableCollection<CompanyCollectionRun> CompanyRuns { get; } = new();
    public ObservableCollection<MarketCollectionDay> MarketDays { get; } = new();
    public ObservableCollection<CollectionJob> CompanyJobs { get; } = new();
    public ObservableCollection<CollectionJob> MarketJobs { get; } = new();
    public ObservableCollection<CollectionJob> FundJobs { get; } = new();
    public ObservableCollection<CollectionJob> TurnoverJobs { get; } = new();
    public string[] TurnoverSources { get; } = ["交易所汇总", "通达信盘后包"];
    public CollectionPeriodOption[] TurnoverPeriods { get; } =
    [
        new("1 天", 1, 0), new("3 天", 3, 0), new("5 天", 5, 0), new("10 天", 10, 0),
        new("1 个月", 0, 1), new("3 个月", 0, 3), new("6 个月", 0, 6),
        new("1 年", 0, 12), new("2 年", 0, 24), new("3 年", 0, 36), new("5 年", 0, 60), new("自定义天数", 0, 0)
    ];
    public DateTime Today => DateTime.Today;
    public DateTime TurnoverStartDate
    {
        get => _turnoverStartDate;
        set { if (SetField(ref _turnoverStartDate, value)) OnPropertyChanged(nameof(TurnoverEndText)); }
    }
    public CollectionPeriodOption? TurnoverPeriod
    {
        get => _turnoverPeriod;
        set
        {
            if (!SetField(ref _turnoverPeriod, value)) return;
            OnPropertyChanged(nameof(IsCustomTurnoverPeriod));
            OnPropertyChanged(nameof(TurnoverEndText));
        }
    }
    public bool IsCustomTurnoverPeriod => TurnoverPeriod is { Days: 0, Months: 0 };
    public string TurnoverCustomDays
    {
        get => _turnoverCustomDays;
        set { if (SetField(ref _turnoverCustomDays, value)) OnPropertyChanged(nameof(TurnoverEndText)); }
    }
    public string TurnoverEndText => TryTurnoverEnd(TurnoverStartDate.Date, TurnoverPeriod, TurnoverCustomDays,
        Today, out var end, out var clamped)
        ? $"截止 {end:yyyy-MM-dd}" + (clamped ? "（截至今天）" : "") : "请选择有效的开始日期和时间长度";
    public string TurnoverSource { get => _turnoverSource; set => SetField(ref _turnoverSource, value); }

    public string CompanySummary { get => _companySummary; set => SetField(ref _companySummary, value); }
    public string MarketSummary { get => _marketSummary; set => SetField(ref _marketSummary, value); }
    public string FundSummary { get => _fundSummary; set => SetField(ref _fundSummary, value); }
    public string StatusText { get => _statusText; set => SetField(ref _statusText, value); }
    public DateTime StartDate { get => _startDate; set => SetField(ref _startDate, value); }
    public DateTime EndDate { get => _endDate; set => SetField(ref _endDate, value); }
    public int SelectedTabIndex { get => _selectedTabIndex; set => SetField(ref _selectedTabIndex, value); }
    public string CompanyInterval { get => _companyInterval; set => SetField(ref _companyInterval, value); }
    public string MarketInterval { get => _marketInterval; set => SetField(ref _marketInterval, value); }
    public string FundInterval { get => _fundInterval; set => SetField(ref _fundInterval, value); }
    public bool CanStart => _canStart && !_busy;
    public bool DebugEnabled { get => _debugEnabled; private set => SetField(ref _debugEnabled, value); }
    public string DebugLogText { get => _debugLogText; private set => SetField(ref _debugLogText, value); }

    public ICommand LoadedCommand { get; }
    public ICommand UnloadedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand StartCompanyCommand { get; }
    public ICommand StartMarketCommand { get; }
    public ICommand StartFundCommand { get; }
    public ICommand StartTurnoverCommand { get; }
    public ICommand ToggleDebugCommand { get; }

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
        var fundJobsTask = _api.GetCollectionJobsAsync("fund");
        var turnoverJobsTask = _api.GetCollectionJobsAsync("turnover");
        var debugTask = _api.GetCollectionDebugLogAsync();
        await Task.WhenAll(companyJobsTask, marketJobsTask, fundJobsTask, turnoverJobsTask, debugTask);
        ApplyDebugLog(await debugTask);
        var companyJobs = await companyJobsTask;
        var marketJobs = await marketJobsTask;
        var fundJobs = await fundJobsTask;
        var turnoverJobs = await turnoverJobsTask;

        long? runningId = companyJobs.Concat(marketJobs).Concat(fundJobs).Concat(turnoverJobs)
            .Where(j => j.Status == "running")
            .Select(j => (long?)j.Id)
            .FirstOrDefault();

        bool changed = runningId != _runningJob
            || LastId(companyJobs) != _lastCompanyJob
            || LastId(marketJobs) != _lastMarketJob
            || LastId(fundJobs) != _lastFundJob || LastId(turnoverJobs) != _lastTurnoverJob;
        bool refreshJobs = records || changed || runningId.HasValue;

        if (refreshJobs)
        {
            Replace(CompanyJobs, companyJobs.Take(100));
            Replace(MarketJobs, marketJobs.Take(100));
            Replace(FundJobs, fundJobs.Take(100));
            Replace(TurnoverJobs, turnoverJobs.Take(100));
            _lastCompanyJob = LastId(companyJobs);
            _lastMarketJob = LastId(marketJobs);
            _lastFundJob = LastId(fundJobs);
            _lastTurnoverJob = LastId(turnoverJobs);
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
            var fundStatsTask = _api.GetFundsAsync("", "", "", 1, 1);
            await Task.WhenAll(statsTask, runsTask, daysTask, fundStatsTask);

            var stats = await statsTask;
            var runs = await runsTask;
            var days = await daysTask;
            var fundStats = (await fundStatsTask).Stats;

            Replace(CompanyRuns, runs);
            Replace(MarketDays, days.OrderByDescending(d => d.TradeDate));

            CompanySummary = "最近采集 " + stats.LatestFetchedAt + "，库内 " + stats.Total + " 家公司，共 "
                + runs.Count + " 个采集批次。";
            MarketSummary = "已入库 " + days.Count + " 个交易日的行情数据。";
            FundSummary = "库内 " + fundStats.FundCount.ToString("#,##0") + " 只基金 · 持仓明细 "
                + fundStats.HoldingRows.ToString("#,##0") + " 行 · 净值 " + fundStats.NavRows.ToString("#,##0")
                + " 行 · 档案覆盖 " + fundStats.ProfileCount.ToString("#,##0") + " 只 · 最新报告期 "
                + (string.IsNullOrEmpty(fundStats.LatestReportDate) ? "—" : fundStats.LatestReportDate);
            _hasRecords = true;
        }
        _canStart = !runningId.HasValue;
        OnPropertyChanged(nameof(CanStart));
    }

    private async Task ToggleDebugAsync()
    {
        var result = await _api.SetCollectionDebugLogAsync(!DebugEnabled);
        ApplyDebugLog(result);
    }

    private void ApplyDebugLog(CollectionDebugLog result)
    {
        DebugEnabled = result.Enabled;
        DebugLogText = string.Join(Environment.NewLine, result.Lines);
    }

    private static long LastId(IEnumerable<CollectionJob> jobs) =>
        jobs.Select(j => j.Id).DefaultIfEmpty(0).Max();

    private static string FormatInterval(double seconds) =>
        seconds.ToString("0.###", CultureInfo.InvariantCulture);

    private bool TryGetInterval(string text, string name, out double seconds)
    {
        seconds = 0;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
            || !double.IsFinite(seconds) || seconds < 0 || seconds > 10)
        {
            _dialogs.ShowMessage(name + "请求间隔须为 0 到 10 秒之间的数字。", "采集管理", MessageBoxImage.Warning);
            return false;
        }
        seconds = Math.Max(0.5, seconds);
        return true;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private async Task StartCompanyAsync()
    {
        if (_busy) return;
        if (!TryGetInterval(CompanyInterval, "基础信息", out var interval)) return;
        if (!_dialogs.Confirm("开始更新公司基础信息？有效数据将自动入库。", "采集管理")) return;
        _settings.Save(_settings.Values with { CompanyIntervalSeconds = interval });
        CompanyInterval = FormatInterval(interval);
        _busy = true;
        OnPropertyChanged(nameof(CanStart));
        try
        {
            StatusText = "正在提交任务…";
            await _api.StartCollectionAsync("company", null, null, interval);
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
        if (!TryGetInterval(MarketInterval, "股价行情", out var interval)) return;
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

            _settings.Save(_settings.Values with { MarketIntervalSeconds = interval });
            MarketInterval = FormatInterval(interval);
            StatusText = "正在提交任务…";
            await _api.StartCollectionAsync("market", StartDate.Date, EndDate.Date, interval);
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

    private async Task StartFundAsync()
    {
        if (_busy) return;
        if (!TryGetInterval(FundInterval, "基金", out var interval)) return;
        if (!_dialogs.Confirm(
            "开始采集基金数据？将抓取全市场基金清单、净值与部分基金档案，并把已有基金持股快照规范化入库。有效数据自动入库。",
            "采集管理")) return;
        _settings.Save(_settings.Values with { FundIntervalSeconds = interval });
        FundInterval = FormatInterval(interval);
        _busy = true;
        OnPropertyChanged(nameof(CanStart));
        try
        {
            StatusText = "正在提交任务…";
            await _api.StartCollectionAsync("fund", null, null, interval);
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

    private async Task StartTurnoverAsync()
    {
        if (!CanStart) return;
        var start = TurnoverStartDate.Date;
        if (!TryTurnoverEnd(start, TurnoverPeriod, TurnoverCustomDays, Today, out var end, out _))
        {
            _dialogs.ShowMessage("开始日期不能晚于今天，自定义天数须为正整数。", "采集管理", MessageBoxImage.Warning);
            return;
        }
        if (TurnoverSource is not ("交易所汇总" or "通达信盘后包")) return;
        string source = TurnoverSource == "通达信盘后包" ? "tdx" : "official";
        if (!_dialogs.Confirm($"补采 {start:yyyy-MM-dd} 至 {end:yyyy-MM-dd} 的成交额？\n"
            + $"数据源 {TurnoverSource}，已有日期将更新。", "采集管理")) return;

        _settings.Save(_settings.Values with
        { TurnoverStartDate = start, TurnoverEndDate = end, TurnoverSource = source });
        _busy = true;
        OnPropertyChanged(nameof(CanStart));
        try
        {
            StatusText = "正在提交成交额补采任务…";
            await _api.StartCollectionAsync("turnover", start, end, 0.5, source: source);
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

    private static bool TryTurnoverEnd(DateTime start, CollectionPeriodOption? period, string customDays,
        DateTime today, out DateTime end, out bool clamped)
    {
        end = today.Date;
        clamped = false;
        start = start.Date;
        today = today.Date;
        if (start > today || period is null) return false;
        int days = period.Days;
        if (period is { Days: 0, Months: 0 }
            && (!int.TryParse(customDays, NumberStyles.None, CultureInfo.InvariantCulture, out days) || days < 1)) return false;
        if (period.Months > 0)
        {
            int remainingMonths = (9999 - start.Year) * 12 + 12 - start.Month;
            if (period.Months > remainingMonths) { clamped = true; return true; }
            end = start.AddMonths(period.Months).AddDays(-1);
        }
        else
        {
            if (days < 1) return false;
            if (days - 1 > (today - start).Days) { clamped = true; return true; }
            end = start.AddDays(days - 1);
        }
        if (end > today) { end = today; clamped = true; }
        return true;
    }
}
