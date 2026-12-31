using System.Net.Http;
using System.Windows;
using StockQuery.Wpf.Navigation;
using StockQuery.Wpf.Services;

namespace StockQuery.Wpf.ViewModels;

// Each closable page owns its HTTP client so closing it cancels pending requests.
public sealed class WorkspacePageSession<T>(HttpClient http, T content, CancellationTokenSource? lifetime = null) : IDisposable
{
    public T Content { get; } = content;
    public void Dispose() { lifetime?.Cancel(); http.Dispose(); lifetime?.Dispose(); }
}

public sealed class WorkspaceSessionFactory(
    IHttpClientFactory clients, IDialogService dialogs, Func<Window> owner)
{
    public WorkspacePageSession<MainWindowViewModel> CreateCompanies()
    {
        var http = clients.CreateClient("WorkspacePages");
        var api = new ApiClient(http);
        var lifetime = new CancellationTokenSource();
        return new(http, new MainWindowViewModel(api, dialogs, owner,
            new HolderPerspectiveViewModel(api), new PriceStatsViewModel(api), new FundViewModel(api),
            new TurnoverViewModel(api), new MarketCapViewModel(api), lifetime.Token), lifetime);
    }

    public WorkspacePageSession<HolderPerspectiveViewModel> CreateHolders()
    {
        var http = clients.CreateClient("WorkspacePages");
        return new(http, new HolderPerspectiveViewModel(new ApiClient(http)));
    }

    public WorkspacePageSession<FundViewModel> CreateFunds()
    {
        var http = clients.CreateClient("WorkspacePages");
        return new(http, new FundViewModel(new ApiClient(http)));
    }
}
