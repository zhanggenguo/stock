using System.Collections.ObjectModel;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 基金页签：左侧基金列表（主档 + 最新报告期持仓汇总），右侧下钻基金档案、重仓股与净值序列。
/// 数据全部经 IApiClient 取自 /api/fund 系列（ADR-001），筛选与汇总展示在客户端完成。
/// </summary>
public sealed class FundViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private const int PageSize = 100;

    private bool _initialized;
    private bool _suppressDateChange;
    private int _detailVersion;
    private int _page = 1;
    private int _total;
    private string _keyword = "";
    private string _fundType = "";
    private string _reportDate = "最新期";
    private string _companyKeyword = "";
    private string _selectedDetailReportDate = "最新期";
    private string _summaryText = "加载中…";
    private string _detailHint = "选择左侧基金查看档案、重仓股与净值";
    private string _detailHintBase = "选择左侧基金查看档案、重仓股与净值";
    private string _profileText = "—";
    private FundItem? _selectedFund;
    private readonly List<FundHoldingItem> _allHoldings = new();

    public FundViewModel(IApiClient api)
    {
        _api = api;
        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        SearchCommand = new AsyncRelayCommand(_ => SearchAsync(), ex => ReportError(ex.Message));
        ResetCommand = new AsyncRelayCommand(_ => ResetAsync(), ex => ReportError(ex.Message));
        RefreshCommand = new AsyncRelayCommand(_ => LoadListAsync(), ex => ReportError(ex.Message));
        NextPageCommand = new AsyncRelayCommand(_ => GoPageAsync(Page + 1), ex => ReportError(ex.Message));
        PrevPageCommand = new AsyncRelayCommand(_ => GoPageAsync(Page - 1), ex => ReportError(ex.Message));
        ReportDateChangedCommand = new AsyncRelayCommand(_ => OnReportDateChangedAsync(), ex => ReportError(ex.Message));
        RefreshDetailCommand = new AsyncRelayCommand(_ => ReloadDetailAsync(), ex => ReportError(ex.Message));
    }

    public ObservableCollection<FundItem> Funds { get; } = new();
    public ObservableCollection<string> FundTypes { get; } = new() { "" };
    public ObservableCollection<string> ReportDates { get; } = new() { "最新期" };
    public ObservableCollection<string> DetailReportDates { get; } = new() { "最新期" };
    public ObservableCollection<FundHoldingItem> Holdings { get; } = new();
    public ObservableCollection<FundNavPoint> NavPoints { get; } = new();

    public string Keyword { get => _keyword; set => SetField(ref _keyword, value ?? ""); }
    // ComboBox 的 SelectedItem 是双向绑定：清空 ItemsSource 时会把绑定源回写成 null。
    // 这里统一归一化为空串/默认项，避免后续 .Length / Contains 等调用抛 NullReferenceException。
    public string FundType { get => _fundType; set => SetField(ref _fundType, value ?? ""); }
    /// <summary>顶部报告期只影响左侧列表的持仓汇总口径。</summary>
    public string ReportDate
    {
        get => _reportDate;
        set
        {
            if (SetField(ref _reportDate, value ?? "最新期") && !_suppressDateChange)
                ReportDateChangedCommand.Execute(null);
        }
    }
    /// <summary>右侧明细区的报告期，精确取该期持仓。</summary>
    public string SelectedDetailReportDate
    {
        get => _selectedDetailReportDate;
        set
        {
            var period = value ?? "最新期";
            if (!SetField(ref _selectedDetailReportDate, period)) return;
            if (_suppressDateChange) return;
            if (SelectedFund is not null) _ = LoadDetailAsync(SelectedFund, period == "最新期" ? null : period);
        }
    }
    /// <summary>右侧重仓股的企业筛选：按代码/名称/行业/交易所即时过滤，不发请求。</summary>
    public string CompanyKeyword
    {
        get => _companyKeyword;
        set { if (SetField(ref _companyKeyword, value)) ApplyHoldingFilter(); }
    }
    public int Page { get => _page; private set => SetField(ref _page, value); }
    public int Total { get => _total; private set => SetField(ref _total, value); }
    public FundItem? SelectedFund
    {
        get => _selectedFund;
        set
        {
            if (!SetField(ref _selectedFund, value)) return;
            _selectedDetailReportDate = "最新期";
            OnPropertyChanged(nameof(SelectedDetailReportDate));
            if (value is not null) _ = LoadDetailAsync(value, null);
        }
    }
    public string SummaryText { get => _summaryText; private set => SetField(ref _summaryText, value); }
    public string DetailHint { get => _detailHint; private set => SetField(ref _detailHint, value); }
    public string ProfileText { get => _profileText; private set => SetField(ref _profileText, value); }

    public string PageText => Total == 0 ? "无结果" : "第 " + Page + " / " + Math.Max(1, (Total + PageSize - 1) / PageSize)
        + " 页 · 共 " + Total.ToString("#,##0") + " 只基金";
    public bool HasFunds => Funds.Count > 0;
    public bool HasHoldings => Holdings.Count > 0;

    public ICommand LoadedCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand PrevPageCommand { get; }
    public ICommand ReportDateChangedCommand { get; }
    public ICommand RefreshDetailCommand { get; }

    private async Task LoadAsync()
    {
        if (_initialized) return;   // TabControl 切走再切回会重复触发 Loaded
        _initialized = true;
        await LoadListAsync();
    }

    private async Task LoadListAsync()
    {
        IsBusy = true;
        var version = ++_detailVersion;   // 列表刷新期间旧明细请求的结果不再覆盖界面
        try
        {
            var result = await _api.GetFundsAsync(Keyword.Trim(), FundType,
                ReportDate == "最新期" ? "" : ReportDate, Page, PageSize);
            Funds.Clear();
            foreach (var item in result.Items) Funds.Add(item);
            Total = result.Total;

            // 先存当前筛选值，再重建下拉项；重建过程中双向绑定可能回写 null，最后统一恢复有效选中项。
            var holdType = FundType;
            var holdDate = ReportDate;
            _suppressDateChange = true;
            try
            {
                FundTypes.Clear();
                FundTypes.Add("");
                foreach (var t in result.FundTypes ?? []) FundTypes.Add(t);
                ReportDates.Clear();
                ReportDates.Add("最新期");
                foreach (var d in result.ReportDates ?? []) ReportDates.Add(d);
                FundType = FundTypes.Contains(holdType) ? holdType : "";
                ReportDate = ReportDates.Contains(holdDate) ? holdDate : "最新期";
            }
            finally { _suppressDateChange = false; }

            var s = result.Stats;
            SummaryText = "库内 " + s.FundCount.ToString("#,##0") + " 只基金 · 有 A 股持仓 " + s.HoldingFundCount.ToString("#,##0")
                + " 只 · 持仓明细 " + s.HoldingRows.ToString("#,##0") + " 行 · 覆盖 " + s.HoldingCompanyCount.ToString("#,##0")
                + " 家公司 · 最新报告期 " + (string.IsNullOrEmpty(s.LatestReportDate) ? "—" : s.LatestReportDate)
                + " · 净值日 " + (string.IsNullOrEmpty(s.LatestNavDate) ? "—" : s.LatestNavDate);
            ErrorText = "";
            OnPropertyChanged(nameof(HasFunds));
            OnPropertyChanged(nameof(PageText));
        }
        finally
        {
            IsBusy = false;
            if (version == _detailVersion && SelectedFund is null && Funds.Count > 0)
                SelectedFund = Funds[0];   // 首次进入自动展示第一只基金，便于直接看到明细
        }
    }

    private async Task SearchAsync()
    {
        Page = 1;
        await LoadListAsync();
    }

    private async Task ResetAsync()
    {
        Keyword = "";
        FundType = "";
        ReportDate = "最新期";
        CompanyKeyword = "";
        Page = 1;
        await LoadListAsync();
    }

    private async Task GoPageAsync(int target)
    {
        if (target < 1 || (Total > 0 && target > (Total + PageSize - 1) / PageSize)) return;
        Page = target;
        await LoadListAsync();
    }

    private async Task OnReportDateChangedAsync()
    {
        Page = 1;
        await LoadListAsync();
    }

    private async Task ReloadDetailAsync()
    {
        if (SelectedFund is null) return;
        await LoadDetailAsync(SelectedFund,
            SelectedDetailReportDate == "最新期" ? null : SelectedDetailReportDate);
    }

    private async Task LoadDetailAsync(FundItem item, string? period)
    {
        var code = item.FundCode;
        if (string.IsNullOrEmpty(code)) return;
        var version = ++_detailVersion;
        IsBusy = true;
        DetailHint = "正在加载 " + item.ShortName + " 的明细…";
        try
        {
            var detailTask = _api.GetFundDetailAsync(code);
            var holdingsTask = _api.GetFundHoldingsAsync(code, period);
            var navTask = _api.GetFundNavAsync(code, 60);
            await Task.WhenAll(detailTask, holdingsTask, navTask);
            if (version != _detailVersion) return;

            var detail = detailTask.Result;
            ProfileText = detail?.ProfileText ?? "代码 " + code + " · " + item.ShortName + "\n（尚未采集基金档案）";

            var holdings = holdingsTask.Result;
            _allHoldings.Clear();
            if (holdings is not null) _allHoldings.AddRange(holdings.Items);

            _suppressDateChange = true;
            try
            {
                DetailReportDates.Clear();
                DetailReportDates.Add("最新期");
                if (holdings is not null)
                    foreach (var d in holdings.ReportDates) DetailReportDates.Add(d);
                _selectedDetailReportDate = "最新期";
                OnPropertyChanged(nameof(SelectedDetailReportDate));
            }
            finally { _suppressDateChange = false; }

            NavPoints.Clear();
            foreach (var point in navTask.Result) NavPoints.Add(point);

            var value = holdings?.TotalHoldValue;
            _detailHintBase = item.ShortName + " · 可见重仓 " + (holdings?.CompanyCount ?? 0) + " 家 · 合计 "
                + (value.HasValue ? "¥" + (value.Value / 100000000m).ToString("#,##0.00") + " 亿" : "--")
                + " · 报告期 " + (string.IsNullOrEmpty(holdings?.SelectedReportDate) ? "—" : holdings.SelectedReportDate)
                + " · 净值序列 " + NavPoints.Count + " 期"
                + "（持仓口径：每家公司前 50 名基金股东，非基金完整组合）";
            ApplyHoldingFilter();
            ErrorText = "";
        }
        finally { IsBusy = false; }
    }

    private void ApplyHoldingFilter()
    {
        var key = CompanyKeyword.Trim();
        IEnumerable<FundHoldingItem> rows = _allHoldings;
        if (key.Length > 0)
            rows = rows.Where(r =>
                Contains(r.CompanyId, key) || Contains(r.CompanyName, key)
                || Contains(r.IndustryEm, key) || Contains(r.Exchange, key));
        var list = rows.ToList();
        Holdings.Clear();
        foreach (var row in list) Holdings.Add(row);
        OnPropertyChanged(nameof(HasHoldings));
        DetailHint = _detailHintBase + (key.Length > 0
            ? "  |  企业筛选「" + key + "」：" + list.Count + "/" + _allHoldings.Count : "");
    }

    private static bool Contains(string? source, string key) =>
        !string.IsNullOrEmpty(source) && source.Contains(key, StringComparison.OrdinalIgnoreCase);
}
