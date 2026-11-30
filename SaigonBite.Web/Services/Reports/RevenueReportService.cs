using Microsoft.EntityFrameworkCore;
using SaigonBite.Domain.Reports;

namespace SaigonBite.Web.Services.Reports;

public interface IRevenueReportService
{
    /// <summary>Both dates inclusive, by placement date (Vietnam local date).</summary>
    Task<RevenueReport> GetAsync(DateOnly from, DateOnly to);
}

// Uses Nhi's OrderLine (UnitPrice = price snapshot, FR16/FR36). The branch has NO global query filters, so soft-deleted
// brands and items are included automatically (FR17).
public sealed class RevenueReportService(SaigonBiteDbContext db) : IRevenueReportService
{
    public async Task<RevenueReport> GetAsync(DateOnly from, DateOnly to)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);           // exclusive upper bound

        var orders = await db.Set<Order>().AsNoTracking()
            .Where(o => o.PlacedAt >= start && o.PlacedAt < end && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Failed)
            .Select(o => new { o.Id, o.Status, o.PaymentMethod, o.RoundedTotal }).ToListAsync();

        var lineRows = await (
            from l in db.Set<OrderLine>().AsNoTracking()
            join o in db.Set<Order>().Where(x => x.PlacedAt >= start && x.PlacedAt < end) on l.OrderId equals o.Id
            join mi in db.Set<MenuItem>() on l.MenuItemId equals mi.Id
            join b in db.Set<Brand>() on mi.BrandId equals b.Id
            select new { l.OrderId, Brand = b.Name, mi.Category, l.Quantity, l.UnitPrice }).ToListAsync();

        var linesByOrder = lineRows.ToLookup(x => x.OrderId, x => new RevenueLine(x.Brand, x.Category, x.Quantity, x.UnitPrice));
        return RevenueCalculator.Build(orders.Select(o =>
            new RevenueOrder(o.Id, o.Status, o.PaymentMethod, o.RoundedTotal, linesByOrder[o.Id].ToList())));
    }
}
