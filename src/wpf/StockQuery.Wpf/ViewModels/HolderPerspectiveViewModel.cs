using System.Collections.ObjectModel;
using System.Windows.Input;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 股东透视：左侧股东列表，选中后右侧下钻该股东投资的企业、持股比例与估算市值。
/// 全部数据经 IApiClient 从 API 获取（ADR-001）。
/// </summary>
public sealed class HolderPerspectiveViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private const int PageSize = 100;

    private string _keyword = "";
    private string _holderType = "";
    private string _reportDate = "";
    private string _companyKeyword = "";
    // 明细已由 /api/holder-perspective/holdings 一次性全量返回，企业筛选在客户端做，避免每次输入都请求 API。
    private readonly List<HolderHoldingItem> _allHoldings = new();
    private string _detailHintBase = "选择左侧股东查看其投资的企业";
    private string _selectedDetailReportDate = "最新期";
    private bool _detailDatesReady;
    // ComboBox 切换会连发多次请求，只接受最后一次的结果，避免旧请求后返回覆盖新口径。
    private int _detailLoadVersion;
    private int _page = 1;
    private int _total;
    private HolderPerspectiveItem? _selectedHolder;
    private HolderHoldingsResult? _holdings;
    private string _summaryText = "加载中…";
    private string _detailHint = "选择左侧股东查看其投资的企业";
    // TabControl 切走再切回会重复触发 Loaded；只在首次进入页签时加载，避免重置筛选与选中行。
    private bool _initialized;

    public HolderPerspectiveViewModel(IApiClient api)
    {
        _api = api;
        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        SearchCommand = new AsyncRelayCommand(_ => SearchAsync(), ex => ReportError(ex.Message));
        ResetCommand = new AsyncRelayCommand(_ => ResetAsync(), ex => ReportError(ex.Message));
        NextPageCommand = new AsyncRelayCommand(_ => GoPageAsync(Page + 1), ex => ReportError(ex.Message));
        PrevPageCommand = new AsyncRelayCommand(_ => GoPageAsync(Page - 1), ex => ReportError(ex.Message));
        SelectHolderCommand = new AsyncRelayCommand(p => SelectHolderAsync(p as HolderPerspectiveItem), ex => ReportError(ex.Message));
        RefreshDetailCommand = new AsyncRelayCommand(_ => ReloadDetailAsync(), ex => ReportError(ex.Message));
    }

    public ObservableCollection<HolderPerspectiveItem> Holders { get; } = new();
    public ObservableCollection<string> HolderTypes { get; } = new();
    public ObservableCollection<HolderHoldingItem> Holdings { get; } = new();
    /// <summary>当前股东在库中的可用报告期；首项「最新期」为每公司每类最新期的默认口径。</summary>
    public ObservableCollection<string> DetailReportDates { get; } = new() { "最新期" };

    public string Keyword { get => _keyword; set => SetField(ref _keyword, value); }
    public string HolderType { get => _holderType; set => SetField(ref _holderType, value); }
    public string ReportDate { get => _reportDate; set => SetField(ref _reportDate, value); }
    /// <summary>右侧持仓明细的企业筛选：匹配证券代码、企业名称、行业或交易所，输入即过滤。</summary>
    public string CompanyKeyword
    {
        get => _companyKeyword;
        set { if (SetField(ref _companyKeyword, value)) ApplyHoldingFilter(); }
    }
    public int Page { get => _page; private set => SetField(ref _page, value); }
    public int Total { get => _total; private set => SetField(ref _total, value); }
    public HolderPerspectiveItem? SelectedHolder
    {
        get => _selectedHolder;
        set { if (SetField(ref _selectedHolder, value) && value is not null) _ = SelectHolderAsync(value); }
    }
    public string SelectedDetailReportDate
    {
        get => _selectedDetailReportDate;
        set
        {
            if (!SetField(ref _selectedDetailReportDate, value)) return;
            // 填下拉时也会改选中项，用守卫避免重复请求；把本次值直接传下去，避免读属性时已被后续切换改写
            if (_detailDatesReady && SelectedHolder is not null)
                _ = LoadDetailAsync(SelectedHolder.HolderKey, value == "最新期" ? null : value);
        }
    }
    public HolderHoldingsResult? HoldingsSummary { get => _holdings; private set => SetField(ref _holdings, value); }
    public string SummaryText { get => _summaryText; private set => SetField(ref _summaryText, value); }
    public string DetailHint { get => _detailHint; private set => SetField(ref _detailHint, value); }

    public string PageText => Total == 0 ? "无结果" : "第 " + Page + " / " + Math.Max(1, (Total + PageSize - 1) / PageSize) + " 页 · 共 " + Total.ToString("#,##0") + " 位股东";
    public bool CanNext => Page * PageSize < Total && !IsBusy;
    public bool CanPrev => Page > 1 && !IsBusy;
    public bool HasHolders => Holders.Count > 0;
    public bool HasHoldings => Holdings.Count > 0;

    public ICommand LoadedCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand PrevPageCommand { get; }
    public ICommand SelectHolderCommand { get; }
    public ICommand RefreshDetailCommand { get; }

    private async Task LoadAsync()
    {
        if (_initialized) return;
        _initialized = true;
        await LoadListAsync();
    }

    private async Task LoadListAsync()
    {
        IsBusy = true;
        RaiseCommands();
        try
        {
            var result = await _api.GetHolderPerspectiveAsync(Keyword.Trim(), HolderType, ReportDate.Trim(), Page, PageSize);
            Holders.Clear();
            foreach (var item in result.Items) Holders.Add(item);
            Total = result.Total;
            HolderTypes.Clear();
            HolderTypes.Add("");
            foreach (var t in result.HolderTypes) HolderTypes.Add(t);

            var s = result.Stats;
            SummaryText = "股东 " + s.HolderCount.ToString("#,##0") + " 位 · 覆盖企业 " + s.CompanyCount.ToString("#,##0")
                + " 家 · 持仓合计 " + s.TotalValueText + " · 报告期 " + (string.IsNullOrEmpty(s.ReportDate) ? "—" : s.ReportDate)
                + " · 行情日 " + (string.IsNullOrEmpty(s.MarketTradeDate) ? "—" : s.MarketTradeDate)
                + "（估算市值 = 最新总市值 × 持股比例）";
            ErrorText = "";
        }
        finally
        {
            IsBusy = false;
            RaiseCommands();
            OnPropertyChanged(nameof(HasHolders));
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
        HolderType = "";
        ReportDate = "";
        CompanyKeyword = "";
        Page = 1;
        await LoadListAsync();
    }

    private async Task GoPageAsync(int target)
    {
        if (target < 1) return;
        Page = target;
        await LoadListAsync();
    }

    private async Task SelectHolderAsync(HolderPerspectiveItem? item)
    {
        if (item is null) return;
        // 换股东时回到默认口径，避免沿用上一位股东选中的报告期
        _detailDatesReady = false;
        SelectedDetailReportDate = "最新期";
        await LoadDetailAsync(item.HolderKey, null);
    }

    private async Task ReloadDetailAsync()
    {
        if (SelectedHolder is null) return;
        await LoadDetailAsync(SelectedHolder.HolderKey,
            SelectedDetailReportDate == "最新期" ? null : SelectedDetailReportDate);
    }

    private async Task LoadDetailAsync(string holderKey, string? period)
    {
        if (string.IsNullOrEmpty(holderKey)) return;
        var version = ++_detailLoadVersion;
        IsBusy = true;
        _detailDatesReady = false;
        RaiseCommands();
        DetailHint = "正在加载持仓明细…";
        try
        {
            var result = await _api.GetHolderHoldingsAsync(holderKey, period);
            if (version != _detailLoadVersion) return;
            _allHoldings.Clear();
            if (result is null)
            {
                HoldingsSummary = null;
                _detailHintBase = "未找到该股东的持仓数据";
                ApplyHoldingFilter();
                return;
            }
            DetailReportDates.Clear();
            DetailReportDates.Add("最新期");
            foreach (var d in result.ReportDates) DetailReportDates.Add(d);
            _allHoldings.AddRange(result.Items);
            HoldingsSummary = result;
            _detailHintBase = result.HolderName + " · 投资 " + result.CompanyCount + " 家企业 · 合计持仓 "
                + (result.TotalValue.HasValue ? "¥" + (result.TotalValue.Value / 100000000m).ToString("#,##0.00") + " 亿" : "暂无行情")
                + " · 行情日 " + (string.IsNullOrEmpty(result.MarketTradeDate) ? "—" : result.MarketTradeDate)
                + " · 口径 " + (period ?? "各公司各自最新期");
            ApplyHoldingFilter();
            ErrorText = "";
        }
        finally
        {
            if (version == _detailLoadVersion)
            {
                _detailDatesReady = true;
                IsBusy = false;
                RaiseCommands();
                OnPropertyChanged(nameof(HasHoldings));
            }
        }
    }

    /// <summary>在已加载的明细上做视图层过滤，不改汇总统计；筛选状态写进提示文字避免"明细变少"的困惑。</summary>
    private void ApplyHoldingFilter()
    {
        var kw = CompanyKeyword.Trim();
        var rows = string.IsNullOrEmpty(kw)
            ? _allHoldings
            : _allHoldings.Where(x =>
                x.CompanyId.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                x.CompanyName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                x.IndustryEm.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                x.Exchange.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        Holdings.Clear();
        foreach (var row in rows) Holdings.Add(row);
        DetailHint = _detailHintBase + (string.IsNullOrEmpty(kw)
            ? ""
            : " · 企业筛选「" + kw + "」：" + rows.Count + "/" + _allHoldings.Count + " 条");
        OnPropertyChanged(nameof(HasHoldings));
    }

    private void RaiseCommands()
    {
        ((AsyncRelayCommand)NextPageCommand).RaiseCanExecuteChanged();
        ((AsyncRelayCommand)PrevPageCommand).RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanPrev));
        OnPropertyChanged(nameof(PageText));
    }
}
