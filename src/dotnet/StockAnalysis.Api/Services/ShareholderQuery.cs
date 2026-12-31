using Dapper;
using StockAnalysis.Api.Data;
using StockAnalysis.Api.Models;

namespace StockAnalysis.Api.Services;

public sealed class ShareholderQuery(Db db)
{
    private const string SelectSql = """
        SELECT id AS Id, company_id AS CompanyId, category AS Category, report_date AS ReportDate,
               holder_rank AS HolderRank, holder_name AS HolderName, holder_type AS HolderType,
               shares_type AS SharesType, hold_num AS HoldNum, hold_num_ratio AS HoldNumRatio,
               free_hold_ratio AS FreeHoldRatio, hold_num_change AS HoldNumChange,
               change_ratio AS ChangeRatio, holder_total_num AS HolderTotalNum,
               payload AS Payload, fetched_at AS FetchedAt
        FROM company_shareholder
        WHERE company_id = @id
        ORDER BY category, report_date DESC, holder_rank
        """;

    public async Task<ShareholderBundle?> GetAsync(string companyId, string? reportDate = null)
    {
        await using var conn = db.Open();
        var all = (await conn.QueryAsync<Shareholder>(SelectSql, new { id = companyId })).ToList();
        if (all.Count == 0) return null;

        var reportDates = all.Where(r => !string.IsNullOrEmpty(r.ReportDate))
            .Select(r => r.ReportDate!).Distinct().OrderByDescending(d => d).ToList();
        var requested = string.IsNullOrWhiteSpace(reportDate) ? null : reportDate.Trim();
        if (requested is not null && !reportDates.Contains(requested)) requested = null;

        // 默认口径：每类只保留最新一期；指定报告期：每类只保留该期（controller 无报告期，恒保留）
        var latest = all
            .GroupBy(r => r.Category)
            .SelectMany(g =>
            {
                if (requested is not null)
                    return ForDate(g, requested);
                var maxDate = g.Where(r => !string.IsNullOrEmpty(r.ReportDate))
                               .Select(r => r.ReportDate).Max();
                return maxDate is null
                    ? g.ToList()
                    : g.Where(r => r.ReportDate == null || r.ReportDate == maxDate).ToList();
            })
            .ToList();

        static IEnumerable<Shareholder> ForDate(IGrouping<string, Shareholder> g, string date) =>
            g.Where(r => r.ReportDate == null || r.ReportDate == date);

        return new ShareholderBundle
        {
            CompanyId = companyId,
            FetchedAt = all.Select(r => r.FetchedAt).Max(),
            ReportDates = reportDates,
            SelectedReportDate = requested,
            Controller = latest.Where(r => r.Category == "controller").ToList(),
            TopHolders = latest.Where(r => r.Category == "sdgd").ToList(),
            TopFloatHolders = latest.Where(r => r.Category == "sdltgd").ToList(),
            HolderCounts = latest.Where(r => r.Category == "gdrs").ToList(),
            Institutions = latest.Where(r => r.Category == "jgcc").ToList(),
            Funds = latest.Where(r => r.Category == "jjcg").ToList()
        };
    }
}
