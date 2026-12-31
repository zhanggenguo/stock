using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using StockQuery.Wpf.Charting;

namespace StockQuery.Wpf.ViewModels;

public sealed record WorkspaceMenuItem(string Key, string Title, bool Available);
public sealed class WorkspaceMenuGroup(string title, params WorkspaceMenuItem[] items) : ViewModelBase
{
    private bool _expanded;
    public string Title { get; } = title;
    public WorkspaceMenuItem[] Items { get; } = items;
    public bool Expanded { get => _expanded; set => SetField(ref _expanded, value); }
}
public sealed class MarketWorkspaceContext(MarketStatisticsViewModel statistics, MainWindowViewModel legacy,
    MarketDeviationViewModel deviation) : ViewModelBase
{
    public const int DeviationSection = 4;
    private int _selectedSection;
    public MarketStatisticsViewModel Statistics { get; } = statistics;
    public MainWindowViewModel Legacy { get; } = legacy;
    public MarketDeviationViewModel Deviation { get; } = deviation;
    public int SelectedSection { get => _selectedSection; set => SetField(ref _selectedSection, value); }
}
public sealed class WorkspaceTab(string key, string title) : ViewModelBase
{
    private bool _active;
    private object? _content;
    public string Key { get; } = key;
    public string Title { get; } = title;
    public bool Active { get => _active; set => SetField(ref _active, value); }
    public object? Content { get => _content; set => SetField(ref _content, value); }
    public bool CanClose => Key != "statistics";
}
public sealed record WorkspaceSnapshot(int Version, string[] Opened, string Active, bool Collapsed)
{
    public bool ZoomX { get; init; } = true;
    public bool ZoomY { get; init; }
}

public sealed class WorkspaceStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StockQuery.Wpf", "workspace-v1.json");
    public WorkspaceSnapshot? Read()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<WorkspaceSnapshot>(File.ReadAllText(_path)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
    public void Save(WorkspaceSnapshot state)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(state));
            File.Move(temp, _path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

public sealed class WorkspaceViewModel : ViewModelBase, IDisposable
{
    private readonly MainWindowViewModel _legacy;
    private readonly MarketStatisticsViewModel _statistics;
    private readonly WorkspaceStore _store;
    private readonly MarketWorkspaceContext _market;
    private readonly WorkspaceSessionFactory _sessions;
    private readonly ChartWheelSettings _wheelSettings;
    private WorkspacePageSession<MainWindowViewModel>? _companies;
    private WorkspacePageSession<HolderPerspectiveViewModel>? _holders;
    private WorkspacePageSession<FundViewModel>? _funds;
    private bool _collapsed;
    private WorkspaceTab? _selected;
    private readonly Dictionary<string, string> _titles = new()
    {
        ["statistics"] = "市场统计", ["companies"] = "公司与个股", ["industries"] = "行业与公司",
        ["holders"] = "股东透视", ["funds"] = "基金"
    };
    public ObservableCollection<WorkspaceTab> Tabs { get; } = [];
    public WorkspaceTab? Selected { get => _selected; private set => SetField(ref _selected, value); }
    public bool Collapsed { get => _collapsed; private set => SetField(ref _collapsed, value); }
    public WorkspaceMenuGroup[] Groups { get; } =
    [
        new("宏观经济数据", new("growth", "经济增长", false), new("prices", "价格与景气", false),
            new("population", "就业与居民", false), new("consumption", "消费与外贸", false)),
        new("货币金融数据", new("credit", "货币与信用", false), new("rates", "利率与国债", false),
            new("fx", "汇率", false), new("debt", "债务结构", false)),
        new("房地产与资产价格", new("housing", "城市房价与租金", false), new("land", "成交与土地", false),
            new("affordability", "住房负担能力", false)),
        new("行业产业数据", new("industries", "行业与公司", true), new("operations", "产业运行", false),
            new("investment", "投资与贸易", false), new("competition", "竞争格局", false)),
        new("企业与证券数据", new("statistics", "市场统计", true), new("companies", "公司与个股", true),
            new("holders", "股东透视", true), new("funds", "基金", true))
    ];
    public ICommand OpenCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand ToggleCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand OpenCollectionCommand => _legacy.OpenCollectionCommand;
    public ICommand OpenInfoSourcesCommand => _legacy.OpenInfoSourcesCommand;
    public ICommand ShowVersionsCommand => _legacy.ShowVersionsCommand;

    public WorkspaceViewModel(MainWindowViewModel legacy, MarketStatisticsViewModel statistics, WorkspaceStore store,
        WorkspaceSessionFactory sessions, MarketDeviationViewModel deviation, ChartWheelSettings wheelSettings)
    {
        _legacy = legacy; _statistics = statistics; _store = store; _sessions = sessions;
        _wheelSettings = wheelSettings;
        _market = new(statistics, legacy, deviation);
        OpenCommand = new RelayCommand(p => { if (p is string key) Open(key); });
        CloseCommand = new RelayCommand(p => { if (p is WorkspaceTab tab) Close(tab); });
        ToggleCommand = new RelayCommand(_ => Collapsed = !Collapsed);
        RefreshCommand = new RelayCommand(_ => Refresh());
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Collapsed)) Save(); };
        var state = _store.Read();
        if (state?.Version == 1)
        {
            _wheelSettings.ZoomX = state.ZoomX;
            _wheelSettings.ZoomY = state.ZoomY;
        }
        _wheelSettings.PropertyChanged += OnWheelSettingsChanged;
        _collapsed = state?.Version == 1 && state.Collapsed;
        Tabs.Add(new("statistics", _titles["statistics"]));
        if (state?.Version == 1 && state.Opened is not null)
            foreach (var key in state.Opened)
                if (key is not null && key != "statistics" && _titles.TryGetValue(key, out var title) && !Tabs.Any(t => t.Key == key))
                    Tabs.Add(new(key, title));
        Groups[^1].Expanded = true;
        var active = state?.Version == 1 ? state.Active : null;
        Activate(Tabs.FirstOrDefault(t => t.Key == active) ?? Tabs[0]);
    }
    private void Open(string key)
    {
        if (!_titles.TryGetValue(key, out var title)) return;
        var tab = Tabs.FirstOrDefault(t => t.Key == key);
        if (tab is null) { tab = new(key, title); Tabs.Add(tab); }
        Activate(tab);
    }
    private void Activate(WorkspaceTab tab)
    {
        if (Selected == tab) return;
        if (tab.Content is null)
        {
            if (tab.Key is "companies" or "industries" && _companies is null)
            {
                _companies = _sessions.CreateCompanies();
                _companies.Content.LoadedCommand.Execute(null);
            }
            tab.Content = tab.Key switch
            {
                "statistics" => _market,
                "holders" => (_holders = _sessions.CreateHolders()).Content,
                "funds" => (_funds = _sessions.CreateFunds()).Content,
                _ => _companies!.Content
            };
        }
        if (Selected is not null) Selected.Active = false;
        Selected = tab; tab.Active = true;
        if (tab.Key == "industries") Groups[3].Expanded = true;
        Save();
    }
    private void Close(WorkspaceTab tab)
    {
        if (!tab.CanClose || !Tabs.Contains(tab)) return;
        var index = Tabs.IndexOf(tab);
        var active = Selected == tab;
        Tabs.Remove(tab);
        tab.Content = null;
        if (tab.Key is "companies" or "industries" && !Tabs.Any(t => t.Key is "companies" or "industries"))
        {
            _companies?.Dispose(); _companies = null;
        }
        if (tab.Key == "holders") { _holders?.Dispose(); _holders = null; }
        if (tab.Key == "funds") { _funds?.Dispose(); _funds = null; }
        if (active)
        {
            Selected = null;
            Activate(Tabs[Math.Min(index, Tabs.Count - 1)]);
        }
        Save();
    }
    private void Refresh()
    {
        switch (Selected?.Key)
        {
            case "statistics":
                switch (_market.SelectedSection)
                {
                    case 1: _legacy.Turnover.RefreshCommand.Execute(null); break;
                    case 2: _legacy.MarketCap.RefreshCommand.Execute(null); break;
                    case 3: _legacy.PriceStats.RefreshCommand.Execute(null); break;
                    case MarketWorkspaceContext.DeviationSection: _market.Deviation.QueryCommand.Execute(null); break;
                    default: _statistics.ApplyCommand.Execute(null); break;
                }
                break;
            case "companies": case "industries": _companies?.Content.SearchCommand.Execute(null); break;
            case "holders": _holders?.Content.SearchCommand.Execute(null); break;
            case "funds": _funds?.Content.RefreshCommand.Execute(null); break;
        }
    }
    private void OnWheelSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Save();
    private void Save() => _store.Save(new(1, Tabs.Select(t => t.Key).ToArray(), Selected?.Key ?? "statistics", Collapsed)
        { ZoomX = _wheelSettings.ZoomX, ZoomY = _wheelSettings.ZoomY });
    public void Dispose()
    {
        _wheelSettings.PropertyChanged -= OnWheelSettingsChanged;
        Save(); _statistics.Dispose(); _market.Deviation.Dispose();
        _companies?.Dispose(); _holders?.Dispose(); _funds?.Dispose();
    }
}
