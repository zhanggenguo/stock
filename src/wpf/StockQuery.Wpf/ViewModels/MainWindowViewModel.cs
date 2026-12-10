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
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private readonly IDialogService _dialogs;
    private Func<Window> _ownerFactory;

    private IndustryNodeViewModel? _selectedIndustryNode;
    private string _selectedIndustryName = "全部公司";
    private string _keyword = "";
    private string _selectedExchange = "全部";
    private int _limit = 500;
    private string _statsText = "";
    private bool _suppressTreeSelection;

    public MainWindowViewModel(IApiClient api, IDialogService dialogs, Func<Window> ownerFactory)
    {
        _api = api;
        _dialogs = dialogs;
        _ownerFactory = ownerFactory;

        LoadedCommand = new AsyncRelayCommand(_ => LoadAsync(), ex => ReportError(ex.Message));
        SearchCommand = new AsyncRelayCommand(_ => DoSearchAsync(), ex => ReportError(ex.Message));
        ResetCommand = new AsyncRelayCommand(_ => ResetAsync(), ex => ReportError(ex.Message));
        RefreshStatsCommand = new AsyncRelayCommand(_ => RefreshStatsAsync(), ex => ReportError(ex.Message));
        ShowVersionsCommand = new AsyncRelayCommand(_ => ShowVersionsAsync(), ex => ReportError(ex.Message));
        OpenDetailCommand = new AsyncRelayCommand(p => OpenDetailAsync(p as Company), ex => ReportError(ex.Message));
        OpenInfoSourcesCommand = new RelayCommand(_ => _dialogs.ShowInfoSources(_ownerFactory()));
        OpenCollectionCommand = new RelayCommand(_ => _dialogs.ShowCollection(_ownerFactory()));
        TreeSelectionChangedCommand = new AsyncRelayCommand(p => OnTreeSelectionChangedAsync(p as IndustryNodeViewModel), ex => ReportError(ex.Message));
        SelectRowCommand = new RelayCommand(p => SelectedCompany = p as Company);

        ErrorText = "";
    }

    public ObservableCollection<IndustryNodeViewModel> IndustryTree { get; } = new();
    public ObservableCollection<Company> Companies { get; } = new();
    public string[] ExchangeOptions { get; } = { "全部", "SSE", "SZSE", "BSE" };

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

    /// <summary>条数：TextBox 中输入，VM 端 clamp 到 10~5000（替代 WinForms NumericUpDown）。</summary>
    public int Limit
    {
        get => _limit;
        set => SetField(ref _limit, Math.Clamp(value, 10, 5000));
    }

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
        string exchange = SelectedExchange == "全部" ? "" : SelectedExchange;
        var rows = await _api.SearchAsync(Keyword.Trim(), exchange, Limit, SelectedIndustryNode?.IndustryId);
        Companies.Clear();
        foreach (var row in rows) Companies.Add(row);
        OnPropertyChanged(nameof(HasNoRows));
        OnPropertyChanged(nameof(HintText));
        StatusText = "行业：" + _selectedIndustryName + " | 本次 " + rows.Count + " 条 | " + _statsText;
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
