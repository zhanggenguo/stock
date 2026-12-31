using System.Windows;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StockQuery.Wpf.Charting;
using StockQuery.Wpf.Navigation;
using StockQuery.Wpf.Services;
using StockQuery.Wpf.ViewModels;
using StockQuery.Wpf.Views;

namespace StockQuery.Wpf;

/// <summary>
/// WPF 应用入口：加载配置 → 装配 DI → 显示主窗口。
/// 保留旧 Program.cs 的“加载配置→构造客户端→注入→可读异常提示”流程（ADR-001 不变）。
/// </summary>
public partial class App : Application
{
    private IServiceProvider? _provider;
    private Window? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
                .Build();

            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(config);
            services.AddSingleton<ICollectionSettings, CollectionSettingsService>();
            services.AddHttpClient<IApiClient, ApiClient>(c =>
            {
                c.BaseAddress = new Uri(config["ApiBaseUrl"] ?? "http://localhost:5000");
                c.Timeout = TimeSpan.FromSeconds(30);
            });
            services.AddHttpClient<MarketStatisticsClient>(c =>
            {
                c.BaseAddress = new Uri(config["ApiBaseUrl"] ?? "http://localhost:5000");
                c.Timeout = TimeSpan.FromSeconds(120);
            });
            services.AddHttpClient("WorkspacePages", c =>
            {
                c.BaseAddress = new Uri(config["ApiBaseUrl"] ?? "http://localhost:5000");
                c.Timeout = TimeSpan.FromSeconds(30);
            });
            services.AddTransient(sp => new WorkspaceSessionFactory(
                sp.GetRequiredService<System.Net.Http.IHttpClientFactory>(), sp.GetRequiredService<IDialogService>(),
                () => _mainWindow!));
            services.AddSingleton<WorkspaceStore>();
            services.AddSingleton((ChartWheelSettings)Resources["ChartWheelSettings"]);
            services.AddTransient<MarketStatisticsViewModel>();
            services.AddTransient<MarketDeviationViewModel>();
            services.AddTransient<WorkspaceViewModel>();

            // 轮询定时器：采集管理每次打开窗口创建独立实例。
            services.AddTransient<IPollTimer>(_ => new DispatcherTimerAdapter(TimeSpan.FromMilliseconds(3500)));

            // 主窗口 VM 持有三个子页签的 VM：基础信息（自身）、股东透视、股价统计、基金。
            services.AddTransient<MainWindowViewModel>(sp =>
                new MainWindowViewModel(
                    sp.GetRequiredService<IApiClient>(),
                    sp.GetRequiredService<IDialogService>(),
                    () => _mainWindow!,
                    sp.GetRequiredService<HolderPerspectiveViewModel>(),
                    sp.GetRequiredService<PriceStatsViewModel>(),
                    sp.GetRequiredService<FundViewModel>(),
                    sp.GetRequiredService<TurnoverViewModel>(),
                    sp.GetRequiredService<MarketCapViewModel>()));
            services.AddTransient<DetailViewModel>(sp =>
                new DetailViewModel(sp.GetRequiredService<IApiClient>()));
            services.AddTransient<InfoSourceViewModel>(sp =>
                new InfoSourceViewModel(
                    sp.GetRequiredService<IApiClient>(),
                    sp.GetRequiredService<IDialogService>()));
            services.AddTransient<CollectionViewModel>(sp =>
                new CollectionViewModel(
                    sp.GetRequiredService<IApiClient>(),
                    sp.GetRequiredService<IDialogService>(),
                    sp.GetRequiredService<IPollTimer>(),
                    sp.GetRequiredService<ICollectionSettings>()));
            services.AddTransient<HolderPerspectiveViewModel>(sp =>
                new HolderPerspectiveViewModel(sp.GetRequiredService<IApiClient>()));
            services.AddTransient<PriceStatsViewModel>(sp =>
                new PriceStatsViewModel(sp.GetRequiredService<IApiClient>()));
            services.AddTransient<FundViewModel>(sp =>
                new FundViewModel(sp.GetRequiredService<IApiClient>()));
            services.AddTransient<TurnoverViewModel>(sp =>
                new TurnoverViewModel(sp.GetRequiredService<IApiClient>()));
            services.AddTransient<MarketCapViewModel>(sp =>
                new MarketCapViewModel(sp.GetRequiredService<IApiClient>()));

            // 窗口工厂：每次打开子窗口都创建新的 ViewModel 实例。
            services.AddTransient<Func<Company, Window, DetailWindow>>(sp => (company, owner) =>
            {
                var vm = sp.GetRequiredService<DetailViewModel>();
                vm.Initialize(company);
                return new DetailWindow { DataContext = vm };
            });
            services.AddTransient<Func<Window, InfoSourceWindow>>(sp => owner =>
                new InfoSourceWindow { DataContext = sp.GetRequiredService<InfoSourceViewModel>() });
            services.AddTransient<Func<Window, CollectionWindow>>(sp => owner =>
                new CollectionWindow { DataContext = sp.GetRequiredService<CollectionViewModel>() });

            services.AddSingleton<IDialogService>(sp => new DialogService(
                sp.GetRequiredService<Func<Company, Window, DetailWindow>>(),
                sp.GetRequiredService<Func<Window, InfoSourceWindow>>(),
                sp.GetRequiredService<Func<Window, CollectionWindow>>()));

            services.AddTransient<MainWindow>(sp =>
                new MainWindow { DataContext = sp.GetRequiredService<WorkspaceViewModel>() });

            _provider = services.BuildServiceProvider();
            _mainWindow = _provider.GetRequiredService<MainWindow>();
            MainWindow = _mainWindow;
            _mainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        (_provider as IDisposable)?.Dispose();
        base.OnExit(e);
    }
}
