using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Input;
using StockQuery.Wpf.Navigation;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 主窗口 ViewModel。数据全部经 IApiClient 从 .NET 10 API 获取（ADR-001）。
/// 旧 MainForm 的业务逻辑在此以命令形式实现，界面无 code-behind 业务代码。
/// 三个页签：本 VM 负责「基础信息」，另两个子 VM 由主窗口 DataContext 分发给对应 UserControl。
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;
    private readonly CancellationToken _pageLifetime;
    private Func<Window> _ownerFactory;

    private IndustryNodeViewModel? _selectedIndustryNode;
    private string _selectedIndustryName = "全部公司";
    private string _keyword = "";
    private string _selectedExchange = "全部";
    private int _limit = 100;
    private int _page = 1;
    private int _totalPages = 1;
    private int _totalMatches;
    private bool _loadingPage;
    private long _searchVersion;
    private string _appliedKeyword = "";
    private string _appliedExchange = "";
    private string? _appliedIndustryId;
    private string _appliedIndustryName = "全部公司";
    private int _appliedPageSize = 100;
    private string _statsText = "";
    private bool _suppressTreeSelection;

    public MainWindowViewModel(IApiClient api, IDialogService dialogs, Func<Window> ownerFactory,
        HolderPerspectiveViewModel holderPerspective, PriceStatsViewModel priceStats, FundViewModel funds,
        TurnoverViewModel turnover, MarketCapViewModel marketCap, CancellationToken pageLifetime = default)
    {
        _api = api;
        _dialogs = dialogs;
        _pageLifetime = pageLifetime;
        _ownerFactory = ownerFactory;
        HolderPerspective = holderPerspective;
        PriceStats = priceStats;
        Funds = funds;
        Turnover = turnover;
        MarketCap = marketCap;

        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        SearchCommand = new AsyncRelayCommand(_ => DoSearchAsync(), ex => ReportError(ex.Message));
        PreviousPageCommand = new AsyncRelayCommand(_ => GoPageAsync(Page - 1), ex => ReportError(ex.Message));
        NextPageCommand = new AsyncRelayCommand(_ => GoPageAsync(Page + 1), ex => ReportError(ex.Message));
        ResetCommand = new AsyncRelayCommand(_ => ResetAsync(), ex => ReportError(ex.Message));
        RefreshStatsCommand = new AsyncRelayCommand(_ => RefreshStatsAsync(), ex => ReportError(ex.Message));
        ShowVersionsCommand = new AsyncRelayCommand(_ => ShowVersionsAsync(), ex => ReportError(ex.Message));
        OpenDetailCommand = new AsyncRelayCommand(p => OpenDetailAsync(p as Company), ex => ReportError(ex.Message));
        OpenInfoSourcesCommand = new RelayCommand(_ => _dialogs.ShowInfoSources(_ownerFactory()));
        OpenCollectionCommand = new RelayCommand(_ =>
        {
            _dialogs.ShowCollection(_ownerFactory());
            if (Turnover.HasLoaded) Turnover.RefreshCommand.Execute(null);
        });
        TreeSelectionChangedCommand = new AsyncRelayCommand(p => OnTreeSelectionChangedAsync(p as IndustryNodeViewModel), ex => ReportError(ex.Message));
        SelectRowCommand = new RelayCommand(p => SelectedCompany = p as Company);

        ErrorText = "";
    }

    public ObservableCollection<IndustryNodeViewModel> IndustryTree { get; } = new();
    public ObservableCollection<Company> Companies { get; } = new();
    public string[] ExchangeOptions { get; } = { "全部", "SSE", "SZSE", "BSE" };

    /// <summary>三个子页签各自的 ViewModel，由 MainWindow.xaml 绑定为子 View 的 DataContext。</summary>
    public HolderPerspectiveViewModel HolderPerspective { get; }
    public PriceStatsViewModel PriceStats { get; }
    public FundViewModel Funds { get; }
    public TurnoverViewModel Turnover { get; }
    public MarketCapViewModel MarketCap { get; }

    public IndustryNodeViewModel? SelectedIndustryNode
    {
        get => _selectedIndustryNode;
        set
        {
            if (SetField(ref _selectedIndustryNode, value) && !_suppressTreeSelection)
                TreeSelectionChangedCommand.Execute(value);
        }
    }

    public string Keyword { get => _keyword; set => SetField(ref _keyword, value); }
    public string SelectedExchange { get => _selectedExchange; set => SetField(ref _selectedExchange, value); }

    /// <summary>每页条数，服务端上限为 500。</summary>
    public int Limit
    {
        get => _limit;
        set => SetField(ref _limit, Math.Clamp(value, 1, 500));
    }

    public int Page { get => _page; private set => SetField(ref _page, value); }
    public int TotalPages { get => _totalPages; private set => SetField(ref _totalPages, value); }
    public int TotalMatches { get => _totalMatches; private set => SetField(ref _totalMatches, value); }
    public string PageText => TotalMatches == 0 ? "无匹配结果" :
        $"第 {Page} / {TotalPages} 页 · 共 {TotalMatches:N0} 家";
    public bool CanPreviousPage => !_loadingPage && Page > 1;
    public bool CanNextPage => !_loadingPage && TotalMatches > 0 && Page < TotalPages;

    public Company? SelectedCompany
    {
        get => _selectedField;
        set => SetField(ref _selectedField, value);
    }
    private Company? _selectedField;

    public string StatusText
    {
        get => _statusText;
        set => SetField(ref _statusText, value);
    }
    private string _statusText = "准备中…";

    public bool HasNoRows => Companies.Count == 0;
    public string HintText => HasNoRows
        ? "没有匹配的数据"
        : "双击行或右键 → 详情    |    数据源：" + _apiBaseUrl;
    private string _apiBaseUrl = "";

    public ICommand LoadedCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand RefreshStatsCommand { get; }
    public ICommand ShowVersionsCommand { get; }
    public ICommand OpenDetailCommand { get; }
    public ICommand OpenInfoSourcesCommand { get; }
    public ICommand OpenCollectionCommand { get; }
    public ICommand TreeSelectionChangedCommand { get; }
    public ICommand SelectRowCommand { get; }

    private async Task LoadAsync()
    {
        try
        {
            _apiBaseUrl = _api.BaseUrl;
            OnPropertyChanged(nameof(HintText));
            var health = await _api.CheckHealthAsync();
            if (!string.Equals(health.Status, "ok", StringComparison.OrdinalIgnoreCase))
            {
                _dialogs.ShowMessage("API 服务状态异常：" + health.Status, "提示", MessageBoxImage.Warning);
                return;
            }
            await LoadIndustryTreeAsync();
            await RefreshStatsAsync();
            await DoSearchAsync();
        }
        catch (OperationCanceledException) when (_pageLifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _dialogs.ShowMessage(ex.Message, "无法加载数据", MessageBoxImage.Error);
            StatusText = "API 未启动：" + _api.BaseUrl;
        }
    }

    private async Task LoadIndustryTreeAsync()
    {
        _suppressTreeSelection = true;
        try
        {
            // 根节点文本从 Stats.Total 动态取值（旧版硬编码 5108）。
            int total = 0;
            try { total = (await _api.GetStatsAsync()).Total; } catch { /* 统计失败保留默认文本 */ }
            IndustryTree.Clear();
            var root = new IndustryNodeViewModel(null, total > 0 ? "全部公司 (" + total + ")" : "全部公司");
            rootText = root.DisplayText;
            OnPropertyChanged(nameof(RootText));
            IndustryTree.Add(root);

            var nodes = await _api.GetIndustryTreeAsync("EM");
            var byId = new Dictionary<string, IndustryNodeViewModel>();
            foreach (var n in nodes)
                byId[n.IndustryId] = new IndustryNodeViewModel(n.IndustryId, n.Name + " (" + n.TotalCount + ")");

            foreach (var n in nodes)
            {
                var node = byId[n.IndustryId];
                var parent = string.IsNullOrEmpty(n.ParentId) || !byId.ContainsKey(n.ParentId)
                    ? root
                    : byId[n.ParentId];
                parent.Children.Add(node);
            }

            SelectedIndustryNode = root;
            _selectedIndustryName = "全部公司";
        }
        finally
        {
            _suppressTreeSelection = false;
        }
    }

    private string rootText = "全部公司";
    public string RootText => rootText;

    private async Task OnTreeSelectionChangedAsync(IndustryNodeViewModel? node)
    {
        if (_suppressTreeSelection || node == null) return;
        _selectedIndustryName = node.IndustryId == null ? "全部公司" : node.DisplayText;
        await DoSearchAsync();
    }

    private async Task ResetAsync()
    {
        _suppressTreeSelection = true;
        try
        {
            _selectedIndustryName = "全部公司";
            if (IndustryTree.Count > 0) SelectedIndustryNode = IndustryTree[0];
        }
        finally { _suppressTreeSelection = false; }
        await DoSearchAsync();
    }

    private async Task RefreshStatsAsync()
    {
        var stats = await _api.GetStatsAsync();
        var sb = new StringBuilder();
        sb.Append("库内 ").Append(stats.Total).Append(" 家");
        if (stats.ByExchange != null)
            foreach (var x in stats.ByExchange)
                sb.Append(" | ").Append(x.Exchange).Append(" ").Append(x.Count);
        sb.Append(" | 最近采集 ").Append(stats.LatestFetchedAt);
        _statsText = sb.ToString();
        StatusText = _statsText;
    }

    private async Task DoSearchAsync()
    {
        var keyword = Keyword.Trim();
        var exchange = SelectedExchange == "全部" ? "" : SelectedExchange;
        await LoadPageAsync(keyword, exchange, SelectedIndustryNode?.IndustryId,
            _selectedIndustryName, Limit, 1);
    }

    private async Task GoPageAsync(int target)
    {
        if (_loadingPage || target < 1 || target > TotalPages) return;
        await LoadPageAsync(_appliedKeyword, _appliedExchange, _appliedIndustryId,
            _appliedIndustryName, _appliedPageSize, target);
    }

    private async Task LoadPageAsync(string keyword, string exchange, string? industryId,
        string industryName, int pageSize, int page)
    {
        long version = ++_searchVersion;
        _loadingPage = true;
        NotifyPageState();
        try
        {
            var result = await _api.SearchCompanyPageAsync(keyword, exchange, page, pageSize, industryId);
            if (version != _searchVersion) return;
            _appliedKeyword = keyword;
            _appliedExchange = exchange;
            _appliedIndustryId = industryId;
            _appliedIndustryName = industryName;
            _appliedPageSize = result.PageSize;
            Page = result.Page;
            TotalPages = result.TotalPages;
            TotalMatches = result.Total;
            Companies.Clear();
            foreach (var row in result.Items) Companies.Add(row);
            OnPropertyChanged(nameof(HasNoRows));
            OnPropertyChanged(nameof(HintText));
            ErrorText = "";
            StatusText = "行业：" + industryName + " | 本页 " + result.Items.Count + " 条 | " + _statsText;
        }
        catch when (version != _searchVersion)
        {
            // 后发起的查询已经替代此请求。
        }
        finally
        {
            if (version == _searchVersion)
            {
                _loadingPage = false;
                NotifyPageState();
            }
        }
    }

    private void NotifyPageState()
    {
        OnPropertyChanged(nameof(PageText));
        OnPropertyChanged(nameof(CanPreviousPage));
        OnPropertyChanged(nameof(CanNextPage));
    }

    private async Task ShowVersionsAsync()
    {
        var list = await _api.GetMigrationsAsync();
        var sb = new StringBuilder();
        sb.AppendLine("数据库迁移版本（来自 API）：");
        foreach (var m in list)
            sb.AppendLine(string.Format("  V{0:D3} {1}  [{2}]  {3}", m.Version, m.Name, m.State, m.AppliedAt));
        _dialogs.ShowMessage(sb.ToString(), "迁移版本");
    }

    private async Task OpenDetailAsync(Company? company)
    {
        var target = company ?? SelectedCompany;
        if (target == null) return;
        var detail = await _api.GetCompanyAsync(target.CompanyId);
        _dialogs.ShowDetail(detail, _ownerFactory());
    }
}
