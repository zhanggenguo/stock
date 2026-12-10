using System.Collections.ObjectModel;
using System.Windows.Input;
using StockQuery.Wpf.Charting;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

/// <summary>
/// 详情窗口 ViewModel：35 字段公司资料 + 历史股价表格 + ScottPlot 图表参数。
/// 图表绘制由纯 C# 的 PriceChartController 完成，VM 不持有 WpfPlot 控件。
/// </summary>
public sealed class DetailViewModel : ViewModelBase
{
    private readonly IApiClient _api;
    private PriceChartController? _chart;
    private string _title = "公司详情";
    private string _priceHint = "";
    private bool _showVolume;
    private bool _showPrice = true;
    private bool _manualPriceAxis;
    private double _priceMin;
    private double _priceMax = 100;
    private double _priceInterval = 1;
    private string _hoverText = PriceChartController.DefaultHoverText;
    private string _priceTabHeader = "历史股价";
    private Company? _company;
    private IChartHost? _host;

    public DetailViewModel(IApiClient api)
    {
        _api = api;

        LoadedCommand = new AsyncRelayCommand(_ => LoadMarketAsync(), ex => ReportError(ex.Message));
        ApplyAxisCommand = new RelayCommand(_ =>
        {
            if (!ManualPriceAxis || _chart == null) return;
            if (!_chart.ApplyPriceAxis(PriceMin, PriceMax, PriceInterval))
                ShowAxisWarningRequested?.Invoke(this, EventArgs.Empty);
        });
        ShowVolumeChangedCommand = new RelayCommand(_ => ApplyVisibility());
        ShowPriceChangedCommand = new RelayCommand(_ => ApplyVisibility());
        ManualAxisChangedCommand = new RelayCommand(_ =>
        {
            OnPropertyChanged(nameof(AxisControlsEnabled));
            if (!ManualPriceAxis) _chart?.ResetPriceAxis();
        });
        ChartMouseWheelCommand = new RelayCommand(_ => _chart?.UpdateDateTicks());
        ChartMouseUpCommand = new RelayCommand(_ => _chart?.UpdateDateTicks());
        ChartMouseMoveCommand = new RelayCommand(p =>
        {
            if (_chart == null || p is not ScottPlot.Pixel pixel) return;
            var row = _chart.HitTest(pixel);
            HoverText = row == null ? PriceChartController.DefaultHoverText : PriceChartController.HoverText(row);
        });
        CloseCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>由窗口工厂在显示前注入公司档案。</summary>
    public void Initialize(Company company)
    {
        _company = company;
        Title = (company.Name ?? "") + "（" + company.Code ?? "" + "）";
        FillCompany(company);
    }

    /// <summary>由 DetailWindow 在 Loaded 时注入图表宿主（WpfPlot 适配器）。</summary>
    public void AttachChart(IChartHost host)
    {
        _host = host;
        _chart = new PriceChartController(host);
        _chart.ResetPriceAxis();
    }

    public string Title { get => _title; set => SetField(ref _title, value); }
    public string PriceTabHeader { get => _priceTabHeader; set => SetField(ref _priceTabHeader, value); }
    public string PriceHint { get => _priceHint; set => SetField(ref _priceHint, value); }
    public bool HasNoMarketRows => MarketRows.Count == 0;

    public ObservableCollection<CompanyFieldViewModel> CompanyFields { get; } = new();
    public ObservableCollection<MarketHistory> MarketRows { get; } = new();

    public bool ShowVolume
    {
        get => _showVolume;
        set { if (SetField(ref _showVolume, value)) ApplyVisibility(); }
    }

    public bool ShowPrice
    {
        get => _showPrice;
        set { if (SetField(ref _showPrice, value)) ApplyVisibility(); }
    }

    public bool ManualPriceAxis
    {
        get => _manualPriceAxis;
        set
        {
            if (SetField(ref _manualPriceAxis, value))
            {
                OnPropertyChanged(nameof(AxisControlsEnabled));
                if (!value) _chart?.ResetPriceAxis();
            }
        }
    }
    public double PriceMin { get => _priceMin; set => SetField(ref _priceMin, value); }
    public double PriceMax { get => _priceMax; set => SetField(ref _priceMax, value); }
    public double PriceInterval { get => _priceInterval; set => SetField(ref _priceInterval, value); }
    public bool AxisControlsEnabled => ManualPriceAxis;
    public string HoverText { get => _hoverText; set => SetField(ref _hoverText, value); }

    public ICommand LoadedCommand { get; }
    public ICommand ApplyAxisCommand { get; }
    public ICommand ShowVolumeChangedCommand { get; }
    public ICommand ShowPriceChangedCommand { get; }
    public ICommand ManualAxisChangedCommand { get; }
    public ICommand ChartMouseMoveCommand { get; }
    public ICommand ChartMouseWheelCommand { get; }
    public ICommand ChartMouseUpCommand { get; }
    public ICommand CloseCommand { get; }

    /// <summary>请求 View 弹出“价格轴设置”警告。</summary>
    public event EventHandler? ShowAxisWarningRequested;
    /// <summary>请求 View 关闭窗口。</summary>
    public event EventHandler? CloseRequested;

    private void FillCompany(Company c)
    {
        CompanyFields.Clear();
        void Add(string label, string? value, bool multiline = false) =>
            CompanyFields.Add(new CompanyFieldViewModel(label, value, multiline));
        static string Num(object? v) => v == null ? "" : Convert.ToString(v) ?? "";

        // 顺序严格照旧 DetailForm.FillCompany（35 字段）。
        Add("公司 ID", c.CompanyId);
        Add("代码", c.Code);
        Add("交易所", c.Exchange);
        Add("板块", c.Board);
        Add("简称", c.Name);
        Add("全称", c.NameFull);
        Add("英文名", c.NameEn);
        Add("曾用名", c.FormerNames);
        Add("上市日", c.ListDate);
        Add("成立日", c.FoundDate);
        Add("东财行业", c.IndustryEm);
        Add("证监会行业", c.IndustryCsrc);
        Add("省份", c.Province);
        Add("法人", c.LegalPerson);
        Add("董事长", c.Chairman);
        Add("总经理", c.President);
        Add("董秘", c.Secretary);
        Add("实控人", c.ActualController);
        Add("注册资本(万)", Num(c.RegCapitalWan));
        Add("员工数", Num(c.EmpNum));
        Add("审计机构", c.Auditor);
        Add("律所", c.LawFirm);
        Add("网址", c.Website);
        Add("电话", c.Tel);
        Add("邮箱", c.Email);
        Add("办公地址", c.Address, true);
        Add("注册地址", c.RegAddress, true);
        Add("发行价", Num(c.IssuePrice));
        Add("面值", Num(c.ParValue));
        Add("发行数量", Num(c.TotalIssueNum));
        Add("抓取时间", c.FetchedAt);
        Add("原始哈希", c.RawHash);
        Add("来源链接", c.SourceUrl, true);
        Add("简介", c.Profile, true);
        Add("经营范围", c.BusinessScope, true);
    }

    private async Task LoadMarketAsync()
    {
        if (_company == null || string.IsNullOrEmpty(_company.CompanyId)) return;
        try
        {
            var rows = await _api.GetMarketDailyAsync(_company.CompanyId, 500);
            MarketRows.Clear();
            if (rows == null || rows.Count == 0)
            {
                PriceHint = "暂无历史股价记录（当前仅回填最近 3 个交易日）";
                OnPropertyChanged(nameof(HasNoMarketRows));
                return;
            }
            foreach (var r in rows) MarketRows.Add(r);
            PriceHint = "";
            PriceTabHeader = "历史股价 (" + rows.Count + ")";
            OnPropertyChanged(nameof(HasNoMarketRows));

            // 图表反转成时间正序，由 controller 内部处理。
            if (_host != null)
            {
                _chart ??= new PriceChartController(_host);
                _chart.Load(rows);
                ApplyVisibility();
            }
        }
        catch (Exception ex)
        {
            PriceHint = "历史股价加载失败：" + ex.Message;
            OnPropertyChanged(nameof(HasNoMarketRows));
        }
    }

    private void ApplyVisibility() => _chart?.UpdateSeriesVisibility(ShowPrice, ShowVolume);
}
