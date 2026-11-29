using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Business.Hubs;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Reports;

public sealed record HubUtilizationRow(int HubId, string HubName, string District, bool IsActive, int OrdersHandled,
                                       int OrdersPrepared, decimal? AvgPrepMinutes, HubLoad CurrentLoad,
                                       int QuietDiscountCount, long QuietDiscountTotal);

public sealed record HubOption(int Id, string Name);

public sealed record HubUtilizationTotals(int OrdersHandled, int OrdersPrepared, decimal? AvgPrepMinutes,
                                          int QuietDiscountCount, long QuietDiscountTotal);

public sealed record HubUtilizationReport(DateOnly From, DateOnly To, int? HubId, DateTime GeneratedAt,
                                          IReadOnlyList<HubUtilizationRow> Rows, HubUtilizationTotals Totals);

/// <summary>
/// Report R2 Hub Utilization (owner 523C0007). FR50, FR51, A-13:
/// <list type="bullet">
/// <item>the period is a range of placement dates in Vietnam time (default: today);</item>
/// <item>orders handled = orders placed in the range that reached Confirmed;</item>
/// <item>average preparation time = mean minutes from the Confirmed row to the Ready row of the status history (FR47);</item>
/// <item>current load % = live, from <see cref="IHubLoadCalculator"/>, when the report runs;</item>
/// <item>Quiet Kitchen discounts = number and VND total of orders with Q &gt; 0, excluding orders later Cancelled.</item>
/// </list>
/// Deactivated hubs stay listed for periods in which they had orders (FR11).
/// </summary>
public interface IHubUtilizationReportService
{
    Task<ServiceResult<HubUtilizationReport>> BuildAsync(DateOnly from, DateOnly to, int? hubId);
    Task<IReadOnlyList<HubOption>> GetHubOptionsAsync();
}

public sealed class HubUtilizationReportService : IHubUtilizationReportService
{
    public const int MaxRangeDays = 366;
    private readonly AppDbContext _db;
    private readonly IHubLoadCalculator _load;
    private readonly IClock _clock;

    public HubUtilizationReportService(AppDbContext db, IHubLoadCalculator load, IClock clock)
    {
        _db = db;
        _load = load;
        _clock = clock;
    }

    public async Task<IReadOnlyList<HubOption>> GetHubOptionsAsync() =>
        await _db.Hubs.IgnoreQueryFilters().AsNoTracking().OrderBy(h => h.Name)
            .Select(h => new HubOption(h.Id, h.IsActive ? h.Name : h.Name + " (deactivated)")).ToListAsync();

    public async Task<ServiceResult<HubUtilizationReport>> BuildAsync(DateOnly from, DateOnly to, int? hubId)
    {
        if (to < from)
            return ServiceResult<HubUtilizationReport>.From(ServiceResult.Fail("To", "The end date cannot be before the start date."));
        if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
            return ServiceResult<HubUtilizationReport>.From(ServiceResult.Fail("To", "Choose a period of at most {0} days.", MaxRangeDays));

        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue); // exclusive

        var orders = await _db.Orders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.PlacedAt >= start && o.PlacedAt < end && (hubId == null || o.HubId == hubId))
            .Select(o => new
            {
                o.HubId,
                o.Status,
                Q = o.Snapshot != null ? o.Snapshot.QuietDiscount : 0m,
                ConfirmedAt = o.History.Where(h => h.ToStatus == OrderStatus.Confirmed).Min(h => (DateTime?)h.At),
                ReadyAt = o.History.Where(h => h.ToStatus == OrderStatus.Ready).Min(h => (DateTime?)h.At)
            })
            .ToListAsync();

        var hubs = await _db.Hubs.IgnoreQueryFilters().AsNoTracking()
            .Where(h => hubId == null || h.Id == hubId)
            .Select(h => new { h.Id, h.Name, h.District, h.IsActive })
            .ToListAsync();

        var hubsWithOrders = orders.Select(o => o.HubId).ToHashSet();
        hubs = hubs.Where(h => h.IsActive || hubsWithOrders.Contains(h.Id) || hubId == h.Id).ToList();
        var loads = await _load.GetLoadsAsync(hubs.Select(h => h.Id));

        var rows = new List<HubUtilizationRow>();
        decimal allPrepMinutes = 0;
        foreach (var h in hubs)
        {
            var mine = orders.Where(o => o.HubId == h.Id).ToList();
            var handled = mine.Count(o => o.ConfirmedAt != null);
            var prepMinutes = mine.Where(o => o.ConfirmedAt != null && o.ReadyAt != null && o.ReadyAt >= o.ConfirmedAt)
                                  .Select(o => (decimal)(o.ReadyAt!.Value - o.ConfirmedAt!.Value).TotalMinutes).ToList();
            allPrepMinutes += prepMinutes.Sum();
            var quiet = mine.Where(o => o.Q > 0 && o.Status != OrderStatus.Cancelled).ToList();
            rows.Add(new HubUtilizationRow(h.Id, h.Name, h.District, h.IsActive, handled, prepMinutes.Count,
                Average(prepMinutes.Sum(), prepMinutes.Count), loads[h.Id], quiet.Count, Vnd(quiet.Sum(o => o.Q))));
        }

        rows = rows.OrderByDescending(r => r.OrdersHandled).ThenBy(r => r.HubName).ToList();
        var prepared = rows.Sum(r => r.OrdersPrepared);
        var totals = new HubUtilizationTotals(rows.Sum(r => r.OrdersHandled), prepared, Average(allPrepMinutes, prepared),
            rows.Sum(r => r.QuietDiscountCount), rows.Sum(r => r.QuietDiscountTotal));

        return ServiceResult<HubUtilizationReport>.Ok(new HubUtilizationReport(from, to, hubId, _clock.Now, rows, totals));
    }

    private static decimal? Average(decimal sum, int count) =>
        count == 0 ? null : Math.Round(sum / count, 1, MidpointRounding.AwayFromZero);

    private static long Vnd(decimal amount) => (long)Math.Round(amount, 0, MidpointRounding.AwayFromZero);
}

/// <summary>CSV export of R2 (FR51). Built from the same report object as the screen, so the totals are identical.</summary>
public static class HubUtilizationCsv
{
    public static string Write(HubUtilizationReport report)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"SaigonBite R2 Hub Utilization,{report.From:yyyy-MM-dd},{report.To:yyyy-MM-dd},generated {report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", inv)}");
        sb.AppendLine("Hub,District,Status,Orders handled,Orders prepared,Avg preparation (min),Current load %,Badge,Quiet discounts,Quiet discount total (VND)");
        foreach (var r in report.Rows)
        {
            sb.AppendLine(string.Join(',',
                Esc(r.HubName), Esc(r.District), r.IsActive ? "Active" : "Deactivated",
                r.OrdersHandled.ToString(inv), r.OrdersPrepared.ToString(inv), r.AvgPrepMinutes?.ToString("0.0", inv) ?? "",
                r.CurrentLoad.Percent.ToString("0.0", inv), r.CurrentLoad.Badge.ToString(),
                r.QuietDiscountCount.ToString(inv), r.QuietDiscountTotal.ToString(inv)));
        }
        var t = report.Totals;
        sb.AppendLine(string.Join(',', "TOTAL", "", "", t.OrdersHandled.ToString(inv), t.OrdersPrepared.ToString(inv),
            t.AvgPrepMinutes?.ToString("0.0", inv) ?? "", "", "", t.QuietDiscountCount.ToString(inv), t.QuietDiscountTotal.ToString(inv)));
        return sb.ToString();
    }

    private static string Esc(string s) =>
        s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
