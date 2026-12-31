using System.IO;
using Newtonsoft.Json;

namespace StockQuery.Wpf.Services;

/// <summary>采集请求间隔设置，按任务类型分别保存。</summary>
public sealed record CollectionSettings(
    double CompanyIntervalSeconds = 0.3,
    double MarketIntervalSeconds = 0.05,
    double FundIntervalSeconds = 0.05,
    DateTime? TurnoverStartDate = null,
    DateTime? TurnoverEndDate = null,
    string TurnoverSource = "official");

public interface ICollectionSettings
{
    CollectionSettings Values { get; }
    void Save(CollectionSettings values);
}

/// <summary>把采集间隔保存到本机用户目录，避免改动发布目录中的 appsettings.json。</summary>
public sealed class CollectionSettingsService : ICollectionSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StockQuery.Wpf", "collection-settings.json");

    public CollectionSettings Values { get; private set; } = Load();

    public void Save(CollectionSettings values)
    {
        Values = values;
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(FilePath, JsonConvert.SerializeObject(values, Formatting.Indented));
    }

    private static CollectionSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new CollectionSettings();
            var json = File.ReadAllText(FilePath);
            var value = JsonConvert.DeserializeObject<CollectionSettings>(json);
            return value is null ? new CollectionSettings() : value;
        }
        catch
        {
            // 设置损坏时回退默认值，不阻塞采集管理窗口。
            return new CollectionSettings();
        }
    }
}
